import AppKit
import RasanteCore
import SwiftUI

/// O cursor do Rasante: vai até o ponto antes de cada clique, para dar para ver onde ele vai mexer. É só desenho, não recebe cliques.
@MainActor final class Guide {
  private static let side = 96.0
  /// Curto, porque cada clique espera por ele.
  private static let longestGlide = 0.13, shortestGlide = 0.07

  let panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: side, height: side), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
  private let rings = [CAShapeLayer(), CAShapeLayer()], arrow = CAShapeLayer(), glow = CAGradientLayer(), drops = CAReplicatorLayer(), drop = CAShapeLayer()
  private var hiding: Task<Void, Never>?, gliding: Task<Void, Never>?, closing: Task<Void, Never>?
  /// O rastro de luz do último voo, um painel por tela que ele cruzou.
  private(set) var trails: [NSPanel] = []
  /// Quanto cada pedaço do rastro fica aceso depois que o cursor passa.
  private static let trailTime = 0.5, trailWidth = 9.0
  private(set) var flashes: [NSPanel] = []
  private static let flashWidth = 5.0, flashTime = 0.9
  private static var isStill: Bool { NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }

  init() {
    let view = NSView(frame: NSRect(x: 0, y: 0, width: Self.side, height: Self.side)), tip = CGPoint(x: Self.side / 2, y: Self.side / 2)
    view.wantsLayer = true
    for ring in rings {
      ring.path = CGPath(ellipseIn: CGRect(x: -26, y: -26, width: 52, height: 52), transform: nil)
      ring.position = tip
      ring.strokeColor = NSColor.systemOrange.cgColor
      ring.lineWidth = 3
      ring.opacity = 0
    }
    rings[0].fillColor = NSColor.systemOrange.withAlphaComponent(0.25).cgColor
    rings[1].fillColor = nil
    glow.type = .radial
    glow.colors = [0.6, 0.22, 0].map { NSColor.systemOrange.withAlphaComponent($0).cgColor }
    glow.startPoint = CGPoint(x: 0.5, y: 0.5)
    glow.endPoint = CGPoint(x: 1, y: 1)
    glow.frame = view.bounds
    arrow.path = Self.arrow
    arrow.position = tip
    arrow.fillColor = NSColor.white.cgColor
    arrow.strokeColor = NSColor.white.cgColor
    arrow.lineWidth = 4.5
    arrow.addSublayer(Self.paint())
    arrow.lineJoin = .round
    arrow.shadowOpacity = 0.45
    arrow.shadowRadius = 4
    arrow.shadowOffset = CGSize(width: 0, height: -2)
    let ray = CGMutablePath()
    ray.addLines(between: [CGPoint(x: 0, y: 21), CGPoint(x: 0, y: 41)])
    drop.path = ray
    drop.strokeColor = NSColor(Sea.ember).cgColor
    drop.lineWidth = 3
    drop.lineCap = .round
    drop.opacity = 0
    drops.position = tip
    drops.instanceCount = 9
    drops.instanceTransform = CATransform3DMakeRotation(2 * .pi / 9, 0, 0, 1)
    drops.addSublayer(drop)
    ([glow] + rings + [drops, arrow]).forEach { view.layer?.addSublayer($0) }
    panel.contentView = view
    _ = Self.overlay(panel)
  }

  private static func paint() -> CALayer {
    let paint = CAGradientLayer(), shape = CAShapeLayer(), box = arrow.boundingBox
    paint.frame = box
    paint.colors = [Sea.ember, Sea.sun].map { NSColor($0).cgColor }
    shape.path = arrow
    shape.position = CGPoint(x: -box.minX, y: -box.minY)
    paint.mask = shape
    return paint
  }

  /// Por cima de tudo, só para olhar.
  private static func overlay(_ panel: NSPanel) -> NSPanel {
    panel.isOpaque = false
    panel.backgroundColor = .clear
    panel.hasShadow = false
    panel.ignoresMouseEvents = true
    panel.hidesOnDeactivate = false
    panel.level = .screenSaver
    panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
    panel.setAccessibilityElement(false)
    return panel
  }

  /// A seta com a ponta na origem.
  static let arrow: CGPath = {
    let path = CGMutablePath()
    path.addLines(between: [(0, 0), (0, -32), (7.5, -25), (12.5, -37), (18.5, -34.5), (13.5, -23), (23, -22)].map { CGPoint(x: $0.0, y: $0.1) })
    path.closeSubpath()
    return path
  }()

  /// Para embaixo do item, sem cobrir o que está escrito nele.
  func show(_ area: CGRect) async { await point(at: CGPoint(x: max(area.midX, area.maxX - 24), y: area.maxY + 8)) }

  /// Leva o cursor até o ponto e marca o clique. Na primeira vez, ele sai de onde está o seu mouse.
  func point(at target: CGPoint, staying time: Duration = .seconds(1.5)) async {
    await fly(to: target)
    pulse()
    hide(after: time)
  }

  /// A ponta da seta agora, contada de cima para baixo.
  private var tip: CGPoint { CGPoint(x: panel.frame.midX, y: Self.top - panel.frame.midY) }
  private static var top: CGFloat { NSScreen.screens.first?.frame.maxY ?? 0 }
  private func put(_ tip: CGPoint) { panel.setFrameOrigin(CGPoint(x: tip.x - Self.side / 2, y: Self.top - tip.y - Self.side / 2)) }

  private func fly(to target: CGPoint) async {
    hiding?.cancel()
    gliding?.cancel()
    if !panel.isVisible {
      let mouse = NSEvent.mouseLocation
      panel.alphaValue = 0
      put(CGPoint(x: mouse.x, y: Self.top - mouse.y))
    }
    panel.orderFrontRegardless()
    fade(to: 1, during: 0.1)
    breathe()
    let from = tip, distance = hypot(from.x - target.x, from.y - target.y)
    if Self.isStill || distance < 2 { return put(target) }
    let duration = min(Self.longestGlide, max(Self.shortestGlide, distance / 8000)), curve = Glide.curve(from: from, to: target)
    leaveTrail(along: curve, during: duration)
    glide(along: curve, during: duration)
    // Espera o tempo combinado, e não o desenho: com o Mac ocupado, o clique não pode ficar preso na animação.
    try? await Task.sleep(for: .seconds(duration))
  }

  private func glide(along path: [CGPoint], during duration: Double) {
    gliding?.cancel()
    let start = CACurrentMediaTime()
    gliding = Task { [weak self] in
      while !Task.isCancelled {
        let time = (CACurrentMediaTime() - start) / duration
        self?.put(Glide.place(along: path, at: Glide.pace(time)))
        if time >= 1 { return }
        try? await Task.sleep(for: .milliseconds(8))
      }
    }
  }

  /// Vai até o começo do traço, como quem pousa a caneta.
  func reach(_ start: CGPoint) async { await fly(to: start) }

  /// Acompanha o traço enquanto ele aparece. Ninguém espera por isto.
  func trace(_ path: [CGPoint], during duration: Double) {
    if Self.isStill, let last = path.last { put(last) } else { glide(along: path, during: duration) }
    hide(after: .seconds(duration + 0.8))
  }

  private func hide(after time: Duration) {
    hiding?.cancel()
    hiding = Task { [weak self] in
      try? await Task.sleep(for: time)
      guard !Task.isCancelled else { return }
      self?.fade(to: 0, during: 0.3)
      try? await Task.sleep(for: .seconds(0.3))
      guard !Task.isCancelled else { return }
      self?.panel.orderOut(nil)
      self?.glow.removeAllAnimations()
    }
  }

  /// Uma janela só para desenho, do tamanho pedido.
  private static func canvas(_ frame: CGRect) -> (panel: NSPanel, layer: CALayer) {
    let panel = overlay(NSPanel(contentRect: frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)), view = NSView()
    view.wantsLayer = true
    let layer = CALayer()
    view.layer?.addSublayer(layer)
    panel.contentView = view
    panel.setFrame(frame, display: true)
    layer.frame = CGRect(origin: .zero, size: frame.size)
    panel.orderFrontRegardless()
    return (panel, layer)
  }

  /// O voo dura poucos quadros. É o rastro, que se apaga da cauda para a ponta depois da chegada, que deixa ver o caminho. Cada
  /// pedaço já nasce com a sua hora marcada: o desenho não ocupa o app.
  private func leaveTrail(along curve: [CGPoint], during duration: Double) {
    trails.forEach { $0.orderOut(nil) }
    let points = curve.map { CGPoint(x: $0.x, y: Self.top - $0.y) }, now = CACurrentMediaTime()
    let bounds = points.dropFirst().reduce(CGRect(origin: points[0], size: .zero)) { $0.union(CGRect(origin: $1, size: .zero)) }.insetBy(dx: -24, dy: -24)
    let areas = NSScreen.screens.map { $0.frame.intersection(bounds) }.filter { !$0.isEmpty }
    trails = areas.map { area in
      let (panel, layer) = Self.canvas(area), pieces = Double(points.count - 1)
      for (index, ends) in zip(points, points.dropFirst()).enumerated() {
        let share = Double(index + 1) / pieces, piece = CAShapeLayer(), path = CGMutablePath()
        path.addLines(between: [ends.0, ends.1].map { CGPoint(x: $0.x - area.minX, y: $0.y - area.minY) })
        piece.path = path
        // Pontas redondas se somariam nas emendas e deixariam pontinhos.
        piece.lineCap = index == points.count - 2 ? .round : .butt
        piece.lineWidth = 1.5 + (Self.trailWidth - 1.5) * share
        piece.strokeColor = (NSColor.systemOrange.blended(withFraction: 0.45 * share, of: .white) ?? .systemOrange).cgColor
        piece.shadowColor = NSColor.systemOrange.cgColor
        piece.shadowOpacity = 0.9
        piece.shadowRadius = 7
        piece.shadowOffset = .zero
        piece.opacity = 0
        let shine = CAKeyframeAnimation(keyPath: "opacity")
        shine.values = [0.25 + 0.65 * share, 0.25 + 0.65 * share, 0]
        shine.keyTimes = [0, 0.25, 1]
        shine.duration = Self.trailTime * (0.55 + 0.45 * share)
        // O cursor passa aqui quando Glide.pace chega nesta parte do caminho. Um quadro a mais, para a luz não sair na frente.
        shine.beginTime = layer.convertTime(now, from: nil) + duration * (1 - cbrt(1 - share)) + 0.016
        piece.add(shine, forKey: "shine")
        layer.addSublayer(piece)
      }
      return panel
    }
    let shown = trails
    closing?.cancel()
    closing = Task { [weak self] in
      try? await Task.sleep(for: .seconds(duration + Self.trailTime + 0.05))
      shown.forEach { $0.orderOut(nil) }
      if !Task.isCancelled { self?.trails = [] }
    }
  }

  /// Uma luz corre pela borda de todas as telas, por um instante: o sinal de que a IA recebeu uma foto delas. Com várias fotos
  /// seguidas, a mesma luz continua, sem recomeçar a cada uma.
  func flash() {
    if flashes.map(\.frame) != NSScreen.screens.map(\.frame) || !flashes.allSatisfy(\.isVisible) {
      flashes.forEach { $0.orderOut(nil) }
      flashes = NSScreen.screens.map { screen in
        let (panel, layer) = Self.canvas(screen.frame)
        Self.light(layer)
        return panel
      }
    }
    let shown = flashes
    for panel in shown {
      let fade = CAKeyframeAnimation(keyPath: "opacity")
      fade.values = [1, 1, 0]
      fade.keyTimes = [0, 0.45, 1]
      fade.duration = Self.flashTime
      fade.fillMode = .forwards
      fade.isRemovedOnCompletion = false
      panel.contentView?.layer?.sublayers?.first?.add(fade, forKey: "fade")
    }
    dimming?.cancel()
    dimming = Task {
      try? await Task.sleep(for: .seconds(Self.flashTime))
      if !Task.isCancelled { shown.forEach { $0.orderOut(nil) } }
    }
  }

  private var dimming: Task<Void, Never>?

  /// O fio, um brilho para dentro e um clarão que dá a volta.
  private static func light(_ layer: CALayer) {
    let size = layer.bounds.size, depth = 44.0, orange = NSColor.systemOrange
    let sides: [(CGRect, CGPoint, CGPoint)] = [
      (CGRect(x: 0, y: 0, width: size.width, height: depth), CGPoint(x: 0.5, y: 0), CGPoint(x: 0.5, y: 1)),
      (CGRect(x: 0, y: size.height - depth, width: size.width, height: depth), CGPoint(x: 0.5, y: 1), CGPoint(x: 0.5, y: 0)),
      (CGRect(x: 0, y: 0, width: depth, height: size.height), CGPoint(x: 0, y: 0.5), CGPoint(x: 1, y: 0.5)),
      (CGRect(x: size.width - depth, y: 0, width: depth, height: size.height), CGPoint(x: 1, y: 0.5), CGPoint(x: 0, y: 0.5)),
    ]
    for (frame, start, end) in sides {
      let side = CAGradientLayer()
      side.frame = frame
      (side.startPoint, side.endPoint) = (start, end)
      side.colors = [0.42, 0.12, 0].map { orange.withAlphaComponent($0).cgColor }
      layer.addSublayer(side)
    }
    let edge = CALayer(), shape = CAShapeLayer(), sweep = CAGradientLayer(), reach = hypot(size.width, size.height)
    edge.frame = layer.bounds
    edge.backgroundColor = orange.cgColor
    shape.path = CGPath(rect: layer.bounds, transform: nil)
    shape.fillColor = nil
    shape.strokeColor = .black
    shape.lineWidth = 2 * flashWidth
    edge.mask = shape
    sweep.type = .conic
    sweep.bounds = CGRect(x: 0, y: 0, width: reach, height: reach)
    sweep.position = CGPoint(x: size.width / 2, y: size.height / 2)
    sweep.startPoint = CGPoint(x: 0.5, y: 0.5)
    sweep.endPoint = CGPoint(x: 1, y: 0.5)
    let pale = NSColor(srgbRed: 1, green: 0.95, blue: 0.8, alpha: 1)
    sweep.colors = [pale.withAlphaComponent(0), pale, pale.withAlphaComponent(0), pale.withAlphaComponent(0), pale, pale.withAlphaComponent(0)].map(\.cgColor)
    sweep.locations = [0, 0.1, 0.2, 0.5, 0.6, 0.7]
    edge.addSublayer(sweep)
    layer.addSublayer(edge)
    if isStill { return }
    let turn = CABasicAnimation(keyPath: "transform.rotation")
    turn.fromValue = 0
    turn.toValue = -2 * Double.pi
    turn.duration = 1.6
    turn.repeatCount = .infinity
    sweep.add(turn, forKey: "turn")
  }

  /// O brilho em volta da seta, enquanto ela está à vista.
  private func breathe() {
    if Self.isStill || glow.animation(forKey: "breathe") != nil { return }
    let breath = CABasicAnimation(keyPath: "opacity")
    (breath.fromValue, breath.toValue) = (0.55, 1)
    breath.duration = 0.7
    breath.autoreverses = true
    breath.repeatCount = .infinity
    breath.timingFunction = CAMediaTimingFunction(name: .easeInEaseOut)
    glow.add(breath, forKey: "breathe")
  }

  private func fade(to alpha: Double, during time: Double) {
    NSAnimationContext.runAnimationGroup({ context in
      context.duration = time
      panel.animator().alphaValue = alpha
    }, completionHandler: nil)
  }

  /// A seta afunda e volta, como um clique, e dois anéis se abrem em volta, um atrás do outro.
  private func pulse() {
    if Self.isStill { return }
    let press = CAKeyframeAnimation(keyPath: "transform.scale")
    press.values = [1, 0.78, 1.06, 1]
    press.keyTimes = [0, 0.3, 0.7, 1]
    press.duration = 0.32
    arrow.add(press, forKey: "press")
    let start = CABasicAnimation(keyPath: "strokeStart"), end = CABasicAnimation(keyPath: "strokeEnd"), glint = CAKeyframeAnimation(keyPath: "opacity"), splash = CAAnimationGroup()
    (start.fromValue, start.toValue) = (0, 1)
    (end.fromValue, end.toValue) = (0.1, 1)
    end.duration = 0.26
    glint.values = [0.95, 0.95, 0]
    splash.animations = [start, end, glint]
    splash.duration = 0.42
    splash.timingFunction = CAMediaTimingFunction(name: .easeOut)
    drop.add(splash, forKey: "splash")
    for (index, ring) in rings.enumerated() {
      let grow = CABasicAnimation(keyPath: "transform.scale")
      grow.fromValue = 0.3
      grow.toValue = 1 + 0.5 * Double(index)
      let fade = CABasicAnimation(keyPath: "opacity")
      fade.fromValue = 1 - 0.4 * Double(index)
      fade.toValue = 0
      let both = CAAnimationGroup()
      both.animations = [grow, fade]
      both.duration = 0.55
      both.beginTime = ring.convertTime(CACurrentMediaTime(), from: nil) + 0.1 * Double(index)
      both.timingFunction = CAMediaTimingFunction(name: .easeOut)
      ring.add(both, forKey: "pulse")
    }
  }
}
