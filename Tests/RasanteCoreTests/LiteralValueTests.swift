import Testing
@testable import RasanteCore

struct LiteralValueTests {
  private static let labels = ["Nome", "Cidade", "Telefone", "Recado", "Quantidade", "Data", "E-mail", "Busca", "CEP", "Endereço", "Título", "Status", "Total", "Linha 3", "Entrega", "Dia", "Visita"]
  private static let form = Snapshot(appID: "local.loja", appName: "Loja", elements: labels.enumerated().map { ScreenElement(ref: $0.offset + 1, role: "field", label: $0.element) }
    + [ScreenElement(ref: 20, role: "button", label: "Salvar")])
  private let parser = ReflexParser(installedApps: ["Safari", "Notas"])

  private static func fill(_ label: String, _ text: String) -> HandAction { .fill(ref: (labels.firstIndex(of: label) ?? -1) + 1, text: text) }

  private func engine(_ hands: FakeHands, _ brain: FakeBrain) -> Engine {
    Engine(parser: parser, hands: hands, brain: brain, companion: Nobody(), patience: .milliseconds(10))
  }

  private struct Nobody: Companion {
    func confirm(_ question: String) async -> Bool { false }
  }

  private func run(_ said: Heard, withPause: Bool = false) async -> (performed: [HandAction], requests: Int) {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), engine = engine(hands, brain)
    _ = await engine.run(said, after: withPause ? engine.headStart(on: said, hasPaused: true) : nil)
    return (await hands.performed, brain.requests.count)
  }

  private func expectOnlyTheModel(_ said: Heard, sourceLocation: SourceLocation = #_sourceLocation) async {
    for withPause in [false, true] {
      let result = await run(said, withPause: withPause)
      #expect(result.performed.isEmpty, sourceLocation: sourceLocation)
      #expect(result.requests > 0, sourceLocation: sourceLocation)
    }
  }

  @Test(arguments: [
    ("coloca também Recife na cidade", "Cidade", "Recife"), ("coloca só Ana no nome", "Nome", "Ana"), ("coloca apenas Ana Lima no nome", "Nome", "Ana Lima"), ("coloca de novo Ana no nome", "Nome", "Ana"),
    ("coloca primeiro Ana no nome", "Nome", "Ana"), ("coloca então a Ana no nome", "Nome", "Ana"), ("coloca Ana de novo no nome", "Nome", "Ana"), ("coloca Maria da Silva também no nome", "Nome", "Maria da Silva"),
    ("coloca Recife ali na cidade", "Cidade", "Recife"), ("coloca Recife lá na cidade", "Cidade", "Recife"), ("coloca 350 ali na quantidade", "Quantidade", "350"), ("preenche a cidade com Recife também", "Cidade", "Recife"),
    ("troca a cidade para Recife de novo", "Cidade", "Recife"), ("aí muda a cidade pra Recife também", "Cidade", "Recife"), ("coloca Ana no nome de novo", "Nome", "Ana"), ("coloca Ana no nome também", "Nome", "Ana"),
    ("muda de novo a cidade para Recife", "Cidade", "Recife"), ("coloca só um 5 na quantidade", "Quantidade", "5"),
  ])
  func aRemarkAboutTheOrderIsNotTyped(said: String, label: String, text: String) async {
    let result = await run(Heard(said))
    #expect(result.performed == [Self.fill(label, text)])
    #expect(result.requests == 0)
  }

  @Test(arguments: [
    ("No recado escreve e entregue.", "No recado escreve entregue", "entregue"), ("no recado escreve enviado pelo correio", "No recado Escreve e enviado pelo correio", "enviado pelo correio"),
    ("Escreve e estou chegando no recado", "escreve estou chegando no recado", "estou chegando"), ("No recado põe entregue", "No recado põe e entregue", "entregue"),
  ])
  func anEchoOfTheVerbIsNotPartOfTheText(sentence: String, dictation: String, text: String) async {
    let result = await run(Heard(sentence: Reading(sentence, confidence: 0.95), dictation: Reading(dictation, confidence: 0.85)))
    #expect(result.performed == [Self.fill("Recado", text)])
    #expect(result.requests == 0)
  }

  @Test func anEchoIsGoneFromWhatIsLeftToo() async {
    let said = Heard(sentence: Reading("Clica em salvar e no recado escreve e entregue", confidence: 0.6), dictation: Reading("C em salvar no recado escreve entregue", confidence: 0.5))
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), engine = engine(hands, brain)
    _ = await engine.run(said, after: engine.headStart(on: "Clica em salvar e no recado escreve"))
    #expect(await hands.performed.first == .press(20))
    #expect(!brain.requests.flatMap { [$0.utterance, $0.otherReading, $0.left, $0.otherLeft] }.compactMap(\.self).contains { $0.contains(" e entregue") })
    #expect(brain.requests.contains { $0.left == "no recado escreve entregue" })
  }

  @Test(arguments: [
    ("No recado escreve e entregue", "No recado escreve e entregue"), ("No recado escreve e aí tudo bem", "No recado escreve aí tudo bem"), ("No recado escreve e entregue", "No recado escreve entregues"),
    ("No recado escreve e aí tudo bem", "No recado escreve a ir tudo bem"), ("Coloca Ana e Paulo no nome", "Coloca Ana Paulo no nome"),
    ("No recado coloca e eles já pagaram", "No recado coloca eles já pagaram"), ("Bota e entregue no recado", "bota entregue no recado"), ("No recado escreve e isso é tudo", "No recado escreve isso é tudo"),
  ])
  func aLinkThatMayBeInTheTextIsForTheModel(sentence: String, dictation: String) async {
    await expectOnlyTheModel(Heard(sentence: Reading(sentence, confidence: 0.95), dictation: Reading(dictation, confidence: 0.85)))
  }

  @Test(arguments: [
    "coloca também recife na cidade", "coloca pago também no status", "coloca Ana também no recado", "coloca ligar depois no recado", "coloca de novo no nome", "coloca Ana já paga no nome", "preenche a cidade com também",
  ])
  func aRemarkThatMayBePartOfTheValueIsForTheModel(said: String) async {
    await expectOnlyTheModel(Heard(said))
  }

  @Test(arguments: [
    "coloca o telefone da Ana no campo telefone", "coloca o telefone da ana no recado", "coloca meu nome no nome", "coloca meu e-mail no e-mail", "coloca o nome dela no nome", "coloca o total no recado", "coloca o dobro na quantidade",
    "coloca a metade na quantidade", "coloca metade na quantidade", "coloca o valor certo na quantidade", "coloca tudo no recado", "coloca esse endereço no endereço", "coloca aquele nome no nome", "preenche o nome com o nome da Ana",
    "preenche o nome com qualquer coisa", "preenche o nome com outra coisa", "troca o nome para o da Ana", "troca a cidade por outra", "coloca o preço no recado", "coloca o maior no recado", "coloca a senhora no nome",
    "coloca telefone da Ana no telefone", "coloca nossa cidade na cidade",
  ])
  func whatStandsForAnotherValueIsNotTyped(said: String) async {
    await expectOnlyTheModel(Heard(said))
  }

  @Test(arguments: [
    "coloca o nome Ana Lima no campo nome", "coloca a cidade Recife no campo cidade", "coloca a palavra teste no nome", "coloca o texto bom dia no recado", "coloca nome Ana Lima no nome", "coloca cliente Ana Lima no nome",
    "coloca o CEP 50030230 no CEP",
  ])
  func theNameOfTheFieldSaidTwiceIsNotPartOfTheValue(said: String) async {
    await expectOnlyTheModel(Heard(said))
  }

  @Test(arguments: [
    "coloca maiúscula no nome", "troca o nome para maiúsculas", "preenche o nome com letra maiúscula", "coloca acento no nome", "coloca aspas no nome", "coloca o cursor no nome", "coloca o foco no nome", "coloca vazio no nome",
    "coloca Recife vírgula Pernambuco na cidade", "coloca sexta na data", "coloca sexta-feira na data", "coloca ontem na data", "coloca meio dia na data",
    "coloca dia 5 na data", "coloca fim do mês na data", "coloca semana passada na data", "coloca natal na data", "coloca quando eu voltar na data", "troca a data para final de semana", "coloca sexta no prazo", "coloca sexta na visita", "coloca sexta-feira na visita", "coloca sexta na entrega", "coloca segunda no dia",
  ])
  func whatHasToBeWorkedOutFirstIsNotTyped(said: String) async {
    await expectOnlyTheModel(Heard(said))
  }

  @Test(arguments: [
    ("coloca Ana Lima no nome", "Nome", "Ana Lima"), ("coloca a Ana Lima no nome", "Nome", "Ana Lima"), ("coloca ana lima no nome", "Nome", "Ana Lima"), ("coloca maria da silva no nome", "Nome", "Maria da Silva"),
    ("coloca Rio de Janeiro na cidade", "Cidade", "Rio de Janeiro"), ("coloca o Rio de Janeiro na cidade", "Cidade", "Rio de Janeiro"), ("coloca 15 na quantidade", "Quantidade", "15"), ("coloca um 5 na quantidade", "Quantidade", "5"),
    ("coloca cliente novo no recado", "Recado", "cliente novo"), ("coloca bom dia no recado", "Recado", "bom dia"), ("coloca oi Ana no recado", "Recado", "oi Ana"), ("coloca reunião sexta no título", "Título", "reunião sexta"),
    ("troca o título para Reunião de vendas", "Título", "Reunião de vendas"), ("muda o título para Orçamento revisado", "Título", "Orçamento revisado"), ("troca o endereço para Rua das Flores, 250", "Endereço", "Rua das Flores, 250"),
    ("coloca pago no status", "Status", "pago"), ("coloca Domingos Neto no nome", "Nome", "Domingos Neto"), ("coloca por favor Ana no nome", "Nome", "Ana"), ("coloca, por favor, Ana no nome", "Nome", "Ana"),
    ("coloca lá Recife na cidade", "Cidade", "Recife"), ("coloca Ana no nome por favor", "Nome", "Ana"), ("coloca depois eu ligo no recado", "Recado", "depois eu ligo"), ("coloca eu também no recado", "Recado", "eu também"),
    ("coloca 15 na data", "Data", "15"), ("coloca ontem no recado", "Recado", "ontem"), ("coloca sexta no título", "Título", "sexta"),
    ("coloca confirmar endereço no recado", "Recado", "confirmar endereço"), ("coloca ligar para outro cliente no recado", "Recado", "ligar para outro cliente"), ("coloca liga depois do almoço no recado", "Recado", "liga depois do almoço"),
  ])
  func aPlainValueIsStillTypedRightAway(said: String, label: String, text: String) async {
    let result = await run(Heard(said))
    #expect(result.performed == [Self.fill(label, text)])
    #expect(result.requests == 0)
  }

  @Test(arguments: [
    "coloca Ana no nome e depois Recife na cidade", "coloca Ana no nome e também Recife na cidade", "coloca Ana no nome, então Recife na cidade", "coloca Ana no nome e aí Recife na cidade", "coloca Ana no nome e Recife na cidade",
    "coloca Ana no nome, depois coloca Recife na cidade", "coloca Ana no nome e depois também Recife na cidade",
  ])
  func theWordsBetweenTwoFieldsBelongToNeither(said: String) async {
    let result = await run(Heard(said))
    #expect(result.performed == [Self.fill("Nome", "Ana"), Self.fill("Cidade", "Recife")])
    #expect(result.requests == 0)
  }

  @Test(arguments: [
    ("coloca Ana no nome e depois eu ligo no recado", "Nome", "Ana"), ("coloca só a Ana no nome e depois eu ligo no recado", "Nome", "Ana"), ("coloca 15 na quantidade e depois eu ligo no recado", "Quantidade", "15"),
    ("preenche o nome com Ana e o recado com depois eu ligo", "Nome", "Ana"),
  ])
  func whatIsSaidAfterThenMayBeTheValueItself(said: String, label: String, text: String) async {
    let result = await run(Heard(said))
    #expect(result.performed == [Self.fill(label, text), Self.fill("Recado", "depois eu ligo")])
    #expect(result.requests == 0)
  }

  @Test(arguments: [
    "digita Oliveira na busca", "digita notebook 16 gigas na busca", "digita receita de pão de queijo na barra de pesquisa", "digita Receita Federal na barra de endereço e dá enter", "digita quarenta e dois na quantidade",
    "digita na busca tênis azul", "digita no campo de busca músicas para relaxar", "digita Ana Lima no nome do cliente", "digita Recife na cidade", "digita 81999990000 no telefone", "digita reunião de alinhamento com o time de vendas no título",
    "digita contato arroba lojasilva ponto com ponto br", "digita contato arroba lojasilva", "digita Ana e clica em Salvar", "digita Ana, clica em Salvar", "digita Ana e escolhe retirar na loja", "digita bom dia e envia", "digita te amo no recado",
    "digita meu nome", "digita o meu e-mail", "digita minha cidade", "digita o nome dela", "digita o telefone da Ana", "digita esse endereço", "digita isso", "digita de novo", "digita isso de novo", "digita Oliveira na busca, por favor",
    "digita aí", "digita ela no sistema, por favor", "digita isso aí", "digita ele ali", "digita aqui bom dia", "digita contato@lojasilva.com.br no e-mail", "digita centro no bairro", "digita São José dos Campos na cidade",
  ])
  func anOrderIsNotDictation(said: String) async {
    await expectOnlyTheModel(Heard(said))
  }

  @Test(arguments: [
    "bom dia no domingo", "vou passar na cidade para pegar o presente", "amanhã de manhã eu passo na empresa", "o telefone da Ana é novo", "meu nome é Ana", "isso é ótimo", "estou no caminho", "oi, tudo bem com você", "de novo não deu certo",
    "aperta enter quando terminar", "largura da tab", "a festa da firma vai ser na empresa", "nome", "42", "a reunião ficou para as nove", "bom dia, te mando no e-mail", "te ligo no celular", "eu estou na cidade", "a loja abre e fecha cedo", "clica aqui para ver", "a", "ela chegou cedo", "a bola que ela me", "e aí tudo bem",
  ])
  func dictationIsStillTypedAsItWasSaid(text: String) async {
    for withPause in [false, true] {
      let result = await run(Heard("digita " + text), withPause: withPause)
      #expect(Self.typed(in: result.performed) == text)
      #expect(result.requests == 0)
    }
  }

  private static func typed(in actions: [HandAction]) -> String? {
    let pieces = actions.compactMap { if case .type(let text) = $0 { text } else { nil } }
    return pieces.count == actions.count ? pieces.joined() : nil
  }

  @Test(arguments: ["oi, tudo bem?", "que ótimo!", "chego às nove, e você?"])
  func theMarkAtTheEndIsTypedOnlyOnce(text: String) async {
    for withPause in [false, true] {
      let result = await run(Heard("digita " + text), withPause: withPause)
      #expect(Self.typed(in: result.performed) == text)
    }
  }

  @Test(arguments: [("digita aí bom dia", "bom dia"), ("digita aí, bom dia", "bom dia"), ("digita pra mim bom dia", "bom dia"), ("digita por favor bom dia", "bom dia")])
  func aCourtesyIsNotTyped(said: String, text: String) async {
    for withPause in [false, true] {
      let result = await run(Heard(said), withPause: withPause)
      #expect(result.performed == [.type(text)])
      #expect(result.requests == 0)
    }
  }

  @Test(arguments: [("digita Ana no campo nome", "Nome", "Ana"), ("digita Recife no campo cidade", "Cidade", "Recife"), ("digite 50030230 no campo CEP", "CEP", "50030230")])
  func theFieldThatWasNamedGetsTheText(said: String, label: String, text: String) async {
    for withPause in [false, true] {
      let result = await run(Heard(said), withPause: withPause)
      #expect(result.performed == [Self.fill(label, text)])
      #expect(result.requests == 0)
    }
  }

  @Test func oneReadingThatGivesAnOrderIsEnoughToo() async {
    await expectOnlyTheModel(Heard(sentence: Reading("Digita bom dia e clico em Salvar", confidence: 0.9), dictation: Reading("Digita bom dia e clica em Salvar", confidence: 0.9)))
  }

  @Test func oneReadingThatNamesTheFieldIsEnough() async {
    let said = Heard(sentence: Reading("Digita Oliveira na busca", confidence: 0.9), dictation: Reading("Digita Oliveira na buska", confidence: 0.9))
    await expectOnlyTheModel(said)
  }

  @Test(arguments: [("bom dia, o telefone", " da Ana mudou"), ("bom dia", ", o que você quer?"), ("bom dia", " o que você quer de presente"), ("bateu", " o ponto")])
  func whatFollowsADictationThatHasBegunIsStillDictation(typed: String, rest: String) async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), engine = engine(hands, brain)
    let first = engine.headStart(on: Heard("digita " + typed), hasPaused: true)
    #expect(await engine.run(Heard("digita " + typed + rest), after: first) == .done(""))
    #expect(await hands.performed == [.type(typed), .type(rest)])
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: ["digita o que ela mandou", "digita o que eu falar", "digita aquilo que ela mandou", "digita aí o que eu falar", "digita o que você quer de presente?"])
  func whatWasSaidElsewhereIsNotTyped(said: String) async {
    await expectOnlyTheModel(Heard(said))
  }

  @Test(arguments: ["digita www ponto google ponto com", "digita google ponto com", "digita lojasilva ponto com ponto br", "digita prefeitura ponto br", "digita google ponto com, por favor"])
  func aSiteThatWasSpelledOutIsNotTyped(said: String) async {
    await expectOnlyTheModel(Heard(said))
  }

  @Test(arguments: ["www.google.com.br", "o ponto fica ali na esquina", "bateu o ponto"])
  func aSiteAlreadyWrittenIsTyped(text: String) async {
    for withPause in [false, true] {
      let result = await run(Heard("digita " + text), withPause: withPause)
      #expect(Self.typed(in: result.performed) == text)
      #expect(result.requests == 0)
    }
  }

  @Test func theSiteIsNotLeftInTheMiddleByAPause() async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), engine = engine(hands, brain)
    let first = engine.headStart(on: "digita google ponto", hasPaused: true)
    _ = await engine.run("digita google ponto com", after: first)
    #expect(await hands.performed == [.type("google")])
    #expect(brain.requests.first?.history == ["digitar “google”"])
  }

  @Test(arguments: ["digita aprovado no status", "digita 350 no total", "digita 50 na linha 3", "digita cinquenta na linha três", "digita aprovado no status, por favor", "digita 350 no total e dá enter", "digita aprovado por todos os gerentes da nossa loja de Recife no status"])
  func aFieldThatIsOnTheScreenIsNotTyped(said: String) async {
    await expectOnlyTheModel(Heard(said))
  }

  @Test(arguments: [
    ("digita Oliveira na busca, por", "digita Oliveira na busca, por favor"), ("digita aprovado no status, por", "digita aprovado no status, por favor"), ("digita aprovado no status e", "digita aprovado no status e clica em Salvar"),
    ("digita 50 na linha", "digita 50 na linha 3"),
  ])
  func aPauseAfterTheFieldDoesNotTypeIt(untilThePause: String, said: String) async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), engine = engine(hands, brain), first = engine.headStart(on: Heard(untilThePause), hasPaused: true)
    await first?.finished()
    #expect(await hands.performed.isEmpty)
    _ = await engine.run(Heard(said), after: first)
    #expect(await hands.performed.isEmpty)
    #expect(!brain.requests.isEmpty)
  }

  @Test(arguments: [
    ("digita aprovado no status", "Status do pedido"), ("digita 350 no total", "Valor total"), ("digita 350 no total e dá enter", "Valor total (R$)"), ("digita 50 na linha", "Linha 3"), ("digita aprovado no status e motivo", "Status e motivo"), ("digita 50 na linha 3", "Linha três"),
    ("digita Oliveira no nome do cliente, por favor", "Busque pelo nome do cliente ou CPF"),
  ])
  func aFieldSaidByAPartOfItsNameIsNotTyped(said: String, label: String) async {
    let screen = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "field", label: "Recado"), ScreenElement(ref: 2, role: "field", label: label)])
    for withPause in [false, true] {
      let hands = FakeHands([screen]), brain = FakeBrain([[.done("Ok.")]]), engine = engine(hands, brain)
      _ = await engine.run(Heard(said), after: withPause ? engine.headStart(on: Heard(said), hasPaused: true) : nil)
      #expect(await hands.performed.isEmpty)
      #expect(!brain.requests.isEmpty)
    }
  }

  @Test(arguments: [
    ("chego cedo no escritório", "Escritórios"), ("chego cedo no escritório da rua", "Escritório novo da rua"), ("a festa é no domingo", "Dom"), ("chego cedo no escritório", "Endereço do escritório"), ("a festa é no galpão", "Telefone do galpão"),
    ("jantar em casa", "Telefone de casa"), ("a chave fica no portão", "Recado no portão"),
  ])
  func aPlaceThatIsNotInTheNameOfAFieldIsTyped(text: String, label: String) async {
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "field", label: label)])]), brain = FakeBrain([[.done("Ok.")]])
    _ = await engine(hands, brain).run(Heard("digita " + text))
    #expect(await hands.performed == [.type(text)])
    #expect(brain.requests.isEmpty)
  }

  @Test func oneReadingThatEndsInAFieldOfTheScreenIsEnough() async {
    await expectOnlyTheModel(Heard(sentence: Reading("Digita aprovado no estatus", confidence: 0.9), dictation: Reading("Digita aprovado no status", confidence: 0.8)))
  }

  @Test func theFieldOfTheScreenComesBeforeTheKey() async {
    guard case .fill(let total, _) = Self.fill("Total", "350") else { return }
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.step(.fill(ref: total, text: "350")), .done("Ok.")]]), engine = engine(hands, brain), said = Heard("digita 350 no total e dá enter")
    #expect(await engine.run(said, after: engine.headStart(on: said)) == .done(""))
    #expect(await hands.performed == [Self.fill("Total", "350"), .key("return")])
    #expect(brain.requests.map(\.utterance) == ["digita 350 no total"])
  }

  @Test func theFieldIsLookedForOnTheScreenOfTheAppThatWasOpened() async {
    let hands = FakeHands([Snapshot(appID: "local.outro", appName: "Outro"), Self.form]), brain = FakeBrain([[.done("Ok.")]])
    _ = await engine(hands, brain).run("abre as Notas e digita aprovado no status")
    #expect(await hands.performed == [.openApp("Notas")])
    #expect(!brain.requests.isEmpty)
  }

  private actor Desk: Hands {
    private(set) var performed: [HandAction] = [], reads = 0
    private let screen: Snapshot?
    init(_ screen: Snapshot?) { self.screen = screen }
    func frontmostAppID() -> String { screen?.appID ?? "local.loja" }
    func perform(_ action: HandAction) { performed.append(action) }
    func snapshot() throws -> Snapshot {
      reads += 1
      return try screen ?? { throw SightRefused.failed }()
    }
  }

  @Test(arguments: [("bom dia, tudo bem?", false), ("em casa eu vejo", false), ("eu estou na cidade", false), ("vou passar no status", false), ("a reunião ficou para as nove", false), ("o pedido chegou no domingo", true)])
  func onlyADictationThatMayEndInAFieldReadsTheScreen(text: String, reads: Bool) async {
    for withPause in [false, true] {
      let desk = Desk(Self.form), brain = FakeBrain([[.done("Ok.")]]), engine = Engine(parser: parser, hands: desk, brain: brain, companion: Nobody(), patience: .milliseconds(10)), said = Heard("digita " + text)
      _ = await engine.run(said, after: withPause ? engine.headStart(on: said, hasPaused: true) : nil)
      #expect(Self.typed(in: await desk.performed) == text)
      #expect(await (desk.reads > 0) == reads)
      #expect(brain.requests.isEmpty)
    }
  }

  @Test func aScreenThatCannotBeReadDoesNotHoldTheDictation() async {
    let desk = Desk(nil)
    #expect(await Engine(parser: parser, hands: desk, brain: FakeBrain([[.done("Ok.")]]), companion: Nobody(), patience: .milliseconds(10)).run("digita aprovado no status") == .done(""))
    #expect(await desk.performed == [.type("aprovado no status")])
  }

  @Test(arguments: [("button", true), ("text", true), ("field", false)])
  func onlyAnEnabledFieldIsAPlaceToType(role: String, isEnabled: Bool) async {
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: role, label: "Status", isEnabled: isEnabled)])]), brain = FakeBrain([[.done("Ok.")]])
    _ = await engine(hands, brain).run("digita aprovado no status")
    #expect(await hands.performed == [.type("aprovado no status")])
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: [
    ("Digita o que eu te falei", "Digita que eu te falei"), ("Digita meu nome", "Digita bem o nome"), ("Digita Oliveira na busca e dá enter", "Digita Oliveira na buska e dá enter"),
  ])
  func bothReadingsHaveToBeOnlyText(sentence: String, dictation: String) async {
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "button", label: "Salvar")])]), brain = FakeBrain([[.done("Ok.")]])
    _ = await engine(hands, brain).run(Heard(sentence: Reading(sentence, confidence: 0.9), dictation: Reading(dictation, confidence: 0.9)))
    #expect(await hands.performed.isEmpty)
    #expect(!brain.requests.isEmpty)
  }

  @Test func theFieldNamedInOnlyOneReadingCountsBeforeAKeyToo() async {
    await expectOnlyTheModel(Heard(sentence: Reading("Digita Oliveira na busca e dá enter", confidence: 0.9), dictation: Reading("Digita Oliveira na buska e dá enter", confidence: 0.9)))
  }

  @Test(arguments: ["digita tênis e dá enter", "digita tênis e aperta enter", "digita tênis e dá um enter", "digita tênis, aperta a tecla enter", "digite tênis e depois aperta o enter.",
                    "por favor digita tênis e dá enter", "por favor, digita tênis e dá enter", "agora digita tênis e dá enter", "pode digitar tênis e dá enter"])
  func theKeyAtTheEndIsPressedAndNotTyped(said: String) async {
    let result = await run(Heard(said))
    #expect(result.performed == [.type("tênis"), .key("return")])
    #expect(result.requests == 0)
  }

  @Test(arguments: ["digita tênis azul", "digita tênis azul e", "digita tênis azul e dá", "digita tênis azul, e dá um", "digita tênis azul e dá enter"])
  func theKeySaidAfterAPauseIsPressedToo(untilThePause: String) async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), engine = engine(hands, brain)
    let first = engine.headStart(on: Heard(untilThePause), hasPaused: true)
    #expect(await engine.run("digita tênis azul e dá enter", after: first) == .done(""))
    #expect(await hands.performed == [.type("tênis azul"), .key("return")])
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: [("digita tênis e dá enter", "digita tênis e dá centro"), ("digita tênis e dá centro", "digita tênis e dá enter")])
  func theTextAndTheKeyComeFromTheSameReading(sentence: String, dictation: String) async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), engine = engine(hands, brain)
    let first = engine.headStart(on: "digita tênis", hasPaused: true)
    _ = await engine.run(Heard(sentence: Reading(sentence, confidence: 0.9), dictation: Reading(dictation, confidence: 0.8)), after: first)
    #expect(await hands.performed == [.type("tênis"), .key("return")])
  }

  @Test func theAppOpenedFirstTheTextAndTheKeyAreAllDirect() async {
    let result = await run("abre o Safari e digita tênis azul e dá enter")
    #expect(result.performed == [.openApp("Safari"), .type("tênis azul"), .key("return")])
    #expect(result.requests == 0)
  }

  @Test func theFieldAndTheKeyAreBothDirect() async {
    let result = await run("digita Ana no campo nome e dá enter")
    #expect(result.performed == [Self.fill("Nome", "Ana"), .key("return")])
    #expect(result.requests == 0)
  }

  @Test(arguments: [
    "coloca deixar no portão e avisar no recado", "coloca deixar no portão e avisar na observação", "coloca ligar no telefone e avisar no recado", "coloca passar na cidade e pegar o presente no recado",
    "coloca também ligar para a Ana no telefone e avisar no recado",
  ])
  func theEndOfANoteIsNotTheWholeNote(said: String) async {
    await expectOnlyTheModel(Heard(said))
  }

  @Test(arguments: [("Oliveira", " na busca"), ("Ana", " e clica em Salvar"), ("aprovado", " no status"), ("50", " na linha 3"), ("google", " ponto com")])
  func anOrderAfterADictationThatHasBegunIsForTheModel(typed: String, rest: String) async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), engine = engine(hands, brain)
    let first = engine.headStart(on: Heard("digita " + typed), hasPaused: true)
    _ = await engine.run(Heard("digita " + typed + rest), after: first)
    #expect(await hands.performed == [.type(typed)])
    #expect(brain.requests.first?.history == ["digitar “\(typed)”"])
  }

  @Test func aReferenceIsNotPutBackInPlaceOfWhatTheModelFound() {
    let found = "telefone da Ana para contato: 81 98888-1111"
    #expect(SaidValues(["coloca o telefone da Ana no recado"]).asSaid(found, in: "Recado") == found)
    #expect(SaidValues(["coloca pão integral e leite no recado"]).asSaid("pão integral e leite desnatado", in: "Recado") == "pão integral e leite")
  }
}
