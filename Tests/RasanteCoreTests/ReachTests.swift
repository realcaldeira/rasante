import Testing
@testable import RasanteCore

struct ReachTests {
  private static func screen(_ items: [(role: String, label: String)]) -> Snapshot {
    Snapshot(appID: "local.loja", appName: "Loja", elements: items.enumerated().map { ScreenElement(ref: $0.offset + 1, role: $0.element.role, label: $0.element.label) })
  }

  private static let clients = screen([
    ("button", "Clientes"), ("button", "Mensagens"), ("button", "Salvar rascunho"), ("text", "Ana Lima"), ("button", "Bruno Reis"), ("button", "Carla Dias"), ("link", "Elisa Prado"),
  ])
  private static let form = screen([
    ("field", "Nome"), ("field", "Cidade"), ("radio", "Retirar na loja"), ("text", "Quantidade: 1"), ("button", "Aumentar"), ("button", "Salvar"), ("button", "Ana Lima"),
  ])
  private static let fast = "claude-haiku-5-5", steady = "claude-sonnet-5-5", strong = "claude-opus-5-6"

  private func model(_ said: String, on screen: Snapshot = clients, failures: Int = 0, history: [String] = [], recent: [String] = [], later: [String] = []) -> String {
    ClaudeBrain.model(for: BrainRequest(utterance: said, snapshot: screen, history: history, failures: failures, later: later, recent: recent))
  }

  @Test(arguments: [
    "Marca a Elisa Prado como urgente", "marca a Ana Lima como urgente", "Copia o telefone do Bruno Reis para a observação da Carla Dias", "Me conta o que o fornecedor escreveu",
    "Esse primeiro não, marca o segundo e o terceiro da lista como urgentes", "Marca os dois últimos da lista como urgentes", "Põe a Carla como urgente, mas espera, não salva ainda", "Vê qual cliente deve mais",
  ])
  func whatThisScreenDoesNotHaveIsForTheSteadyModel(_ said: String) {
    #expect(model(said) == Self.steady)
  }

  @Test(arguments: [
    "Pode marcar a Elisa Prado como urgente?", "Você pode marcar a Elisa Prado como urgente?", "Você poderia marcar a Elisa Prado como urgente?", "Quero que você marque a Elisa Prado como urgente",
    "Dá para marcar a Elisa Prado como urgente?", "Você pode, por favor, marcar a Elisa Prado como urgente?", "Corrige o telefone da Elisa Prado", "Pode ir marcando a Elisa Prado como urgente", "Tem como copiar o telefone do Bruno Reis para a observação da Carla Dias?", "Eu preciso que você copie o telefone do Bruno Reis para a observação da Carla Dias",
  ])
  func askingNicelyIsStillAsking(_ said: String) {
    #expect(model(said) == Self.steady)
  }

  @Test(arguments: ["Você pode abrir a Elisa Prado?", "Quero ver as mensagens", "Dá para clicar em Mensagens?", "Abre a compra do Bruno Reis", "Eu quero marcar um almoço com a minha mãe", "Preciso comprar pão"])
  func askingNicelyForWhatIsOnTheScreenStaysWithTheFastModel(_ said: String) {
    #expect(model(said) == Self.fast)
  }

  @Test(arguments: ["Manda um lembrete para quem ainda não pagou", "Marca como urgente quem deve mais de cem", "Arquiva os que já foram respondidos", "Coloca desconto em todos que compraram em maio"])
  func whoeverMeetsAConditionThatThisScreenDoesNotShowIsForTheSteadyModel(_ said: String) {
    #expect(model(said) == Self.steady)
  }

  @Test(arguments: ["Marca quem é Ana Lima", "Abre os que venceram", "Os que moram longe chegam tarde"])
  func whatTheScreenShowsOrIsNoOrderStaysWithTheFastModel(_ said: String) {
    #expect(model(said) == Self.fast)
  }

  @Test(arguments: ["Tira a urgência de quem não deve nada", "Vê quem deve mais e marca como urgente", "Por favor, escreve oi no recado", "A Ana não, marca o Bruno", "Agora arquiva os antigos",
    "Pode marcar a Elisa como urgente?", "Você pode marcar a Elisa como urgente?", "Quero que você marque a Elisa como urgente", "Dá para marcar a Elisa como urgente?",
    "Agora eu queria que você escrevesse oi no recado", "Preciso responder a Ana", "Será que você consegue excluir o rascunho?", "Me faz um pedido de três bonés",
    "Corrige o telefone da Ana", "Altera o endereço do Bruno", "Atualiza o telefone da Ana", "Inclui um boné no pedido", "Encaminha a mensagem para o Bruno", "Registra o pagamento da Ana",
    "Você pode, por favor, marcar a Elisa como urgente?", "Você pode por favor marcar a Elisa como urgente?", "Teria como marcar a Elisa como urgente?", "Pode ir marcando a Elisa como urgente",
    "Pode já marcar a Elisa como urgente", "Você pode corrigir o telefone da Ana?", "Marca a Elisa, por favor"])
  func theseAskForAChange(_ said: String) {
    #expect(BrainRequest(utterance: said, snapshot: Self.clients, history: []).asksForAChange)
  }

