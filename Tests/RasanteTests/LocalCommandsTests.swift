import Foundation
import RasanteCore
import Testing
@testable import Rasante

@MainActor struct LocalCommandsTests {
  @Test func onlyApprovedCommandsPersist() throws {
    let id = UUID().uuidString
    let store = try #require(UserDefaults(suiteName: id))
    defer { store.removePersistentDomain(forName: id) }
    let model = LocalCommands(store: store)
    let parser = ReflexParser(installedApps: ["Safari"])
    let saved = Routine(name: "Manhã", commands: ["Abre o Safari", "janela à esquerda", "rola para baixo"])
    let alias = LabelCorrection(appID: "shop", spoken: "avança", label: "Continuar")
    model.remember("Abre o Safari")
    #expect(model.add(saved, using: parser))
    #expect(!model.add(saved, using: parser))
    #expect(!model.add(Routine(name: "Other", commands: ["digita segredo"]), using: parser))
    #expect(model.add(alias))
    #expect(!model.add(LabelCorrection(appID: "shop", spoken: "ok", label: "Excluir")))
    let restored = LocalCommands(store: store)
    #expect(restored.recent.isEmpty)
    #expect(restored.routines == [saved])
    #expect(restored.corrections == [alias])
    restored.remove(saved)
    restored.remove(alias)
    #expect(LocalCommands(store: store).routines.isEmpty)
    #expect(LocalCommands(store: store).corrections.isEmpty)
  }
}
