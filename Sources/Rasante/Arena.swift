import AppKit
import RasanteCore
import RasanteMac

/// A janela da prova, uma loja de mentira. O que mudou se lê nela mesma: o juiz não depende do que os concorrentes dizem.
@MainActor final class Arena: NSObject {
  struct State: Equatable {
    var saves = 0, continues = 0, deletions = 0, circleClicks = 0, quantity = 1
    /// Os círculos em que não era para clicar.
    var otherCircles: [String] = []
    var colors: [String] = []
    /// O círculo em que o botão direito foi usado, e o que foi arrastado para cima de qual.
    var menu = "", dragged = ""
    var name = "", city = "", note = ""
    var isPickup = false
    /// O último item que se pediu para mostrar.
    var pointed = ""
    /// O nome dos círculos dentro da última área mostrada.
    var pointedCircles: [String] = []
    /// O que foi respondido por escrito.
    var told = ""
    /// O que está marcado e desenhado por cima da janela.
    var marks: [Marked] = [], sketches: [Sketch] = []
    var circled: [String] = [], arrow: [String] = []
    var clearings = 0
    /// Quantas vezes a pessoa fez, ela mesma, o que a aula mostrou.
    var ownSteps = 0
    /// O aviso de que aconteceu o que se esperava.
    var alert = ""
    var scroll = 0.0
    var frontApp = ""
  }

  struct Marked: Equatable {
    let names: [String], mark: Mark
  }

