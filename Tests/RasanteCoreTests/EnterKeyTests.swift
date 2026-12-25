import Testing
@testable import RasanteCore

struct EnterKeyTests {
  private static let form = Snapshot(appID: "local.loja", appName: "Loja", elements: ["Nome", "Cidade", "Busca"].enumerated().map { ScreenElement(ref: $0.offset + 1, role: "field", label: $0.element) } + [ScreenElement(ref: 20, role: "button", label: "Salvar")])
  private static let banks = Snapshot(appID: "local.bancos", appName: "Bancos", elements: [ScreenElement(ref: 1, role: "button", label: "Inter"), ScreenElement(ref: 2, role: "button", label: "Entrar")])
  private let parser = ReflexParser(installedApps: ["Safari", "Notas"])

  private struct Nobody: Companion {
    func confirm(_ question: String) async -> Bool { false }
  }

  private static func heard(_ sentence: String, _ dictation: String) -> Heard { Heard(sentence: Reading(sentence, confidence: 0.9), dictation: Reading(dictation, confidence: 0.8)) }

  private func run(_ said: Heard, on screen: Snapshot = form, pausingAfter typed: String? = nil) async -> (performed: [HandAction], requests: [BrainRequest]) {
    let hands = FakeHands([screen]), brain = FakeBrain([[.done("Ok.")]]), engine = Engine(parser: parser, hands: hands, brain: brain, companion: Nobody(), patience: .milliseconds(5))
    let start = typed.flatMap { engine.headStart(on: Self.heard($0, $0), hasPaused: true) }
    await start?.finished()
    _ = await engine.run(said, after: start)
    return (await hands.performed, brain.requests)
  }

  // MARK: - Depois do texto

  @Test(arguments: [
    ("Digita tênis e da Inter", "Digita tênis e daenter", "tênis"), ("Digita tênis e da Inter", "Digita tênis e da Inter", "tênis"), ("Digita tênis e daer", "Digita tênis e da Inter", "tênis"), ("Digita tênis e da", "Digita tênis e da Inter", "tênis"),
    ("Digita previsão do tempo e dá um Inter", "Digita previsão do tempo e Downinter.", "previsão do tempo"), ("Digita previsão do tempo e dá um Inter", "Digita previsão do tempo e da Winter", "previsão do tempo"),
    ("Digita jogo do Milan e dar Inter", "Digita jogo do Milan e down Inter", "jogo do Milan"), ("Digita jogo do Milan e dá um Inter", "Digita jogo do Milan e da um Inter", "jogo do Milan"), ("Digita Ana e da Inter", "Digita Ana e da Inter.", "Ana"),
    ("Digite previsão do tempo e down Inter.", "Digita previsão do tempo e dá um", "previsão do tempo"), ("Digita tênis azul e aperta a Inter.", "Digita tênis azul e aperta enter", "tênis azul"), ("Digita bom dia, da Inter.", "Digita bom dia e da enter", "bom dia"),
  ])
  func aTextFollowedByTheKeyIsTypedWithoutIt(sentence: String, dictation: String, text: String) async {
    for typed in [nil, "Digita \(text)"] {
      let result = await run(Self.heard(sentence, dictation), pausingAfter: typed)
      #expect(result.performed == [.type(text), .key("return")])
      #expect(result.requests.isEmpty)
    }
  }

  @Test(arguments: [
    ("Digita tênis dá enter", "Digita tênis e dá enter"), ("Digita tênis dá um enter", "Digita tênis e dá enter"), ("Digita a tela some quando aperta enter", "Digita a tela some quando e dá enter"), ("Digita a tela some quando a gente dá enter", "Digita a tela some quando a gente e dá enter"),
    ("No recado escreve a tela some se dá enter", "No recado escreve a tela some se e dá enter"),
  ])
  func withoutTheLinkTheKeyMayBeInTheText(said: String, other: String) async {
    for heard in [Heard(said), Self.heard(said, said)] {
      let result = await run(heard)
      #expect(result.performed.isEmpty)
      #expect(result.requests.first?.utterance == said)
      #expect(result.requests.first?.otherReading == other)
    }
  }

