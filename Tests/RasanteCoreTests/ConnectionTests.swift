import Foundation
import Testing
@testable import RasanteCore

struct ConnectionTests {
  private final class FlakyBrain: Brain, @unchecked Sendable {
    private let lock = NSLock()
    private var rounds: [(lines: [PlanLine], error: (any Error)?)]
    private var received: [BrainRequest] = []

    init(_ rounds: [(lines: [PlanLine], error: (any Error)?)]) { self.rounds = rounds }

    var requests: [BrainRequest] { lock.withLock { received } }

    func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, any Error> {
      let round = lock.withLock {
        received.append(request)
        return rounds.count > 1 ? rounds.removeFirst() : rounds[0]
      }
      return AsyncThrowingStream { stream in
        round.lines.forEach { stream.yield($0) }
        stream.finish(throwing: round.error)
      }
    }
  }

  private struct Silent: Companion { func confirm(_ question: String) async -> Bool { true } }

  private let shop = Snapshot(appID: "loja", appName: "Loja", elements: [
    ScreenElement(ref: 1, role: "button", label: "Aumentar"), ScreenElement(ref: 2, role: "button", label: "Continuar"),
  ])

  private func run(_ brain: FlakyBrain, _ hands: FakeHands) async -> Outcome {
    await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .milliseconds(5)).run("arruma o pedido de ontem para mim")
  }

  @Test(arguments: [URLError(.networkConnectionLost), URLError(.timedOut), BrainError.service("overloaded_error"), BrainError.http(529), BrainError.truncated] as [any Error])
  func whatWasDoneSurvivesADropInTheMiddle(error: any Error) async {
    let hands = FakeHands([shop]), brain = FlakyBrain([([.step(.clickRef(1))], error), ([.step(.clickRef(2)), .done("Pronto.")], nil), ([.done("Pronto.")], nil)])
    #expect(await run(brain, hands) == .done("Pronto."))
    #expect(await hands.performed == [.press(1), .press(2)])
    let second = brain.requests.dropFirst().first
    #expect(second?.history.contains { $0.contains("Aumentar") } == true)
    #expect(second?.failures == (error as? BrainError == .truncated ? 1 : 0))
  }

  @Test func aConnectionThatStaysDownEndsTheRequest() async {
    let hands = FakeHands([shop]), brain = FlakyBrain([([], URLError(.notConnectedToInternet))])
    guard case .failed = await run(brain, hands) else {
      Issue.record("devia falhar")
      return
    }
    #expect(brain.requests.count == 3)
    #expect(brain.requests.allSatisfy { $0.failures == 0 })
    #expect(await hands.performed.isEmpty)
  }

  @Test func aProgressBetweenDropsStartsTheCountAgain() async {
    let drop = URLError(.networkConnectionLost)
    let hands = FakeHands([shop]), brain = FlakyBrain([([], drop), ([], drop), ([.step(.clickRef(1)), .look], nil), ([], drop), ([], drop), ([.done("Pronto.")], nil)])
    #expect(await run(brain, hands) == .done("Pronto."))
  }

  @Test func aLoginProblemIsNotAskedAgain() async {
    let hands = FakeHands([shop]), brain = FlakyBrain([([], BrainError.unauthorized)])
    guard case .failed = await run(brain, hands) else {
      Issue.record("devia falhar")
      return
    }
    #expect(brain.requests.count == 1)
  }

  @Test func anAnswerCutTwiceEndsTheRequest() async {
    let brain = FlakyBrain([([], BrainError.truncated)])
    #expect(await run(brain, FakeHands([shop])) == .failed("A resposta do modelo veio cortada."))
    #expect(brain.requests.count == 2)
  }

  @Test func stoppingDoesNotWaitForTheConnection() async {
    let brain = FlakyBrain([([], URLError(.networkConnectionLost))]), hands = FakeHands([shop])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .seconds(60))
    let work = Task { await engine.run("arruma o pedido de ontem para mim") }
    await waitUntil { brain.requests.count == 1 }
    try? await Task.sleep(for: .milliseconds(50))
    let start = ContinuousClock.now
    work.cancel()
    #expect(await work.value == .cancelled)
    #expect(.now - start < .seconds(1))
    #expect(brain.requests.count == 1)
  }
}
