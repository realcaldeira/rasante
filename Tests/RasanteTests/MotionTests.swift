import AppKit
import RasanteCore
import Testing
@testable import Rasante

extension ScreenTests {
  @MainActor struct MotionTests {
    init() { _ = NSApplication.shared }

    /// A caneta passa por cima do traço, do começo ao fim, qualquer que seja a forma.
    @Test func thePenFollowsTheDrawing() throws {
      let corners = [CGPoint(x: 100, y: 100), CGPoint(x: 300, y: 200)]
      for shape in [Sketch.Shape.box, .circle, .line, .arrow] {
        let sketch = try #require(Sketch(shape, path: corners)), route = Figures.route(of: sketch), path = try #require(Figures.path(of: sketch))
        let ink = path.copy(strokingWithWidth: 6, lineCap: .round, lineJoin: .round, miterLimit: 1)
        #expect(route.count >= 2 && route.allSatisfy { ink.contains($0) }, "\(shape)")
        if shape == .box || shape == .circle { #expect(route.first == route.last && route.count > 20) }
      }
      #expect(try Figures.route(of: #require(Sketch(.text, path: [corners[0]], note: "oi"))).isEmpty)
    }

    /// Uma lista de compras inventada.
    private static func page(_ size: CGSize, name: CGRect, save: CGRect, total: CGRect) {
      func box(_ area: CGRect, _ color: NSColor) {
        color.setFill()
        NSBezierPath(roundedRect: NSRect(x: area.minX, y: size.height - area.maxY, width: area.width, height: area.height), xRadius: 8, yRadius: 8).fill()
      }
      func write(_ text: String, _ x: CGFloat, _ y: CGFloat, _ color: NSColor = .init(white: 0.2, alpha: 1), size letter: CGFloat = 15) {
        text.draw(at: NSPoint(x: x, y: size.height - y - letter * 1.25), withAttributes: [.font: NSFont.systemFont(ofSize: letter, weight: .medium), .foregroundColor: color])
      }
      NSColor(srgbRed: 0.95, green: 0.97, blue: 0.98, alpha: 1).setFill()
      CGRect(origin: .zero, size: size).fill()
      write("Lista de compras", 90, 60, size: 26)
      for (index, row) in [("Arroz", "R$ 28,90"), ("Café", "R$ 32,00"), ("Panetone", "R$ 24,00")].enumerated() {
        box(CGRect(x: 90, y: 118 + index * 50, width: 400, height: 40), .white)
        write(row.0, 106, CGFloat(128 + index * 50))
        write(row.1, 404, CGFloat(128 + index * 50))
      }
      write("Quem vai comprar", name.minX, name.minY - 28, .init(white: 0.4, alpha: 1), size: 13)
      box(name, .white)
      write("Ana Lima", name.minX + 14, name.minY + 8)
      box(save, NSColor(srgbRed: 0.05, green: 0.29, blue: 0.35, alpha: 1))
      write("Salvar", save.minX + 36, save.minY + 8, .white)
      box(total, .white)
      write("Total: R$ 84,90", total.minX + 20, total.minY + 8)
    }

    /// O rastro sai sozinho, e a chegada continua curta.
    @Test func theTrailFadesByItself() async throws {
      let guide = Guide()
      await guide.point(at: CGPoint(x: 200, y: 200))
      let start = ContinuousClock.now
      await guide.point(at: CGPoint(x: 800, y: 500))
      #expect(.now - start < .milliseconds(300))
      if !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion { #expect(!guide.trails.isEmpty && guide.trails.allSatisfy(\.ignoresMouseEvents)) }
      while !guide.trails.isEmpty, .now - start < .seconds(3) { try await Task.sleep(for: .milliseconds(20)) }
      #expect(guide.trails.isEmpty)
      guide.panel.orderOut(nil)
    }

    /// Para ver: com RASANTE_FILME, grava quadro a quadro as janelas do próprio Rasante sobre uma página inventada.
    @Test(.enabled(if: ProcessInfo.processInfo.environment["RASANTE_FILME"] != nil)) func filmsTheAnimations() async throws {
      let folder = try #require(ProcessInfo.processInfo.environment["RASANTE_FILME"]), guide = Guide(), board = Board()
      let size = CGSize(width: 900, height: 560), top = try #require(NSScreen.screens.first).frame.maxY
      board.mouse = { CGPoint(x: -5000, y: -5000) }
      board.willMark = { await guide.show($0) }
      board.willDraw = { await guide.reach($0) }
      board.onDraw = { guide.trace($0, during: $1) }
      let save = CGRect(x: 90, y: 440, width: 120, height: 36), next = CGRect(x: 90, y: 330, width: 120, height: 36), total = CGRect(x: 560, y: 120, width: 160, height: 36)
      let start = CACurrentMediaTime()
      var closing: [NSPanel] = []
      var frames: [(Double, NSBitmapImageRep)] = []
      let filming = Task {
        while !Task.isCancelled {
          let image = try #require(NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(size.width), pixelsHigh: Int(size.height), bitsPerSample: 8, samplesPerPixel: 4,
            hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0))
          let context = try #require(NSGraphicsContext(bitmapImageRep: image))
          NSGraphicsContext.current = context
          Self.page(size, name: next, save: save, total: total)
          for panel in guide.flashes + board.panels + closing + guide.trails + [guide.panel] where panel.isVisible {
            guard let layer = panel.contentView?.layer else { continue }
            context.cgContext.saveGState()
            context.cgContext.setAlpha(panel.alphaValue)
            context.cgContext.translateBy(x: panel.frame.minX, y: panel.frame.minY - (top - size.height))
            (layer.presentation() ?? layer).render(in: context.cgContext)
            context.cgContext.restoreGState()
          }
          NSGraphicsContext.current = nil
          frames.append((CACurrentMediaTime() - start, image))
          try? await Task.sleep(for: .milliseconds(12))
        }
      }
      await guide.point(at: CGPoint(x: 150, y: 80))
      try await Task.sleep(for: .milliseconds(700))
      await guide.point(at: CGPoint(x: 640, y: 138))
      try await Task.sleep(for: .milliseconds(1000))
      guide.flash()
      try await Task.sleep(for: .milliseconds(1000))
      await board.mark(next, as: Mark("1. Confira o nome", ink: .blue), on: nil)
      try await Task.sleep(for: .milliseconds(500))
      await board.mark(save, as: Mark("2. Clique aqui para salvar"), on: nil)
      try await Task.sleep(for: .milliseconds(1200))
      await board.draw(try #require(Sketch(.arrow, path: [CGPoint(x: 460, y: 420), CGPoint(x: 560, y: 330), CGPoint(x: 630, y: 170)], ink: .red, note: "Confira o total")), on: nil)
      try await Task.sleep(for: .milliseconds(700))
      await board.draw(try #require(Sketch(.circle, path: [CGPoint(x: 530, y: 95), CGPoint(x: 750, y: 180)], ink: .green)), on: nil)
      try await Task.sleep(for: .milliseconds(1300))
      // Os painéis saem da lista na hora em que se limpa, e ainda se apagam por um instante.
      closing = board.panels
      _ = board.clear()
      try await Task.sleep(for: .milliseconds(700))
      filming.cancel()
      for (index, frame) in frames.enumerated() {
        try frame.1.representation(using: .png, properties: [:])?.write(to: URL(filePath: folder).appending(path: String(format: "q%04d-%05d.png", index, Int(frame.0 * 1000))))
      }
      guide.panel.orderOut(nil)
    }

    @Test(.enabled(if: ProcessInfo.processInfo.environment["RASANTE_FILME_AJUSTES"] != nil)) func filmsTheSettings() async throws {
      let folder = try #require(ProcessInfo.processInfo.environment["RASANTE_FILME_AJUSTES"]), model = SettingsModel(), window = SettingsWindow(model: model)
      (model.microphoneName, model.account) = ("Microfone do Mac", .browser)
      window.appearance = NSAppearance(named: ProcessInfo.processInfo.environment["RASANTE_ESCURO"] == nil ? .aqua : .darkAqua)
      window.orderFrontRegardless()
      try await Task.sleep(for: .milliseconds(400))
      let view = try #require(window.contentView), start = CACurrentMediaTime()
      var frames: [(Double, NSBitmapImageRep)] = []
      let filming = Task {
        while !Task.isCancelled {
          let time = CACurrentMediaTime() - start
          (model.access, model.canPhotograph, model.isMicrophoneDenied, model.microphoneName) = (.allApps, true, false, "Microfone do Mac")
          model.level.set(model.isOn && time > 2.6 ? 0.45 + 0.4 * sin(time * 5) * sin(time * 1.7) : 0)
          let image = try #require(view.bitmapImageRepForCachingDisplay(in: view.bounds))
          view.cacheDisplay(in: view.bounds, to: image)
          frames.append((time, image))
          try await Task.sleep(for: .milliseconds(12))
        }
      }
      try await Task.sleep(for: .milliseconds(700))
      (model.isOn, model.microphone) = (true, .hearing)
      try await Task.sleep(for: .milliseconds(5000))
      model.page = .preferences
      try await Task.sleep(for: .milliseconds(1500))
      model.page = .phrases
      try await Task.sleep(for: .milliseconds(1700))
      (model.isOn, model.microphone, model.page) = (false, nil, .essentials)
      try await Task.sleep(for: .milliseconds(1800))
      filming.cancel()
      for (index, frame) in frames.enumerated() {
        try frame.1.representation(using: .png, properties: [:])?.write(to: URL(filePath: folder).appending(path: String(format: "q%04d-%05d.png", index, Int(frame.0 * 1000))))
      }
      window.orderOut(nil)
    }
  }
}