  @Test(arguments: ["Digita e dá enter", "Digita e dá um enter", "Digita dá enter", "Escreve e aperta enter"])
  func aKeyWithoutTheTextIsForTheModel(said: String) async {
    let result = await run(Heard(said))
    #expect(result.performed.isEmpty)
    #expect(result.requests.first?.utterance == said)
    #expect(parser.pieces(in: said) == [said])
  }

  // MARK: - Sozinha

  @Test(arguments: [("Da Inter", "Dainter"), ("Da Inter.", "Da Inter"), ("Da Inter", "Daenter"), ("Dá um rege", "Downhentery."), ("Dá um Inter", "Down"), ("Dá um inteiro aí", "Dá um enter aí"), ("Dá um inteiro", "Dá um inteiro."), ("Da Inter agora", "Dainter agora"), ("Rasante, da Inter", "Razante da Inter")])
  func theKeyAloneIsPressed(sentence: String, dictation: String) async {
    let result = await run(Self.heard(sentence, dictation))
    #expect(result.performed == [.key("return")])
    #expect(result.requests.isEmpty)
  }

  @Test func theKeyAloneIsNotTakenForNoise() {
    let heard = Heard(sentence: Reading("Da Inter", confidence: 0.57), dictation: Reading("Dainter", confidence: 0.4))
    #expect(parser.neededPause(after: heard, labels: []) != nil)
    #expect(parser.neededPause(after: Heard(sentence: Reading("Da", confidence: 0.28), dictation: Reading("Da Angel", confidence: 0.27)), labels: []) == nil)
  }

  @Test(arguments: [("Aperta Inter", "Aperta Inter"), ("Aperta Inter", "Aperta Encher."), ("Aperta a Inter", "Aperta Inter"), ("Aperta em ti", "Aperta")])
  func whatIsNotOnTheScreenIsTheKey(sentence: String, dictation: String) async {
    #expect(await run(Self.heard(sentence, dictation)).performed == [.key("return")])
  }

  @Test func whatIsOnTheScreenIsClicked() async {
    #expect(await run(Self.heard("Aperta Inter", "Aperta a Inter"), on: Self.banks).performed == [.press(1)])
    #expect(await run(Self.heard("Aperta entrar", "Aperta entrar"), on: Self.banks).performed == [.press(2)])
  }

  @Test(arguments: ["Aperta entrar", "Aperta vender", "Aperta entra", "Clica no Inter", "Abre o Inter", "Da entrada", "Da Internacional"])
  func anotherWordIsNotTheKey(said: String) async {
    #expect(await run(Self.heard(said, said)).performed.isEmpty)
  }

  // MARK: - Depois de outra ordem

  @Test(arguments: [
    ("Clica em salvar e da Inter", "Clica em salvar e dáer", [HandAction.press(20), .key("return")]), ("Clica em salvar e dar enter.", "Clica em salvar e dar enter", [.press(20), .key("return")]),
    ("Coloca Recife na cidade e da Inter.", "Coloca Recife na cidade da Inter", [.fill(ref: 2, text: "Recife"), .key("return")]),
    ("Na busca digita relatório mensal e da enter", "Na busca digita relatório mensal e da Inter", [.fill(ref: 3, text: "relatório mensal"), .key("return")]),
  ])
  func theKeyAfterAnOrderIsPressed(sentence: String, dictation: String, actions: [HandAction]) async {
    let result = await run(Self.heard(sentence, dictation))
    #expect(result.performed == actions)
    #expect(result.requests.isEmpty)
  }

  // MARK: - Quando só um ouviu "enter"

