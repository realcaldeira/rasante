import AppKit
@testable import RasanteCore
@preconcurrency import ScreenCaptureKit
import Testing
@testable import Rasante
@testable import RasanteMac

extension ScreenTests {
  @MainActor struct ScreenEyesTests {
    init() { _ = NSApplication.shared }

    @Test func startsWithTheScreenOfTheWindow() {
      let screens = [CGRect(x: 0, y: 0, width: 1000, height: 800), CGRect(x: 1000, y: 0, width: 1000, height: 800), CGRect(x: 2000, y: 0, width: 500, height: 800)]
      #expect(ScreenEyes.order(screens, startingAt: CGRect(x: 900, y: 100, width: 600, height: 400)) == [1, 0, 2])
      #expect(ScreenEyes.order(screens, startingAt: nil) == [0, 1, 2])
      #expect(ScreenEyes.order(screens, startingAt: CGRect(x: 9000, y: 0, width: 10, height: 10)) == [0, 1, 2])
    }

    /// O ícone do app de senhas na barra fica sempre lá, e não mostra senha nenhuma.
    @Test func aPasswordWindowInSightStopsThePhoto() {
      #expect(ScreenEyes.showsPasswords([("com.apple.Notes", CGRect(x: 0, y: 0, width: 800, height: 600)), ("com.1password.1password", CGRect(x: 5, y: 5, width: 700, height: 500))]))
      #expect(!ScreenEyes.showsPasswords([("com.1password.1password", CGRect(x: 900, y: 0, width: 30, height: 24))]))
    }

    @Test func anotherCopyOfTheAppStaysInThePhoto() {
      let windows: [ScreenEyes.Listed] = [
        .init(id: 1, app: "local.rasante", owner: 10, layer: 25), .init(id: 2, app: "local.rasante", owner: 10, layer: 0),
        .init(id: 3, app: "local.rasante", owner: 20, layer: 3), .init(id: 4, app: "com.1password.1password", owner: 30, layer: 0),
        .init(id: 5, app: "com.apple.Notes", owner: 40, layer: 0),
      ]
      #expect(ScreenEyes.hidden(windows, from: 10) == [1, 4])
    }

    /// Só a janela do próprio teste, que o macOS deixa fotografar sem permissão.
    @Test func photographsAWindowInTheRightSize() async throws {
      let window = NSWindow(contentRect: NSRect(x: 200, y: 200, width: 400, height: 300), styleMask: [.borderless], backing: .buffered, defer: false)
      window.isReleasedWhenClosed = false
      window.backgroundColor = .black
      window.orderFrontRegardless()
      defer { window.orderOut(nil) }
      try await Task.sleep(for: .milliseconds(200))
      let own = try await SCShareableContent.currentProcess.windows.first { $0.windowID == CGWindowID(window.windowNumber) }
      let filter = SCContentFilter(desktopIndependentWindow: try #require(own)), frame = CGRect(x: 0, y: 0, width: 400, height: 300)
      let dark = try await ScreenEyes.photo(of: filter, frame: frame)
      #expect((dark.width, dark.height) == (400, 300))
      #expect(NSImage(data: dark.jpeg)?.representations.first.map { [$0.pixelsWide, $0.pixelsHigh] } == [400, 300])
      window.backgroundColor = .white
      window.display()
      try await Task.sleep(for: .milliseconds(200))
      let light = try await ScreenEyes.photo(of: filter, frame: frame), again = try await ScreenEyes.photo(of: filter, frame: frame)
      #expect(light.hasChanged(since: dark))
      #expect(!again.hasChanged(since: light))
    }

    @Test func theArenaIsSeenAndClickedByPlace() throws {
      let arena = Arena(isHidden: true)
      arena.comeToFront()
      defer { arena.window.orderOut(nil) }
      let before = try arena.photo(), top = try #require(NSScreen.screens.first).frame.maxY
      #expect(try !arena.photo().hasChanged(since: before))
      let place = arena.window.convertPoint(toScreen: arena.center(of: "azul")), point = CGPoint(x: place.x, y: top - place.y)
      arena.pretend(.clickAt(point, .single), apps: InstalledApps())
      #expect(arena.state.circleClicks == 1 && arena.state.otherCircles.isEmpty)
      #expect(try arena.photo().hasChanged(since: before))
      arena.pretend(.mark(CGRect(x: point.x - 30, y: point.y - 30, width: 60, height: 60)), apps: InstalledApps())
      #expect(arena.state.pointedCircles == ["azul"])
    }

    /// Toda foto que sai é avisada, em todas as telas, e o aviso não atrapalha o mouse.
    @Test func theBorderFlashesOnEveryScreenAndLeaves() async throws {
      let guide = Guide()
      guide.flash()
      #expect(guide.flashes.count == NSScreen.screens.count)
      #expect(guide.flashes.allSatisfy { $0.isVisible && $0.ignoresMouseEvents })
      let start = ContinuousClock.now
      while guide.flashes.contains(where: \.isVisible), .now - start < .seconds(3) { try await Task.sleep(for: .milliseconds(20)) }
      #expect(guide.flashes.allSatisfy { !$0.isVisible })
    }
  }
}
