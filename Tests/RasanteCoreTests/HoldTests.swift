import Foundation
import Synchronization
import Testing
@testable import RasanteCore

@MainActor private final class Board: Display {
  private(set) var shown: [String] = []
  var isTyping = false
  var isAsking: Bool { false }
  func show(_ text: String, hidingAfter delay: Duration?) { shown.append(text) }
  func ask(_ question: String) async -> Bool { false }
  func answerQuestion(_ isAccepted: Bool) {}
}

private struct Quiet: Companion { func confirm(_ question: String) async -> Bool { false } }

private actor SlowHands: Hands {
  private(set) var performed: [HandAction] = []
  private let screen: Snapshot
  private var isHeld: Bool
  init(_ screen: Snapshot, isHeld: Bool = false) { (self.screen, self.isHeld) = (screen, isHeld) }
  func letGo() { isHeld = false }
  func frontmostAppID() -> String { screen.appID }
  func snapshot() -> Snapshot { screen }
  func perform(_ action: HandAction) async throws {
    performed.append(action)
    try await Task.sleep(for: .milliseconds(300))
    while isHeld { try await Task.sleep(for: .milliseconds(2)) }
  }
}

private struct Wanderer: Companion {
  let hands: FakeHands, followUps: FollowUps, then: Snapshot

  func confirm(_ question: String) async -> Bool { true }

  func paused() async {
    await hands.bringToFront(then)
    followUps.resume()
  }
}

private final class Saver: Brain {
  private let requests = Mutex(0), first: PlanLine?, whileThinking: @Sendable () async -> Void

  init(first: PlanLine? = nil, whileThinking: @escaping @Sendable () async -> Void = {}) { (self.first, self.whileThinking) = (first, whileThinking) }

  var asked: Int { requests.withLock(\.self) }

  func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, Error> {
    let isFirst = requests.withLock {
      $0 += 1
      return $0 == 1
    }
    let button = request.snapshot.elements.first { $0.label == "Salvar" }, start = first ?? button.map { .step(.clickRef($0.ref)) }
    return AsyncThrowingStream { stream in
      Task {
        if isFirst { await whileThinking() }
        if request.history.isEmpty, let start { stream.yield(start) }
        stream.yield(.done("Salvei."))
        stream.finish()
      }
    }
  }
}

private actor Pages: Hands {
  private let pages: [String: [String]], delay: Duration, onClick: @Sendable (String) async -> Void
  private var page = "Lista"
  private(set) var clicked: [String] = []

  init(_ pages: [String: [String]], delay: Duration, onClick: @escaping @Sendable (String) async -> Void) { (self.pages, self.delay, self.onClick) = (pages, delay, onClick) }

  func frontmostAppID() -> String { "local.loja" }
  func peek() -> Snapshot? { snapshot() }
  func snapshot() -> Snapshot {
    Snapshot(appID: "local.loja", appName: "Loja", windowTitle: "Loja", elements: (pages[page] ?? []).enumerated().map { ScreenElement(ref: $0.offset + 1, role: "button", label: $0.element) })
  }

  func perform(_ action: HandAction) {
    guard case .press(let ref, _) = action, let label = pages[page]?[ref - 1] else { return }
    clicked.append(label)
    let next = label == "Voltar" ? "Lista" : pages[label] == nil ? page : label
    Task { await onClick(label) }
    Task {
      try? await Task.sleep(for: delay)
      page = next
    }
  }
}

@MainActor struct HoldTests {
  private let board = Board()
  private let shop = Snapshot(appID: "local.loja", appName: "Loja", elements: [
    ScreenElement(ref: 1, role: "button", label: "Salvar"), ScreenElement(ref: 2, role: "button", label: "Filtrar"),
  ])
  private let walk = [PlanLine.step(.scroll(.down)), .step(.scroll(.up)), .step(.scroll(.down)), .step(.scroll(.up)), .done("Arrumei.")]
  private let sequence: Heard = "rola para baixo, clica em Filtrar, rola para cima e clica em Salvar"

