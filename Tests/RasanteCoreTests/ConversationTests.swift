import Foundation
import Synchronization
import Testing
@testable import RasanteCore

@MainActor private final class FakeDisplay: Display {
  private(set) var shown: [String] = []
  private(set) var questions: [String] = []
  private var answer: CheckedContinuation<Bool, Never>?
  var isTyping = false
  var isAsking: Bool { answer != nil }

  /// Quanto tempo a última frase fica na tela.
  private(set) var staying: Duration?
  private(set) var flashes = 0

  func show(_ text: String, hidingAfter delay: Duration?) { (staying, _) = (delay, shown.append(text)) }
  func flash() { flashes += 1 }

  func ask(_ question: String) async -> Bool {
    questions.append(question)
    return await withCheckedContinuation { answer = $0 }
  }

  private(set) var repeated: [String] = []
  func repeatQuestion(_ question: String) { repeated.append(question) }

  func answerQuestion(_ isAccepted: Bool) {
    answer?.resume(returning: isAccepted)
    answer = nil
  }
}

@MainActor struct ConversationTests {
  private let mail = Snapshot(appID: "com.apple.mail", appName: "Mail", elements: [
    ScreenElement(ref: 1, role: "button", label: "Salvar"), ScreenElement(ref: 2, role: "button", label: "Enviar"),
  ])
  private let notes = Snapshot(appID: "com.apple.Notes", appName: "Notas")
  private let display = FakeDisplay()

