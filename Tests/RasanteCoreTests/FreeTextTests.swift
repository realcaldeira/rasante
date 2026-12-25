import Testing
@testable import RasanteCore

struct FreeTextTests {
  private static let labels = ["Nome", "Cidade", "Recado", "Observação", "Busca", "Título", "Status", "Quantidade", "Linha 3"]
  private static let form = Snapshot(appID: "local.loja", appName: "Loja", elements: labels.enumerated().map { ScreenElement(ref: $0.offset + 1, role: "field", label: $0.element) }
    + [ScreenElement(ref: 20, role: "button", label: "Salvar"), ScreenElement(ref: 21, role: "button", label: "Consulta"), ScreenElement(ref: 22, role: "button", label: "Voltar")]
    + ["Ida e volta", "Código copia e cola", "Corta e cola", "Liga e desliga"].enumerated().map { ScreenElement(ref: $0.offset + 23, role: "radio", label: $0.element) })
  private let parser = ReflexParser(installedApps: ["Safari", "Notas"])

  private static func fill(_ label: String, _ text: String) -> HandAction { .fill(ref: (labels.firstIndex(of: label) ?? -1) + 1, text: text) }

  private struct Nobody: Companion {
    func confirm(_ question: String) async -> Bool { false }
  }

  private static func start(of heard: Heard, _ count: Int, behind: Int) -> Heard {
    func cut(_ reading: Reading, _ count: Int) -> Reading { Reading(reading.text.split(separator: " ").prefix(max(count, 0)).joined(separator: " "), confidence: reading.confidence) }
    return Heard(sentence: cut(heard.sentence, count), dictation: cut(heard.dictation, count - behind))
  }

  private static func theEnd(of text: String) -> Int { (text.split(separator: " ").firstIndex { $0 == "e" || $0.hasSuffix(",") } ?? 1) + 1 }