  private func conversation(_ hands: any Hands, _ brain: any Brain, patience: Duration = .zero) -> Conversation {
    Conversation(parser: ReflexParser(installedApps: ["Mail"]), hands: hands, brain: brain, display: board, patience: patience)
  }

  private func say(_ heard: Heard, to conversation: Conversation) {
    conversation.voiceBegan()
    conversation.ended(heard)
  }

  @Test(arguments: ["não continua", "não pode continuar", "Não, não continua", "não segue"]) func askingNotToGoOnIsAPause(_ said: String) {
    #expect(Control(Heard(said)) == .pause)
  }

  @Test func oneReadingWithTheNoIsEnough() {
    #expect(Control(Heard(sentence: Reading("continua"), dictation: Reading("não continua"))) == .pause)
  }

  @Test func aPausedRequestStaysStillWhenToldNotToGoOn() async {
    let hands = SlowHands(shop, isHeld: true), subject = conversation(hands, FakeBrain([walk, [.step(.clickRef(1)), .done("Arrumei.")]]))
    say("arruma as mensagens de ontem", to: subject)
    await waitUntil { await hands.performed.count == 1 }
    say("Espera", to: subject)
    await hands.letGo()
    await waitUntil { board.shown.last?.contains("Pausado") == true }
    say("não continua", to: subject)
    try? await Task.sleep(for: .milliseconds(700))
    #expect(await hands.performed.count == 1)
    subject.interrupt()
  }

  @Test func aRunningRequestHoldsWhenToldNotToGoOn() async {
    let hands = SlowHands(shop), subject = conversation(hands, FakeBrain([walk]))
    say("arruma as mensagens de ontem", to: subject)
    await waitUntil { await hands.performed.count == 1 }
    say("não pode continuar", to: subject)
    try? await Task.sleep(for: .milliseconds(1000))
    #expect(await hands.performed.count < 3)
    subject.interrupt()
  }

  @Test(arguments: ["para, para", "Para! Para!", "não, para", "opa, para", "para já", "ei, para tudo", "cancela, cancela", "tá bom, pode parar"])
  func stoppingInAHurryStopsASequence(_ said: String) async {
    let hands = SlowHands(shop), subject = conversation(hands, FakeBrain([[.done("")]]))
    say(sequence, to: subject)
    await waitUntil { await hands.performed.count == 1 }
    say(Heard(said), to: subject)
    try? await Task.sleep(for: .milliseconds(1000))
    #expect(await hands.performed.count < 3)
  }

  @Test(arguments: ["Parei", "Parece", "Pra", "Chega", "Já chega"]) func aStopHeardWrongStillStopsTheWork(_ said: String) async {
    let hands = SlowHands(shop), subject = conversation(hands, FakeBrain([walk]))
    say("arruma as mensagens de ontem", to: subject)
    await waitUntil { await hands.performed.count == 1 }
    say(Heard(said), to: subject)
    await waitUntil { !subject.isWorking }
    #expect(!subject.isWorking)
    #expect(await hands.performed.count < 3)
  }

  @Test(arguments: ["Parei", "Parece"]) func withNothingToStopItIsJustSpeech(_ said: String) async {
    let brain = FakeBrain([[.ignore]]), subject = conversation(SlowHands(shop), brain)
    say(Heard(said), to: subject)
    await waitUntil { !brain.requests.isEmpty }
    #expect(brain.requests.count == 1)
  }

  @Test func whatIsWrittenIsTakenAsItIs() async {
    let hands = SlowHands(shop), brain = FakeBrain([walk, [.done("Arrumei.")]]), subject = conversation(hands, brain)
    say("arruma as mensagens de ontem", to: subject)
    await waitUntil { await hands.performed.count == 1 }
    subject.wrote("Parece")
    await waitUntil { brain.requests.count > 1 }
    #expect(brain.requests.last?.later == ["Parece"])
    subject.interrupt()
  }