  @Test(arguments: ["Vê quem deve mais", "Abre a Elisa Prado", "Acha quem deve menos", "Me conta o que a marca nova escreveu", "Quem marca a reunião?", "Onde eu clico para trocar a senha?", "Procura a nota de ontem",
    "Me responde uma coisa: quanto ela deve?", "Faz a conta de quanto falta para mil", "Me passa o telefone da Ana", "Me manda o telefone dela aqui", "Faz um resumo do que está na tela",
    "Você pode me dizer quem deve mais?", "Dá para ver quanto falta?", "Que marca é essa?", "Da marca nova, quanto vendeu?", "Quero marcas famosas",
    "Abre a compra do Bruno", "Mostra a página pública", "Você pode conferir quem deve mais?", "Dá para resumir a página?", "Vamos ver a conta ativa"])
  func theseOnlyAskOrOpen(_ said: String) {
    #expect(!BrainRequest(utterance: said, snapshot: Self.clients, history: []).asksForAChange)
  }

  @Test(arguments: ["Clica em Mensagens", "Abre a Elisa Prado", "Abre a conversa com a Ana Lima", "Abre o cliente mais recente", "Abre o segundo", "Rola a página para baixo", "Salva o rascunho", "Onde eu clico para ver as mensagens da Ana?", "Mostra o Bruno Reis para mim"])
  func aPlainOrderStaysWithTheFastModel(_ said: String) {
    #expect(model(said) == Self.fast)
  }

  @Test(arguments: ["Coloca Ana Lima no nome", "Escolhe retirar na loja", "Bota quatro na quantidade", "Aumenta a quantidade para três", "Aumenta a quantidade para três, clica em Salvar e rola para baixo", "Preenche o nome com João Souza e a cidade com Recife"])
  func fillingWhatIsOnTheScreenStaysWithTheFastModel(_ said: String) {
    #expect(model(said, on: Self.form) == Self.fast)
  }

  @Test(arguments: ["A Ana Lima falou que amanhã não vem", "Acho que o Bruno ficou de ligar mais tarde", "Os clientes de Recife são os mais legais", "Cara, a Elisa é muito engraçada"])
  func talkAboutSomeoneOnTheScreenStaysWithTheFastModel(_ said: String) {
    #expect(model(said) == Self.fast)
  }

  @Test func leaningOnTheLastRequestAboutSomethingOnTheScreenIsForTheSteadyModel() {
    let recent = ["“Marca a Ana como urgente” → Marquei a Ana Lima como urgente."]
    #expect(model("Não, eu quis dizer a Elisa", recent: recent) == Self.steady)
    #expect(model("Agora faz a mesma coisa com o Bruno", recent: recent) == Self.steady)
    #expect(model("Não, é Paula", on: Self.form, recent: recent) == Self.fast)
    #expect(model("Não, eu quis dizer a Elisa") == Self.fast)
  }

  @Test func whatIsSaidLaterCounts() {
    #expect(model("Abre a Elisa Prado", later: ["marca ela como urgente"]) == Self.steady)
  }

  @Test(arguments: ["Wagner Dias", "Walter Reis", "César Souza", "Valdir Prado", "Jair Lopes", "Oscar Neves", "Esther Lima"])
  func aNameThatLooksLikeAVerbIsStillAName(_ name: String) {
    let screen = Self.screen([("button", "Clientes"), ("button", "Salvar rascunho"), ("button", name)])
    #expect(model("Marca \(name) como urgente", on: screen) == Self.steady)
    #expect(model("Marca \(name.prefix { $0 != " " }) como urgente", on: screen) == Self.steady)
  }

  @Test func openingAnAccountIsStillJustOpening() {
    #expect(model("Abre a conta atrasada da Elisa Prado") == Self.fast)
    #expect(model("Abre a Elisa Prado e conta os pedidos atrasados") == Self.steady)
  }

  @Test func anAnswerAWatchOrSomethingToShowStaysWithTheFastModel() {
    let said = "Marca a Elisa Prado como urgente"
    #expect(ClaudeBrain.model(for: BrainRequest(utterance: said, snapshot: Self.clients, history: [], pending: PendingQuestion(request: "Marca a Elisa", question: "Como?"))) == Self.fast)
    #expect(ClaudeBrain.model(for: BrainRequest(utterance: said, snapshot: Self.clients, history: [], watching: Watch("a Elisa responder"))) == Self.fast)
    #expect(model("\(said) e mostra") == Self.fast)
  }