  private func hear(_ said: Heard, pausingFrom first: Int? = nil, behind: Int = 0) async -> (performed: [HandAction], requests: [BrainRequest]) {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), engine = Engine(parser: parser, hands: hands, brain: brain, companion: Nobody(), patience: .milliseconds(5))
    let length = [said.sentence, said.dictation].map { $0.text.split(separator: " ").count }.max() ?? 0
    var start: Engine.HeadStart?
    for count in (first ?? Self.theEnd(of: said.sentence.text))...length {
      start = engine.headStart(on: Self.start(of: said, count, behind: behind), continuing: start, hasPaused: true)
      await start?.finished()
    }
    _ = await engine.run(said, after: start)
    return (await hands.performed, brain.requests)
  }

  private func expectOnlyTheModel(_ said: Heard, pausingFrom first: Int? = nil, behind: Int = 0, sourceLocation: SourceLocation = #_sourceLocation) async {
    let result = await hear(said, pausingFrom: first, behind: behind)
    #expect(result.performed.isEmpty, sourceLocation: sourceLocation)
    #expect(Set(result.requests.map(\.utterance)) == [said.readings.first?.text ?? ""], sourceLocation: sourceLocation)
  }

  @Test(arguments: [
    "Na busca digita tinta e cola", "preenche a busca com tinta e cola", "troca o título para corta e cola", "No título coloca ida e volta", "muda o título para liga e desliga",
    "No recado escreve cliente vai ligar e marca a consulta", "preenche o recado com cliente vai ligar e marca a consulta", "Na observação coloca pediu desconto e manda amanhã", "Na observação coloca pediu desconto, manda amanhã",
    "preenche o recado com deixa no portão e toca a campainha", "No recado escreve chego tarde e me avisa", "No recado escreve chego tarde e depois me liga", "No recado escreve fechado hoje e volta amanhã",
    "No recado coloca fechado hoje e volta amanhã", "preenche o recado com fechado hoje e depois me liga", "No recado coloca entra no site e clica em Consulta", "No recado coloca cliente vem amanhã e escolhe a consulta",
    "No recado coloca chega no portão e aperta a campainha", "No recado coloca deixar na portaria e na sexta coloca o lixo", "No título coloca corre e salva vidas", "No recado coloca chega cedo e abre as notas fiscais", "No status coloca pago e manda",
    "No campo de observação do pedido novo coloca cliente vai ligar e marca a consulta", "preenche o nome da empresa com Corta e Cola", "No recado coloca cliente ligou e muda a consulta para sexta", "No recado coloca rua estreita e desce",
  ])
  func aTextThatGoesOnIsForTheModel(said: String) async {
    await expectOnlyTheModel(Heard(said))
  }

  @Test(arguments: [
    "coloca no recado cliente vai ligar e marca a consulta", "bota no recado cliente vai ligar amanhã", "coloca na observação pediu desconto e manda amanhã", "coloca no título ida e volta", "bota no campo recado cliente vai ligar e volta amanhã",
    "coloca o cliente pediu desconto e manda amanhã na observação", "coloca cliente novo vai ligar e marca a consulta no recado", "bota passagem ida e volta no título", "adiciona no recado cliente vai ligar e marca a consulta",
    "acrescenta na observação pediu desconto e manda amanhã", "inclui no título ida e volta", "adiciona uma tarefa liga para a Ana e marca a consulta", "preenche o recado cliente vai ligar e marca a consulta", "deixa um recado cliente vai ligar e marca a consulta",
    "renomeia a pasta para corta e cola", "altera o título para corta e cola", "altera o título para fechado hoje e volta amanhã", "preenche a legenda com fechado hoje e volta amanhã", "substitui o título por corta e cola", "busca por passagem ida e volta", "pesquisa passagem ida e volta para Recife", "busca por tinta e cola", "procura por tinta e cola na Amazon", "No Google pesquisa tinta e cola",
  ])
  func norIsItCutForTheModel(said: String) async {
    await expectOnlyTheModel(Heard(said), pausingFrom: 2)
  }

  @Test(arguments: [
    ("coloca no recado oi e clica em Salvar", ["coloca no recado oi", "clica em Salvar"]), ("coloca cliente novo no recado e clica em Salvar", ["coloca cliente novo no recado", "clica em Salvar"]),
    ("coloca dois desse no carrinho e finaliza, volta para a loja", ["coloca dois desse no carrinho e finaliza", "volta para a loja"]), ("coloca 2 e marca a caixa", ["coloca 2", "marca a caixa"]), ("adiciona leite e ovos na lista e volta", ["adiciona leite e ovos na lista", "volta"]),
    ("coloca o volume no máximo e volta", ["coloca o volume no máximo", "volta"]), ("procura boleto e abre o mais recente", ["procura boleto", "abre o mais recente"]), ("pesquisa tênis azul e clica no primeiro", ["pesquisa tênis azul", "clica no primeiro"]),
    ("busca Gilberto Gil e toca a primeira", ["busca Gilberto Gil", "toca a primeira"]), ("seleciona tudo, copia e cola no recado", ["seleciona tudo", "copia", "cola no recado"]),
    ("clica na busca e cola", ["clica na busca", "cola"]), ("clica no botão pesquisa e volta", ["clica no botão pesquisa", "volta"]),
    ("coloca o título em negrito e volta", ["coloca o título em negrito", "volta"]), ("deixa o volume no máximo e volta", ["deixa o volume no máximo", "volta"]),
  ])
  func otherOrdersAreCutAsBefore(said: String, pieces: [String]) {
    #expect(parser.pieces(in: said) == pieces)
  }

  @Test(arguments: [("clica em ida e volta", 23), ("marca a opção ida e volta", 23), ("escolhe código copia e cola", 24), ("clica na opção código copia e cola", 24), ("clica em corta e cola", 25), ("clica em liga e desliga", 26)])
  func aNameOfTwoVerbsIsOneThing(said: String, ref: Int) async {
    let result = await hear(Heard(said), pausingFrom: 2)
    #expect(result.performed == [.press(ref)])
    #expect(result.requests.isEmpty)
  }

  @Test(arguments: [
    ("No recado escreve oi, clica em Salvar", [fill("Recado", "oi"), .press(20)]), ("No recado escreve oi e no nome coloca Ana", [fill("Recado", "oi"), fill("Nome", "Ana")]),
    ("No recado coloca oi e clica em Salvar", [fill("Recado", "oi"), .press(20)]), ("No recado coloca oi, no nome coloca Ana e clica em Salvar", [fill("Recado", "oi"), fill("Nome", "Ana"), .press(20)]),
    ("No recado coloca oi e coloca Ana no nome", [fill("Recado", "oi"), fill("Nome", "Ana")]), ("No recado coloca oi e troca a cidade para Recife", [fill("Recado", "oi"), fill("Cidade", "Recife")]),
    ("preenche o recado com oi e preenche o nome com Ana", [fill("Recado", "oi"), fill("Nome", "Ana")]), ("preenche o recado com oi e o nome com Ana", [fill("Recado", "oi"), fill("Nome", "Ana")]),
    ("No título coloca Relatório mensal e salva", [fill("Título", "Relatório mensal"), .press(20)]), ("preenche o recado com cliente vai ligar e clica em Salvar", [fill("Recado", "cliente vai ligar"), .press(20)]),
    ("Na busca digita tênis azul e aperta enter", [fill("Busca", "tênis azul"), .key("return")]), ("preenche a busca com tênis e dá enter", [fill("Busca", "tênis"), .key("return")]),
    ("No recado coloca oi e abre o Safari", [fill("Recado", "oi"), .openApp("Safari")]), ("Na busca coloca tênis e desce a página", [fill("Busca", "tênis"), .scroll(.down)]),
    ("No título coloca Vendas e na linha 3 coloca pago", [fill("Título", "Vendas"), fill("Linha 3", "pago")]), ("No título coloca Vendas e no status coloca 30", [fill("Título", "Vendas"), fill("Status", "30")]), ("No status coloca 5 e volta", [fill("Status", "5"), .press(22)]),
    ("No recado, coloca oi e no nome, coloca Ana", [fill("Recado", "oi"), fill("Nome", "Ana")]),
  ] as [(String, [HandAction])])
  func aClearOrderStillEndsTheText(said: String, actions: [HandAction]) async {
    let result = await hear(Heard(said))
    #expect(result.performed == actions)
    #expect(result.requests.isEmpty)
  }

  @Test func anAppOpenedForSomethingEndsTheTextToo() async {
    let result = await hear(Heard("No recado coloca oi e abre o Safari procura gatos"))
    #expect(result.performed == [Self.fill("Recado", "oi"), .openApp("Safari")])
    #expect(result.requests.first?.left == "procura gatos")
  }

  @Test(arguments: [("No nome coloca Ana e volta", fill("Nome", "Ana")), ("Na quantidade coloca 5 e volta", fill("Quantidade", "5")), ("troca a cidade para Recife e volta", fill("Cidade", "Recife"))])
  func aValueThatIsNotAFreeTextEndsWithAnyOrder(said: String, first: HandAction) async {
    #expect(await hear(Heard(said)).performed == [first, .press(22)])
  }

  @Test(arguments: [
    ("No recado coloca oi e marca a consulta", "No recado coloca oi e clica na consulta"), ("No recado coloca oi e clica na consulta", "No recado coloca oi e marca a consulta"),
    ("preenche a busca com tinta e cola", "preenche a busca com tinta e clica em cola"), ("preenche o recado com chego tarde e clica em Salvar", "preenche o recado com chego tarde e salvo"),
    ("coloca cliente vai ligar e marca a consulta no recado", "coloca cliente vai ligar e clica na consulta no recado"),
  ])
  func theTwoReadingsHaveToAgreeThatTheTextEnded(sentence: String, dictation: String) async {
    let said = Heard(sentence: Reading(sentence, confidence: 0.9), dictation: Reading(dictation, confidence: 0.9))
    for behind in [0, 3] { await expectOnlyTheModel(said, behind: behind) }
  }

  @Test(arguments: ["digita aprovado no status e me avisa", "digita aprovado no status, e depois me liga", "digita chego cedo em observação"])
  func aPlaceOfTheScreenIsWaitedForFromItsFirstWord(said: String) async {
    await expectOnlyTheModel(Heard(said), pausingFrom: said.split(separator: " ").firstIndex { ["no", "em"].contains($0) }! + 1)
  }

  @Test(arguments: ["cheguei no domingo e vou sair", "a reunião ficou na sala dois e começa às nove", "pão na chapa e café"])
  func aPlaceThatIsNotOnTheScreenIsStillDictation(text: String) async {
    let result = await hear(Heard("digita " + text), pausingFrom: 2)
    #expect(result.performed.map { if case .type(let text) = $0 { text } else { "?" } }.joined() == text)
    #expect(result.requests.isEmpty)
  }
}
