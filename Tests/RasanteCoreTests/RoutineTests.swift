import Synchronization
import Testing
@testable import RasanteCore

private actor Answers: Companion {
  private(set) var questions: [String] = []
  private var answers: [Bool]
  private let whenAsked: @Sendable () async -> Void

  init(_ answers: [Bool] = [], whenAsked: @escaping @Sendable () async -> Void = {}) { (self.answers, self.whenAsked) = (answers, whenAsked) }

  func confirm(_ question: String) async -> Bool {
    questions.append(question)
    await whenAsked()
    return answers.isEmpty ? true : answers.removeFirst()
  }
}

private actor Restless: Hands {
  private(set) var performed: [HandAction] = []
  private var asked = 0
  private let calm: Int, screen: Snapshot
  init(calm: Int, _ screen: Snapshot) { (self.calm, self.screen) = (calm, screen) }

  func frontmostAppID() -> String {
    asked += 1
    return asked <= calm ? screen.appID : "com.apple.Notes"
  }
  func snapshot() -> Snapshot { screen }
  func perform(_ action: HandAction) { performed.append(action) }
}

struct RoutineTests {
  private let parser = ReflexParser(installedApps: ["Mail", "Notas"])
  private let shop = Snapshot(appID: "local.loja", appName: "Loja", elements: [
    ScreenElement(ref: 1, role: "button", label: "Salvar"), ScreenElement(ref: 2, role: "radio", label: "Entregar"), ScreenElement(ref: 3, role: "button", label: "Enviar"),
  ])

