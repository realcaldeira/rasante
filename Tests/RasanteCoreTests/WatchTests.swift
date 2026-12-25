import Foundation
import Testing
@testable import RasanteCore

@MainActor private final class Screen: Display {
  let isAsking = false, isTyping = false
  private(set) var shown: [String] = [], alerts: [String] = [], goals: [[String]] = [], flashes = 0
  func show(_ text: String, hidingAfter delay: Duration?) { shown.append(text) }
  func ask(_ question: String) async -> Bool { true }
  func answerQuestion(_ isAccepted: Bool) {}
  func alert(_ text: String) { alerts.append(text) }
  func watching(_ goals: [String]) { self.goals.append(goals) }
  func flash() { flashes += 1 }
}

@MainActor struct WatchTests {
  private let shop = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "button", label: "Salvar")])
  private let download = Watch("o download terminar")
  private let screen = Screen()

  private func engine(_ hands: any Hands, _ brain: any Brain) -> Engine {
    Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .zero)
  }
  private struct Silent: Companion { func confirm(_ question: String) async -> Bool { false } }

  private func conversation(_ hands: DrawingHands, _ brain: FakeBrain) -> Conversation {
    Conversation(parser: ReflexParser(installedApps: ["Notas"]), hands: hands, brain: brain, display: screen, patience: .zero)
  }

  private func say(_ heard: Heard, to conversation: Conversation) {
    conversation.voiceBegan()
    conversation.ended(heard)
  }

  /// Olhar é de graça: a IA só recebe a foto quando a tela muda.
  @Test func asksOnlyWhenTheScreenChanges() async {
    let hands = DrawingHands([shop], views: Array(repeating: [view()], count: 30) + [[view(255, count: 50)]])
    let brain = FakeBrain([[.ignore], [.done("O download terminou.")]])
    #expect(await engine(hands, brain).keepWatch(download) == .happened("O download terminou."))
    #expect(brain.requests.count == 2)
    #expect(await hands.looks >= 31)
    #expect(brain.requests.allSatisfy { $0.watching == download && $0.photos.count == 1 })
  }

  @Test func aPasswordAppOnlyPausesTheWatch() async {
    let hands = PeekingHands(shop, refusals: 3), brain = FakeBrain([[.done("")]])
    #expect(await engine(hands, brain).keepWatch(download) == .happened("Aconteceu: o download terminar."))
  }

  @Test func aStoppedWatchEndsAtOnce() async {
    let engine = engine(DrawingHands([shop], views: [[view()]]), FakeBrain([[.ignore]])), watch = download
    let watching = Task { await engine.keepWatch(watch) }
    watching.cancel()
    #expect(await watching.value == .stopped)
  }

  @Test func givesUpWhenTheModelKeepsFailing() async {
    let hands = DrawingHands([shop], views: (0..<40).map { [view(Int16($0 % 2) * 255, count: 50)] })
    guard case .failed = await engine(hands, FailingBrain()).keepWatch(download) else { return #expect(Bool(false)) }
  }

  @Test func tellsAndThenDoesWhatWasAsked() async {
    let hands = DrawingHands([shop], views: [[view()], [view()], [view(255, count: 50)]])
    let brain = FakeBrain([[.watch(Watch("o download terminar", then: "clica em Salvar"))], [.ignore], [.done("Terminou.")]])
    let conversation = conversation(hands, brain)
    say("quando o download terminar clica em Salvar", to: conversation)
    await waitUntil { await hands.performed == [.press(1)] }
    #expect(screen.shown.contains("De olho. Aviso quando o download terminar."))
    #expect(screen.alerts == ["Terminou."])
    #expect(screen.goals == [["o download terminar"], []])
    #expect(await hands.performed == [.press(1)])
    #expect(screen.flashes == 2)
  }

  /// Vigiar não ocupa: dá para pedir outras coisas enquanto isso.
  @Test func otherRequestsGoOnMeanwhile() async {
    let hands = DrawingHands([shop], views: [[view()]]), brain = FakeBrain([[.watch(download)], [.ignore]])
    let conversation = conversation(hands, brain)
    say("me avisa quando o download terminar", to: conversation)
    await waitUntil { screen.goals.count == 1 }
    say("clica em Salvar", to: conversation)
    await waitUntil { await hands.performed == [.press(1)] }
    #expect(await hands.performed == [.press(1)])
    // Esc larga o pedido, não a vigia: essa tecla se usa o dia todo.
    conversation.interrupt()
    #expect(screen.goals == [["o download terminar"]])
    say("para", to: conversation)
    await waitUntil { screen.goals.count == 2 }
    #expect(screen.goals.last == [])
    let looks = await hands.looks
    try? await Task.sleep(for: .milliseconds(60))
    #expect(await hands.looks <= looks + 1)
  }

  @Test func keepsFewWatches() async {
    let hands = DrawingHands([shop], views: [[view()]])
    let brain = GoalBrain(), conversation = Conversation(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, display: screen, patience: .zero)
    for goal in ["um", "outro", "mais um", "o último"] {
      let before = screen.goals.count
      say(Heard("me avisa quando chegar \(goal)"), to: conversation)
      await waitUntil { screen.goals.count > before }
    }
    #expect(screen.goals.last?.count == 3)
    #expect(screen.goals.last?.last?.hasSuffix("o último") == true)
    conversation.forgetWatches()
    #expect(screen.goals.last == [])
  }
}

/// Um app de senhas à vista nas primeiras olhadas.
private actor PeekingHands: Hands {
  private let screen: Snapshot
  private var refusals: Int
  init(_ screen: Snapshot, refusals: Int) { (self.screen, self.refusals) = (screen, refusals) }
  func frontmostAppID() -> String { screen.appID }
  func snapshot() -> Snapshot { screen }
  func perform(_ action: HandAction) {}
  func canSee() -> Bool { true }
  func look() throws -> [ScreenPhoto] {
    refusals -= 1
    if refusals >= 0 { throw SightRefused.passwords }
    return [view()]
  }
}

private struct FailingBrain: Brain {
  func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, any Error> { AsyncThrowingStream { $0.finish(throwing: BrainError.http(500)) } }
}

/// Aceita vigiar o que for pedido e nunca acha que aconteceu.
private struct GoalBrain: Brain {
  func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, any Error> {
    AsyncThrowingStream { stream in
      stream.yield(request.watching == nil ? .watch(Watch(request.utterance)) : .ignore)
      stream.finish()
    }
  }
}
