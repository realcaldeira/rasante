import AppKit
import RasanteCore
import RasanteMac

/// O que é desenhado por cima de todas as telas: contornos, setas, círculos e notas. Não recebe cliques. O que marca um item vai
/// junto quando a página rola, e sai quando você clica nele, com Esc ou quando vem outra marca. Os desenhos ficam até limpar.
@MainActor final class Board: Canvas {
  private static let markTime = Duration.seconds(120)
  private static let calm = Duration.milliseconds(50), quick = Duration.milliseconds(16), dwell = Duration.milliseconds(350)
  private static let noteFont = NSFont.systemFont(ofSize: 15, weight: .semibold), widestNote = 280.0, padding = CGSize(width: 11, height: 7)
  /// Quantas leituras seguidas sem achar o item até desistir dele. Uma página que se redesenha some por um instante.
  private static let mostMisses = 10
  private static let traceTime = 0.45, eraseTime = 0.22
  private static var isStill: Bool { NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }

  /// Uma marca ou um desenho, com as medidas contadas de cima para baixo.
  final class Item {
    let mark: Mark?
    let sketch: Sketch?
    fileprivate(set) var area: CGRect
    /// Onde a nota está escrita. nil enquanto não se achou o lugar.
    fileprivate(set) var note: CGRect?
    fileprivate(set) var isHidden = false
    fileprivate var anchor: Anchor?
    /// Quanto o item em que ele está preso já andou.
    fileprivate var start: CGRect?
    fileprivate let home: CGRect
    fileprivate var misses = 0
    fileprivate let since = ContinuousClock.now
    fileprivate let page: Int
    fileprivate var layers: [Layers] = []

    fileprivate init(mark: Mark?, sketch: Sketch?, area: CGRect, anchor: Anchor?, page: Int) {
      (self.mark, self.sketch, self.area, self.home, self.anchor, self.page) = (mark, sketch, area, area, anchor, page)
    }

    var ink: Ink { mark?.ink ?? sketch?.ink ?? .orange }
    var text: String { mark?.note ?? sketch?.note ?? "" }
    /// O desenho no lugar de agora.
    var current: Sketch? {
      sketch.flatMap { sketch in
        Sketch(sketch.shape, path: sketch.path.map { CGPoint(x: $0.x + area.minX - home.minX, y: $0.y + area.minY - home.minY) }, ink: sketch.ink, note: sketch.note)
      }
    }
    fileprivate var path: CGPath? { mark.map { Figures.path(around: area, $0.shape) } ?? current.flatMap(Figures.path) }
    /// Tudo que ele ocupa, com a nota.
    var frame: CGRect { (path?.boundingBox.insetBy(dx: -4, dy: -4) ?? note ?? area).union(note ?? path?.boundingBox ?? area) }
  }

  fileprivate struct Layers {
    let root = CALayer(), halo = CAShapeLayer(), line = CAShapeLayer(), card = CALayer(), text = CATextLayer()
  }

  private(set) var items: [Item] = []
  private(set) var panels: [NSPanel] = []
  /// O botão que aparece quando o mouse para em cima de um desenho.
  let clearButton = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
  private var page = 0
  private var following: Task<Void, Never>?
  private var reading: (task: Task<[TextLayer], Never>, at: ContinuousClock.Instant)?
  private var rest: (place: CGPoint, since: ContinuousClock.Instant) = (.zero, .now)

  /// Onde há texto na tela, para a nota não ficar em cima.
  var readTexts: (@Sendable () async -> [TextLayer])?
  /// Uma marca nova vai aparecer aqui.
  var willMark: (CGRect) async -> Void = { _ in }
  /// O cursor pousa no começo do traço e depois o acompanha, como uma caneta.
  var willDraw: (CGPoint) async -> Void = { _ in }
  var onDraw: ([CGPoint], Double) -> Void = { _, _ in }
  /// O que está desenhado mudou de lugar ou de tamanho.
  var onChange: () -> Void = {}
  var mouse: () -> CGPoint = { NSEvent.mouseLocation }