  @Test func theFirstSoundOfAStopAlreadyHoldsTheHands() async {
    let hands = SlowHands(shop), subject = conversation(hands, FakeBrain([walk]))
    say("arruma as mensagens de ontem", to: subject)
    await waitUntil { await hands.performed.count == 1 }
    subject.voiceBegan()
    subject.preview("Para")
    try? await Task.sleep(for: .milliseconds(900))
    #expect(await hands.performed.count < 3)
    subject.ended("Para a Ana também")
    await waitUntil { await hands.performed.count >= 3 }
    #expect(await hands.performed.count >= 3)
    subject.interrupt()
  }

  @Test(arguments: ["para baixo", "para a Ana", "não para de chover", "para de olhar", "para o Bruno também", "não", "opa", "já", "tá bom"])
  func otherWordsWithParaDoNotStop(_ said: String) {
    #expect(ReflexParser(installedApps: []).parse(said) != .stop)
  }

  @Test(arguments: [true, false]) func nothingIsClickedAfterAWaitOrACorrection(isPause: Bool) async {
    let followUps = FollowUps(), hands = Pages(["Lista": ["Ana"], "Ana": ["Arquivar"]], delay: .milliseconds(600)) { _ in
      try? await Task.sleep(for: .milliseconds(80))
      if isPause { followUps.pause() } else { followUps.add("não, essa não") }
    }
    let brain = FakeBrain([[.step(.clickRef(1)), .step(.click("Arquivar")), .done("Arquivei.")], [.done("Certo.")]])
    let run = Task { await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Quiet(), patience: .milliseconds(1000)).run("tira a conversa da Ana daqui", followUps: followUps) }
    await waitUntil { await hands.clicked.count == 1 }
    try? await Task.sleep(for: .milliseconds(1400))
    #expect(await hands.clicked == ["Ana"])
    run.cancel()
    _ = await run.value
  }

  @Test func aWalkThroughTheListStopsWhereItIs() async {
    let followUps = FollowUps(), hands = Pages(["Lista": ["Básico", "Médio"], "Básico": ["Custa 90 reais", "Voltar"], "Médio": ["Custa 45 reais", "Voltar"]], delay: .milliseconds(600)) {
      guard $0 == "Voltar" else { return }
      try? await Task.sleep(for: .milliseconds(50))
      followUps.pause()
    }
    let brain = FakeBrain([[.tour(["Básico", "Médio"])], [.done("Médio.")]])
    let run = Task { await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Quiet(), patience: .seconds(5)).run("compara o preço dos planos dessa página", followUps: followUps) }
    for _ in 0..<3 { await waitUntil { followUps.isPaused } }
    #expect(followUps.isPaused)
    try? await Task.sleep(for: .milliseconds(1300))
    #expect(await hands.clicked == ["Básico", "Voltar"])
    run.cancel()
    _ = await run.value
  }

  @Test func theLocalStartAlsoWaits() async {
    let followUps = FollowUps(), hands = Pages(["Lista": ["Pedido 975"], "Pedido 975": ["Marcar como conferido", "Arquivar"]], delay: .milliseconds(600)) { _ in
      try? await Task.sleep(for: .milliseconds(50))
      followUps.pause()
    }
    let run = Task {
      await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: FakeBrain([[.done("Certo.")]]), companion: Quiet(), patience: .milliseconds(1500))
        .run("Abre o pedido 975, clica em Arquivar e escreve no recado o que ficou faltando", followUps: followUps)
    }
    for _ in 0..<3 { await waitUntil { followUps.isPaused } }
    #expect(followUps.isPaused)
    try? await Task.sleep(for: .milliseconds(1300))
    #expect(await hands.clicked == ["Pedido 975"])
    run.cancel()
    _ = await run.value
  }

  @Test(arguments: ["pausa", "pause", "pausar"]) func aLonePauseIsAnOrderForTheScreen(_ said: String) async {
    let brain = FakeBrain([[.step(.clickRef(1)), .done("Pausei.")]])
    let subject = conversation(SlowHands(Snapshot(appID: "com.spotify.client", appName: "Spotify", elements: [ScreenElement(ref: 1, role: "button", label: "Tocar")])), brain)
    say(Heard(said), to: subject)
    await waitUntil { !brain.requests.isEmpty }
    #expect(!brain.requests.isEmpty)
    subject.interrupt()
  }

  @Test(arguments: ["espera", "calma", "um momento"]) func waitingWithNothingToHoldIsJustTalk(_ said: String) async {
    let brain = FakeBrain([[.done("")]]), subject = conversation(SlowHands(shop), brain)
    say(Heard(said), to: subject)
    try? await Task.sleep(for: .milliseconds(60))
    #expect(brain.requests.isEmpty)
  }

  private let moved = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 101, role: "button", label: "Voltar"), ScreenElement(ref: 102, role: "button", label: "Salvar")])

  private func engine(_ hands: FakeHands, _ brain: Saver, _ followUps: FollowUps, then: Snapshot? = nil) -> Engine {
    Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Wanderer(hands: hands, followUps: followUps, then: then ?? moved), patience: .zero)
  }

  @Test(arguments: ["clica em Salvar", "arruma o pedido de ontem para mim"], [false, true])
  func whatWasSeenBeforeThePauseIsSeenAgain(_ said: String, isAnticipated: Bool) async {
    let hands = FakeHands([shop]), followUps = FollowUps(), brain = Saver(), engine = engine(hands, brain, followUps)
    let early = isAnticipated ? engine.anticipate(Heard(said), labels: ["Filtrar"]) : nil
    #expect((early != nil) == isAnticipated)
    if isAnticipated { await waitUntil { brain.asked > 0 } }
    followUps.pause()
    _ = await engine.run(Heard(said), early: early, followUps: followUps)
    #expect(await hands.performed == [.press(102)])
  }

  @Test func whatLeftTheScreenDuringThePauseIsNotClicked() async {
    let hands = FakeHands([shop]), followUps = FollowUps(), brain = Saver()
    let engine = engine(hands, brain, followUps, then: Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 101, role: "button", label: "Voltar")]))
    let early = engine.anticipate("clica em Salvar", labels: ["Filtrar"])
    await waitUntil { brain.asked > 0 }
    followUps.pause()
    _ = await engine.run("clica em Salvar", early: early, followUps: followUps)
    #expect(await hands.performed.isEmpty)
  }

  @Test func aWalkThatWaitedLooksAgain() async {
    let hands = FakeHands([shop]), followUps = FollowUps(), brain = Saver(first: .tour(["Salvar"])) { followUps.pause() }
    _ = await engine(hands, brain, followUps).run("compara o preço dos planos dessa página", followUps: followUps)
    #expect(await hands.performed == [.press(102)])
  }

  @Test func whatYouFoundDuringThePauseEndsTheSearch() async {
    let hands = FakeHands([shop]), followUps = FollowUps(), brain = Saver(first: .seek(.down, until: ["Pedido 981"])) { followUps.pause() }
    let then = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 101, role: "text", label: "Pedido 981")])
    _ = await engine(hands, brain, followUps, then: then).run("vai descendo até o pedido de ontem", followUps: followUps)
    #expect(await hands.performed.isEmpty)
  }

  @Test(arguments: [nil, PlanLine.tour(["Salvar"])]) func aPauseThatEndsWhileTheModelThinksAlsoCounts(first: PlanLine?) async {
    let hands = FakeHands([shop]), followUps = FollowUps(), moved = moved
    let brain = Saver(first: first) {
      followUps.pause()
      await hands.bringToFront(moved)
      followUps.resume()
    }
    _ = await engine(hands, brain, followUps).run("arruma o pedido de ontem para mim", followUps: followUps)
    #expect(await hands.performed == [.press(102)])
  }

  @Test func aWordThatOnlySoundedLikeAPauseCostsNothing() async {
    let hands = FakeHands([shop]), followUps = FollowUps()
    let brain = Saver {
      followUps.hold()
      followUps.resume()
    }
    _ = await engine(hands, brain, followUps).run("arruma o pedido de ontem para mim", followUps: followUps)
    let calm = Saver()
    _ = await engine(FakeHands([shop]), calm, FollowUps()).run("arruma o pedido de ontem para mim")
    #expect(await hands.performed == [.press(1)])
    #expect(brain.asked == calm.asked)
  }
}
