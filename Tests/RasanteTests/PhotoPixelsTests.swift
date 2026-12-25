import AppKit
import RasanteCore
import Testing
@testable import Rasante
@testable import RasanteMac

private final class Patch: NSButton {
  var paint = NSColor.white
  override func draw(_ dirtyRect: NSRect) {
    NSColor.white.setFill()
    bounds.fill()
    paint.setFill()
    NSBezierPath(roundedRect: bounds, xRadius: 6, yRadius: 6).fill()
    title.draw(at: NSPoint(x: 14, y: 6), withAttributes: [.foregroundColor: NSColor.white, .font: NSFont.systemFont(ofSize: 13)])
  }
}

extension ScreenTests {
  @MainActor struct PhotoPixelsTests {
    init() { _ = NSApplication.shared }

    private func tones(of patches: [(name: String, color: NSColor, x: Double, y: Double)]) throws -> [String: Tones] {
      let window = NSWindow(contentRect: NSRect(x: 200, y: 200, width: 500, height: 300), styleMask: [.titled], backing: .buffered, defer: false), content = NSView(frame: NSRect(x: 0, y: 0, width: 500, height: 300))
      window.isReleasedWhenClosed = false
      window.contentView = content
      window.orderFront(nil)
      defer { window.orderOut(nil) }
      let top = NSScreen.screens.first?.frame.maxY ?? 0, buttons = patches.map { patch in
        let button = Patch(frame: NSRect(x: patch.x, y: patch.y, width: 110, height: 30))
        button.title = patch.name
        button.paint = patch.color
        content.addSubview(button)
        return button
      }
      let areas = buttons.enumerated().map { index, button in
        let place = window.convertToScreen(button.convert(button.bounds, to: nil))
        return (ref: index, area: CGRect(x: place.minX, y: top - place.maxY, width: place.width, height: place.height))
      }
      let pixels = try #require(PhotoPixels(try content.photo()))
      return Dictionary(uniqueKeysWithValues: pixels.painted(areas).map { (patches[$0.ref].name, $0.tones) })
    }

    @Test func eachButtonHasTheColorItIsFilledWith() throws {
      let tones = try tones(of: [
        ("Continuar", NSColor(deviceRed: 0.05, green: 0.43, blue: 0.99, alpha: 1), 20, 200), ("Salvar", NSColor(deviceRed: 0.16, green: 0.65, blue: 0.27, alpha: 1), 200, 200),
        ("Cancelar", .white, 20, 60), ("Outro", NSColor(deviceRed: 0.31, green: 0.27, blue: 0.9, alpha: 1), 200, 60),
      ])
      #expect(tones == ["Continuar": .blue, "Salvar": .green, "Cancelar": .white, "Outro": [.blue, .purple]])
    }

    @Test func whatIsOutOfThePictureHasNoColor() throws {
      #expect(try tones(of: [("Continuar", .blue, 20, 200), ("Longe", .blue, 460, 200)]).keys.sorted() == ["Continuar"])
    }

    @Test(arguments: ["azul", "vermelho", "verde"]) func aCircleIsFoundInTheWholeWindow(color: String) throws {
      let arena = Arena(isHidden: true)
      arena.comeToFront()
      defer { arena.window.orderOut(nil) }
      arena.window.layoutIfNeeded()
      let hands = OwnWindowHands(windowTitled: arena.window.title) { _ in }
      hands.onLook = { try arena.photo() }
      let found = try hands.shapes(try #require(ShapeName("círculo \(color)"))), place = arena.place(of: color)
      #expect(found.count == 1)
      #expect(found.first.map { hypot($0.midX - place.x, $0.midY - place.y) < 3 } == true)
    }

    @Test func withoutSightThereAreNoColors() {
      let hands = OwnWindowHands(windowTitled: "Sem visão") { _ in }
      #expect(throws: SightRefused.failed) { try hands.painted([1]) }
    }
  }
}
