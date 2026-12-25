import Testing
@testable import RasanteCore

struct NaturalCommandTests {
  private typealias Item = (role: String, label: String)
  private let parser = ReflexParser(installedApps: ["Safari", "Notas"])

  private actor Yes: Companion {
    private(set) var questions: [String] = []
    func confirm(_ question: String) -> Bool {
      questions.append(question)
      return true
    }
  }

  private func run(_ said: Heard, in app: String = "local.loja", on items: [Item]) async -> (performed: [HandAction], requests: Int, questions: Int) {
    let screen = Snapshot(appID: app, appName: "Loja", elements: items.enumerated().map { ScreenElement(ref: $0.offset + 1, role: $0.element.role, label: $0.element.label) })
    let hands = FakeHands([screen]), brain = FakeBrain([[.ignore]]), companion = Yes()
    _ = await Engine(parser: parser, hands: hands, brain: brain, companion: companion, patience: .milliseconds(10)).run(said)
    return (await hands.performed, brain.requests.count, await companion.questions.count)
  }

  @Test(arguments: [
    ("por favor, clica em Salvar", Step.click("Salvar")), ("pode clicar em Salvar", .click("Salvar")), ("agora clica em Salvar, por favor", .click("Salvar")), ("clica aí em Salvar", .click("Salvar")),
    ("clica ali no botão Salvar", .click("Salvar")), ("agora pode clicar lá em Salvar", .click("Salvar")),
    ("me abre o Safari", .openApp("Safari")), ("abre o Safari pra mim", .openApp("Safari")), ("abre pra mim o Safari", .openApp("Safari")), ("pode abrir o Safari para mim, por favor", .openApp("Safari")), ("abre aí o Safari", .openApp("Safari")),
    ("salva aí", .key("cmd+s")), ("pode salvar", .key("cmd+s")), ("salva isso", .key("cmd+s")), ("salva agora", .key("cmd+s")), ("desfaz isso", .key("cmd+z")), ("desfaz aí", .key("cmd+z")),
    ("para aí", .stop), ("pode parar", .stop), ("para agora", .stop), ("agora para", .stop),
    ("coloca aí Recife na cidade", .fillField(name: "cidade", text: "Recife", replaces: false)), ("coloca Recife na cidade pra mim", .fillField(name: "cidade", text: "Recife", replaces: false)),
    ("agora preenche o nome com Ana", .fillField(name: "nome", text: "Ana", replaces: true)),
    ("preenche o nome com ana lima", .fillField(name: "nome", text: "Ana Lima", replaces: true)),
    ("preenche o nome de usuário com ana", .fillField(name: "nome de usuario", text: "ana", replaces: true)),
  ])
  func politeWordsDoNotChangeAnOrder(said: String, step: Step) {
    #expect(parser.parse(said) == step)
  }

  @Test(arguments: [
    ("rola", ScrollDirection.down), ("rola a página", .down), ("rola um pouco", .down), ("rola a tela para baixo", .down), ("rola um pouco para cima", .up), ("rola a página pra direita", .right), ("pode descer", .down), ("desce aí", .down),
    ("sobe a página pra mim", .up), ("rola mais um pouco pra cima", .up),
  ])
  func scrollingIsSaidInManyWays(said: String, direction: ScrollDirection) {
    #expect(parser.parse(said) == .scroll(direction))
  }

  @Test(arguments: [
    ("aperta esc", "esc"), ("aperta o tab", "tab"), ("aperta a tecla espaço", "space"), ("dá um enter", "return"), ("aperta o enter", "return"), ("abre uma nova guia", "cmd+t"), ("abre uma aba nova", "cmd+t"), ("nova guia", "cmd+t"),
    ("fecha essa guia", "cmd+w"), ("fecha a guia", "cmd+w"), ("próxima aba", "ctrl+tab"), ("vai para a próxima aba", "ctrl+tab"), ("aba anterior", "ctrl+shift+tab"), ("volta para a aba anterior", "ctrl+shift+tab"),
  ])
  func keysAndTabsAreSaidInManyWays(said: String, key: String) {
    #expect(parser.parse(said) == .key(key))
    #expect(KeyCombo(key) != nil)
  }