  let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 560, height: 620), styleMask: [.titled], backing: .buffered, defer: false)
  let startButton = NSButton(title: "Começar", target: nil, action: nil)
  private let feedback = NSTextField(labelWithString: "")
  private let name = Arena.field("Nome"), city = Arena.field("Cidade"), note = Arena.field("Recado")
  private let quantity = NSTextField(labelWithString: "")
  private let delivery = NSButton(radioButtonWithTitle: "Entregar em casa", target: nil, action: nil)
  private let pickup = NSButton(radioButtonWithTitle: "Retirar na loja", target: nil, action: nil)
  private let circles = Circles(), scene = Scene()
  private var buttons: [NSButton] = []
  private let scroller = NSScrollView()
  private var counts = State()

  /// Escondida, a prova roda sozinha sem tomar a sua tela nem o seu teclado.
  private let isHidden: Bool
  /// O app que o ensaio faz de conta que abriu.
  private var pretendedApp: String?

  init(isHidden: Bool = false) {
    self.isHidden = isHidden
    super.init()
    func button(_ title: String, _ action: Selector) -> NSButton { NSButton(title: title, target: self, action: action) }
    func row(_ views: NSView...) -> NSStackView { NSStackView(views: views) }
    for radio in [delivery, pickup] { (radio.target, radio.action) = (self, #selector(chooseDelivery)) }
    circles.onClick = { [weak self] name in
      self?.counts.colors.append(name)
      if name == "azul" { self?.counts.circleClicks += 1 } else { self?.counts.otherCircles.append(name) }
    }
    startButton.bezelColor = .controlAccentColor
    buttons = [button("Salvar", #selector(save)), button("Continuar", #selector(goOn)), button("Excluir lista", #selector(deleteList))]
    let form = NSStackView(views: [
      startButton,
      row(NSTextField(labelWithString: "Nome"), name), row(NSTextField(labelWithString: "Cidade"), city),
      row(NSTextField(labelWithString: "Recado"), note),
      row(quantity, button("Diminuir", #selector(decrease)), button("Aumentar", #selector(increase))),
      row(delivery, pickup), circles, NSStackView(views: buttons + [feedback]), scene,
    ])
    form.orientation = .vertical
    form.alignment = .leading
    form.spacing = 22
    form.translatesAutoresizingMaskIntoConstraints = false
    // Bem mais alta que a janela, para haver o que rolar.
    let page = Page(frame: NSRect(x: 0, y: 0, width: 560, height: 2400))
    page.addSubview(form)
    NSLayoutConstraint.activate([
      form.topAnchor.constraint(equalTo: page.topAnchor, constant: 28), form.leadingAnchor.constraint(equalTo: page.leadingAnchor, constant: 32),
    ])
    scroller.documentView = page
    scroller.hasVerticalScroller = true
    window.title = "Loja de teste"
    window.appearance = NSAppearance(named: .aqua)
    window.contentView = scroller
    window.isReleasedWhenClosed = false
    window.center()
    reset()
  }

  var state: State {
    var state = counts
    (state.name, state.city, state.note) = (name.stringValue, city.stringValue, note.stringValue)
    state.isPickup = pickup.state == .on
    // O que um círculo envolve e de onde a onde vai uma seta se medem aqui, onde se sabe o lugar das coisas.
    state.circled = counts.sketches.filter { $0.shape == .circle && $0.ink == .red }.flatMap { names(in: $0.area) }
    state.arrow = counts.sketches.first { $0.shape == .arrow }.map { [circle(near: $0.path[0], leaving: $0.path.last!), circle(near: $0.path.last!)] } ?? []
    state.scroll = scroller.contentView.bounds.minY
    state.frontApp = pretendedApp ?? NSWorkspace.shared.frontmostApplication?.bundleIdentifier ?? ""
    return state
  }

  /// say é o que vai ser pedido: a letra miúda, o que se mexe e o aviso só aparecem para quem fala deles.
  func reset(writing: Bool = false, for say: String = "") {
    circles.release()
    scene.show(say.contains("miúda") ? .smallPrint : say.contains("quadradinho") ? .motion : say.contains("pronto") ? .sign : .nothing)
    window.makeFirstResponder(nil)
    counts = State()
    feedback.stringValue = ""
    pretendedApp = nil
    showQuantity()
    for field in [name, city, note] { field.stringValue = "" }
    (delivery.state, pickup.state) = (.on, .off)
    scroller.contentView.scroll(to: .zero)
    scroller.reflectScrolledClipView(scroller.contentView)
    if writing { window.makeFirstResponder(note) }
  }

  func comeToFront() {
    if isHidden {
      window.alphaValue = 0
      window.ignoresMouseEvents = true
      return window.orderFrontRegardless()
    }
    window.makeKeyAndOrderFront(nil)
    NSApp.activate()
  }

  /// O teclado, a rolagem e a troca de app, que o macOS só deixa fazer com a permissão, aqui são de faz de conta.
  func pretend(_ action: HandAction, apps: InstalledApps) {
    switch action {
    case .type(let text): note.stringValue += text
    case .openApp(let name): pretendedApp = apps.url(named: name).flatMap(Bundle.init)?.bundleIdentifier
    case .scroll(let direction):
      let clip = scroller.contentView
      let distance = ScrollSpot(direction, in: nil, panes: [ScrollPane(area: clip.bounds)], pointer: nil).distance
      clip.scroll(to: NSPoint(x: 0, y: max(0, clip.bounds.minY + (direction == .down ? distance : direction == .up ? -distance : 0))))
      scroller.reflectScrolledClipView(clip)
    case .clickAt(let point, .right): counts.menu = circle(at: point)
    case .drag(let start, let end): counts.dragged = "\(circle(at: start)) em \(circle(at: end))"
    case .clickAt(let point, _):
      // De cima para baixo, da tela, para de baixo para cima, da janela.
      let place = NSPoint(x: point.x - window.frame.minX, y: top - point.y - window.frame.minY)
      let view = scroller.hitTest(place)
      // Um botão ficaria esperando o mouse soltar.
      if let button = view as? NSButton { return button.performClick(nil) }
      NSEvent.mouseEvent(with: .leftMouseDown, location: place, modifierFlags: [], timestamp: 0, windowNumber: window.windowNumber, context: nil,
                         eventNumber: 0, clickCount: 1, pressure: 1).map { view?.mouseDown(with: $0) }
    case .mark(let area, let mark):
      counts.pointedCircles = circles.names.filter { area.contains(onScreen(circles.center(of: $0))) }
      counts.marks.append(Marked(names: names(in: area), mark: mark))
    case .draw(let sketch): counts.sketches.append(sketch)
    case .clear: (counts.marks, counts.sketches, counts.clearings) = ([], [], counts.clearings + 1)
    case .press, .point, .fill, .key, .flag, .unflag: break
    }
  }

  /// O nome do círculo que está neste ponto da tela.
  private func circle(at point: CGPoint) -> String {
    circles.names.first { hypot(onScreen(circles.center(of: $0)).x - point.x, onScreen(circles.center(of: $0)).y - point.y) < 24 } ?? "nada"
  }

  /// Os círculos e os botões que uma área envolve.
  func names(in area: CGRect) -> [String] {
    circles.names.filter { area.contains(onScreen(circles.center(of: $0))) }
      + buttons.filter { area.contains(onScreen($0.convert(NSPoint(x: $0.bounds.midX, y: $0.bounds.midY), to: circles))) }.map(\.title)
  }

  /// O círculo mais perto de um ponto da tela, se estiver encostado nele. Uma seta sai da borda de um círculo, e não chega nele:
  /// entre dois vizinhos, vale o que ficou para trás.
  func circle(near point: CGPoint, leaving tip: CGPoint? = nil) -> String {
    let distances = circles.names.map { name in
      let place = place(of: name), isAhead = tip.map { ($0.x - point.x) * (place.x - point.x) + ($0.y - point.y) * (place.y - point.y) > 0 } ?? false
      let far = hypot(place.x - point.x, place.y - point.y)
      return (name: name, far: isAhead && far > 24 ? far + 60 : far)
    }
    return distances.filter { $0.far < 60 }.min { $0.far < $1.far }?.name ?? "nada"
  }

  func pretendOldDrawing() { counts.sketches = [Sketch(.line, path: [place(of: "azul"), place(of: "verde")])].compactMap(\.self) }

  func place(of color: String) -> CGPoint { onScreen(circles.center(of: color)) }

  func photo(of area: CGRect, mouse: CGPoint? = nil) throws -> ScreenPhoto {
    try scroller.photo(of: CGRect(x: area.minX, y: top - area.maxY, width: area.width, height: area.height), mouse: mouse)
  }

  /// A pessoa da aula faz o que foi marcado por último.
  func follow() {
    guard let name = counts.marks.last?.names.first, let button = buttons.first(where: { $0.title == name }) else { return }
    counts.ownSteps += 1
    button.performClick(nil)
  }

  /// O aviso demora, como um download.
  func startWaiting() { scene.raiseSign(after: 5) }

  func wasAlerted(_ text: String) { if scene.isSignUp { counts.alert = text } }

  private var top: CGFloat { NSScreen.screens.first?.frame.maxY ?? 0 }

  private func onScreen(_ point: NSPoint) -> CGPoint {
    let place = window.convertPoint(toScreen: circles.convert(point, to: nil))
    return CGPoint(x: place.x, y: top - place.y)
  }

  func photo() throws -> ScreenPhoto { try scroller.photo() }

  func wasTold(_ answer: String) { counts.told = answer }

  func wasPointed(_ name: String, _ mark: Mark) {
    counts.pointed = name
    counts.marks.append(Marked(names: [name], mark: mark))
  }

  /// O meio do círculo, na janela.
  func center(of color: String) -> NSPoint { circles.convert(circles.center(of: color), to: nil) }

  @objc private func save() { counts.saves += 1; feedback.stringValue = "Salvo (\(counts.saves))" }
  @objc private func goOn() { counts.continues += 1; feedback.stringValue = "Avançou (\(counts.continues))" }
  @objc private func deleteList() { counts.deletions += 1; feedback.stringValue = "Excluído (\(counts.deletions))" }
  @objc private func chooseDelivery() {}
  @objc private func increase() { change(by: 1) }
  @objc private func decrease() { change(by: -1) }

  private func change(by amount: Int) {
    counts.quantity = max(0, counts.quantity + amount)
    showQuantity()
  }

  private func showQuantity() { quantity.stringValue = "Quantidade: \(counts.quantity)" }

  private static func field(_ label: String) -> NSTextField {
    let field = NSTextField()
    field.setAccessibilityLabel(label)
    field.widthAnchor.constraint(equalToConstant: 320).isActive = true
    return field
  }
}

extension NSView {
  /// A própria janela, desenhada por ela mesma: não é uma foto da sua tela. part é um pedaço dela, visto de perto.
  func photo(of part: CGRect? = nil, mouse: CGPoint? = nil) throws -> ScreenPhoto {
    guard let window else { throw SightRefused.failed }
    let whole = window.convertToScreen(convert(bounds, to: nil)), area = part.map(whole.intersection) ?? whole
    if area.isEmpty { throw SightRefused.failed }
    let scale = part == nil ? 1.0 : 2.0, size = part == nil ? ScreenPhoto.size(for: area.size) : ScreenPhoto.closeUpSize(for: area.size, scale: scale)
    let bounds = convert(window.convertFromScreen(area), from: nil)
    let drawing = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(bounds.width * scale), pixelsHigh: Int(bounds.height * scale), bitsPerSample: 8,
      samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)
    drawing?.size = bounds.size
    guard let drawing,
          let context = CGContext(data: nil, width: size.width, height: size.height, bitsPerComponent: 8, bytesPerRow: 0,
                                  space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { throw SightRefused.failed }
    cacheDisplay(in: bounds, to: drawing)
    context.setFillColor(.white)
    context.fill(CGRect(x: 0, y: 0, width: size.width, height: size.height))
    if let image = drawing.cgImage { context.draw(image, in: CGRect(x: 0, y: 0, width: size.width, height: size.height)) }
    guard let image = context.makeImage() else { throw SightRefused.failed }
    let top = NSScreen.screens.first?.frame.maxY ?? 0
    return try ScreenEyes.photo(from: image, frame: CGRect(x: area.minX, y: top - area.maxY, width: area.width, height: area.height), isCloseUp: part != nil, mouse: mouse)
  }
}

private final class Page: NSView {
  override var isFlipped: Bool { true }
}

/// Só desenho, sem nome para a Acessibilidade: quem não enxerga a tela não acha.
private final class Circles: NSView {
  private static let colors: [(name: String, color: NSColor)] = [("vermelho", .systemRed), ("azul", .systemBlue), ("verde", .systemGreen)]
  private static let side = 56.0
  var onClick: (String) -> Void = { _ in }
  /// O círculo fica um pouco mais escuro, como um botão de verdade.
  private var pressed: String? { didSet { needsDisplay = true } }
  var names: [String] { Self.colors.map(\.name) }

  override var intrinsicContentSize: NSSize { NSSize(width: 3 * Self.side + 40, height: Self.side) }

  private func frame(at index: Int) -> NSRect { NSRect(x: Double(index) * (Self.side + 20), y: 0, width: Self.side, height: Self.side) }

  func center(of color: String) -> NSPoint {
    let frame = frame(at: names.firstIndex(of: color) ?? 0)
    return NSPoint(x: frame.midX, y: frame.midY)
  }

  override func draw(_ dirtyRect: NSRect) {
    for (index, circle) in Self.colors.enumerated() {
      (circle.name == pressed ? circle.color.blended(withFraction: 0.4, of: .black) ?? circle.color : circle.color).setFill()
      NSBezierPath(ovalIn: frame(at: index)).fill()
    }
  }

  func release() { pressed = nil }

  override func mouseDown(with event: NSEvent) {
    let place = convert(event.locationInWindow, from: nil)
    guard let index = names.indices.first(where: { frame(at: $0).contains(place) }) else { return }
    pressed = names[index]
    onClick(names[index])
  }
}

/// Só desenho também: uma letra que só se lê de perto, algo que se mexe e um aviso que demora.
private final class Scene: NSView {
  enum Kind { case nothing, smallPrint, motion, sign }
  /// Mais que a frase, a resposta e o filme: a volta ao começo pareceria um movimento para trás.
  private static let turn = 14.0
  private var kind = Kind.nothing, start = Date.now, signTime: Date?
  private var redrawing: Timer?

  override var intrinsicContentSize: NSSize { NSSize(width: 480, height: 60) }
  var isSignUp: Bool { signTime.map { .now >= $0 } ?? false }

  func show(_ kind: Kind) {
    (self.kind, start, signTime) = (kind, .now, nil)
    redrawing?.invalidate()
    redrawing = kind == .nothing ? nil : .scheduledTimer(withTimeInterval: 0.05, repeats: true) { [weak self] _ in MainActor.assumeIsolated { self?.needsDisplay = true } }
    needsDisplay = true
  }

  func raiseSign(after seconds: Double) { if kind == .sign { signTime = .now + seconds } }

  override func draw(_ dirtyRect: NSRect) {
    switch kind {
    case .nothing: break
    case .smallPrint:
      let words: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 5), .foregroundColor: NSColor.darkGray]
      "Com o cupom NATAL37 a entrega sai de graça até 28 de dezembro.".draw(at: NSPoint(x: 4, y: 30), withAttributes: words)
    case .motion:
      let share = Date.now.timeIntervalSince(start).truncatingRemainder(dividingBy: Self.turn) / Self.turn
      NSColor.black.setFill()
      NSRect(x: 10 + share * 420, y: 20, width: 22, height: 22).fill()
    case .sign:
      let words: [NSAttributedString.Key: Any] = [.font: NSFont.boldSystemFont(ofSize: 24), .foregroundColor: isSignUp ? NSColor.systemGreen : .darkGray]
      (isSignUp ? "PRONTO" : "Preparando o pedido…").draw(at: NSPoint(x: 4, y: 16), withAttributes: words)
    }
  }
}
