import Foundation
import Testing
@testable import RasanteCore

private let shop = Snapshot(appID: "local.loja", appName: "Loja", elements: [
  ScreenElement(ref: 1, role: "button", label: "Salvar"), ScreenElement(ref: 2, role: "button", label: "Filtrar"),
])

struct TraceTests {
  @Test func quantilesNeedEnoughSamples() {
    let values = (1...100).map(Double.init)
    #expect(Quantile.median.of(values) == 50.5)
    #expect(Quantile.p90.of(values) == 90)
    #expect(Quantile.p95.of(values) == 95)
    #expect(Quantile.p99.of(values) == 99)
    #expect(Quantile.p99.of(Array(values.prefix(99))) == nil)
    #expect(Quantile.p95.of(Array(values.prefix(19))) == nil)
    #expect(Quantile.p90.of(Array(values.prefix(9))) == nil)
    #expect(Quantile.median.of([3]) == 3)
    #expect(Quantile.median.of([]) == nil)
  }

  @Test func theBillFollowsTheModelAndTheCache() throws {
    let usage = ModelCall.Usage(input: 1_000_000, output: 1_000_000, cacheRead: 1_000_000, cacheWrite: 1_000_000)
    let cost = try #require(ModelCall.cost(of: usage, model: "claude-sonnet-5-6")), expected: Double = 14.6
    #expect(abs(cost - expected) < 0.0001)
    #expect(ModelCall.cost(of: usage, model: "claude-sonnet-5-5") == cost)
    #expect(ModelCall.cost(of: usage, model: "outro") == nil)
  }

  private func measured(_ hands: any Hands, _ brain: FakeBrain, _ said: Heard) async -> Measure {
    let trace = Trace(mode: .text)
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .milliseconds(5))
    let outcome = await Trace.$current.withValue(trace) {
      trace.begin()
      return await engine.run(said)
    }
    return trace.finish(outcome)
  }

  private struct Silent: Companion { func confirm(_ question: String) async -> Bool { true } }

  @Test func aDirectCommandIsLocal() async throws {
    let measure = await measured(FakeHands([shop]), FakeBrain([[.done("")]]), "clica em Filtrar")
    #expect(measure.kind == .local)
    #expect(measure.calls.isEmpty)
    #expect(measure.actions == 1)
    #expect(measure.outcome == "done")
    #expect(measure.screenReads == 1)
    let first = try #require(measure.firstAction)
    #expect(first <= measure.total)
  }

  @Test func theAnswerToASaveIsWaitedForOnce() async {
    let measure = await measured(FakeHands([shop]), FakeBrain([[.done("")]]), "clica em Salvar e clica em Filtrar")
    #expect(measure.actions == 2)
    #expect(measure.stages["settle"]?.times == 1)
  }

  @Test func aTaskWithTheModelCountsCallsActionsAndGaps() async throws {
    let brain = FakeBrain([[.step(.clickRef(1)), .step(.scroll(.down)), .look], [.step(.clickRef(2)), .look], [.done("Pronto.")]])
    let measure = await measured(FakeHands([shop]), brain, "arruma a lista de ontem para mim")
    #expect(measure.kind == .complex)
    #expect(measure.rounds == 3)
    #expect(measure.actions == 3)
    #expect(measure.gaps.count == 2)
    #expect(measure.failures == 0)
    #expect(try #require(measure.firstStep) <= #require(measure.firstAction))
  }

  @Test func whatStartedInTheMiddleOfTheSentenceCountsOnce() async throws {
    let trace = Trace(mode: .text), hands = FakeHands([shop]), parser = ReflexParser(installedApps: [])
    let engine = Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("")]]), companion: Silent())
    let measure = await Trace.$current.withValue(trace) {
      let start = engine.headStart(on: "rola para baixo e clica em Salvar", hasPaused: true)
      let outcome = await engine.run("rola para baixo e clica em Salvar", after: start)
      return trace.finish(outcome)
    }
    #expect(await hands.performed.count == 2)
    #expect(measure.actions == 2)
  }

  @Test func aStumbleIsCounted() async {
    let hands = FakeHands([shop], errors: [StaleElement()]), brain = FakeBrain([[.step(.clickRef(1))], [.step(.clickRef(1)), .done("ok")]])
    let measure = await measured(hands, brain, "arruma a lista de ontem para mim")
    #expect(measure.failures == 1)
    #expect(measure.actions == 1)
    #expect(measure.isRecovered)
  }

  @Test func nothingThatWasSaidOrSeenIsWritten() async throws {
    let brain = FakeBrain([[.step(.clickRef(1)), .done("Segredo da resposta")]])
    let line = try await measured(FakeHands([shop]), brain, "arruma o segredo de ontem").line
    #expect(!line.contains("segredo") && !line.contains("Segredo") && !line.contains("Salvar") && !line.contains("loja"))
    #expect(try Measure(line: line).id.count > 6)
  }

  @Test func theReportSeparatesKindsAndSaysWhenThereIsTooLittle() async throws {
    let measures = await [measured(FakeHands([shop]), FakeBrain([[.done("")]]), "clica em Salvar")]
    let report = MeasureReport(measures).markdown
    #expect(report.contains("| local |"))
    #expect(!report.contains("| complexa |"))
    #expect(report.contains("poucas"))
  }

  @Test func theReportSeparatesColdAndWarmAnswers() {
    let measures = [(0, 900.0), (2600, 500), (2600, 700)].map { cacheRead, time in
      var call = ModelCall(model: "claude-haiku-5-5")
      call.firstToken = time
      call.usage = ModelCall.Usage(input: 900, output: 20, cacheRead: cacheRead, cacheWrite: 0)
      let trace = Trace(mode: .text)
      trace.begin()
      _ = trace.open(call)
      return trace.finish(.done(""))
    }
    let report = MeasureReport(measures).markdown
    #expect(report.contains("| haiku-5-5 | fria | 1 | 900 | poucas | poucas |"))
    #expect(report.contains("| haiku-5-5 | quente | 2 | 600 | poucas | poucas |"))
  }

  @Test func aReportWithoutTheModelHasNoTableOfAnswers() async {
    let measures = await [measured(FakeHands([shop]), FakeBrain([[.done("")]]), "clica em Salvar")]
    #expect(!MeasureReport(measures).markdown.contains("Partida"))
  }

  @Test func theModelCallIsMeasuredFromTheStream() async throws {
    let events = [
      #"data: {"type":"message_start","message":{"usage":{"input_tokens":1200,"cache_read_input_tokens":2600,"output_tokens":1}}}"#,
      #"data: {"type":"content_block_delta","delta":{"type":"text_delta","text":"{\"do\":\"done\",\"text\":\"\"}\n"}}"#,
      #"data: {"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":42}}"#,
    ]
    let brain = ClaudeBrain(credential: { .apiKey("chave") }) { _ in
      (200, AsyncThrowingStream { stream in
        events.forEach { stream.yield($0) }
        stream.finish()
      })
    }
    let trace = Trace(mode: .text)
    try await Trace.$current.withValue(trace) {
      for try await _ in brain.plan(for: BrainRequest(utterance: "oi", snapshot: shop, history: [])) {}
    }
    let call = try #require(trace.finish(.done("")).calls.first)
    #expect(call.model == "claude-haiku-5-5")
    #expect(call.usage == ModelCall.Usage(input: 1200, output: 42, cacheRead: 2600, cacheWrite: 0))
    #expect(call.firstToken != nil)
  }
}
