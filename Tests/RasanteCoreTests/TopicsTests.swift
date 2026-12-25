import Testing
@testable import RasanteCore

struct TopicsTests {
  private static let card = Snapshot(appID: "local.loja", appName: "Loja", elements: [
    ScreenElement(ref: 1, role: "text", label: "Rita Moura"), ScreenElement(ref: 2, role: "radio", label: "Normal", value: "checked"), ScreenElement(ref: 3, role: "radio", label: "Urgente", value: "unchecked"),
    ScreenElement(ref: 4, role: "field", label: "Observação"), ScreenElement(ref: 5, role: "button", label: "Salvar"), ScreenElement(ref: 6, role: "button", label: "Voltar"),
  ])

  private func leavesTheSave(_ said: String, or other: String? = nil, pending: PendingQuestion? = nil, later: [String] = []) -> Bool {
    BrainRequest(utterance: said, otherReading: other, snapshot: Self.card, history: [], later: later, pending: pending).leaves(Self.card.elements[4])
  }

  @Test(arguments: [
    "Anota na observação que ela é cliente nova", "Anota na observação que ela continua doente", "Anota na observação que a loja fecha às seis", "Anota na observação que ela mandou o contrato", "Anota na observação que o pedido foi enviado",
    "Anota na observação que ela vai para Recife", "Anota na observação que ela chega amanhã na loja", "anota ligar para ela na observação", "escreve um recado para Ana no campo observação", "coloca ligar para ele no recado", "muda o prazo para sexta no pedido",
    "Anota na observação que ela faz um tratamento", "Anota na observação que ela toca piano", "Deixa ela como urgente porque ela vai para o hospital", "Deixa ela como urgente, ela mandou mensagem", "Põe urgente, o contrato fecha hoje", "a Rita passa para urgente",
    "abre a ficha que ela mandou e marca urgente", "anota que terminei", "Prefiro buscar no balcão", "Deixa ela como urgente", "Escreve no recado que vou fechar a conta amanhã", "Coloca na observação: ela prefere que mandem por e-mail",
    "Põe na observação dela que o cartão foi cancelado e que vai adicionar outro", "Muda a cidade para Recife porque ela está lá até março", "anota aí que ele segue esperando a peça", "escreve que a próxima consulta é terça", "marca como urgente, ele vai lançar o livro na sexta",
    "deixa normal, já mandei o boleto", "coloca o telefone novo que ela enviou ontem", "põe a Maria no lugar do Pedro, o Pedro fechou a loja", "escreve na observação que o cliente conclui a obra em maio", "marca urgente porque a entrega chega na sexta", "coloca urgente e avisa que vai para a manutenção",
  ])
  func whatIsToldIsNotAnOrderToSave(said: String) { #expect(leavesTheSave(said)) }

  @Test(arguments: [
    "Anota na observação que ela é cliente nova e salva", "Anota na observação que ela é cliente nova. Salva.", "Anota na observação que ela é cliente nova e deixa salvo", "Anota na observação que ela é cliente nova, salva e volta", "quero que você salve", "eu quero que você abra a ficha e salve", "pode salvar",
    "não esquece de salvar", "preenche o nome e não esquece de gravar", "põe urgente e já salva", "escolhe a cor que combina e vai para a próxima", "ela é urgente, pode salvar", "terminei, salva", "o recado, manda para ela", "escolhe camisa branca e já vai para o pagamento", "escolhe camisa branca e me leva até o pagamento",
    "a próxima", "abre a próxima etapa", "marca urgente salvando no fim", "dá para salvar?", "você pode salvar?", "salva", "vai para a próxima", "agora salva para mim", "por favor salva", "coloca Recife na cidade e confirma", "anota que ela mudou de endereço e grava", "marca como urgente, salva e fecha", "manda isso",
    "troca para normal e aplica", "quando terminar de preencher, salva", "deixa ela como urgente. Agora salva.", "queria que salvasse", "é só salvar", "falta só salvar", "vamos salvar", "tem como salvar?", "deixa urgente e vai no salvar", "tudo certo, pode seguir", "aperta o último botão", "anota que ela ligou, depois salva",
  ])
  func anOrderToSaveIsHeardAnywhereInTheRequest(said: String) { #expect(!leavesTheSave(said)) }

  @Test func whatForbidsOrAsksMayComeFromOutsideTheSentence() {
    #expect(leavesTheSave("põe urgente e salva", later: ["não, não salva ainda"]))
    #expect(leavesTheSave("põe urgente e salva", or: "põe urgente e não salva"))
    #expect(!leavesTheSave("a segunda", pending: PendingQuestion(request: "marca a Rita e salva", question: "Qual das duas?")))
    #expect(leavesTheSave("a segunda", pending: PendingQuestion(request: "marca a Rita", question: "Qual das duas?")))
  }
}