  @Test func routinesStopAtTheFirstRefusalWithoutCallingTheModel() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("")]])
    let subject = conversation(hands, brain)
    subject.routines = { [Routine(name: "trabalho", commands: ["Abre Mail", "Clica em Enviar", "Abre Notas"])] }
    subject.wrote("rotina trabalho")
    await waitUntil { display.isAsking || !display.shown.isEmpty }
    #expect(display.isAsking)
    display.answerQuestion(true)
    await waitUntil { display.questions.count == 2 || display.shown.contains("Rotina concluída.") }
    #expect(display.questions.count == 2)
    display.answerQuestion(false)
    await waitUntil { display.shown.last == "Certo, não fiz." }
    #expect(await hands.performed == [.openApp("Mail")])
    #expect(brain.requests.isEmpty)
  }

  @Test func anUnknownRoutineDoesNotGoToTheModel() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("")]])
    let subject = conversation(hands, brain)
    say("rotina desconhecida", to: subject)
    await waitUntil { !display.shown.isEmpty }
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: ["rotina", "rotina manhã"]) func aRoutineWithoutANameOfItsOwnIsNotGuessed(said: String) async {
    let hands = FakeHands([mail]), subject = conversation(hands)
    subject.routines = { [Routine(name: "Manhã", commands: ["Rola para baixo"]), Routine(name: "manha", commands: ["Rola para cima"])] }
    say(Heard(said), to: subject)
    await waitUntil { !display.shown.isEmpty }
    #expect(display.shown.last == "Não reconheci a rotina. Confira o nome nos ajustes.")
    #expect(display.questions.isEmpty)
    #expect(await hands.performed.isEmpty)
  }

  @Test(arguments: ["rotina rola para baixo e depois me mostra a página", "rotina rola para baixo e clica em Salvar"])
  func aRoutineIsNeverStartedInTheMiddleOfTheSentence(said: String) async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("")]]), subject = conversation(hands, brain)
    subject.voiceBegan()
    subject.preview(Heard(said))
    subject.mayHaveEnded(Heard(said))
    #expect(await isQuiet())
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.isEmpty)
  }

  @Test func afterARoutineTheNextRequestIsHeard() async {
    let hands = FakeHands([mail]), subject = conversation(hands)
    subject.routines = { [Routine(name: "descer", commands: ["Rola para baixo", "Janela à esquerda"])] }
    say("executar rotina descer", to: subject)
    say("rola para cima", to: subject)
    await waitUntil { display.isAsking }
    display.answerQuestion(true)
    await waitUntil { await hands.performed.count == 2 }
    #expect(await hands.performed == [.scroll(.down), .scroll(.up)])
    #expect(await hands.placed == [.left])
    #expect(display.shown.contains("Rotina concluída."))
  }

  @Test func aRoutineCountsAsAnyOtherRequest() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("Ok.")]]), subject = conversation(hands, brain, attention: .milliseconds(400))
    var measures: [Measure] = []
    subject.onMeasure = { measures.append($0) }
    subject.needsName = { true }
    subject.routines = { [Routine(name: "descer", commands: ["Rola para baixo"])] }
    say(called("rotina descer"), to: subject)
    await waitUntil { display.isAsking }
    display.answerQuestion(true)
    await waitUntil { display.shown.last == "Rotina concluída." }
    say("faz de novo", to: subject)
    await waitUntil { display.shown.last == "Ok." }
    #expect(brain.requests.last?.recent == ["“rotina descer” → Rotina concluída."])
    #expect(measures.count == 2 && measures.first?.outcome == "done")
  }

  @Test(arguments: ["rotina descer", "clica em avançar"]) func escWithAQuestionOnTheScreenIsNotARefusal(said: String) async {
    let shop = Snapshot(appID: "loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "button", label: "Continuar")])
    let hands = FakeHands([shop]), subject = conversation(hands)
    subject.routines = { [Routine(name: "descer", commands: ["Rola para baixo"])] }
    subject.labels = { ["Continuar"] }
    subject.corrections = { [LabelCorrection(appID: "loja", spoken: "avançar", label: "Continuar")] }
    say(Heard(said), to: subject)
    await waitUntil { display.isAsking }
    subject.interrupt()
    await waitUntil { display.shown.last == "Parei." || display.shown.last == "Certo, não fiz." }
    #expect(display.shown.last == "Parei.")
    #expect(await hands.performed.isEmpty)
  }

  private static let store = Snapshot(appID: "loja", appName: "Loja", windowTitle: "Carrinho", elements: [
    ScreenElement(ref: 1, role: "button", label: "Continuar"), ScreenElement(ref: 2, role: "button", label: "Enviar"),
  ])

  private func atTheStore(_ hands: FakeHands, _ brain: FakeBrain, knowsForward: Bool = true) -> Conversation {
    let subject = conversation(hands, brain)
    subject.labels = { ["Continuar", "Enviar"] }
    subject.corrections = { knowsForward ? [LabelCorrection(appID: "loja", spoken: "avançar", label: "Continuar")] : [] }
    return subject
  }

  @Test func aSavedNameIsClickedAfterAYes() async {
    let hands = FakeHands([Self.store], renumbers: true), brain = FakeBrain([[.done("")]]), subject = atTheStore(hands, brain)
    subject.voiceBegan()
    subject.mayHaveEnded("clica em avançar")
    #expect(await isQuiet())
    subject.ended("clica em avançar")
    await waitUntil { display.isAsking }
    #expect(display.questions == ["Você quis dizer clicar em “Continuar” no Loja?"])
    #expect(await hands.performed.isEmpty)
    display.answerQuestion(true)
    await waitUntil { display.shown.last == "Feito." }
    #expect(await hands.performed == [.press(201)])
    #expect(brain.requests.isEmpty)
  }

  @Test func aNameHeardByOnlyOneOfThemIsNotAskedInThePause() async {
    let hands = FakeHands([Self.store]), brain = FakeBrain([[.done("")]]), subject = atTheStore(hands, brain, knowsForward: false)
    let said = heard("E em continuar o Vasco.", 0.9, "Continuar", 0.9)
    subject.voiceBegan()
    subject.mayHaveEnded(said)
    #expect(await isQuiet())
    subject.ended(said)
    await waitUntil { display.isAsking }
    #expect(display.questions == ["Você quis dizer clicar em “Continuar” no Loja?"])
    display.answerQuestion(true)
    await waitUntil { display.shown.last == "Feito." }
    #expect(await hands.performed == [.press(1)])
    #expect(brain.requests.isEmpty)
  }

  @Test func aCircleIsForTheEyesAndNotForACorrection() async {
    let screen = Snapshot(appID: "loja", appName: "Loja", windowTitle: "Carrinho", elements: [ScreenElement(ref: 1, role: "button", label: "Círculo azur")])
    let brain = FakeBrain([[.ignore]]), subject = atTheStore(FakeHands([screen]), brain, knowsForward: false)
    subject.labels = { ["Círculo azur"] }
    say("clica no círculo azul", to: subject)
    await waitUntil { display.isAsking || brain.requests.count == 2 }
    #expect(display.questions.isEmpty)
    #expect(brain.requests.map(\.failures) == [0, 1])
  }

  @Test func aRefusedCorrectionClicksNothing() async {
    let hands = FakeHands([Self.store]), brain = FakeBrain([[.done("")]])
    say("clica em avançar", to: atTheStore(hands, brain))
    await waitUntil { display.isAsking }
    display.answerQuestion(false)
    await waitUntil { display.shown.last == "Certo, não fiz." }
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: [
    Snapshot(appID: "com.apple.Notes", appName: "Notas", windowTitle: "Carrinho", elements: [ScreenElement(ref: 1, role: "button", label: "Continuar")]),
    Snapshot(appID: "loja", appName: "Loja", windowTitle: "Pagamento", elements: [ScreenElement(ref: 1, role: "button", label: "Continuar")]),
    Snapshot(appID: "loja", appName: "Loja", windowTitle: "Carrinho", elements: [ScreenElement(ref: 1, role: "button", label: "Continuar", isEnabled: false)]),
    Snapshot(appID: "loja", appName: "Loja", windowTitle: "Carrinho", elements: [ScreenElement(ref: 1, role: "button", label: "Continuar"), ScreenElement(ref: 2, role: "link", label: "Continuar")]),
    Snapshot(appID: "loja", appName: "Loja", windowTitle: "Carrinho", elements: [ScreenElement(ref: 1, role: "button", label: "Avançar"), ScreenElement(ref: 2, role: "button", label: "Continuar")]),
  ])
  func aScreenThatChangedWhileItAskedIsNotTouched(now: Snapshot) async {
    let hands = FakeHands([Self.store]), brain = FakeBrain([[.done("")]])
    say("clica em avançar", to: atTheStore(hands, brain))
    await waitUntil { display.isAsking }
    await hands.bringToFront(now)
    display.answerQuestion(true)
    await waitUntil { display.shown.last == "Parei." }
    #expect(display.shown.last == "Parei.")
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.isEmpty)
  }

  @Test func whatWasWrittenWasNotMisheard() async {
    let brain = FakeBrain([[.step(.clickRef(1)), .done("Ok.")]])
    atTheStore(FakeHands([Self.store]), brain).wrote("clica em avançar")
    await waitUntil { display.shown.last == "Ok." }
    #expect(display.questions.isEmpty)
    #expect(brain.requests.count == 1)
  }

  @Test func theEarlyPlanIsDroppedWhenTheCorrectionTakesItsPlace() async {
    let hands = FakeHands([Self.store]), brain = FakeBrain([[.step(.scroll(.down)), .done("")]], betweenLines: { try? await Task.sleep(for: .seconds(5)) })
    let subject = atTheStore(hands, brain, knowsForward: false)
    subject.voiceBegan()
    subject.mayHaveEnded("clica em continua")
    await waitUntil { brain.requests.count == 1 }
    subject.ended("clica em continua")
    await waitUntil { display.isAsking }
    display.answerQuestion(true)
    await waitUntil { display.shown.last == "Feito." }
    #expect(await hands.performed == [.press(1)])
    #expect(brain.requests.count == 1)
  }

  @Test func aCircleHeardAsACircusIsReadAsACircle() async {
    let brain = FakeBrain([[.step(.clickRef(1)), .done("Ok.")]]), subject = atTheStore(FakeHands([Self.store]), brain, knowsForward: false)
    subject.voiceBegan()
    subject.mayHaveEnded("Clica no circo azul")
    await waitUntil { brain.requests.count == 1 }
    subject.ended("Clica no circo azul")
    await waitUntil { display.shown.last == "Ok." }
    #expect(brain.requests.map(\.utterance) == ["Clica no círculo azul"])
    #expect(display.questions.isEmpty)
    #expect(display.shown.contains("Clica no circo azul"))
  }

  @Test func openingsAndScrollsAreKeptForANewRoutine() async {
    let hands = FakeHands([mail]), subject = conversation(hands)
    var steps: [String] = []
    subject.onLocalStep = { steps.append($0) }
    for said in ["abre o e-mail", "Rola para baixo", "clica em Salvar", "abre o Mail e rola para baixo", "desfaz"] { say(Heard(said), to: subject) }
    await waitUntil { await hands.performed.count == 6 }
    _ = await isQuiet()
    #expect(steps == ["Abre Mail", "Rola para baixo"])
  }

  @Test func whatWasNotDoneIsNotKept() async {
    let hands = FakeHands([Snapshot(appID: "com.1password.1password", appName: "1Password", elements: mail.elements)]), subject = conversation(hands)
    var steps: [String] = []
    subject.onLocalStep = { steps.append($0) }
    say("Rola para baixo", to: subject)
    await waitUntil { display.shown.count > 1 }
    #expect(await isQuiet())
    #expect(await hands.performed.isEmpty)
    #expect(steps.isEmpty)
  }

  @Test func eachRequestIsMeasuredFromTheEndOfTheVoice() async {
    let subject = conversation(FakeHands([mail]), [[.step(.clickRef(1)), .done("Pronto.")]])
    var measures: [Measure] = []
    subject.onMeasure = { measures.append($0) }
    subject.voiceBegan()
    subject.preview("grava e desce")
    subject.ended("grava e desce", after: .milliseconds(400))
    await waitUntil { measures.count == 1 }
    subject.wrote("rola para baixo")
    await waitUntil { measures.count == 2 }
    #expect(measures.map(\.mode) == [.voice, .text])
    #expect(measures.map(\.kind) == [.model, .local])
    #expect(measures.first.map { $0.total >= 400 } == true)
    #expect(measures.first?.firstPartial != nil && measures.last?.firstPartial == nil)
    #expect(measures.allSatisfy { $0.actions == 1 })
  }

  @Test func anAnsweredQuestionDoesNotAnswerTheNextOne() async {
    let subject = conversation(FakeHands([mail]), answerLimit: .milliseconds(600))
    let first = Task { await subject.confirm("Posso?") }
    await waitUntil { display.isAsking }
    display.answerQuestion(true)
    #expect(await first.value)
    try? await Task.sleep(for: .milliseconds(400))
    let second = Task { await subject.confirm("E agora?") }
    await waitUntil { display.isAsking }
    try? await Task.sleep(for: .milliseconds(320))
    #expect(display.isAsking)
    display.answerQuestion(true)
    #expect(await second.value)
  }

  /// Ler a tela outra vez, à procura de um nome mal ouvido, tirava o valor dos números que o plano adiantado já usava: o
  /// primeiro clique falhava, e a IA recomeçava e clicava em dobro.
  @Test func lookingForAMisheardNameKeepsTheEarlyPlanValid() async {
    let hands = FakeHands([mail], renumbers: true), brain = FakeBrain([[.step(.clickRef(101)), .done("Salvei.")]])
    let subject = conversation(hands, brain), heard = Heard("Clica aí salvar e depois vem continuar")
    subject.labels = { ["Salvar", "Enviar"] }
    subject.voiceBegan()
    subject.mayHaveEnded(heard)
    await waitUntil { !brain.requests.isEmpty }
    subject.ended(heard)
    await waitUntil { display.shown.contains("Salvei.") }
    #expect(await hands.performed == [.press(101)])
    #expect(brain.requests.count == 1)
  }

  private func conversation(_ hands: FakeHands, _ plans: [[PlanLine]] = [[.done("")]], answerLimit: Duration = .seconds(20)) -> Conversation {
    conversation(hands, FakeBrain(plans), answerLimit: answerLimit)
  }

  private func conversation(_ hands: FakeHands, _ brain: FakeBrain, answerLimit: Duration = .seconds(20), attention: Duration = .seconds(10), breath: Duration = .seconds(60)) -> Conversation {
    Conversation(parser: ReflexParser(installedApps: ["Mail", "Notas"]), hands: hands, brain: brain, display: display,
                 patience: .zero, answerLimit: answerLimit, attention: attention, breath: breath)
  }

  /// Uma frase inteira, da primeira voz à pausa.
  private func say(_ heard: Heard, to conversation: Conversation) {
    conversation.voiceBegan()
    conversation.ended(heard)
  }

  private func isQuiet() async -> Bool {
    let before = display.shown.count
    try? await Task.sleep(for: .milliseconds(400))
    return display.shown.count == before
  }

  @Test func doesOneRequestAtATimeInTheOrderTheyWereSaid() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    say("rola para baixo", to: conversation)
    say("clica em Salvar", to: conversation)
    say("rola para cima", to: conversation)
    await waitUntil { await hands.performed.count == 3 }
    #expect(await hands.performed == [.scroll(.down), .press(1), .scroll(.up)])
  }

  /// Antes, um pedido longo ficava meio minuto com a mesma frase na tela, como se nada acontecesse.
  @Test func tellsWhatItIsDoingAtEachStep() async {
    let hands = FakeHands([mail]), conversation = conversation(hands, [[.step(.clickRef(1)), .step(.scroll(.down)), .done("Pronto.")]])
    say("grava e desce", to: conversation)
    await waitUntil { display.shown.last == "Pronto." }
    #expect(display.shown == [
      "grava e desce", "grava e desce\nPensando…", "grava e desce\nClicar em “Salvar”…", "grava e desce\nRolar para baixo…", "Pronto.",
    ])
  }

  private actor SlowHands: Hands {
    private(set) var performed: [HandAction] = []
    private let screen: Snapshot
    private let pace: Duration
    private var isHeld: Bool
    init(_ screen: Snapshot, pace: Duration = .milliseconds(300), isHeld: Bool = false) { (self.screen, self.pace, self.isHeld) = (screen, pace, isHeld) }
    func letGo() { isHeld = false }
    func frontmostAppID() -> String { screen.appID }
    func snapshot() -> Snapshot { screen }
    func perform(_ action: HandAction) async throws {
      performed.append(action)
      try await Task.sleep(for: pace)
      while isHeld { try await Task.sleep(for: .milliseconds(2)) }
    }
  }

  private func longTask(_ hands: SlowHands, _ brain: FakeBrain) async -> Conversation {
    let subject = Conversation(parser: ReflexParser(installedApps: ["Mail", "Notas"]), hands: hands, brain: brain, display: display, patience: .zero)
    say("arruma as mensagens de ontem", to: subject)
    await waitUntil { await hands.performed.count == 1 }
    return subject
  }

  private let walk = [PlanLine.step(.scroll(.down)), .step(.scroll(.up)), .step(.scroll(.down)), .done("Arrumei.")]

  @Test func waitHoldsTheTaskUntilToldToGoOn() async {
    let hands = SlowHands(mail, isHeld: true), brain = FakeBrain([walk, [.done("Arrumei.")]])
    let subject = await longTask(hands, brain)
    say("Espera", to: subject)
    await hands.letGo()
    await waitUntil { display.shown.last?.contains("Pausado") == true }
    #expect(await isQuiet())
    #expect(await hands.performed.count == 1)
    say("Pode continuar", to: subject)
    await waitUntil { display.shown.contains("Arrumei.") }
    #expect(display.shown.last == "Arrumei.")
    #expect(brain.requests.count == 2)
    #expect(brain.requests.last?.later == [])
  }

  @Test func waitHoldsAsSoonAsItIsHeardAndTheRestOfThePhraseGoesOn() async {
    let hands = SlowHands(mail), brain = FakeBrain([walk, [.done("Arrumei.")]])
    let subject = await longTask(hands, brain)
    subject.voiceBegan()
    subject.preview("Espera")
    await waitUntil { display.shown.last?.contains("Pausado") == true }
    subject.ended("Espera, não salva ainda")
    await waitUntil { display.shown.contains("Arrumei.") }
    #expect(brain.requests.last?.later == ["Espera, não salva ainda"])
  }

  @Test func aNoiseThatSoundedLikeWaitDoesNotHoldForever() async {
    let hands = SlowHands(mail), brain = FakeBrain([walk, [.done("Arrumei.")]])
    let subject = await longTask(hands, brain)
    subject.preview("Espera")
    subject.forget()
    await waitUntil { display.shown.contains("Arrumei.") }
    #expect(display.shown.last == "Arrumei.")
  }

  @Test func whatIsSaidDuringThePauseWaitsForGoOn() async {
    let hands = SlowHands(mail, isHeld: true), brain = FakeBrain([walk, [.done("Arrumei.")]])
    let subject = await longTask(hands, brain)
    say("Espera", to: subject)
    await hands.letGo()
    await waitUntil { display.shown.last?.contains("Pausado") == true }
    say("só as da Ana", to: subject)
    #expect(await isQuiet())
    #expect(await hands.performed.count == 1)
    say("continua", to: subject)
    await waitUntil { display.shown.contains("Arrumei.") }
    #expect(brain.requests.last?.later == ["só as da Ana"])
  }

  @Test func stopEndsAPausedTask() async {
    let hands = SlowHands(mail, isHeld: true), subject = await longTask(hands, FakeBrain([walk]))
    say("Espera", to: subject)
    await hands.letGo()
    await waitUntil { display.shown.last?.contains("Pausado") == true }
    say("Para tudo", to: subject)
    await waitUntil { display.shown.last == "Parei." }
    #expect(await hands.performed.count == 1)
  }

  @Test func waitWithNothingRunningIsJustTalk() async {
    let brain = FakeBrain([[.done("")]]), subject = conversation(FakeHands([mail]), brain)
    say("Espera aí", to: subject)
    #expect(await isQuiet())
    #expect(brain.requests.isEmpty)
  }

  @Test func aSpokenYesAnswersTheQuestion() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    say("clica em Enviar", to: conversation)
    await waitUntil { display.isAsking }
    try? await Task.sleep(for: .milliseconds(350))
    say("sim", to: conversation)
    await waitUntil { await !hands.performed.isEmpty }
    #expect(await hands.performed == [.press(2)])
  }

  /// Você diz "sim" a alguém, e a pergunta aparece antes de a frase terminar de chegar.
  @Test func aYesThatBeganBeforeTheQuestionIsNotAnAnswer() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    say("clica em Enviar", to: conversation)
    conversation.voiceBegan()
    await waitUntil { display.isAsking }
    try? await Task.sleep(for: .milliseconds(350))
    conversation.ended("sim")
    #expect(display.isAsking)
    #expect(await hands.performed == [])
    display.answerQuestion(false)
  }

  /// O reconhecedor perde o "não" de "não pode fazer".
  @Test(arguments: [heard("Eu podia fazer.", 0.49, "Pode fazer", 0.51), heard("confirma.", 0.75, "Confirma", 0.03), "pode"])
  func onlyTheWordYesAuthorizes(said: Heard) async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    say("clica em Enviar", to: conversation)
    await waitUntil { display.isAsking }
    try? await Task.sleep(for: .milliseconds(350))
    say(said, to: conversation)
    #expect(display.isAsking)
    #expect(await hands.performed == [])
    display.answerQuestion(false)
  }

  @Test(arguments: [heard("Menu.", 0.45, "Melo", 0.3), heard("Xinga.", 0.6, "", 0), heard("Olha", 0.5, "Ar", 0.2)])
  func whatWasNotUnderstoodBringsTheQuestionBack(said: Heard) async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    say("clica em Enviar", to: conversation)
    await waitUntil { display.isAsking }
    try? await Task.sleep(for: .milliseconds(350))
    say(said, to: conversation)
    #expect(display.isAsking)
    #expect(display.repeated == ["Não entendi. Posso clicar em “Enviar”? Diga “sim, pode” ou “não”."])
    #expect(await hands.performed == [])
    display.answerQuestion(false)
  }

  @Test func anAnswerInWholeWordsIsTaken() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    say("clica em Enviar", to: conversation)
    await waitUntil { display.isAsking }
    try? await Task.sleep(for: .milliseconds(350))
    say("Sim, pode enviar.", to: conversation)
    #expect(!display.isAsking)
    await waitUntil { !conversation.isWorking }
    #expect(await hands.performed.count == 1)
  }

  @Test(arguments: ["Parei", "Parece", "Pra", "Chega"]) func aStopHeardWrongAlsoDeclines(said: String) async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    say("clica em Enviar", to: conversation)
    await waitUntil { display.isAsking }
    say(Heard(said), to: conversation)
    #expect(!display.isAsking)
    await waitUntil { !conversation.isWorking }
    #expect(await hands.performed == [])
  }

  @Test func theEarsKnowWhatIsGoingOn() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    var moments: [Moment] = []
    conversation.onMoment = { moments.append($0) }
    say("clica em Enviar", to: conversation)
    #expect(moments.last == .working)
    await waitUntil { display.isAsking }
    #expect(moments.last == .asking)
    display.answerQuestion(true)
    await waitUntil { !conversation.isWorking }
    #expect(moments.last == .idle)
    #expect(await hands.performed == [.press(2)])
  }

  @Test(arguments: [heard("confirmar.", 0.7, "Não confirma", 0.37), "não, manda amanhã", "cancela", "para, por favor", "parar"])
  func anyNoDeclines(said: Heard) async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    say("clica em Enviar", to: conversation)
    await waitUntil { display.isAsking }
    say(said, to: conversation)
    #expect(!display.isAsking)
    await waitUntil { display.shown.last == "Certo, não fiz." }
    #expect(await hands.performed == [])
  }

  @Test func silenceIsNotAYes() async {
    let hands = FakeHands([mail]), conversation = conversation(hands, answerLimit: .milliseconds(40))
    say("clica em Enviar", to: conversation)
    await waitUntil { display.shown.last == "Certo, não fiz." }
    #expect(display.questions.count == 1)
    #expect(await hands.performed == [])
  }

  @Test func whatIsSaidWhileYouWriteIsNotARequest() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    display.isTyping = true
    say("rola para baixo", to: conversation)
    #expect(await isQuiet())
    display.isTyping = false
    conversation.wrote("rola para cima")
    await waitUntil { await !hands.performed.isEmpty }
    #expect(await hands.performed == [.scroll(.up)])
  }

  @Test func stopWorksEvenWhileYouWrite() async {
    let hands = FakeHands([mail])
    let brain = FakeBrain([[.step(.scroll(.down)), .step(.scroll(.up)), .done("")]], betweenLines: { try? await Task.sleep(for: .milliseconds(1500)) })
    let conversation = conversation(hands, brain)
    say("me mostra a página", to: conversation)
    await waitUntil { await !hands.performed.isEmpty }
    display.isTyping = true
    say("para", to: conversation)
    await waitUntil { display.shown.last == "Parei." }
    #expect(await hands.performed == [.scroll(.down)])
  }

  /// Esc no meio da frase: o app que ela já tinha aberto não entra na história da próxima.
  @Test func interruptingForgetsWhatWasAnticipated() async {
    let hands = FakeHands([mail, notes]), brain = FakeBrain([[.ignore]]), conversation = conversation(hands, brain)
    conversation.voiceBegan()
    conversation.preview("abre as Notas e escreve")
    await waitUntil { await !hands.performed.isEmpty }
    conversation.interrupt()
    say("me ajuda com isso", to: conversation)
    await waitUntil { !brain.requests.isEmpty }
    #expect(brain.requests.map(\.history) == [[]])
  }

  @Test func stoppingAlsoDropsTheRequestsInLine() async {
    let hands = FakeHands([mail])
    let brain = FakeBrain([[.step(.scroll(.down)), .step(.scroll(.up)), .done("")]], betweenLines: { try? await Task.sleep(for: .milliseconds(1500)) })
    let conversation = conversation(hands, brain)
    say("me mostra a página", to: conversation)
    say("clica em Salvar", to: conversation)
    await waitUntil { await !hands.performed.isEmpty }
    say("para", to: conversation)
    await waitUntil { display.shown.last == "Parei." }
    #expect(await isQuiet())
    #expect(await hands.performed == [.scroll(.down)])
  }

  @Test func whatIsSaidRightAfterStoppingIsANewRequest() async {
    let hands = FakeHands([mail])
    let brain = FakeBrain([[.step(.scroll(.down)), .step(.scroll(.up)), .done("")]], betweenLines: { try? await Task.sleep(for: .milliseconds(1500)) })
    let conversation = conversation(hands, brain)
    say("me mostra a página", to: conversation)
    await waitUntil { await !hands.performed.isEmpty }
    say("para", to: conversation)
    say("clica em Salvar", to: conversation)
    await waitUntil { await hands.performed.count == 2 }
    #expect(await hands.performed == [.scroll(.down), .press(1)])
  }

  @Test func anInterruptedRequestAsksNothing() async {
    let conversation = conversation(FakeHands([mail]), answerLimit: .milliseconds(40))
    let asking = Task { await conversation.confirm("Posso?") }
    asking.cancel()
    #expect(await !asking.value)
    #expect(display.questions.isEmpty)
  }

  /// Uma resposta sobre o que está na tela pode ter duas frases, e em quatro segundos não dá para ler.
  @Test(arguments: [("Pronto.", 4000), ("São três: o azul em cima, o verde no meio e o vermelho embaixo. O azul é o maior.", 5670)])
  func aLongAnswerStaysLongEnoughToBeRead(answer: String, milliseconds: Int) async {
    let conversation = conversation(FakeHands([mail]), [[.done(answer)]])
    say("quantos círculos tem ali", to: conversation)
    await waitUntil { display.shown.last == answer }
    #expect(display.staying == .milliseconds(milliseconds))
  }

  /// Quem está na frente da tela sempre vê quando ela foi fotografada.
  @Test func showsASignWhenAPhotoIsTaken() {
    conversation(FakeHands([mail])).saw()
    #expect(display.flashes == 1)
  }

  /// Esc não é um "não": a pessoa largou o pedido inteiro.
  @Test func escOnAQuestionStopsTheRequest() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    say("clica em Enviar", to: conversation)
    await waitUntil { display.isAsking }
    conversation.interrupt()
    await waitUntil { display.shown.last == "Parei." }
    #expect(display.shown.last == "Parei.")
    #expect(await hands.performed.isEmpty)
  }

  @Test func theAnswerToAnOpenQuestionGoesWithItsRequest() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.ask("Qual Ana?")], [.ask("Qual Ana?")], [.done("Ok.")]]), conversation = conversation(hands, brain)
    say("abre a conversa com a Ana", to: conversation)
    await waitUntil { display.shown.last == "Qual Ana?" }
    say("a Lima", to: conversation)
    await waitUntil { brain.requests.count >= 3 }
    #expect(brain.requests.last?.utterance == "a Lima")
    #expect(brain.requests.last?.pending == PendingQuestion(request: "abre a conversa com a Ana", question: "Qual Ana?"))
  }

  /// Com a caixa de escrever aberta, a pergunta não aparece: o que você escreve ali não é resposta a ela.
  @Test func aQuestionYouNeverSawIsNotAnswered() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.ask("Qual Ana?")], [.ask("Qual Ana?")], [.done("Ok.")]]), conversation = conversation(hands, brain)
    say("abre a conversa com a Ana", to: conversation)
    display.isTyping = true
    await waitUntil { brain.requests.count == 2 }
    try? await Task.sleep(for: .milliseconds(400))
    display.isTyping = false
    conversation.wrote("me mostra o relatório")
    await waitUntil { brain.requests.count >= 3 }
    #expect(brain.requests.last?.utterance == "me mostra o relatório")
  }

  @Test func speakingDuringARequestJoinsItInsteadOfWaitingInLine() async {
    let hands = FakeHands([mail])
    let brain = FakeBrain([[.step(.scroll(.down)), .step(.scroll(.up)), .done("")], [.done("Ok.")]], betweenLines: { try? await Task.sleep(for: .milliseconds(1500)) })
    let conversation = conversation(hands, brain)
    say("me mostra a página", to: conversation)
    await waitUntil { await !hands.performed.isEmpty }
    say("na verdade só o começo", to: conversation)
    await waitUntil { display.shown.last == "Ok." }
    #expect(brain.requests.map(\.utterance) == ["me mostra a página", "me mostra a página"])
    #expect(brain.requests.last?.later == ["na verdade só o começo"])
    #expect(await hands.performed == [.scroll(.down)])
  }

  @Test func remembersTheLastRequests() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.ignore], [.step(.clickRef(1)), .done("Gravei.")], [.done("Ok.")]]), conversation = conversation(hands, brain)
    say("então, amanhã eu passo aí", to: conversation)
    await waitUntil { display.shown.last == "Não era comigo." }
    say("rola para baixo", to: conversation)
    await waitUntil { display.shown.last == "Feito." }
    say("grava isso aí", to: conversation)
    await waitUntil { display.shown.last == "Gravei." }
    say("faz de novo", to: conversation)
    await waitUntil { display.shown.last == "Ok." }
    #expect(brain.requests.last?.recent == ["“rola para baixo” → feito", "“grava isso aí” → Gravei."])
  }

  private static let form = Snapshot(appID: "local.loja", appName: "Loja", elements: [
    ScreenElement(ref: 1, role: "field", label: "Recado"), ScreenElement(ref: 2, role: "button", label: "Consulta"), ScreenElement(ref: 3, role: "button", label: "Salvar"), ScreenElement(ref: 4, role: "field", label: "Nome"),
  ])

  @Test(arguments: [("No recado escreve cliente vai ligar", "e marca a consulta"), ("No recado escreve entra no site", "e clica na consulta"), ("No recado escreve entra no site", "e clica na consulta e volta"), ("No recado coloca pediu desconto", "e me avisa"), ("clica em Salvar e no recado coloca oi", "e volta")])
  func aTextThatGoesOnAfterTheSilenceIsTheSameText(said: String, rest: String) async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), conversation = conversation(hands, brain)
    say(Heard(said), to: conversation)
    await waitUntil { !display.shown.isEmpty && !conversation.isWorking }
    let done = await hands.performed.count
    conversation.voiceBegan()
    conversation.preview(Heard(rest))
    conversation.mayHaveEnded(Heard(rest))
    conversation.ended(Heard(rest))
    await waitUntil { !brain.requests.isEmpty && !conversation.isWorking }
    #expect(await hands.performed.count == done)
    #expect(brain.requests.last?.utterance == said.replacing("clica em Salvar e ", with: "") + " " + rest)
    #expect(brain.requests.last?.recent == [])
  }

  @Test(arguments: [("coloca no recado pediu desconto", "coloca no recado pediu desconto e manda amanhã"), ("acrescenta no recado pediu desconto", "e manda amanhã"), ("deixa o recado em negrito", "e manda amanhã")])
  func onlyATextThatReplacesTheFieldIsSentAgain(said: String, last: String) async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), conversation = conversation(hands, brain)
    say(Heard(said), to: conversation)
    await waitUntil { !display.shown.isEmpty && !conversation.isWorking }
    say("e manda amanhã", to: conversation)
    await waitUntil { brain.requests.last?.utterance != said && !conversation.isWorking }
    #expect(brain.requests.last?.utterance == last)
  }

  @Test func theRestOfTheTextIsWrittenWithIt() async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), conversation = conversation(hands, brain)
    say("No recado coloca pediu desconto", to: conversation)
    await waitUntil { await hands.performed.count == 1 && !conversation.isWorking }
    say("Depois me avisa.", to: conversation)
    await waitUntil { await hands.performed.count == 2 }
    #expect(await hands.performed == [.fill(ref: 1, text: "pediu desconto"), .fill(ref: 1, text: "pediu desconto depois me avisa")])
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: [("No recado escreve cliente vai ligar", "e clica em Salvar"), ("No nome coloca Ana", "e clica em Salvar"), ("No recado escreve cliente vai ligar", "clica em Salvar")])
  func anOrderAfterTheSilenceIsAnotherRequest(said: String, rest: String) async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), conversation = conversation(hands, brain)
    say(Heard(said), to: conversation)
    await waitUntil { await hands.performed.count == 1 && !conversation.isWorking }
    let first = await hands.performed
    say(Heard(rest), to: conversation)
    await waitUntil { await hands.performed.contains(.press(3)) }
    #expect(await hands.performed == first + [.press(3)])
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: ["Aí, para", "E para"]) func aStopAfterATextIsStillAStop(said: String) async {
    let hands = SlowHands(Self.form, pace: .seconds(60)), brain = FakeBrain([[.done("Ok.")]])
    let conversation = Conversation(parser: ReflexParser(installedApps: ["Notas"]), hands: hands, brain: brain, display: display, patience: .zero, breath: .seconds(60))
    say("No recado escreve cliente vai ligar", to: conversation)
    await waitUntil { await hands.performed.count == 1 }
    say(Heard(said), to: conversation)
    await waitUntil { !conversation.isWorking }
    #expect(brain.requests.isEmpty)
    #expect(display.shown.last == "Parei.")
  }

  @Test(arguments: [("E para", "E para"), ("Aí, para", "Aí, para"), ("Aí, cancela", "Aí, cancela"), ("Aí, chega", "Aí, chega"), ("Aí já chega", "Aí já chega"), ("Aí para tudo", "Aí para tudo"), ("Aí para com isso", "Aí para com isso"), ("Então espera", "Então espera"), ("E rotina da manhã", "Rotina da manhã"), ("E não", "Não")])
  func whatIsForTheAppIsNotMoreText(sentence: String, dictation: String) async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), conversation = conversation(hands, brain)
    say("No recado escreve cliente vai ligar", to: conversation)
    await waitUntil { await hands.performed.count == 1 && !conversation.isWorking }
    say(Heard(sentence: Reading(sentence, confidence: 0.9), dictation: Reading(dictation, confidence: 0.8)), to: conversation)
    _ = await isQuiet()
    await waitUntil { !conversation.isWorking }
    #expect(await hands.performed.count == 1)
    #expect(!brain.requests.contains { $0.utterance.contains("recado") })
  }

  @Test(arguments: ["me mostra a agenda", "É isso aí"]) func withoutTheLinkItIsAnotherRequestToo(said: String) async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), conversation = conversation(hands, brain)
    say("No recado escreve cliente vai ligar", to: conversation)
    await waitUntil { await hands.performed.count == 1 && !conversation.isWorking }
    say(Heard(said), to: conversation)
    await waitUntil { !brain.requests.isEmpty }
    #expect(brain.requests.first?.utterance == said)
  }

  @Test func bothReadingsHaveToBeStillInTheText() async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), conversation = conversation(hands, brain)
    say(Heard(sentence: Reading("No recado coloca pediu desconto", confidence: 0.9), dictation: Reading("No recado, coloca pediu desconto e clica em Salvar", confidence: 0.9)), to: conversation)
    await waitUntil { !brain.requests.isEmpty && !conversation.isWorking }
    say("e volta amanhã", to: conversation)
    await waitUntil { brain.requests.last?.utterance == "e volta amanhã" }
    #expect(brain.requests.last?.utterance == "e volta amanhã")
  }

  @Test func muchLaterItIsAnotherRequest() async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), conversation = conversation(hands, brain, breath: .milliseconds(5))
    say("No recado escreve cliente vai ligar", to: conversation)
    await waitUntil { await hands.performed.count == 1 && !conversation.isWorking }
    try? await Task.sleep(for: .milliseconds(20))
    say("e volta amanhã", to: conversation)
    await waitUntil { !brain.requests.isEmpty }
    #expect(brain.requests.first?.utterance == "e volta amanhã")
  }

  @Test func afterAnInterruptionItIsAnotherRequest() async {
    let hands = FakeHands([Self.form]), brain = FakeBrain([[.done("Ok.")]]), conversation = conversation(hands, brain)
    say("No recado escreve cliente vai ligar", to: conversation)
    await waitUntil { await hands.performed.count == 1 && !conversation.isWorking }
    conversation.interrupt()
    say("e volta amanhã", to: conversation)
    await waitUntil { !brain.requests.isEmpty }
    #expect(brain.requests.first?.utterance == "e volta amanhã")
  }

  private func called(_ text: String) -> Heard { Heard("Rasante, " + text) }

  @Test func withTheNameRequiredTalkInTheRoomNeverReachesTheModel() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("")]]), conversation = conversation(hands, brain)
    conversation.needsName = { true }
    conversation.voiceBegan()
    conversation.preview("então amanhã a gente vê isso com o João")
    conversation.mayHaveEnded("então amanhã a gente vê isso com o João")
    conversation.ended("então amanhã a gente vê isso com o João")
    say("rola para baixo", to: conversation)
    #expect(await isQuiet())
    #expect(display.shown.isEmpty && brain.requests.isEmpty)
    #expect(await hands.performed.isEmpty)
  }

  /// Dito o nome uma vez, a conversa segue sem repetir.
  @Test func theNameCallsAndTheNextRequestNeedsNoName() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    conversation.needsName = { true }
    say(called("rola para baixo"), to: conversation)
    await waitUntil { display.shown.contains("Feito.") }
    say("rola para cima", to: conversation)
    await waitUntil { await hands.performed.count == 2 }
    #expect(await hands.performed == [.scroll(.down), .scroll(.up)])
  }

  @Test func onlyTheNameOpensTheConversation() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    conversation.needsName = { true }
    conversation.called()
    #expect(display.shown == ["Pode falar."])
    say("rola para baixo", to: conversation)
    await waitUntil { await hands.performed.count == 1 }
    #expect(await hands.performed == [.scroll(.down)])
  }

  /// O que era conversa não mantém a porta aberta.
  @Test func talkRightAfterARequestClosesTheConversation() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.ignore]]), conversation = conversation(hands, brain, attention: .milliseconds(150))
    conversation.needsName = { true }
    say(called("então o João falou aquilo"), to: conversation)
    await waitUntil { display.shown.contains("Não era comigo.") }
    say("rola para baixo", to: conversation)
    #expect(await isQuiet())
    #expect(await hands.performed.isEmpty)
  }

  // MARK: - Enquanto você fala

  @Test func whatIsBeingDoneShowsUnderWhatIsBeingSaid() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    conversation.voiceBegan()
    conversation.preview("rola para baixo")
    conversation.preview("rola para baixo e clica")
    await waitUntil { await !hands.performed.isEmpty }
    conversation.preview("rola para baixo e clica em")
    #expect(display.shown == ["rola para baixo", "rola para baixo e clica", "rola para baixo e clica\nRolar para baixo…", "rola para baixo e clica em\nRolar para baixo…"])
    conversation.ended("rola para baixo e clica em salvar")
    await waitUntil { await hands.performed.count == 2 }
    #expect(await hands.performed == [.scroll(.down), .press(1)])
  }

  @Test func escStopsWhatWasStartedInTheMiddleOfTheSentence() async {
    let hands = FakeHands([mail])
    let mayGoOn = Mutex(false)
    let brain = FakeBrain([[.step(.scroll(.down)), .step(.scroll(.down)), .done("")]], betweenLines: {
      while !mayGoOn.withLock(\.self), !Task.isCancelled { try? await Task.sleep(for: .milliseconds(2)) }
    })
    let conversation = conversation(hands, brain)
    conversation.voiceBegan()
    conversation.preview("vai até o fim da página e clica")
    await waitUntil { await !hands.performed.isEmpty }
    conversation.interrupt()
    mayGoOn.withLock { $0 = true }
    try? await Task.sleep(for: .milliseconds(150))
    #expect(await hands.performed == [.scroll(.down)])
  }

  @Test(arguments: [[], ["Salvar"]]) func whatIsSaidWhileAButtonIsAwaitedIsHeard(labels: [String]) async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("Tudo bem, não clico.")]]), conversation = conversation(hands, brain)
    conversation.labels = { labels }
    say("Clica em Baixar assim que aparecer", to: conversation)
    await waitUntil { display.shown.contains { $0.contains("Esperando") } }
    say("não clica mais", to: conversation)
    await waitUntil { display.shown.contains("Tudo bem, não clico.") }
    #expect(brain.requests.first?.later == ["não clica mais"])
    await hands.bringToFront(Snapshot(appID: "com.apple.mail", appName: "Mail", elements: [ScreenElement(ref: 1, role: "button", label: "Baixar")]))
    try? await Task.sleep(for: .milliseconds(250))
    #expect(await hands.performed.isEmpty)
  }

  @Test func theHandsRestAfterDoingAPieceOfTheSentence() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    var rests = 0
    conversation.onRest = { rests += 1 }
    conversation.preview("rola para baixo e clica")
    await waitUntil { rests > 0 }
    #expect(rests == 1)
  }

  @Test func typesAtThePauseWithoutWaitingForTheEnd() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    conversation.voiceBegan()
    conversation.preview("digita bom dia")
    conversation.mayHaveEnded("Digita bom dia.")
    await waitUntil { await !hands.performed.isEmpty }
    #expect(await hands.performed == [.type("bom dia")])
    conversation.ended("Digita bom dia tudo bem")
    await waitUntil { await hands.performed.count == 2 }
    #expect(await hands.performed == [.type("bom dia"), .type(" tudo bem")])
  }

  @Test func anOrderFromTheRoomIsNotStartedEarly() async {
    let hands = FakeHands([mail]), conversation = conversation(hands)
    conversation.needsName = { true }
    conversation.preview("rola para baixo e clica")
    #expect(await isQuiet())
    #expect(await hands.performed.isEmpty)
  }
}