  init() {
    let button = NSButton(title: tr("Limpar", "Clear"), target: self, action: #selector(pressClear))
    button.image = NSImage(systemSymbolName: "xmark", accessibilityDescription: nil)
    button.imagePosition = .imageLeading
    button.bezelStyle = .push
    button.controlSize = .large
    button.sizeToFit()
    clearButton.contentView = button
    clearButton.setContentSize(button.fittingSize)
    Self.overlay(clearButton)
    clearButton.ignoresMouseEvents = false
  }

  private static func overlay(_ panel: NSPanel) {
    panel.isOpaque = false
    panel.backgroundColor = .clear
    panel.hasShadow = false
    panel.ignoresMouseEvents = true
    panel.hidesOnDeactivate = false
    panel.level = .screenSaver
    panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
  }

  /// O que é ocupado agora, para a legenda desviar.
  var occupied: [CGRect] { items.filter { !$0.isHidden }.map(\.frame) }

  // MARK: - Canvas

  func mark(_ area: CGRect, as mark: Mark, on anchor: Anchor?) async {
    let item = await item(mark: mark, sketch: nil, area: area, anchor: anchor)
    // A mesma marca de novo é a mesma: não se empilha.
    remove { $0.mark != nil && ($0.page != page || $0.area == area) }
    add(item)
    await willMark(area)
  }

  func draw(_ sketch: Sketch, on anchor: Anchor?) async {
    let item = await item(mark: nil, sketch: sketch, area: sketch.area, anchor: anchor), line = Figures.route(of: sketch)
    if let start = line.first { await willDraw(start) }
    add(item)
    if !line.isEmpty { onDraw(line, Self.traceTime) }
  }

  /// O lugar do item é lido antes de desenhar: se a página rolar logo em seguida, já dá para saber quanto.
  private func item(mark: Mark?, sketch: Sketch?, area: CGRect, anchor: Anchor?) async -> Item {
    let item = Item(mark: mark, sketch: sketch, area: area, anchor: anchor, page: page)
    item.start = await anchor?.find()?.area
    return item
  }

  func clear() -> Bool {
    defer { remove { _ in true } }
    return !items.isEmpty
  }

  func drawings() -> [Sketch] { items.filter { !$0.isHidden }.compactMap(\.current) }

  // MARK: - O que tira as marcas

  /// Daqui em diante é outro pedido, ou outro passo: a próxima marca tira as de antes.
  func turnPage() { page += 1 }

  func clearMarks() { remove { $0.mark != nil } }

  func unmark() { clearMarks() }

  /// Você clicou no que estava marcado.
  func clicked(at point: CGPoint) { remove { $0.mark != nil && $0.area.insetBy(dx: -4, dy: -4).contains(point) } }

  @objc private func pressClear() { _ = clear() }

  private func remove(where isGone: (Item) -> Bool) {
    let gone = items.filter(isGone)
    guard !gone.isEmpty else { return }
    items.removeAll(where: isGone)
    let layers = gone.filter { !$0.isHidden }.flatMap(\.layers), closing = items.isEmpty ? panels : []
    gone.filter(\.isHidden).flatMap(\.layers).forEach { $0.root.removeFromSuperlayer() }
    if Self.isStill || layers.isEmpty {
      layers.forEach { $0.root.removeFromSuperlayer() }
      closing.forEach { $0.orderOut(nil) }
    } else {
      layers.forEach(Self.erase)
      Task {
        try? await Task.sleep(for: .seconds(Self.eraseTime))
        layers.forEach { $0.root.removeFromSuperlayer() }
        closing.forEach { $0.orderOut(nil) }
      }
    }
    if items.isEmpty {
      following?.cancel()
      following = nil
      panels = []
      clearButton.orderOut(nil)
    }
    onChange()
  }

  // MARK: - Desenho

  private var top: CGFloat { NSScreen.screens.first?.frame.maxY ?? 0 }
  private func flipped(_ area: CGRect) -> CGRect { CGRect(x: area.minX, y: top - area.maxY, width: area.width, height: area.height) }

  private func add(_ item: Item) {
    if panels.map(\.frame) != NSScreen.screens.map(\.frame) { layOut() }
    items.append(item)
    attach(item)
    place(item)
    if !Self.isStill { drawIn(item) }
    if !item.text.isEmpty { Task { await write(item) } }
    if let shape = item.path?.boundingBox {
      for other in items where other !== item && other.note?.intersects(shape) ?? false && other.sketch?.shape != .text { Task { await write(other) } }
    }
    follow()
    onChange()
  }

  /// Um painel por tela. Com as telas trocadas, os desenhos passam para os novos.
  private func layOut() {
    panels.forEach { $0.orderOut(nil) }
    panels = NSScreen.screens.map { screen in
      let panel = NSPanel(contentRect: screen.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
      Self.overlay(panel)
      let view = NSView()
      view.wantsLayer = true
      view.setAccessibilityElement(false)
      panel.contentView = view
      panel.setFrame(screen.frame, display: true)
      panel.setAccessibilityElement(false)
      panel.orderFrontRegardless()
      return panel
    }
    items.forEach(attach)
    items.forEach(place)
  }

  private func attach(_ item: Item) {
    item.layers.forEach { $0.root.removeFromSuperlayer() }
    item.layers = panels.map { panel in
      let layers = Layers()
      for line in [layers.halo, layers.line] {
        line.fillColor = nil
        line.lineCap = .round
        line.lineJoin = .round
        layers.root.addSublayer(line)
      }
      layers.halo.strokeColor = item.ink.halo.cgColor
      layers.halo.lineWidth = Figures.stroke + 3.5
      layers.line.strokeColor = item.ink.color.cgColor
      layers.line.lineWidth = Figures.stroke
      layers.root.shadowOpacity = 0.3
      layers.root.shadowRadius = 3
      layers.root.shadowOffset = .zero
      layers.card.backgroundColor = item.ink.color.cgColor
      layers.card.borderColor = item.ink.halo.cgColor
      layers.card.borderWidth = 1.5
      layers.card.cornerRadius = 9
      layers.text.string = Self.words(item)
      layers.text.isWrapped = true
      layers.text.contentsScale = panel.backingScaleFactor
      layers.card.addSublayer(layers.text)
      layers.root.addSublayer(layers.card)
      panel.contentView?.layer?.addSublayer(layers.root)
      return layers
    }
  }

  private static func words(_ item: Item) -> NSAttributedString {
    NSAttributedString(string: item.text, attributes: [.font: noteFont, .foregroundColor: item.ink.text])
  }

  static func noteSize(_ item: Item) -> CGSize {
    let text = words(item).boundingRect(with: CGSize(width: widestNote, height: 400), options: [.usesLineFragmentOrigin, .usesFontLeading])
    return CGSize(width: ceil(text.width) + 2 * padding.width + 1, height: ceil(text.height) + 2 * padding.height)
  }

  /// Põe tudo no lugar, sem animar: quem rola a página quer a marca colada nela.
  private func place(_ item: Item) {
    CATransaction.begin()
    CATransaction.setDisableActions(true)
    for (panel, layers) in zip(panels, item.layers) {
      var turn = CGAffineTransform(a: 1, b: 0, c: 0, d: -1, tx: -panel.frame.minX, ty: top - panel.frame.minY)
      let path = item.path?.copy(using: &turn)
      layers.halo.path = path
      layers.line.path = path
      layers.root.isHidden = item.isHidden
      layers.card.isHidden = item.note == nil
      if let note = item.note {
        layers.card.frame = flipped(note).offsetBy(dx: -panel.frame.minX, dy: -panel.frame.minY)
        layers.text.frame = CGRect(origin: .zero, size: note.size).insetBy(dx: Self.padding.width, dy: Self.padding.height)
      }
    }
    CATransaction.commit()
  }

  private func drawIn(_ item: Item) {
    let trace = CABasicAnimation(keyPath: "strokeEnd")
    trace.fromValue = 0
    trace.toValue = 1
    trace.duration = Self.traceTime
    // A mesma cadência do cursor que o acompanha, Glide.pace.
    trace.timingFunction = CAMediaTimingFunction(controlPoints: 1 / 3, 1, 2 / 3, 1)
    for layers in item.layers {
      [layers.halo, layers.line].forEach { $0.add(trace, forKey: "trace") }
      shine(layers, as: item)
    }
  }

  /// O traço brilha algumas vezes na própria cor, para o olho achar, e depois fica quieto.
  private func shine(_ layers: Layers, as item: Item) {
    let glow = CABasicAnimation(keyPath: "shadowRadius"), light = CABasicAnimation(keyPath: "shadowOpacity"), both = CAAnimationGroup()
    (glow.fromValue, glow.toValue) = (2, 9)
    (light.fromValue, light.toValue) = (0.15, 0.75)
    both.animations = [glow, light]
    both.duration = 0.75
    both.autoreverses = true
    both.repeatCount = item.mark == nil ? 2 : 4
    both.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
    layers.halo.shadowColor = (item.ink == .black ? NSColor.white : item.ink.color).cgColor
    layers.halo.shadowOffset = .zero
    layers.halo.add(both, forKey: "shine")
  }

  /// O traço se apaga pelo mesmo caminho em que foi feito, e a nota encolhe.
  private static func erase(_ layers: Layers) {
    let away = CABasicAnimation(keyPath: "strokeStart"), fade = CABasicAnimation(keyPath: "opacity"), shrink = CABasicAnimation(keyPath: "transform.scale")
    (away.fromValue, away.toValue) = (0, 1)
    (fade.fromValue, fade.toValue) = (1, 0)
    (shrink.fromValue, shrink.toValue) = (1, 0.85)
    for animation in [away, fade, shrink] {
      animation.duration = eraseTime
      animation.timingFunction = CAMediaTimingFunction(name: .easeIn)
      animation.fillMode = .forwards
      animation.isRemovedOnCompletion = false
    }
    [layers.halo, layers.line].forEach { $0.add(away, forKey: "away") }
    layers.root.add(fade, forKey: "fade")
    layers.card.add(shrink, forKey: "shrink")
  }

  // MARK: - Notas

  private func write(_ item: Item) async {
    if item.sketch?.shape == .text {
      item.note = inside(CGRect(origin: item.area.origin, size: Self.noteSize(item)))
    } else {
      let texts = await texts()
      guard items.contains(where: { $0 === item }) else { return }
      item.note = notePlace(for: item, texts)
    }
    place(item)
    if !Self.isStill { item.layers.forEach { Self.pop($0.card) } }
    onChange()
  }

  /// A nota cresce um pouco além da conta e assenta.
  private static func pop(_ card: CALayer) {
    let fade = CABasicAnimation(keyPath: "opacity"), grow = CASpringAnimation(keyPath: "transform.scale")
    (fade.fromValue, fade.toValue) = (0, 1)
    fade.duration = 0.16
    (grow.fromValue, grow.toValue) = (0.6, 1)
    (grow.stiffness, grow.damping) = (420, 20)
    grow.duration = grow.settlingDuration
    card.add(fade, forKey: "fade")
    card.add(grow, forKey: "pop")
  }

  /// Várias marcas de uma vez usam a mesma leitura.
  private func texts() async -> [TextLayer] {
    guard let readTexts else { return [] }
    if let reading, .now - reading.at < .seconds(1) { return await reading.task.value }
    let task = Task { await readTexts() }
    reading = (task, .now)
    return await task.value
  }

  private func screen(of area: CGRect) -> CGRect {
    let screens = NSScreen.screens.map { flipped($0.visibleFrame) }
    func share(_ screen: CGRect) -> Double { screen.intersection(area).isNull ? 0 : screen.intersection(area).width * screen.intersection(area).height + 1 }
    return screens.max { share($0) < share($1) } ?? area
  }

  private func inside(_ note: CGRect) -> CGRect {
    let screen = screen(of: note)
    return CGRect(x: max(screen.minX, min(note.minX, screen.maxX - note.width)), y: max(screen.minY, min(note.minY, screen.maxY - note.height)), width: note.width, height: note.height)
  }

  private func notePlace(for item: Item, _ texts: [TextLayer]) -> CGRect {
    // A nota de uma seta explica de onde ela sai.
    let target = item.current.flatMap { [.line, .arrow].contains($0.shape) ? CGRect(origin: $0.path[0], size: .zero).insetBy(dx: -6, dy: -6) : nil }
      ?? item.path?.boundingBox ?? item.area
    let screen = screen(of: target)
    let others = items.filter { $0 !== item && !$0.isHidden }.flatMap { [$0.path?.boundingBox, $0.note].compactMap(\.self) }
    let own = item.sketch == nil ? [] : [item.path?.boundingBox ?? .null]
    let busy = (others + own).map { TextLayer(frame: $0, texts: [$0]) }
    let map = TextMap(screen: screen, layers: busy + texts)
    return NotePlace.beside(target, size: Self.noteSize(item), on: screen, covered: map.cover)
  }

  // MARK: - Acompanhar

  private func follow() {
    guard following == nil else { return }
    following = Task { [weak self] in
      while !Task.isCancelled {
        guard let hasMoved = await self?.step() else { return }
        try? await Task.sleep(for: hasMoved ? Self.quick : Self.calm)
      }
    }
  }

  /// true se algo saiu do lugar. nil quando não resta nada.
  private func step() async -> Bool? {
    remove { $0.mark != nil && .now - $0.since > Self.markTime }
    var hasMoved = false
    for item in items {
      guard let anchor = item.anchor else { continue }
      let found = await anchor.find()
      guard items.contains(where: { $0 === item }) else { continue }
      hasMoved = update(item, found) || hasMoved
    }
    offerToClear()
    return items.isEmpty ? nil : hasMoved
  }

  private func update(_ item: Item, _ found: Anchor.Place?) -> Bool {
    guard let found else {
      item.misses += 1
      if item.misses == Self.mostMisses {
        if item.mark != nil { remove { $0 === item } } else { item.anchor = nil }
      }
      return false
    }
    item.misses = 0
    let start = item.start ?? found.area
    item.start = start
    // Uma marca é do tamanho do item, que pode crescer. Um desenho só anda junto.
    let shift = CGVector(dx: found.area.minX - start.minX, dy: found.area.minY - start.minY)
    let size = item.mark != nil && start.size != .zero
      ? CGSize(width: max(1, item.home.width + found.area.width - start.width), height: max(1, item.home.height + found.area.height - start.height)) : item.home.size
    let area = CGRect(origin: CGPoint(x: item.home.minX + shift.dx, y: item.home.minY + shift.dy), size: size)
    guard area != item.area || item.isHidden == found.isVisible else { return false }
    let hasShown = item.isHidden && found.isVisible
    if let note = item.note { item.note = note.offsetBy(dx: area.minX - item.area.minX, dy: area.minY - item.area.minY) }
    item.area = area
    item.isHidden = !found.isVisible
    // De volta à vista, ou empurrada para fora da tela, a nota procura outro lado.
    if !item.isHidden, let note = item.note, hasShown || !screen(of: area).contains(note), item.sketch?.shape != .text { item.note = notePlace(for: item, []) }
    place(item)
    onChange()
    return true
  }

  // MARK: - Limpar

  /// Só com o mouse parado em cima do traço ou da nota: quem está de passagem para clicar no item não quer um botão na frente.
  private func offerToClear() {
    let spot = mouse(), point = CGPoint(x: spot.x, y: top - spot.y)
    if hypot(spot.x - rest.place.x, spot.y - rest.place.y) > 3 { rest = (spot, .now) }
    if clearButton.isVisible {
      if !clearButton.frame.insetBy(dx: -30, dy: -30).contains(spot), !items.contains(where: { isOver($0, point) }) { clearButton.orderOut(nil) }
      return
    }
    guard .now - rest.since > Self.dwell, let item = items.first(where: { isOver($0, point) }) else { return }
    let size = clearButton.frame.size
    let place = NotePlace.beside(CGRect(origin: point, size: .zero), size: size, on: screen(of: item.frame)) { area in
      items.contains { $0.note?.intersects(area) ?? false } ? 1 : 0
    }
    clearButton.setFrameOrigin(flipped(place).origin)
    clearButton.orderFrontRegardless()
  }

  private func isOver(_ item: Item, _ point: CGPoint) -> Bool {
    if item.isHidden { return false }
    if item.note?.contains(point) ?? false { return true }
    return item.path?.copy(strokingWithWidth: 18, lineCap: .round, lineJoin: .round, miterLimit: 1).contains(point) ?? false
  }
}