  private func engine(_ hands: any Hands, _ companion: any Companion = Answers()) -> Engine {
    Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("")]]), companion: companion, patience: .zero)
  }

  private func run(_ hands: any Hands, _ commands: String...) async -> Outcome {
    await engine(hands).runRoutine(Routine(name: "Teste", commands: commands))
  }

  @Test func keepsOnlyWhatWasWritten() {
    let routine = Routine(name: "  Bom  Dia! \n", commands: [" Abre o Mail ", "", "   ", "Rola para baixo"])
    #expect(routine.name == "Bom  Dia!")
    #expect(routine.key == "bom dia")
    #expect(routine.commands == ["Abre o Mail", "Rola para baixo"])
  }

  @Test(arguments: [
    "Abre o Mail", "Rola para baixo", "desce mais um pouco", "Clica em Salvar", "Marca Entregar", "Janela à esquerda", "janela a direita", "MAXIMIZA  A JANELA",
  ])
  func theseStepsAreLocal(command: String) {
    #expect(Routine(name: "Teste", commands: [command]).isValid(using: parser))
  }

  @Test(arguments: [
    "digita segredo", "salva", "aperta Enter", "para", "Abre o Mail e clica em Salvar", "não clica em Salvar", "clica em Não salvar", "clica em Salvar e clica em Enviar",
    "troca a cidade para Natal", "janela no meio", "abre o Photoshop", "me mostra a página", "Clica em Salvar\nClica em Enviar", "Clica em Salvar\u{2028}agora",
  ])
  func theseStepsAreNot(command: String) {
    #expect(!Routine(name: "Teste", commands: ["Rola para baixo", command]).isValid(using: parser))
  }

  @Test func nameAndSizeHaveLimits() {
    func isValid(_ name: String, _ steps: Int, _ command: String = "Rola para baixo") -> Bool {
      Routine(name: name, commands: Array(repeating: command, count: steps)).isValid(using: parser)
    }
    let long = String(repeating: "a", count: 48)
    #expect(isValid("Teste", 1) && isValid("Teste", 12) && isValid(long, 1) && isValid("Teste", 1, "Clica em " + String(repeating: "a", count: 91)))
    #expect(!isValid("Teste", 0) && !isValid("Teste", 13) && !isValid(long + "a", 1) && !isValid("Teste", 1, "Clica em " + String(repeating: "a", count: 92)))
    #expect(!isValid("", 1) && !isValid(" . ", 1) && !isValid("um\ndois", 1))
  }

  @Test(arguments: [
    (Heard("rotina trabalho"), "trabalho"), (Heard("Rotina, Bom Dia."), "bom dia"), (Heard("executar rotina trabalho"), "trabalho"), (Heard("rotina"), ""), (Heard("executar rotina"), ""),
    (heard("rotina trabalho", 0.9, "Executar rotina trabalho", 0.9), "trabalho"), (heard("rotina trabalho", 0.9, "rotina trabalhos", 0.9), ""),
    (heard("rotina trabalho", 0.9, "retina trabalho", 0.9), ""), (heard("retina trabalho", 0.9, "rotina trabalho", 0.9), ""),
    (Heard("abre a rotina"), nil), (Heard("minha rotina trabalho"), nil), (Heard("executar trabalho"), nil), (Heard("executar a rotina trabalho"), nil), (Heard("rotinas"), nil), (Heard(""), nil),
  ] as [(Heard, String?)])
  func onlyTheWordRoutineCallsOne(heard: Heard, name: String?) {
    #expect(Routine.trigger(heard) == name)
  }

  @Test func doesEachStepInOrderAfterAYes() async {
    let hands = FakeHands([shop, shop]), person = Answers()
    let routine = Routine(name: "Manhã", commands: ["Abre o Mail", "Janela à esquerda", "Rola para baixo", "Clica em Salvar", "Marca Entregar", "Maximiza a janela", "Janela à direita"])
    #expect(await engine(hands, person).runRoutine(routine) == .done("Rotina concluída."))
    #expect(await person.questions == ["Executar “Manhã”? Abre o Mail → Janela à esquerda → Rola para baixo → Clica em Salvar → Marca Entregar → Maximiza a janela → Janela à direita"])
    #expect(await hands.performed == [.openApp("Mail"), .scroll(.down), .press(1), .press(2)])
    #expect(await hands.placed == [.left, .full, .right])
  }

  @Test func withoutAYesNothingIsDone() async {
    let hands = FakeHands([shop])
    #expect(await engine(hands, Answers([false])).runRoutine(Routine(name: "Teste", commands: ["Rola para baixo", "Janela à esquerda"])) == .declined)
    #expect(await hands.performed.isEmpty)
    #expect(await hands.placed.isEmpty)
  }

  @Test func aBrokenRoutineIsNotEvenOffered() async {
    let hands = FakeHands([shop]), person = Answers()
    #expect(await engine(hands, person).runRoutine(Routine(name: "Teste", commands: ["Rola para baixo", "digita segredo"])) == .failed("Revise os passos da rotina nos ajustes."))
    #expect(await person.questions.isEmpty)
    #expect(await hands.performed.isEmpty)
  }

  @Test(arguments: [
    [], [ScreenElement(ref: 1, role: "button", label: "Salvar"), ScreenElement(ref: 2, role: "link", label: "Salvar")],
    [ScreenElement(ref: 1, role: "button", label: "Salvar", isEnabled: false)], [ScreenElement(ref: 1, role: "button", label: "Salvar como")],
  ])
  func aButtonThatIsNotTheOnlyOneStopsIt(items: [ScreenElement]) async {
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: items)])
    #expect(await run(hands, "Rola para baixo", "Clica em Salvar", "Rola para cima") == .failed("Parei no passo 2. Confira a tela antes de repetir."))
    #expect(await hands.performed == [.scroll(.down)])
  }

  @Test func aButtonThatIsOffDoesNotCount() async {
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: [
      ScreenElement(ref: 1, role: "button", label: "Salvar", isEnabled: false), ScreenElement(ref: 2, role: "button", label: "Salvar"),
    ])])
    #expect(await run(hands, "Clica em Salvar") == .done("Rotina concluída."))
    #expect(await hands.performed == [.press(2)])
  }

  @Test(arguments: ["Rola para baixo", "Janela à esquerda"])
  func aStepThatFailsStopsIt(command: String) async {
    let hands = FakeHands([shop], errors: [UnconfirmedEffect()])
    #expect(await run(hands, command, "Rola para cima", "Janela à direita") == .failed("Parei no passo 1. Confira a tela antes de repetir."))
    #expect(await hands.performed.isEmpty)
    #expect(await hands.placed.isEmpty)
  }

  @Test func anotherAppInFrontEndsIt() async {
    let hands = FakeHands([shop]), other = Snapshot(appID: "com.apple.Notes", appName: "Notas", elements: shop.elements)
    let person = Answers { if await !hands.performed.isEmpty { await hands.bringToFront(other) } }
    #expect(await engine(hands, person).runRoutine(Routine(name: "Teste", commands: ["Rola para baixo", "Clica em Enviar", "Rola para cima"])) == .failed("Parei no passo 2. Confira a tela antes de repetir."))
    #expect(await hands.performed == [.scroll(.down)])
  }

  @Test func anotherAppBetweenTwoStepsEndsIt() async {
    let hands = Restless(calm: 3, shop)
    #expect(await run(hands, "Rola para baixo", "Rola para cima") == .cancelled)
    #expect(await hands.performed == [.scroll(.down)])
  }

  @Test func theNextStepsAreForTheAppThatOpened() async {
    let mail = Snapshot(appID: "com.apple.mail", appName: "Mail", elements: [ScreenElement(ref: 7, role: "button", label: "Responder")])
    let hands = FakeHands([shop, mail])
    #expect(await run(hands, "Abre o Mail", "Clica em Responder", "Janela à direita") == .done("Rotina concluída."))
    #expect(await hands.performed == [.openApp("Mail"), .press(7)])
    #expect(await hands.placed == [.right])
  }

  @Test(arguments: ["Janela à esquerda", "Rola para baixo", "Clica em Salvar"])
  func aBlockedAppIsLeftAlone(command: String) async {
    let hands = FakeHands([Snapshot(appID: "com.1password.1password", appName: "1Password", elements: shop.elements)])
    #expect(await run(hands, command) == .blocked)
    #expect(await hands.performed.isEmpty)
    #expect(await hands.placed.isEmpty)
  }

  @Test(arguments: [["Rola para baixo", "Janela à esquerda"], ["Janela à esquerda", "Rola para baixo"]], [true, false])
  func stoppingEndsItBeforeTheNextStep(commands: [String], accepts: Bool) async {
    let hands = FakeHands([shop]), work = Mutex<Task<Outcome, Never>?>(nil)
    let person = Answers([accepts]) { work.withLock { $0?.cancel() } }
    let subject = engine(hands, person)
    let task = Task {
      await waitUntil { work.withLock { $0 != nil } }
      return await subject.runRoutine(Routine(name: "Teste", commands: commands))
    }
    work.withLock { $0 = task }
    #expect(await task.value == .cancelled)
    #expect(await hands.performed.isEmpty)
    #expect(await hands.placed.isEmpty)
  }
}
