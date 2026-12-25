import AppKit
import Testing
@testable import Rasante

@MainActor struct MenuTests {
  init() { _ = NSApplication.shared }

  /// Com ícone no Dock, o primeiro menu é o do app. Antes o primeiro era o Editar, e não havia como sair por ele.
  @Test func hasTheMenusOfAnOrdinaryApp() throws {
    let bar = MainMenu.make(settings: #selector(NSObject.description), target: nil)
    #expect(bar.items.map { $0.submenu?.title } == ["Rasante", "Editar", "Janela"])
    let keys = bar.items.flatMap { $0.submenu?.items ?? [] }.map(\.keyEquivalent)
    #expect([",", "h", "q", "x", "c", "v", "a", "w", "m"].allSatisfy(keys.contains))
  }

  /// Aberto por você, mostra a janela. Aberto junto com o Mac, fica quieto.
  @Test(arguments: [([], false, true), ([], true, false), (["--background"], false, false)])
  func showsTheWindowOnlyWhenYouOpenIt(arguments: [String], isLoginItem: Bool, shows: Bool) {
    #expect(Assistant.showsSettings(arguments: arguments, isLoginItem: isLoginItem) == shows)
  }
}
