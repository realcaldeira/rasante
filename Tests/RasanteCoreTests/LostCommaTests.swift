import Testing
@testable import RasanteCore

struct LostCommaTests {
  private let screen = Snapshot(appID: "local.loja", appName: "Loja", elements: ["Mensagens", "Relatório", "Ana Lima", "Bruno Reis", "Elisa Prado", "Nota fiscal"].enumerated().map { ScreenElement(ref: $0.offset + 1, role: "button", label: $0.element) } + [ScreenElement(ref: 9, role: "text", label: "Recife")])

  private func asked(_ said: String) -> BrainRequest { BrainRequest(utterance: said, otherReading: said, snapshot: screen, history: [], later: [said]) }

  @Test(arguments: [
    ("Esse primeiro não marca o segundo e o terceiro como lidos.", "Esse primeiro não, marca o segundo e o terceiro como lidos."),
    ("Esse não abre o segundo", "Esse não, abre o segundo"), ("Espera, o último não pega o penúltimo", "Espera, o último não, pega o penúltimo"),
    ("O de cima não clica no de baixo", "O de cima não, clica no de baixo"), ("o da direita nao seleciona o da esquerda", "o da direita nao, seleciona o da esquerda"),
    ("Essa não abre a outra", "Essa não, abre a outra"), ("Esse aqui não usa aquele", "Esse aqui não, usa aquele"),
    ("A Ana não marca a Elisa como urgente", "A Ana não, marca a Elisa como urgente"), ("Mensagens não abre o relatório", "Mensagens não, abre o relatório"),
    ("Ana Lima não. Abre o Bruno", "Ana Lima não. Abre o Bruno"),
  ]) func theCommaComesBack(_ said: String, _ meant: String) {
    let request = asked(said)
    #expect(request.utterance == meant)
    #expect(request.otherReading == meant)
    #expect(request.later == [meant])
  }

  @Test(arguments: [
    "Esse não marca como urgente", "Esse não salva", "Esse não, abre o segundo", "Ela não marca a consulta há meses", "O João não abre a loja no domingo", "Esse menino não abre o segundo armário",
    "A Ana não envia a nota fiscal", "Esse não apaga o outro", "Não marca o segundo", "A Ana não marca a caixa", "A Ana não marca a Ana Lima", "O primeiro não", "O primeiro não marca", "A cidade não abre o relatório",
    "Escreve que esse não abre o segundo", "Recife não abre o relatório",
  ]) func whatMayBeAWarningStaysAsItWasSaid(_ said: String) {
    #expect(asked(said).utterance == said)
  }

  @Test(arguments: [
    "Esse não coloca na outra lista", "Esse não escreve no primeiro campo", "Esse não tira da outra lista", "Esse não abre em outra aba", "A Ana não coloca no relatório",
    "Na outra não coloca isso", "No primeiro não escreve isso", "Do segundo não copia o último",
  ]) func aBanIsNotTurnedIntoAnOrder(_ said: String) {
    #expect(asked(said).utterance == said)
  }

  @Test(arguments: [
    ("O segundo não clica no terceiro", "O segundo não, clica no terceiro"), ("No segundo não clica no terceiro", "No segundo não, clica no terceiro"), ("Esse não vai no primeiro", "Esse não, vai no primeiro"),
    ("O Bruno não aperta na Ana", "O Bruno não, aperta na Ana"),
  ]) func aClickIsAlwaysSomewhere(_ said: String, _ meant: String) {
    #expect(asked(said).utterance == meant)
  }

  @Test func anOrderAfterTheRefusalIsAChange() {
    #expect(asked("Esse primeiro não marca o segundo como lido").asksForAChange)
  }
}
