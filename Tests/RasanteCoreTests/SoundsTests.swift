import Foundation
import Testing
@testable import RasanteCore

struct SoundsTests {
  private func screen(_ labels: [String], role: String = "button", isSecure: Bool = false) -> Snapshot {
    Snapshot(appID: "a", appName: "A", elements: labels.enumerated().map { ScreenElement(ref: $0.offset + 1, role: role, label: $0.element, isSecure: isSecure) })
  }

  private let labels = ["Salvar", "Settings", "Slack", "Workflows", "Checkout", "Retirar na loja", "Marina Castro", "Backup", "Histórico"]

  @Test(arguments: [
    (["Clica em sete Gis.", "Clica em Things"], "Settings"), (["Abriu o Sac.", "Abre o Sac"], "Slack"), (["Clica em Lov of Flows."], "Workflows"),
    (["Clica em check-out"], "Checkout"), (["Clica em bar da Castro"], "Marina Castro"), (["Clique em Bacum."], "Backup"),
  ])
  func findsTheNameThatWasMisheard(_ heard: [String], _ label: String) {
    #expect(screen(labels).soundingLike(heard).first?.label == label)
  }

  @Test func theSameNameTakesOnlyOnePlace() {
    let near = screen(["Tiago Gomes", "Settings", "Tiago Gomes", "Tiago Gomez", "Settings", "Tiago Lomes"]).soundingLike(["Clica em Tiago Comes"]).map(\.label)
    #expect(near.count == Set(near).count && near.contains("Tiago Gomez"), "\(near)")
  }

  @Test func staysQuietWhenTheNameIsThere() {
    #expect(screen(labels).soundingLike(["Clica em Salvar"]).isEmpty)
  }

  @Test(arguments: ["Marca a Marina Castro como urgente", "Abre o Histórico do cliente", "Clica em Retirar na loja agora"])
  func staysQuietWhenTheWholeNameWasSaidInsideALongerOrder(_ said: String) {
    #expect(screen(labels).soundingLike([said]).isEmpty)
  }

  @Test func staysQuietWhenNothingSoundsLikeIt() {
    #expect(screen(labels).soundingLike(["Clica em pinguim amarelo"]).isEmpty)
    #expect(screen(labels).soundingLike(["qual é a previsão do tempo"]).isEmpty)
  }

  @Test func leavesOutWhatCannotBePressed() {
    #expect(screen(labels, role: "text").soundingLike(["Clica em sete Gis."]).isEmpty)
    #expect(screen(labels, isSecure: true).soundingLike(["Clica em sete Gis."]).isEmpty)
  }

  @Test func onlyTheFirstLookOfARequestCarriesTheHint() throws {
    let first = BrainRequest(utterance: "Clica em sete Gis.", snapshot: screen(labels), history: [])
    #expect(first.soundalikes.first?.label == "Settings")
    #expect(BrainRequest(utterance: "Clica em sete Gis.", snapshot: screen(labels), history: ["abrir Mail"]).soundalikes.isEmpty)
    #expect(BrainRequest(utterance: "Clica em sete Gis.", snapshot: screen(labels), history: [], screens: 1).soundalikes.isEmpty)
  }

  @Test func theHintAndItsRuleGoTogether() throws {
    func sent(_ said: String) throws -> String {
      let request = BrainRequest(utterance: said, snapshot: screen(labels), history: [])
      return String(decoding: try #require(try ClaudeBrain.urlRequest(for: request, credential: .apiKey("chave")).httpBody), as: UTF8.self)
    }
    #expect(try sent("Clica em sete Gis.").components(separatedBy: "sounds_like").count == 5)
    #expect(try !sent("Clica em Salvar").contains("sounds_like"))
  }
}
