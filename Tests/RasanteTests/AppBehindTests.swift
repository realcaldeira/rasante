import CoreGraphics
import Testing
@testable import RasanteMac

struct AppBehindTests {
  private func window(_ app: Int32, layer: Int = 0) -> [String: Any] { [kCGWindowOwnerPID as String: app, kCGWindowLayer as String: layer] }

  /// Com os ajustes na frente, "rola para baixo" é para o app que você estava usando, não para a janela do Rasante.
  @Test func isTheFirstOrdinaryWindowThatIsNotOurs() {
    let windows = [window(50, layer: 25), window(7), window(7), window(60, layer: 1000), window(9), window(8)]
    #expect(appBehind(7, in: windows) { $0 != 9 } == 8)
    #expect(appBehind(7, in: windows) { _ in true } == 9)
    #expect(appBehind(7, in: [window(7)]) { _ in true } == nil)
  }
}
