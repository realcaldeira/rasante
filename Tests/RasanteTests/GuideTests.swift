import AppKit
import Testing
@testable import Rasante

extension ScreenTests {
  @MainActor struct GuideTests {
    init() { _ = NSApplication.shared }

    /// A ponta da seta fica no meio do painel, e o ponto vem contado de cima para baixo.
    @Test func arrivesAtThePointWithoutHoldingTheClick() async throws {
      let guide = Guide(), screen = try #require(NSScreen.screens.first).frame
      for target in [CGPoint(x: 200, y: 150), CGPoint(x: screen.width - 40, y: screen.height - 40)] {
        let start = ContinuousClock.now
        await guide.point(at: target)
        let time = ContinuousClock.now - start
        func isThere() -> Bool { abs(guide.panel.frame.midX - target.x) < 1 && abs(screen.maxY - guide.panel.frame.midY - target.y) < 1 }
        while !isThere(), .now - start < .seconds(2) { try await Task.sleep(for: .milliseconds(10)) }
        #expect(isThere())
        #expect(time < .milliseconds(400), "\(time)")
      }
      #expect(guide.panel.isVisible && guide.panel.ignoresMouseEvents)
      guide.panel.orderOut(nil)
    }

    /// Quem pergunta onde fica um botão precisa ler o nome dele: a seta para embaixo.
    @Test func showsAnItemWithoutCoveringIt() async throws {
      let guide = Guide(), top = try #require(NSScreen.screens.first).frame.maxY
      await guide.show(CGRect(x: 300, y: 200, width: 120, height: 30))
      let start = ContinuousClock.now
      while abs(guide.panel.frame.midX - 396) > 1, .now - start < .seconds(2) { try await Task.sleep(for: .milliseconds(10)) }
      // A ponta da seta é o ponto mais alto dela.
      #expect(top - guide.panel.frame.midY >= 230)
      guide.panel.orderOut(nil)
    }
  }
}
