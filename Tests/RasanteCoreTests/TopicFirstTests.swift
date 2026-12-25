import Testing
@testable import RasanteCore

struct TopicFirstTests {
  private static let labels = ["Nome", "Cidade", "Telefone", "Recado", "Quantidade", "CEP", "Assunto", "Observação"]
  private static let form = Snapshot(appID: "local.loja", appName: "Loja", elements: labels.enumerated().map { ScreenElement(ref: $0.offset + 1, role: "field", label: $0.element) }
    + [ScreenElement(ref: 20, role: "button", label: "Salvar"), ScreenElement(ref: 21, role: "button", label: "Continuar")])
  private let parser = ReflexParser(installedApps: ["Safari", "Notas"])

  private static func fill(_ label: String, _ text: String) -> HandAction { .fill(ref: (labels.firstIndex(of: label) ?? -1) + 1, text: text) }

  private struct Nobody: Companion {
    func confirm(_ question: String) async -> Bool { false }
  }

  private func engine(_ hands: FakeHands, _ brain: FakeBrain) -> Engine {
    Engine(parser: parser, hands: hands, brain: brain, companion: Nobody(), patience: .milliseconds(10))
  }

  private func hear(_ parts: [Heard], hasPaused: Bool = false, plan: [PlanLine] = [.done("Ok.")]) async -> (performed: [HandAction], requests: [BrainRequest]) {
    let hands = FakeHands([Self.form]), brain = FakeBrain([plan]), engine = engine(hands, brain)
    var start: Engine.HeadStart?
    for part in parts {
      start = engine.headStart(on: part, continuing: start, hasPaused: hasPaused)
      await start?.finished()
    }
    _ = await engine.run(parts[parts.count - 1], after: start)
    return (await hands.performed, brain.requests)
  }

  // MARK: - O assunto fica com o pedido

  @Test(arguments: [
    "O botão Continuar, clica nele", "O botão continuar Clica nele.", "Botão continuar clica nele", "Esse link azul aí, abre", "Aquela aba do banco, vai nela", "No campo cidade escreve Belo Horizonte",
    "No nome, coloca Carla Mendes", "O telefone dele tá errado, coloca 11 98765 4321", "O nome da cliente é Rita Alves, preenche aí", "A quantidade aumenta pra três", "Essa ficha aí, abre pra mim",
    "Título do artigo, cola na referência", "Carlos Pereira, vinte e dois anos, Recife, preenche a próxima linha", "Embrulho pra presente, marca isso", "O nome da mãe vai no campo de baixo, passa pra lá",
    "Pro chefe escreve hoje não consigo entrar", "Aquela conta de luz, abre ela", "Na nossa busca digita tênis",
  ])
  func whatComesBeforeTheOrderStaysWithIt(said: String) {
    #expect(parser.pieces(in: said) == [said])
  }

  @Test(arguments: [
    ("Na cidade, bota Curitiba e clica em Salvar", ["Na cidade, bota Curitiba", "clica em Salvar"]),
    ("Essa foto da praia, coloca ela como papel de parede e fecha a galeria", ["Essa foto da praia, coloca ela como papel de parede", "fecha a galeria"]),
    ("Esse valor aí, coloca no campo de baixo, salva e fecha a aba", ["Esse valor aí, coloca no campo de baixo", "salva", "fecha a aba"]),
    ("A calculadora, abre ela também e clica no dois", ["A calculadora, abre ela", "clica no dois"]),
    ("No campo de busca digita músicas para relaxar e dá enter", ["No campo de busca digita músicas para relaxar", "dá enter"]),
    ("No recado escreve oi e clica em Salvar", ["No recado escreve oi e clica em Salvar"]), ("No CEP você coloca 30140 071 e clica em buscar", ["No CEP você coloca 30140 071", "clica em buscar"]),
  ])
  func whatComesAfterTheOrderIsStillCut(said: String, pieces: [String]) {
    #expect(parser.pieces(in: said) == pieces)
  }

  @Test(arguments: [
    ("Duplica esse slide, muda o título pra Resultados", 2), ("Arquiva essas três conversas e marca o resto como lido", 2), ("Pega o nome desse cliente e pesquisa no Google", 2), ("Atualiza a página e clica em Salvar", 2),
    ("Entra no Spotify, procura Gilberto Gil e toca a primeira", 3), ("Pode abrir o Safari e clica em Salvar", 2), ("Clicar em Salvar e abre o menu", 2),
    ("Minimiza essa janela e abre o Safari", 2), ("Pausa o vídeo e volta dez segundos", 2), ("Recorta isso e cola lá embaixo", 2), ("Me mostra o relatório e clica em Salvar", 2), ("Por favor abre as notas e clica em Salvar", 2),
    ("Quanto a Ana deve? Abre a conta dela", 2),
  ])
  func aKnownOrderIsStillCutFromTheNext(said: String, count: Int) {
    #expect(parser.pieces(in: said).count == count)
  }