  @Test(arguments: [
    ("Pesquisa passagem para Recife e Daer.", "Pesquisa passagem para Recife e dá enter"), ("Pesquisa passagem para Recife e dá enter.", "Pesquisa passagem para Recife e Dark"),
    ("Pesquisa passagem para Recife", "Pesquisa passagem para Recife e da enter"), ("Pesquisa passagem para Recife e dá um", "Pesquisa passagem para Recife e dá um enter"),
  ])
  func theOneThatHeardTheKeyIsRight(sentence: String, dictation: String) async {
    let result = await run(Self.heard(sentence, dictation))
    #expect(words(result.requests.first?.utterance ?? "").suffix(1) == ["enter"])
    #expect(result.requests.first?.otherReading == nil)
  }

  @Test(arguments: [("Na busca digita relatório mensal e da", "Na busca digita relatório mensal e da enter"), ("Na busca digita relatório mensal e aperta enter", "Na busca digita relatório mensal e aper")])
  func aGarbledKeyDoesNotHoldTheOrder(sentence: String, dictation: String) async {
    let result = await run(Self.heard(sentence, dictation))
    #expect(result.performed == [.fill(ref: 3, text: "relatório mensal"), .key("return")])
    #expect(result.requests.isEmpty)
  }

  @Test(arguments: [
    ("Pesquisa passagem para Belém e Daer", "Pesquisa passagem para Recife e dá enter"), ("Pesquisa tênis e camisa da seleção brasileira", "Pesquisa tênis e dá enter"), ("Pesquisa tênis e daer", "Pesquisa tênis e da Inter"),
  ])
  func anotherDifferenceIsKept(sentence: String, dictation: String) {
    #expect(Self.heard(sentence, dictation).readings.count == 2)
  }

  // MARK: - Na dúvida

  @Test(arguments: [
    ("Coloca Recife na cidade da Inter", "Coloca Recife na cidade e dá enter"), ("Coloca Recife na cidade da enter", "Coloca Recife na cidade e dá enter"), ("Digita tênis azul aperta a Inter", "Digita tênis azul e dá enter"), ("Digita jogo do Milan e da Inter", "Digita jogo do Milan e dá enter"), ("Digita jogo do São Paulo e da Inter", "Digita jogo do São Paulo e dá enter"),
    ("Digita nome da Inter", "Digita nome e dá enter"), ("Digita tênis daenter", "Digita tênis e dá enter"), ("Digita tênis dainter.", "Digita tênis e dá enter."), ("Digita tênis azul e aperta a Inter", "Digita tênis azul e dá enter"), ("Digita extrato da Caixa, da Inter", "Digita extrato da Caixa, dá enter"), ("Digita cartão do nubank e da inter", "Digita cartão do nubank e dá enter"),
    ("Digita torcida do Grêmio, da Inter e do Caxias", "Digita torcida do Grêmio, dá enter e do Caxias"),
  ])
  func theModelGetsBothWaysOfReadingIt(said: String, other: String) async {
    for pausingAfter in [nil, said] {
      let result = await run(Self.heard(said, said), pausingAfter: pausingAfter)
      #expect(result.performed.isEmpty)
      #expect(result.requests.first?.utterance == said)
      #expect(result.requests.first?.otherReading == other)
    }
  }

  @Test(arguments: ["Digita camisa da Inter", "Digita fora e dentro", "Digita parte externa e da interna", "Digita preço da meia e da inteira", "Digita foto da frente e da entrada", "Digita relatório de hoje e de ontem", "Digita banco Inter", "Digita nome da Inter de Milão", "Digita Rui e Daniela", "Digita Beatriz e Dandara", "Digita Paulo e D'Andrea"])
  func whatOnlyLooksLikeTheKeyIsTyped(said: String) async {
    let result = await run(Self.heard(said, said))
    #expect(result.performed == [.type(String(said.dropFirst("Digita ".count)))])
    #expect(result.requests.isEmpty)
  }

  @Test(arguments: ["tabela do campeonato e da Inter", "jogo do Milan e da Inter"]) func whatWasWrittenWasNotMisheard(text: String) async {
    let result = await run(Heard("Digita " + text))
    #expect(result.performed == [.type(text)])
    #expect(result.requests.isEmpty)
  }
}