  @Test(arguments: [
    "rola mais", "rola até o fim", "vai descendo", "rola a foto", "preenche o nome com Ana pra mim", "copia isso", "pode", "agora", "por favor", "me ajuda", "quero abrir o Safari", "você pode salvar", "abre pra mim", "desce até o pedido de ontem",
    "salva o arquivo pra mim", "não salva agora", "aperta o botão azul para mim e volta",
  ])
  func whatNeedsThinkingStaysWithTheModel(said: String) {
    let step = parser.parse(said)
    if case .click? = step { return }
    #expect(step == nil)
  }

  @Test(arguments: [
    ("agora digita bom dia pra mim", "bom dia pra mim"), ("por favor, digita me liga agora", "me liga agora"), ("pode digitar até logo, por favor", "até logo, por favor"), ("digita agora sim", "agora sim"), ("digita pode ser aí", "pode ser aí"),
  ])
  func whatIsDictatedIsNeverCut(said: String, text: String) {
    #expect(parser.parse(said) == .type(text))
  }

  @Test func aNameThatEndsLikeAPoliteWordIsKept() async {
    let both: [Item] = [("button", "Assistir"), ("button", "Assistir agora")]
    #expect(await run("clica em Assistir agora", on: both).performed == [.press(2)])
    #expect(await run("clica em Assistir", on: both).performed == [.press(1)])
    #expect(await run("clica em Assistir pra mim", on: both).performed == [.press(1)])
    #expect(await run("escolhe Retirar na loja pra mim", on: [("radio", "Retirar na loja")]).performed == [.press(1)])
  }

  @Test(arguments: [
    ("marca como conferido", "Marcar como conferido"), ("Marque como conferido.", "Marcar como conferido"), ("marca isso como lido", "Marcar como lido"), ("marca ela como lida, por favor", "Marcar como lida"),
    ("adiciona ao carrinho", "Adicionar ao carrinho"), ("abre o relatório completo", "Abrir relatório completo"), ("cria um pedido novo", "Criar pedido novo"), ("responde a todos", "Responder a todos"), ("responda a todos", "Responder a todos"),
    ("imprime a etiqueta", "Imprimir etiqueta"), ("pode imprimir a etiqueta", "Imprimir etiqueta"), ("salva", "Salvar"), ("pode salvar", "Salvar"), ("salva isso aí", "Salvar"), ("continua", "Continuar"), ("avança", "Avançar"), ("volta", "Voltar"),
  ])
  func anOrderThatIsTheNameOfAButtonPressesIt(said: String, label: String) async {
    let (performed, requests, questions) = await run(Heard(said), on: [("text", label), ("button", "Outro"), ("button", label), ("button", label + " depois")])
    #expect(performed == [.press(3)])
    #expect(requests == 0)
    #expect(questions == 0)
  }

  @Test(arguments: ["envia a mensagem", "exclui o cadastro", "confirma", "envia"])
  func anOrderThatCannotBeUndoneStillAsks(said: String) async {
    let result = await run(Heard(said), on: [("button", "Enviar mensagem"), ("button", "Excluir cadastro"), ("button", "Confirmar"), ("button", "Enviar")])
    #expect(result.performed.count == 1)
    #expect(result.questions == 1)
  }

  @Test(arguments: [
    ("marca o pedido 975 como conferido", [("button", "Marcar como conferido")]), ("marca como conferido", [("button", "Marcar como conferido"), ("button", "Marcar como conferido")]), ("marca como urgente", [("checkbox", "Marcar como urgente")]),
    ("marca como conferida", [("button", "Marcar como conferido")]), ("não marca como conferido", [("button", "Marcar como conferido")]), ("marca como conferido se já foi pago", [("button", "Marcar como conferido")]),
    ("entra", [("button", "Entrar")]), ("busca", [("button", "Buscar")]), ("liga", [("button", "Ligar")]), ("vê a nota", [("button", "Ver nota")]), ("a marca do carro", [("button", "Marcar carro")]),
  ])
  private func anythingLessIsForTheModel(said: String, items: [Item]) async {
    let (performed, requests, _) = await run(Heard(said), on: items)
    #expect(performed.isEmpty)
    #expect(requests > 0)
  }