  @Test(arguments: [
    ["O botão continuar", "O botão continuar clica", "O botão continuar clica nele"], ["Botão continuar", "Botão continuar clica nele"], ["O continuar. Clica", "O continuar. Clica nele."],
  ])
  func theThingIsNotTouchedBeforeTheOrderIsHeard(parts: [String]) async {
    for hasPaused in [false, true] {
      let result = await hear(parts.map { Heard($0) }, hasPaused: hasPaused, plan: [.step(.clickRef(21)), .done("Cliquei em Continuar.")])
      #expect(result.performed == [.press(21)])
      #expect(Set(result.requests.map(\.utterance)) == [parts[parts.count - 1]])
    }
  }

  // MARK: - O lugar dito antes

  @Test(arguments: [
    ("No campo cidade escreve Belo Horizonte", "Cidade", "Belo Horizonte"), ("No campo cidade, escreve Belo Horizonte", "Cidade", "Belo Horizonte"), ("Na cidade bota Recife", "Cidade", "Recife"),
    ("No nome, coloca Carla Mendes", "Nome", "Carla Mendes"), ("No nome. Coloca a Carla Mendes.", "Nome", "Carla Mendes"), ("No campo o nome. Coloca Paulo Reis.", "Nome", "Paulo Reis"), ("na quantidade bota 5", "Quantidade", "5"),
    ("no campo quantidade digita 15", "Quantidade", "15"), ("Nesse campo de CEP, escreve 01310-100", "CEP", "01310-100"), ("No campo do assunto coloca Relatório mensal", "Assunto", "Relatório mensal"),
    ("No assunto, põe Relatório de março, por favor", "Assunto", "Relatório de março"), ("aí na cidade bota Recife", "Cidade", "Recife"), ("e na cidade bota Recife", "Cidade", "Recife"), ("no campo observação coloca cliente novo", "Observação", "cliente novo"),
    ("na cidade coloca também Recife", "Cidade", "Recife"), ("No telefone você põe 81999990000", "Telefone", "81999990000"),
  ])
  func aFieldSaidFirstIsFilledRightAway(said: String, label: String, text: String) async {
    let result = await hear([Heard(said)])
    #expect(result.performed == [Self.fill(label, text)])
    #expect(result.requests.isEmpty)
  }

  @Test(arguments: [("coloca Relatório mensal no campo do assunto", "Assunto", "Relatório mensal"), ("coloca Ana no campo o nome", "Nome", "Ana"), ("preenche o campo de CEP com 01310-100", "CEP", "01310-100")])
  func theSameFieldSaidAtTheEnd(said: String, label: String, text: String) async {
    let result = await hear([Heard(said)])
    #expect(result.performed == [Self.fill(label, text)])
    #expect(result.requests.isEmpty)
  }

  @Test(arguments: [
    "No campo nome coloca o meu", "No nome coloca o nome dela", "No CEP põe o da Ana", "No nome coloca Ana no final", "Na cidade escreve o mesmo do anterior", "No canto de cima coloca um título", "Na célula B4 coloca 350",
    "No lugar de Santos coloca São Vicente", "Na quantidade bota cinco", "No fim da observação coloca obrigado", "No nome troca Ana por Bruna", "No e-mail coloca carla arroba loja ponto com", "No campo data coloca sexta",
    "Na cidade bota Recife no lugar de Olinda", "No nome coloca Ana e Recife na cidade", "No recado escreve que eu chego às nove",
  ])
  func aFieldSaidFirstWithAnythingElseIsForTheModel(said: String) async {
    let result = await hear([Heard(said)])
    #expect(result.performed.isEmpty)
    #expect(!result.requests.isEmpty)
  }

  @Test func theTwoReadingsHaveToAgreeOnTheFieldAndTheValue() {
    func heard(_ sentence: String, _ dictation: String) -> [Step] { parser.commands(in: Heard(sentence: Reading(sentence, confidence: 0.9), dictation: Reading(dictation, confidence: 0.9))) }
    #expect(heard("Na cidade. Bota a Curitiba", "Na cidade bota Curitiba") == [.fillField(name: "cidade", text: "Curitiba", replaces: false)])
    #expect(heard("No nome. Coloca a Carla Mendes.", "Meu nome coloca Carla Mendes").isEmpty)
    #expect(heard("Na cidade bota Curitiba", "Na cidade bota Coritiba").isEmpty)
  }

