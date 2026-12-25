import Testing
@testable import RasanteCore

private actor Witness: Companion {
  private(set) var questions: [String] = []
  func confirm(_ question: String) -> Bool { questions.append(question); return false }
}

struct EnterTests {
  private let chat = Snapshot(appID: "com.google.Chrome", appName: "Google Chrome", windowTitle: "WhatsApp - Google Chrome", elements: [
    ScreenElement(ref: 1, role: "field", label: "Digite uma mensagem", value: "chego às nove"),
  ])
  private let warning = Snapshot(appID: "com.apple.finder", appName: "Finder", elements: [
    ScreenElement(ref: 1, role: "text", label: "Tem certeza de que deseja apagar “Fotos” permanentemente?"),
    ScreenElement(ref: 2, role: "button", label: "Cancelar"), ScreenElement(ref: 3, role: "button", label: "Apagar"),
  ])
  private let search = Snapshot(appID: "com.google.Chrome", appName: "Google Chrome", windowTitle: "Loja - Google Chrome", elements: [
    ScreenElement(ref: 1, role: "field", label: "Buscar", value: "camisa"),
  ])

  private func run(_ said: Heard, on screen: Snapshot, _ plan: [PlanLine] = [.done("")]) async -> (performed: [HandAction], questions: [String], outcome: Outcome) {
    let hands = FakeHands([screen]), witness = Witness()
    let outcome = await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: FakeBrain([plan]), companion: witness, patience: .zero).run(said)
    return (await hands.performed, await witness.questions, outcome)
  }

  @Test(arguments: ["aperta enter", "dá um enter", "aperta o enter", "pressiona enter"])
  func inAChatInTheBrowserItAsks(_ said: String) async {
    let result = await run(Heard(said), on: chat)
    #expect(result.questions.count == 1)
    #expect(result.performed.isEmpty)
    #expect(result.outcome == .declined)
  }

  @Test(arguments: ["aperta enter", "dá um enter"]) func onAWarningItAsks(_ said: String) async {
    let result = await run(Heard(said), on: warning)
    #expect(result.questions == ["Posso apertar return? A tela diz: “Tem certeza de que deseja apagar “Fotos” permanentemente?”"])
    #expect(result.performed.isEmpty)
  }

  @Test func atTheStartOfALongerRequestItAsksToo() async {
    #expect(await run("Dá um enter e abre o relatório do mês passado", on: chat).performed.isEmpty)
  }

  @Test func aTextWithSeveralLinesSendsTheFirstOnes() async {
    let result = await run("digita oi\ntudo bem?", on: chat)
    #expect(result.questions.count == 1)
    #expect(result.performed.isEmpty)
  }

  @Test func inASearchItJustGoes() async {
    let result = await run("dá um enter", on: search)
    #expect(result.performed == [.key("return")])
    #expect(result.questions.isEmpty)
  }

  @Test func otherKeysDoNotReadTheScreen() async {
    let result = await run("aperta esc", on: chat)
    #expect(result.performed == [.key("esc")])
  }

  @Test func otherKeysDoNotAsk() async {
    let result = await run("aperta esc", on: chat)
    #expect(result.questions.isEmpty)
    #expect(result.performed == [.key("esc")])
  }
}