  @Test func savingUsesTheButtonOfThePageAndOtherwiseTheKey() async {
    #expect(await run("salva", on: [("button", "Salvar")]).performed == [.press(1)])
    #expect(await run("salva", on: [("button", "Cancelar")]).performed == [.key("cmd+s")])
  }

  @Test(arguments: [["Salvar", "Salvar"], ["Salvar rascunho", "Salvar cliente"], ["Salvar busca", "Voltar", "Gravar pedido"]])
  func whichOfTheSaveButtonsIsForTheModel(labels: [String]) async {
    let buttons: [Item] = labels.map { ("button", $0) }
    for (said, done) in [("salva", []), ("escreve ligar na observação e salva", [HandAction.fill(ref: labels.count + 1, text: "ligar")])] {
      let result = await run(Heard(said), on: buttons + [("field", "Observação")])
      #expect(result.performed == done && result.requests > 0, "\(said)")
    }
  }

  @Test(arguments: [
    ("salva", [("button", "Salvar cliente"), ("button", "Voltar")]), ("pode salvar", [("button", "Gravar pedido")]), ("salva isso", [("button", "Save changes"), ("button", "Cancel")]),
    ("salva", [("button", "Salvar"), ("button", "Salvar rascunho")]), ("salva", [("button", "Salvar alterações"), ("button", "Salvar como PDF")]),
  ])
  private func savingUsesTheOnlyButtonThatSaves(said: String, items: [Item]) async {
    let result = await run(Heard(said), on: items)
    #expect(result.performed == [.press(1)])
    #expect(result.requests == 0)
  }

  @Test(arguments: [[("button", "Salvar como")], [("button", "Salvar e enviar")], [("text", "Salvar cliente")], [("link", "Salvar e compartilhar")]])
  private func anyOtherWayOfSavingIsNotGuessed(items: [Item]) async {
    #expect(await run("salva", on: items).performed == [.key("cmd+s")])
  }