  // MARK: - O lugar no meio

  @Test(arguments: [
    ("Coloca Ana no nome e na cidade bota Recife", ["Coloca Ana no nome", "na cidade bota Recife"]), ("Coloca Ana no nome, na cidade bota Recife", ["Coloca Ana no nome", "na cidade bota Recife"]),
    ("coloca Ana no nome na cidade coloca Recife", ["coloca Ana no nome", "na cidade coloca Recife"]), ("No nome coloca Ana e na cidade coloca Recife", ["No nome coloca Ana", "na cidade coloca Recife"]),
    ("clica em Salvar e no recado escreve entregue", ["clica em Salvar", "no recado escreve entregue"]),
    ("clica em Salvar, no recado escreve entregue", ["clica em Salvar", "no recado escreve entregue"]), ("abre o pedido da Ana e na observação põe entregue", ["abre o pedido da Ana", "na observação põe entregue"]),
    ("coloca Ana no nome e depois na cidade bota Recife e clica em Salvar", ["coloca Ana no nome", "na cidade bota Recife", "clica em Salvar"]),
  ])
  func aPlaceBeforeTheNextOrderBelongsToIt(said: String, pieces: [String]) {
    #expect(parser.pieces(in: said) == pieces)
  }

  @Test(arguments: [
    ("coloca Ana na cidade coloca Recife", ["coloca Ana na cidade", "coloca Recife"]), ("coloca Ana no nome e no recado, coloca Recife na cidade", ["coloca Ana no nome e no recado", "coloca Recife na cidade"]),
    ("seleciona o primeiro e o segundo, clica em excluir", ["seleciona o primeiro e o segundo", "clica em excluir"]), ("coloca Ana no nome e clica em Salvar", ["coloca Ana no nome", "clica em Salvar"]),
    ("clica no menu e no botão de baixo clica também", ["clica no menu e no botão de baixo", "clica"]),
  ])
  func aPlaceOfTheOrderBeforeStaysWithIt(said: String, pieces: [String]) {
    #expect(parser.pieces(in: said) == pieces)
  }

  @Test func bothFieldsAreFilledWithoutTheModel() async {
    let result = await hear(["Coloca Ana no nome e na cidade", "Coloca Ana no nome e na cidade bota", "Coloca Ana no nome e na cidade bota Recife"])
    #expect(result.performed == [Self.fill("Nome", "Ana"), Self.fill("Cidade", "Recife")])
    #expect(result.requests.isEmpty)
  }

  // MARK: - A pausa

  @Test(arguments: ["No campo nome", "na cidade", "No recado,", "e no campo de busca", "Nesse campo de CEP", "Na parte do endereço"])
  func aPlaceAloneWaitsForTheOrder(said: String) {
    #expect(parser.neededPause(after: Heard(said), labels: Self.labels, pace: .quick) == .milliseconds(1000))
    #expect(parser.neededPause(after: Heard(said), labels: Self.labels, pace: .quick, moment: .asking) == .milliseconds(600))
  }

  @Test func aPlaceAloneIsNotWorthAQuestion() {
    let engine = engine(FakeHands([Self.form]), FakeBrain([[.done("Ok.")]]))
    #expect(engine.anticipate("No campo telefone do cliente", labels: Self.labels) == nil)
    #expect(engine.anticipate("O telefone do cliente", labels: Self.labels) != nil)
  }

  @Test(arguments: ["O de baixo", "Esse link azul", "O nome dela é Fernanda Oliveira", "Recife", "no Safari abre uma aba nova"])
  func whatMayBeWholeDoesNotWaitMore(said: String) {
    #expect(parser.neededPause(after: Heard(said), labels: Self.labels, pace: .quick).map { $0 <= .milliseconds(600) } ?? true)
  }

  @Test func aFieldSaidFirstEndsLikeAnyValue() {
    #expect(parser.neededPause(after: "No campo cidade escreve Belo Horizonte", labels: Self.labels) == .milliseconds(500))
  }

  // MARK: - Pedido ou conversa

  private static let page = Snapshot(appID: "local.loja", appName: "Loja", elements: ["Relatório", "Mensagens", "Resposta", "Salvar"].enumerated().map { ScreenElement(ref: $0.offset + 1, role: "link", label: $0.element) })
  private static let click = PlanLine.step(.clickRef(1))

