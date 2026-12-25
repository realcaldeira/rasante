import Testing
@testable import RasanteCore

private struct Silent: Companion { func confirm(_ question: String) async -> Bool { true } }

struct ReadingPiecesTests {
  @Test(arguments: [
    (["Número ", "da ", "casa ", "1", "40", "7 ", "apartamento ", "30", "2"], "Número da casa 1407 apartamento 302"),
    (["Coloca ", "no ", "telefone ", "85 ", "3", "2", "22 ", "- ", "7", "0", "70"], "Coloca no telefone 85 3222 - 7070"),
    (["tira ", "2", "35", ",", "60 ", "do ", "total"], "tira 235,60 do total"),
    (["O telefone", " novo", " é vinte", " e", " um."], "O telefone novo é vinte e um."),
    ([" ", "Abre ", "o ", "pedido", " ", " ", "9", "75"], "Abre o pedido 975"),
    ([], ""),
    ([" ", " "], ""),
  ])
  func aNumberHeardInPiecesIsOneNumber(_ pieces: [String], _ text: String) {
    #expect(Reading(pieces: pieces.map { Reading($0) }).text == text)
  }

  @Test func longerPiecesWeighMoreInTheConfidence() {
    let heard = Reading(pieces: [Reading(" ", confidence: 0), Reading("abre ", confidence: 0.9), Reading("já", confidence: 0.6)])
    #expect(heard.text == "abre já")
    #expect(abs(heard.confidence - 0.8) < 0.0001)
    #expect(Reading(pieces: [Reading(" ")]).confidence == 0)
  }

  @Test func anOrderWithANumberHeardInPiecesNeedsNoModel() async {
    let orders = Snapshot(appID: "local.loja", appName: "Loja", elements: [
      ScreenElement(ref: 1, role: "button", label: "Pedido 975"), ScreenElement(ref: 2, role: "button", label: "Pedido 97"), ScreenElement(ref: 3, role: "button", label: "Pedido 9"),
    ])
    let hands = FakeHands([orders]), brain = FakeBrain([[.done("Não era para perguntar.")]]), engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent())
    let heard = Heard(sentence: Reading("Abre o pedido novecentos e setenta e cinco"), dictation: Reading(pieces: ["Abre ", "o ", "pedido ", "9", "75"].map { Reading($0) }))
    #expect(await engine.run(heard) == .done(""))
    #expect(await hands.performed == [.press(1)])
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: [
    (["Escreve ", "no ", "C", "P", "5", "0", "0", "3", "0", "2", "3", "0"], "Escreve no CP 50030230"), (["Abre", " o", " pedido", "302."], "Abre o pedido 302."), (["Entra", " na", " BR", "101"], "Entra na BR 101"),
    (["as ", "14h", "30"], "as 14h30"), (["H", "2", "O"], "H2O"), (["o ", "MP", "3"], "o MP3"), (["sala ", "B", "204"], "sala B204"),
  ])
  func aNumberGluedToTheWordBeforeItIsReadApart(_ pieces: [String], _ whole: String) {
    #expect(Reading(pieces: pieces.map { Reading($0) }).text == whole)
  }

  @Test func whatWasTypedKeepsItsCode() {
    #expect(Heard("Escreve ABC1234 no código").sentence.text == "Escreve ABC1234 no código")
  }
}
