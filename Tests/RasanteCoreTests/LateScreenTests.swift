import Foundation
import Testing
@testable import RasanteCore

private actor Counter: Hands {
  private(set) var performed: [HandAction] = []
  private var isMarked = false, isSaved = false
  private let delay: Duration?

  init(savesAfter delay: Duration?) { self.delay = delay }

  func frontmostAppID() -> String { "local.loja" }
  func snapshot() -> Snapshot { screen }
  func peek() -> Snapshot? { screen }

  private var screen: Snapshot {
    Snapshot(appID: "local.loja", appName: "Loja", elements: [
      ScreenElement(ref: 1, role: "radio", label: "Urgente", value: isMarked ? "1" : "0"), ScreenElement(ref: 2, role: "button", label: "Salvar"),
    ] + (isSaved ? [ScreenElement(ref: 3, role: "text", label: "Cliente salvo")] : []))
  }

  func perform(_ action: HandAction) {
    performed.append(action)
    if action == .press(1) { isMarked = true }
    guard action == .press(2), let delay else { return }
    Task {
      try? await Task.sleep(for: delay)
      isSaved = true
    }
  }
}

private actor Restless: Hands {
  private(set) var touches = 0, peeks = 0
  private let peekTakes: Duration, canPeek: Bool

  init(peekTakes: Duration = .zero, canPeek: Bool = true) { (self.peekTakes, self.canPeek) = (peekTakes, canPeek) }

  func frontmostAppID() -> String { "local.loja" }
  func snapshot() -> Snapshot { showing("12:00") }
  func perform(_ action: HandAction) { touches += 1 }

  func peek() async -> Snapshot? {
    try? await Task.sleep(for: peekTakes)
    peeks += 1
    return canPeek ? showing("12:00:\(peeks)") : nil
  }

  private func showing(_ time: String) -> Snapshot {
    Snapshot(appID: "local.loja", appName: "Loja", elements: [
      ScreenElement(ref: 1, role: "button", label: "Salvar"), ScreenElement(ref: 2, role: "button", label: "Conferir"), ScreenElement(ref: 3, role: "text", label: time),
    ])
  }
}

private actor Reloading: Hands {
  private struct Stale: Error {}

  private(set) var clicked: [String] = [], reads = 0
  private let shown: [String], returnsAfter: Duration?
  private var isAway = false

  private var labels: [String] { isAway ? ["Mensagens"] + shown : ["Mensagens", "Ana Lima", "Bruno Reis", "Davi Rocha"] }

  init(shows shown: [String], returnsAfter: Duration? = nil) { (self.shown, self.returnsAfter) = (shown, returnsAfter) }

  func frontmostAppID() -> String { "local.loja" }

  func snapshot() -> Snapshot {
    reads += 1
    return Snapshot(appID: "local.loja", appName: "Loja", elements: labels.enumerated().map { ScreenElement(ref: reads * 100 + $0.offset + 1, role: "button", label: $0.element) })
  }

  func perform(_ action: HandAction) throws {
    guard case .press(let ref, _) = action, ref / 100 == reads, labels.indices.contains(ref % 100 - 1) else { throw Stale() }
    clicked.append(labels[ref % 100 - 1])
    guard ref % 100 == 1 else { return }
    isAway = true
    guard let returnsAfter else { return }
    Task {
      try? await Task.sleep(for: returnsAfter)
      isAway = false
    }
  }
}

struct LateScreenTests {
  private struct Silent: Companion { func confirm(_ question: String) async -> Bool { true } }