  private func request(_ said: String, failures: Int = 0, screens: Int = 0, history: [String] = []) -> BrainRequest {
    BrainRequest(utterance: said, snapshot: Self.page, history: history, failures: failures, screens: screens)
  }

  @Test(arguments: [
    "O botão continuar clica nele", "A quantidade aumenta para três", "Esse relatório abre ele", "A opção retirar na loja marca ela", "A ficha da Ana abre para mim", "Esse pedido aí marca como urgente", "Essa aba do banco fecha",
    "O telefone dela copia", "O nome da cliente é Rita Alves preenche aí", "O título muda para relatório de vendas", "essas fotos manda tudo pra Viagem Bahia", "a margem tá muito grande diminui pra 2 centímetros",
    "o nome tá errado apaga e escreve de novo", "o que tá selecionado você cola lá embaixo", "esse número que tá na tela cola na resposta", "O CEP também coloca 80020 310", "essa mensagem da Fernanda responde que sim",
    "aquele arquivo ali renomeia o título dele", "o telefone dele tá errado coloca 11 98765 4321", "guarda o que eu falei antes numa nota", "também avisa o chefe que ele falou certo", "finaliza a compra aí pra mim",
    "aquele arquivo que eu falei arrasta pra pasta Fiscal", "O protocolo copia e manda pro Rafael", "embaixo do título bota Relatório Mensal de Vendas", "Dentro de Trabalho faz mais uma pasta", "Nessa nota aqui acrescenta leite e ovos",
    "o nome da cliente é Rita Alves preenche o cadastro", "pro João Pedro digita chego às três", "dá um clique com o botão direito nessa foto", "Os lembretes atrasados passa todos pra amanhã",
  ]) func anOrderThatNamesTheThingFirstIsReadOnceByABetterModel(said: String) {
    let one = request(said)
    #expect(one.soundsLikeTalk)
    #expect(ClaudeBrain.model(for: one) == "claude-sonnet-5-5")
    #expect(!one.isForTheStrongModel(Self.click))
  }

  @Test(arguments: [
    "meu chefe fecha o relatório às seis", "a Carla abre as mensagens dela toda hora", "o gerente marca o pedido e some", "a Ana abre a porta e sai correndo", "essa ficha abre sozinha quando eu entro", "minha mãe manda mensagem toda manhã",
    "o preço aumenta todo mês", "a quantidade aumenta no fim do ano", "esse botão fecha a janela", "o relatório a Carla manda na sexta", "ela marca a consulta e depois esquece", "na reunião o Pedro abre o relatório e mostra",
    "o meu irmão coloca açúcar em tudo", "a minha chefe responde na hora", "o site abre devagar hoje", "o menino apaga a luz e dorme", "a loja fecha às dez", "ele fecha a janela toda vez que o chefe passa",
    "eu virei para ela e falei liga pro seu irmão", "você salva o telefone do encanador no seu celular", "a Juliana apaga tudo e depois fica procurando", "nossa esqueci de salvar aquele arquivo ontem", "ele tentou abrir o relatório e não conseguiu",
    "o relatório ela manda", "ela todo dia marca aqui", "o sistema salva tudo", "pro chefe ela manda tudo na sexta", "embaixo do prédio o seu João abre a loja", "o João abre a porta e entra", "a moça que me falou escreve para a revista", "a Bia apaga todos na sexta",
  ]) func talkIsStillDoubtedBeforeActing(said: String) {
    let one = request(said)
    #expect(ClaudeBrain.model(for: one) == "claude-haiku-5-5")
    #expect(one.isForTheStrongModel(Self.click))
  }

  @Test func onlyTheFirstLookAtTheRequestChanges() {
    let said = "O botão continuar clica nele"
    #expect(ClaudeBrain.model(for: request(said, failures: 1)) == "claude-opus-5-6")
    #expect(ClaudeBrain.model(for: request(said, history: ["clicar em “Continuar”"])) == "claude-haiku-5-5")
    #expect(ClaudeBrain.model(for: request("clica no botão continuar")) == "claude-haiku-5-5")
  }

  @Test func whoActsOnItIsNotAskedTwice() async {
    let hands = FakeHands([Self.page]), brain = FakeBrain([[Self.click, .done("Abri.")]])
    _ = await engine(hands, brain).run("Esse relatório abre ele")
    #expect(await hands.performed == [.press(1)] && brain.requests.map(\.failures) == [0])
  }
}
