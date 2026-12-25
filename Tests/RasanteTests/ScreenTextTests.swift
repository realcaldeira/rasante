import AppKit
import ApplicationServices
import RasanteCore
import Testing
@testable import Rasante
@testable import RasanteMac

extension ScreenTests {
  @MainActor struct ScreenTextTests {
    init() {
      // Sem isto o macOS não entrega as janelas de um programa de testes.
      NSApplication.shared.setActivationPolicy(.accessory)
      NSApp.finishLaunching()
    }

    /// Numa janela de verdade: tudo que tem letra é visto, e a legenda acha um lugar fora dali.
    @Test func seesEveryTextOfARealWindow() async throws {
      let arena = Arena(isHidden: true)
      arena.comeToFront()
      arena.reset()
      defer { arena.window.orderOut(nil) }
      try await Task.sleep(for: .milliseconds(200))
      let app = AXUIElementCreateApplication(ProcessInfo.processInfo.processIdentifier)
      let windows = attribute(kAXWindowsAttribute, of: app) as? [AXUIElement] ?? []
      let window = try #require(windows.first { attribute(kAXTitleAttribute, of: $0) as? String == arena.window.title })
      var reader = WindowReader(firstRef: 0, maxListed: 4000)
      reader.read(window)
      #expect(!reader.isCut)
      let bounds = RasanteMac.frame(of: window), frame = try #require(bounds), content = try #require(arena.window.contentView)
      func writings(_ view: NSView) -> [NSView] {
        (view is NSButton || (view as? NSTextField).map { !$0.stringValue.isEmpty || $0.isEditable } == true ? [view] : []) + view.subviews.flatMap(writings)
      }
      let height = try #require(NSScreen.screens.first?.frame.maxY), seen = writings(content)
      #expect(seen.count > 10)
      for view in seen {
        let place = arena.window.convertToScreen(view.convert(view.bounds, to: nil)), middle = CGPoint(x: place.midX, y: height - place.midY)
        guard frame.contains(middle) else { continue }
        #expect(reader.areas.contains { $0.contains(middle) }, "\(view)")
      }
      let map = TextMap(screen: frame, layers: [TextLayer(frame: frame, texts: reader.areas)])
      let place = try #require(map.place(CGSize(width: 240, height: 58)))
      #expect(!reader.areas.contains { $0.intersects(place) })
    }

    @Test func saysWhenTheListGoesOnBeyondTheScreen() async throws {
      let window = NSWindow(contentRect: NSRect(x: 200, y: 200, width: 300, height: 200), styleMask: [.titled], backing: .buffered, defer: false)
      window.isReleasedWhenClosed = false
      window.title = "Lista comprida"
      let scroller = NSScrollView(frame: NSRect(x: 0, y: 0, width: 300, height: 200)), rows = (1...40).map { NSTextField(labelWithString: "Pedido \($0)") }
      let page = NSStackView(views: rows)
      page.orientation = .vertical
      page.alignment = .leading
      page.frame.size = page.fittingSize
      scroller.documentView = page
      window.contentView = scroller
      window.orderFrontRegardless()
      defer { window.orderOut(nil) }
      try await Task.sleep(for: .milliseconds(200))
      func read(at place: CGFloat) throws -> WindowReader {
        page.scroll(NSPoint(x: 0, y: place))
        scroller.reflectScrolledClipView(scroller.contentView)
        let windows = attribute(kAXWindowsAttribute, of: AXUIElementCreateApplication(ProcessInfo.processInfo.processIdentifier)) as? [AXUIElement] ?? []
        var reader = WindowReader(firstRef: 0)
        reader.read(try #require(windows.first { attribute(kAXTitleAttribute, of: $0) as? String == window.title }))
        return reader
      }
      let bottom = page.frame.height - scroller.contentView.bounds.height
      #expect(try read(at: bottom).goesOn == [.down])
      #expect(try read(at: bottom / 2).goesOn == [.down, .up])
      #expect(try read(at: 0).goesOn == [.up])
    }

    @Test func saysWhenARowOnlyGoesSideways() async throws {
      let window = NSWindow(contentRect: NSRect(x: 200, y: 200, width: 300, height: 120), styleMask: [.titled], backing: .buffered, defer: false)
      window.isReleasedWhenClosed = false
      window.title = "Fila de cartões"
      let scroller = NSScrollView(frame: NSRect(x: 0, y: 0, width: 300, height: 120)), page = NSView(frame: NSRect(x: 0, y: 0, width: 1500, height: 100))
      for place in 0..<10 {
        let card = NSButton(title: "Cartão \(place + 1)", target: nil, action: nil)
        card.frame = NSRect(x: place * 150, y: 40, width: 120, height: 30)
        page.addSubview(card)
      }
      scroller.documentView = page
      window.contentView = scroller
      window.orderFrontRegardless()
      defer { window.orderOut(nil) }
      try await Task.sleep(for: .milliseconds(200))
      func read(at place: CGFloat) throws -> Set<ScrollDirection> {
        page.scroll(NSPoint(x: place, y: 0))
        scroller.reflectScrolledClipView(scroller.contentView)
        let windows = attribute(kAXWindowsAttribute, of: AXUIElementCreateApplication(ProcessInfo.processInfo.processIdentifier)) as? [AXUIElement] ?? []
        var reader = WindowReader(firstRef: 0)
        reader.read(try #require(windows.first { attribute(kAXTitleAttribute, of: $0) as? String == window.title }))
        return reader.goesOn
      }
      #expect(try read(at: 0) == [.right])
      #expect(try read(at: 600) == [.left, .right])
      #expect(try read(at: 1200) == [.left])
    }

    /// Os pedaços da barra são botões sem nome: pedir "os três botões de baixo" marcava a barra.
    @Test func theScrollBarIsNotOnTheList() async throws {
      let window = NSWindow(contentRect: NSRect(x: 200, y: 200, width: 300, height: 200), styleMask: [.titled], backing: .buffered, defer: false)
      window.isReleasedWhenClosed = false
      window.title = "Barra de rolagem"
      let scroller = NSScrollView(frame: NSRect(x: 0, y: 0, width: 300, height: 200)), page = NSView(frame: NSRect(x: 0, y: 0, width: 280, height: 900))
      page.addSubview(NSButton(title: "Salvar", target: nil, action: nil))
      page.subviews[0].frame = NSRect(x: 20, y: 40, width: 100, height: 30)
      scroller.scrollerStyle = .legacy
      scroller.autohidesScrollers = false
      scroller.hasVerticalScroller = true
      scroller.documentView = page
      window.contentView = scroller
      window.orderFrontRegardless()
      defer { window.orderOut(nil) }
      try await Task.sleep(for: .milliseconds(200))
      let app = AXUIElementCreateApplication(ProcessInfo.processInfo.processIdentifier)
      let windows = attribute(kAXWindowsAttribute, of: app) as? [AXUIElement] ?? []
      var reader = WindowReader(firstRef: 0)
      reader.read(try #require(windows.first { attribute(kAXTitleAttribute, of: $0) as? String == window.title }))
      #expect(reader.elements.filter { $0.role == "button" }.map(\.label) == ["Salvar"])
    }

    /// Sem permissão, nenhuma janela pode ser lida: todas contam como cheias, em vez de vazias.
    @Test func whatCannotBeReadCountsAsText() async {
      let start = ContinuousClock.now, layers = await ScreenText.read()
      #expect(.now - start < .milliseconds(1500))
      if Access.current == .none { #expect(layers.allSatisfy { $0.texts == [$0.frame] }) }
    }
  }
}