  @Test func savingAtTheEndOfTheSentenceUsesTheButtonToo() async {
    let page: [Item] = [("field", "Observação"), ("button", "Salvar cliente")]
    #expect(await run("escreve ligar na observação e salva", on: page).performed == [.fill(ref: 1, text: "ligar"), .press(2)])
    #expect(await run("escreve ligar na observação e salva", on: [page[0]]).performed == [.fill(ref: 1, text: "ligar"), .key("cmd+s")])
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: page.enumerated().map { ScreenElement(ref: $0 + 1, role: $1.role, label: $1.label) })])
    let engine = Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("")]]), companion: Yes(), patience: .milliseconds(5))
    _ = await engine.headStart(on: "salva e clica")?.finished()
    #expect(await hands.performed == [.press(2)])
  }

  @Test(arguments: ["volta", "Volta aí.", "pode voltar", "volta uma página", "volta para a página anterior", "página anterior"])
  func goingBackUsesTheButtonOrTheKeyOfTheBrowser(said: String) async throws {
    let page: [Item] = [("link", "Voltar ao topo"), ("button", "Pedidos")]
    #expect(await run(Heard(said), on: page + [("button", "Voltar")]).performed == [.press(3)])
    let keys = await run(Heard(said), in: "com.google.Chrome", on: page).performed
    guard case .key(let key)? = keys.first else { return #expect(keys == [.key("")]) }
    #expect(keys.count == 1)
    #expect(KeyCombo(key) != nil)
    #expect(await run(Heard(said), on: page).requests > 0)
  }

  @Test func aWholeOrderEndsTheSentenceSoonerAndSkipsTheModel() {
    let labels = ["Marcar como conferido", "Salvar", "Imprimir etiqueta", "Imprimir etiqueta grande"]
    #expect(parser.neededPause(after: "marca como conferido", labels: labels) == .milliseconds(200))
    #expect(parser.neededPause(after: "imprime a etiqueta", labels: labels) == .milliseconds(600))
    #expect(parser.neededPause(after: "marca como", labels: labels) == .milliseconds(500))
    #expect(parser.neededPause(after: "clica em Salvar pra mim", labels: labels) == .milliseconds(200))
    #expect(!parser.needsModel("marca como conferido", labels: labels))
    #expect(!parser.needsModel("clica em Salvar pra mim", labels: labels))
    #expect(parser.needsModel("marca como pago", labels: labels))
  }

  @Test func aScrollWithoutASideWaitsForIt() {
    #expect(parser.neededPause(after: "rola a página") == .milliseconds(500))
    #expect(parser.neededPause(after: "rola a página para cima") == .milliseconds(200))
    #expect(parser.neededPause(after: "desce a página") == .milliseconds(200))
  }

  @Test func aWholeRequestMayBeDoneWithoutTheModel() async {
    let result = await run("Clica em Pedidos e marca como conferido", on: [("button", "Pedidos"), ("button", "Marcar como conferido")])
    #expect(result.performed == [.press(1), .press(2)])
    #expect(result.requests == 0)
  }

  @Test(arguments: [
    ("Preenche o nome com João Souza, a cidade com Recife e clica em Continuar",
     ["Preenche o nome com João Souza", "Preenche a cidade com Recife", "clica em Continuar"]),
    ("coloca Ana Lima no nome, Recife na cidade e 3 na quantidade", ["coloca Ana Lima no nome", "coloca Recife na cidade", "coloca 3 na quantidade"]),
    ("troca a cidade para Natal e o bairro para Centro", ["troca a cidade para Natal", "troca o bairro para Centro"]),
    ("preenche o endereço com Rua das Flores, 123, a cidade com Recife", ["preenche o endereço com Rua das Flores, 123", "preenche a cidade com Recife"]),
    ("preenche o nome com Ana e o campo cidade com Recife", ["preenche o nome com Ana", "preenche o campo cidade com Recife"]),
    ("preenche o nome com João Souza a cidade com Recife o campo bairro com Centro", ["preenche o nome com João Souza", "preenche a cidade com Recife", "preenche o campo bairro com Centro"]),
  ])
  func theVerbOfTheFirstFieldGoesForTheOthers(said: String, pieces: [String]) {
    #expect(ReflexParser(installedApps: []).pieces(in: said) == pieces)
  }

  @Test(arguments: [
    "preenche o recado com volto logo, a chave com o porteiro", "coloca Ana e Bia no nome", "preenche o nome com Ana, a irmã do Pedro",
    "preenche a cidade com Rio de Janeiro e Niterói", "Preenche o nome com João Souza, a cidade com", "Preenche o nome com João Souza, a cidade",
    "preenche a observação com entregar com cuidado, a rua com defeito", "preenche o nome com João Souza a cidade com", "preenche o título com o nome da cidade", "preenche o título com fotos da cidade com neve",
  ])
  func whatOnlyLooksLikeAnotherFieldStaysTogether(said: String) {
    #expect(ReflexParser(installedApps: []).pieces(in: said) == [said])
  }

  @Test func manyFieldsInOneSentenceNeedNoModel() async {
    let result = await run("Preenche o nome com João Souza, a cidade com Recife e clica em Continuar", on: [("field", "Nome"), ("field", "Cidade"), ("button", "Continuar")])
    #expect(result.performed == [.fill(ref: 1, text: "João Souza"), .fill(ref: 2, text: "Recife"), .press(3)])
    #expect(result.requests == 0)
  }

  private static let groceries = [
    "leite", "pão", "ovos", "arroz", "feijão", "café", "açúcar", "sal", "óleo", "macarrão", "queijo", "presunto", "manteiga", "banana", "maçã", "laranja", "tomate", "alface",
    "cebola", "batata", "cenoura", "frango", "peixe", "sabão", "papel",
  ]

  @Test(arguments: ["coloca", "põe", "troca", "muda", "preenche"]) func aLongListIsReadAtOnce(verb: String) {
    let said = "\(verb) na lista " + Self.groceries.joined(separator: ", "), start = ContinuousClock.now
    #expect(parser.pieces(in: said) == [said])
    #expect(.now - start < .seconds(1))
  }

  @Test func aLongListOfPlacesIsReadAtOnce() {
    let said = "coloca " + Self.groceries.map { "\($0) na lista" }.joined(separator: ", "), start = ContinuousClock.now
    #expect(parser.pieces(in: said) == [said])
    #expect(parser.firstClosedPiece(of: Heard(said)) == nil)
    #expect(.now - start < .seconds(1))
  }
}