  private func run(_ hands: any Hands, _ brain: any Brain, patience: Duration = .milliseconds(100), said: Heard = "arruma o cliente de ontem para mim", recent: [String] = []) async -> Outcome {
    await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: patience).run(said, recent: recent)
  }

  private static let save: [PlanLine] = [.step(.clickRef(1)), .step(.clickRef(2)), .look]
  private static let openMessages: [PlanLine] = [.step(.clickRef(101)), .step(.clickRef(102)), .look]

  @Test func anItemOfTheScreenBeforeIsNotWaitedForOnceAnotherPageCame() async {
    let hands = Reloading(shows: ["Ana Lima: Orçamento", "Bruno Reis: Pedido", "Davi Rocha: Reunião"]), brain = FakeBrain([Self.openMessages, [.done("ok")]])
    _ = await run(hands, brain, patience: .milliseconds(400))
    #expect(brain.requests.count == 2)
    #expect(await hands.clicked == ["Mensagens"])
    #expect(await hands.reads < 10)
  }

  @Test func anItemAskedForByNameIsWaitedForWhileThePageComesInPieces() async {
    let hands = Reloading(shows: ["Arquivadas", "Favoritas", "Lixeira"], returnsAfter: .milliseconds(500))
    _ = await run(hands, FakeBrain([[.step(.clickRef(101)), .step(.click("Bruno Reis")), .look], [.done("ok")]]), patience: .milliseconds(400))
    #expect(await hands.clicked == ["Mensagens", "Bruno Reis"])
  }

  @Test func aListThatIsLoadingAgainIsWaitedFor() async {
    let hands = Reloading(shows: ["Carregando", "Cancelar"], returnsAfter: .milliseconds(500))
    _ = await run(hands, FakeBrain([Self.openMessages, [.done("ok")]]), patience: .milliseconds(400))
    #expect(await hands.clicked == ["Mensagens", "Ana Lima"])
  }

  @Test func aSaveThatDidNothingIsToldEvenIfTheStepBeforeItChangedTheScreen() async {
    let brain = FakeBrain([Self.save, [.done("ok")]])
    _ = await run(Counter(savesAfter: nil), brain)
    #expect(brain.requests.dropFirst().first?.history.last?.contains("a tela não mudou") == true)
  }

  @Test func aSaveThatShowedSomethingIsNot() async {
    let brain = FakeBrain([Self.save, [.done("ok")]])
    _ = await run(Counter(savesAfter: .zero), brain, patience: .milliseconds(400))
    #expect(brain.requests.dropFirst().first?.history.last == "clicar em “Salvar”")
    #expect(brain.requests.dropFirst().first?.snapshot.elements.count == 3)
  }

  @Test func aSlowSaveIsWaitedFor() async {
    let brain = FakeBrain([Self.save, [.done("ok")]])
    _ = await run(Counter(savesAfter: .milliseconds(150)), brain, patience: .seconds(3))
    #expect(brain.requests.dropFirst().first?.snapshot.elements.count == 3)
  }

  @Test func onlyAButtonIsExpectedToChangeTheScreen() async {
    let brain = FakeBrain([[.step(.clickRef(1)), .step(.scroll(.down)), .look], [.done("ok")]])
    _ = await run(Counter(savesAfter: nil), brain)
    #expect(brain.requests.dropFirst().first?.history.last == "rolar para baixo")
  }

  @Test func eachAnswerIsComparedWithTheScreenItStartedFrom() async {
    let brain = FakeBrain([Self.save, [.note("visto")], [.done("ok")]])
    _ = await run(Counter(savesAfter: .zero), brain, patience: .milliseconds(400))
    #expect(brain.requests.dropFirst(2).first?.history.last?.contains("a tela não mudou") == true)
  }

  @Test func aPlanMadeBeforeTheScreenReactedIsDropped() async {
    let hands = Counter(savesAfter: .milliseconds(350)), brain = SlowBrain([Self.save, [.step(.clickRef(2)), .look], [.done("ok")]]) { $0 == 2 ? .seconds(5) : .zero }
    #expect(await run(hands, brain) == .done("ok"))
    #expect(await hands.performed == [.press(1), .press(2)])
    #expect(brain.requests.count == 3)
    await waitUntil { !brain.dropped.isEmpty }
    #expect(brain.dropped == [2])
  }

  @Test func whatTheModelSaysOutLoudIsNotYetAPlan() async {
    let hands = Counter(savesAfter: .milliseconds(350))
    let brain = SlowBrain([Self.save, [.sight("Ainda não salvou."), .step(.clickRef(2)), .look], [.done("ok")]]) { $0 == 2 ? .seconds(5) : .zero }
    #expect(await run(hands, brain) == .done("ok"))
    #expect(await hands.performed == [.press(1), .press(2)])
    #expect(brain.requests.count == 3)
  }

  @Test func theCheckGoesAgainWithWhatWasSaidWhenTheScreenReacts() async {
    let brain = SlowBrain([[.step(.clickRef(2)), .done("Salvei o cliente.")], [.done("Salvei.")]]) { $0 == 2 ? .seconds(5) : .zero }
    let outcome = await run(Counter(savesAfter: .milliseconds(350)), brain, said: "agora faz o mesmo com este", recent: ["“Salva o Bruno” → Salvei."])
    #expect(outcome == .done("Salvei."))
    #expect(brain.requests.map(\.claim) == [nil, "Salvei o cliente.", "Salvei o cliente."])
  }

  @Test func aScreenThatNeverRestsDoesNotKeepDroppingPlans() async {
    let hands = Restless(), brain = SlowBrain([Self.save, Self.save, Self.save, Self.save, Self.save, [.done("ok")]]) { $0 == 2 || $0 == 4 ? .seconds(5) : .milliseconds(200) }
    #expect(await run(hands, brain, patience: .zero) == .done("ok"))
    #expect(await hands.touches == 6)
    #expect(brain.requests.count == 6)
    await waitUntil { brain.dropped.count == 2 }
    #expect(brain.dropped == [2, 4])
  }

  @Test func onceThePlanStartsItIsFollowedToTheEnd() async {
    let hands = Restless(), brain = FakeBrain([Self.save, [.step(.clickRef(1)), .step(.scroll(.down)), .look], [.done("ok")]], betweenLines: { try? await Task.sleep(for: .milliseconds(200)) })
    #expect(await run(hands, brain, patience: .zero) == .done("ok"))
    #expect(await hands.touches == 4)
    #expect(brain.requests.count == 3)
  }

  @Test func aLineThatComesDuringAPeekDoesNotWaitForIt() async {
    let brain = SlowBrain([Self.save, [.done("ok")]]) { $0 == 2 ? .milliseconds(200) : .zero }, start = ContinuousClock.now
    #expect(await run(Restless(peekTakes: .seconds(10)), brain, patience: .zero) == .done("ok"))
    #expect(brain.requests.count == 2)
    #expect(.now - start < .seconds(5))
  }

  @Test func handsThatCannotPeekAreNotAskedAgain() async {
    let hands = Restless(canPeek: false), brain = SlowBrain([Self.save, [.done("ok")]]) { $0 == 2 ? .milliseconds(600) : .zero }
    #expect(await run(hands, brain, patience: .zero) == .done("ok"))
    #expect(brain.requests.count == 2)
    #expect(await hands.peeks == 1)
  }

  @Test func stoppingWhileTheScreenIsWatchedEndsTheRequest() async {
    let brain = SlowBrain([Self.save, [.done("ok")]]) { $0 == 2 ? .seconds(60) : .zero }, work = Task { await run(Counter(savesAfter: nil), brain, patience: .zero) }
    await waitUntil { brain.requests.count == 2 }
    try? await Task.sleep(for: .milliseconds(200))
    work.cancel()
    #expect(await work.value == .cancelled)
    await waitUntil { !brain.dropped.isEmpty }
    #expect(brain.dropped == [2])
  }
}

private final class SlowBrain: Brain, @unchecked Sendable {
  private let lock = NSLock(), wait: @Sendable (Int) -> Duration
  private var rounds: [[PlanLine]], received: [BrainRequest] = [], cancelled: [Int] = []

  init(_ rounds: [[PlanLine]], wait: @escaping @Sendable (Int) -> Duration) { (self.rounds, self.wait) = (rounds, wait) }

  var requests: [BrainRequest] { lock.withLock { received } }
  var dropped: [Int] { lock.withLock { cancelled } }

  func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, any Error> {
    let (lines, turn) = lock.withLock {
      received.append(request)
      return (rounds.count > 1 ? rounds.removeFirst() : rounds[0], received.count)
    }
    return AsyncThrowingStream { stream in
      let work = Task {
        let talk = lines.prefix { if case .sight = $0 { true } else { false } }
        talk.forEach { stream.yield($0) }
        do { try await Task.sleep(for: wait(turn)) } catch { return lock.withLock { cancelled.append(turn) } }
        lines.dropFirst(talk.count).forEach { stream.yield($0) }
        stream.finish()
      }
      stream.onTermination = { _ in work.cancel() }
    }
  }
}
