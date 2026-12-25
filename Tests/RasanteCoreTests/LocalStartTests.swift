import Testing
@testable import RasanteCore

private actor Sales: Hands {
  private(set) var performed: [HandAction] = []
  private var opened: Int?
  private let brain: FakeBrain
  private let delay: Duration?
  private(set) var askedBefore: [Int] = []

  init(watching brain: FakeBrain, opensAfter delay: Duration? = .zero) {
    self.brain = brain
    self.delay = delay
  }

  func frontmostAppID() -> String { "local.loja" }
  func peek() -> Snapshot? { snapshot() }

  func snapshot() -> Snapshot {
    let page = opened.map { [ScreenElement(ref: 20, role: "text", label: "Pedido \($0)"), ScreenElement(ref: 21, role: "button", label: "Marcar como conferido"), ScreenElement(ref: 22, role: "button", label: "Voltar")] }
      ?? [ScreenElement(ref: 1, role: "button", label: "Pedido 975"), ScreenElement(ref: 2, role: "button", label: "Pedido 974"), ScreenElement(ref: 3, role: "button", label: "Enviar tudo")]
    return Snapshot(appID: "local.loja", appName: "Loja", elements: page)
  }

  func perform(_ action: HandAction) {
    performed.append(action)
    askedBefore.append(brain.requests.count)
    guard case .press(let ref, _) = action, ref < 3, let delay else { return }
    if delay == .zero { return opened = 976 - ref }
    Task {
      try? await Task.sleep(for: delay)
      opened = 976 - ref
    }
  }
}

struct LocalStartTests {
  private struct Silent: Companion { func confirm(_ question: String) async -> Bool { false } }

  private func run(_ said: Heard, _ rounds: [[PlanLine]] = [[.step(.clickRef(21)), .done("Marquei.")]], opensAfter delay: Duration? = .zero,
                   patience: Duration = .milliseconds(20)) async -> (outcome: Outcome, hands: Sales, brain: FakeBrain) {
    let brain = FakeBrain(rounds), hands = Sales(watching: brain, opensAfter: delay)
    let outcome = await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: patience).run(said)
    return (outcome, hands, brain)
  }

  @Test func whatIsPlainInALongerRequestIsDoneBeforeAsking() async {
    let (outcome, hands, brain) = await run("Abre o pedido 975 e marca ele como já conferido")
    #expect(outcome == .done("Marquei."))
    #expect(await hands.performed == [.press(1), .press(21)])
    #expect(await hands.askedBefore == [0, 1])
    #expect(brain.requests.map(\.history) == [["clicar em “Pedido 975”"]])
    #expect(brain.requests.first?.snapshot.elements.map(\.role) == ["text", "button", "button"])
    #expect(brain.requests.first?.utterance == "Abre o pedido 975 e marca ele como já conferido")
  }

  @Test func theModelOnlySeesTheScreenThatWasOpened() async {
    let (_, hands, brain) = await run("Abre o pedido 975 e marca ele como já conferido", opensAfter: .milliseconds(150), patience: .seconds(3))
    #expect(brain.requests.map { $0.snapshot.elements.first?.label } == ["Pedido 975"])
    #expect(brain.requests.first?.snapshot.elements.count == 3)
    #expect(brain.requests.first?.earlier.contains { $0.contains("Pedido 974") } == true)
    #expect(await hands.performed == [.press(1), .press(21)])
  }

  @Test func theModelIsToldWhenNothingOpened() async {
    let (_, _, brain) = await run("Abre o pedido 975 e marca ele como já conferido", [[.done("Ok.")]], opensAfter: nil)
    #expect(brain.requests.first?.history.count == 2)
    #expect(brain.requests.first?.history.last?.hasPrefix("a tela não mudou depois disso") == true)
  }

  @Test func aSecondPlainRequestWaitsForTheScreenOfTheFirst() async {
    let (outcome, hands, brain) = await run("Abre o pedido 975 e clica em Marcar como conferido", opensAfter: .milliseconds(60), patience: .seconds(3))
    #expect(outcome == .done(""))
    #expect(await hands.performed == [.press(1), .press(21)])
    #expect(brain.requests.isEmpty)
  }

  @Test func onlyWhatIsLeftSaysWhichModelIsNeeded() async {
    let here = await run("Abre o pedido 975 e marca ele como já conferido", [[.done("Ok.")]]).brain.requests.first
    let beyond = await run("Abre o pedido 975 e marca os três clientes que mais devem", [[.done("Ok.")]]).brain.requests.first
    #expect(here?.left == "marca ele como já conferido")
    #expect(here?.isBeyondTheScreen == false)
    #expect(beyond?.left == "marca os três clientes que mais devem")
    #expect(beyond?.isBeyondTheScreen == true)
  }

  @Test(arguments: ["Abre o pedido 975 e clica em Voltar antes", "Abre o pedido 975 e clica em Voltar primeiro"])
  func anOrderSaidAtTheEndIsRespected(_ said: String) async {
    let (_, hands, brain) = await run(Heard(said), [[.done("Ok.")]])
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.first?.history == [])
  }

  @Test func whatIsSaidMeanwhileStopsTheLocalSteps() async {
    let brain = FakeBrain([[.done("Ok.")]]), hands = Sales(watching: brain), followUps = FollowUps()
    followUps.add("na verdade é o 974")
    _ = await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .milliseconds(20)).run("Abre o pedido 975 e marca ele como já conferido", followUps: followUps)
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.first?.later == ["na verdade é o 974"])
  }

  @Test(arguments: ["Abre o pedido 975, não, o 974, e marca ele como já conferido", "Abre o pedido 975 e marca ele como já conferido, mas não salva", "Abre o pedido 970 e marca ele como já conferido", "Vê o pedido 975 e abre o 974"])
  func whatMayStillChangeWaitsForTheWholeSentence(_ said: String) async {
    let (_, hands, brain) = await run(Heard(said), [[.done("Ok.")]])
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.first?.history == [])
  }

  @Test func whatNeedsAYesIsNotStartedAlone() async {
    let (_, hands, brain) = await run("Clica em Enviar tudo e abre o relatório do mês passado", [[.ignore]])
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.first?.history == [])
  }

  @Test func anAnswerToAQuestionIsNotCutInPieces() async {
    var said = Heard("abre o pedido 975 e marca ele")
    said.pending = PendingQuestion(request: "Confere o pedido", question: "Qual?")
    let (_, hands, brain) = await run(said, [[.ignore]])
    #expect(await hands.performed.isEmpty)
    #expect(!brain.requests.isEmpty)
  }
}
