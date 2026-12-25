import Testing
@testable import RasanteCore

struct OpenByNameTests {
  private typealias Item = (role: String, label: String, isEnabled: Bool)
  private let parser = ReflexParser(installedApps: ["Safari", "Notes", "Contacts"])
  private let labels = ["Clientes", "Mensagens", "Elisa Prado", "Ana Lima", "Ana Lima Souza", "Relatório"]

  private actor Yes: Companion {
    private(set) var questions: [String] = []
    func confirm(_ question: String) -> Bool {
      questions.append(question)
      return true
    }
  }

  private func run(_ said: Heard, on items: [Item]) async -> (performed: [HandAction], requests: [BrainRequest], questions: [String]) {
    let screen = Snapshot(appID: "local.loja", appName: "Loja", elements: items.enumerated().map { ScreenElement(ref: $0.offset + 1, role: $0.element.role, label: $0.element.label, isEnabled: $0.element.isEnabled) })
    let hands = FakeHands([screen]), brain = FakeBrain([[.ignore]]), companion = Yes()
    _ = await Engine(parser: parser, hands: hands, brain: brain, companion: companion, patience: .milliseconds(10)).run(said)
    return (await hands.performed, brain.requests, await companion.questions)
  }

  @Test(arguments: [
    "abre a Elisa Prado", "Abre Elisa Prado.", "abra o link Elisa Prado", "vai para Elisa Prado", "entra na Elisa Prado", "vai no botão Elisa Prado, por favor", "volta para a Elisa Prado", "muda para Elisa Prado",
  ])
  func theOnlyItemWithThatNameIsOpenedWithoutTheModel(_ said: String) async {
    let (performed, requests, _) = await run(Heard(said), on: [("button", "Clientes", true), ("link", "Elisa Prado", true), ("text", "Elisa Prado", true)])
    #expect(performed == [.press(2)])
    #expect(requests.isEmpty)
  }

  @Test func theNameMayBeginWithAnArticleOrANoun() async {
    #expect(await run("abre a casa", on: [("button", "A Casa", true)]).performed == [.press(1)])
    #expect(await run("abre o menu principal", on: [("button", "Menu principal", true), ("button", "Principal", true)]).performed == [.press(1)])
    #expect(await run("abre a segunda via", on: [("button", "Segunda via", true)]).performed == [.press(1)])
  }

  @Test(arguments: [
    [("button", "Elisa Prado", true), ("link", "Elisa Prado", true)], [("button", "Elisa Prado Lima", true)], [("text", "Elisa Prado", true)], [("button", "Elisa Prado", false)],
    [("checkbox", "Elisa Prado", true)], [("field", "Elisa Prado", true)], [("button", "Clientes", true)],
  ])
  private func anythingElseIsForTheModel(_ items: [Item]) async {
    let (performed, requests, _) = await run("abre a Elisa Prado", on: items)
    #expect(performed.isEmpty)
    #expect(!requests.isEmpty)
  }

  @Test(arguments: ["abre o primeiro", "abre a segunda", "abre esse", "não abre a Elisa Prado", "abre a Elisa Prado, não, a Ana", "abre a conversa com a Elisa Prado", "vê a Elisa Prado"])
  func whatIsNotJustANameIsForTheModel(_ said: String) async {
    let (performed, requests, _) = await run(Heard(said), on: [("button", "Elisa Prado", true), ("button", "Primeiro", true), ("button", "Segunda", true), ("button", "Esse", true)])
    #expect(performed.isEmpty)
    #expect(!requests.isEmpty)
  }

  @Test func theScreenIsNotReadTwiceWhenTheNameIsNotThere() async {
    let screen = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "button", label: "Clientes")]), brain = FakeBrain([[.ignore]])
    _ = await Engine(parser: parser, hands: FakeHands([screen], renumbers: true), brain: brain, companion: Yes(), patience: .milliseconds(10)).run("abre a Elisa Prado")
    #expect(brain.requests.map { $0.snapshot.elements.map(\.ref) } == [[101]])
  }

  @Test func theTwoReadingsMustNotPointToDifferentItems() async {
    let items: [Item] = [("button", "Ana", true), ("button", "Eva", true)]
    let one = Heard(sentence: Reading("abre a Ana", confidence: 0.9), dictation: Reading("abre a Hana", confidence: 0.9))
    let two = Heard(sentence: Reading("abre a Ana", confidence: 0.9), dictation: Reading("abre a Eva", confidence: 0.9))
    #expect(await run(one, on: items).performed == [.press(1)])
    #expect(await run(two, on: items).performed == [])
  }

  @Test func whatCannotBeUndoneStillAsks() async {
    let (performed, _, questions) = await run("abre Finalizar compra", on: [("button", "Finalizar compra", true)])
    #expect(performed == [.press(1)])
    #expect(questions.count == 1)
  }

  @Test func anAppWithThatNameWins() async {
    let items: [Item] = [("button", "Safari", true), ("button", "Notes", true)]
    #expect(await run("abre o Safari", on: items).performed == [.openApp("Safari")])
    let heard = Heard(sentence: Reading("abre a snotas", confidence: 0.9), dictation: Reading("abre as Notes", confidence: 0.9))
    #expect(await run(heard, on: items).performed == [.openApp("Notes")])
  }

  @Test func onlyTheWholeNameOnTheScreenSkipsTheModel() {
    #expect(!parser.needsModel("abre a Elisa Prado", labels: labels))
    #expect(!parser.needsModel("abre a Ana Lima", labels: labels))
    #expect(parser.needsModel("abre a Elisa", labels: labels))
    #expect(parser.needsModel("abre a conversa com a Ana", labels: labels))
    #expect(parser.needsModel("abre a Elisa Prado", labels: labels + ["Elisa Prado"]))
    #expect(parser.needsModel("abre a Elisa Prado"))
  }

  @Test func aNameThatIsCompleteEndsTheSentenceSooner() {
    #expect(parser.neededPause(after: "abre a Elisa Prado", labels: labels) == .milliseconds(200))
    #expect(parser.neededPause(after: "abre a Ana Lima", labels: labels) == .milliseconds(600))
    #expect(parser.neededPause(after: "abre a conversa com a Ana", labels: labels) == .milliseconds(600))
    #expect(parser.neededPause(after: "abre a conversa com a", labels: labels) == .milliseconds(1000))
    #expect(parser.neededPause(after: Heard(sentence: Reading("abre a Elisa Prado", confidence: 0.9), dictation: Reading("abre a Elisa Prado e", confidence: 0.9)), labels: labels) == .milliseconds(600))
  }

  @Test func anAnswerStaysAnAnswerAndARoutineStaysPlain() {
    #expect(!parser.isDirect("abre a Elisa Prado"))
    #expect(parser.sequence(in: "abre a Elisa Prado e clica em Salvar").isEmpty)
    #expect(!Routine(name: "Conferir", commands: ["abre a Elisa Prado"]).isValid(using: parser))
  }
}