  @Test(arguments: [
    ("button", "Ana Lima", true, "claude-sonnet-5-5"), ("tab", "Ana Lima", true, "claude-haiku-5-5"), ("button", "Ana Lima", false, "claude-haiku-5-5"),
    ("button", "Ana Lima pediu para ligar amanhã", true, "claude-haiku-5-5"), ("button", "Procurar Ana Lima", true, "claude-haiku-5-5"),
  ])
  func onlyWhatCanBePickedByItsNameCounts(role: String, label: String, isEnabled: Bool, expected: String) {
    let screen = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: role, label: label, isEnabled: isEnabled)])
    #expect(model("Marca a Ana Lima como urgente", on: screen) == expected)
  }

  @Test func aControlNamedInTheOrderKeepsItWithTheFastModel() {
    #expect(model("Marca a Ana Lima como urgente hoje", on: Self.screen([("button", "Ana Lima"), ("radio", "Urgente")])) == Self.fast)
  }

  @Test func theTextToWriteIsNotLookedForOnTheScreen() {
    #expect(model("Escreve para a Ana Lima dizendo que o pedido chegou") == Self.fast)
  }

  private static func orders(_ goesOn: Set<ScrollDirection>) -> Snapshot {
    let rows = [("Pedido 981", "Ana Lima"), ("Pedido 980", "Elisa Prado"), ("Pedido 979", "Bruno Reis")].flatMap { [("button", $0.0), ("text", $0.1)] }
    let page = screen([("button", "Mensagens"), ("field", "Recado"), ("button", "Aumentar")] + rows)
    return Snapshot(appID: page.appID, appName: page.appName, elements: page.elements, goesOn: goesOn)
  }

  @Test(arguments: [
    "Qual é o maior pedido?", "Quantos pedidos são da Ana Lima?", "Quais pedidos são da Elisa?", "Tem pedido do Davi Rocha?", "Tem algum pedido acima de três mil reais?",
    "Quem fez mais pedidos?", "Qual é o pedido mais barato?", "Me diz os três maiores pedidos", "Quem comprou menos?", "Qual foi o menos vendido?", "Existe pedido de novembro?", "Me mostra o mais antigo", "Marca todos como conferidos",
    "Quem ainda não pagou?", "Marca os que são da Elisa Prado", "Abre as que venceram",
  ])
  func whatDependsOnTheWholeListIsForTheSteadyModelWhenTheListGoesOn(_ said: String) {
    #expect(model(said, on: Self.orders([.down])) == Self.steady)
    #expect(model(said, on: Self.orders([.up])) == Self.steady)
    #expect(model(said, on: Self.orders([.right])) == model(said, on: Self.orders([])))
  }

  @Test(arguments: ["Acha o último pedido da lista", "Abre o penúltimo", "Mostra os últimos"]) func theLastOnesMatterOnlyWhenTheListGoesOnBelow(_ said: String) {
    #expect(model(said, on: Self.orders([.down])) == Self.steady)
    #expect(model(said, on: Self.orders([.up])) == Self.fast)
  }

  @Test(arguments: ["Acha o primeiro pedido da lista", "Abre o primeiro", "Mostra os primeiros"]) func theFirstOnesMatterOnlyWhenTheListGoesOnAbove(_ said: String) {
    #expect(model(said, on: Self.orders([.up])) == Self.steady)
    #expect(model(said, on: Self.orders([.down])) == Self.fast)
  }

  @Test(arguments: [
    "Abre o Pedido 981", "Rola mais um pouco", "Desce mais", "Sobe mais", "Clica em Mensagens", "Escreve mais tarde no recado", "Aumenta mais um", "Aumenta mais dois", "Não quero mais isso", "Vai mais para baixo", "Abre o primeiro da lista",
    "Volta para as mensagens", "Escreve no recado que tem que ligar", "O que é isso?", "Mais devagar", "Mostra mais detalhes", "Escreve no recado dizendo que é o maior cliente",
  ])
  func whatDoesNotDependOnTheWholeListStaysWithTheFastModel(_ said: String) {
    #expect(model(said, on: Self.orders([.down])) == Self.fast)
  }

  @Test func aStumbleStillGoesToTheStrongModel() {
    #expect(model("Marca a Elisa Prado como urgente", failures: 1) == Self.strong)
  }

  @Test func whatIsLeftOfASentenceAlreadyStartedStaysWithTheFastModel() {
    #expect(model("Marca a Elisa Prado como urgente", history: ["abrir Loja"]) == Self.fast)
  }
}
