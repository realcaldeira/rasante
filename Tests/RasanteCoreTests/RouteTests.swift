import Foundation
import Testing
@testable import RasanteCore

struct RouteTests {
  private struct Sent: Decodable {
    struct Text: Decodable { let text: String }
    struct Message: Decodable { let role: String }
    struct Kind: Decodable, Equatable { let type: String }
    struct Output: Decodable, Equatable { let effort: String }
    let model: String
    let thinking: Kind?
    let outputConfig: Output
    let fallbacks: String?
    let maxTokens: Int
    let stream: Bool?
    let system: [Text]
  }

  private static func sent(_ request: URLRequest) throws -> Sent {
    let decoder = JSONDecoder()
    decoder.keyDecodingStrategy = .convertFromSnakeCase
    return try decoder.decode(Sent.self, from: request.httpBody ?? Data())
  }

  private final class Servers: @unchecked Sendable {
    private let lock = NSLock()
    private let quick: String?, quickFarther: String, gone: String?
    private var bodies: [Data] = []
    init(quick: String?, quickFarther: String = "", gone: String? = nil) { (self.quick, self.quickFarther, self.gone) = (quick, quickFarther, gone) }

    var requests: [Data] { lock.withLock { bodies } }

    func answer(_ request: URLRequest) async throws -> (status: Int, lines: AsyncThrowingStream<String, Error>) {
      let sent = try RouteTests.sent(request)
      lock.withLock { bodies.append(request.httpBody ?? Data()) }
      guard let quick else { throw URLError(.notConnectedToInternet) }
      if sent.model == gone { return (404, AsyncThrowingStream { $0.finish() }) }
      let opening = String(sent.system[0].text.prefix { $0 == "\n" })
      try await Task.sleep(for: .milliseconds(opening == (sent.fallbacks == nil ? quick : quickFarther) ? 5 : 90))
      return (200, AsyncThrowingStream { stream in
        if sent.stream == true { stream.yield(#"data: {"type":"content_block_delta","delta":{"type":"text_delta","text":"{\"do\":\"done\",\"text\":\"Salvo.\"}\n"}}"#) }
        stream.finish()
      })
    }
  }

  private static let notes = Snapshot(appID: "a", appName: "Notas", windowTitle: "Contrato da Ana", elements: [])
  private let request = BrainRequest(utterance: "salva o contrato da Ana", snapshot: notes, history: [])
  private static let long = BrainRequest(utterance: "salva o contrato da Ana", snapshot: notes, history: ["clicar em “Ana”"], screens: 1)
  private static let doubtful = BrainRequest(utterance: "salva o contrato da Ana", snapshot: notes, history: ["clicar em “Ana”"], screens: 1, isInDoubt: true)
  private static let stuck = BrainRequest(utterance: "salva o contrato da Ana", snapshot: notes, history: ["clicar em “Ana”"], failures: 1, screens: 1)

  private func finish(_ brain: ClaudeBrain, _ request: BrainRequest) async throws {
    for try await _ in brain.plan(for: request) {}
  }

  @Test func goesWhereTheAnswerStartsSooner() async throws {
    let quick = Route.openings[2], servers = Servers(quick: quick), route = Route()
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { try await servers.answer($0) }, route: route)
    #expect(route.opening(for: Self.fast) == "")
    await brain.findRoute()
    #expect(route.opening(for: Self.fast) == quick && route.opening(for: Self.middle) == "")
    let request = try ClaudeBrain.urlRequest(for: request, credential: .token("a"), opening: route.opening(for: Self.fast))
    #expect(try Self.sent(request).system[0].text.hasPrefix(quick + "You operate"))
  }

  @Test func looksWithoutSayingAnythingAboutTheUser() async throws {
    let servers = Servers(quick: "")
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { try await servers.answer($0) }, owner: { "Tadeu Quaresma" }, route: Route())
    await brain.findRoute()
    #expect(servers.requests.count == Route.openings.count * 3)
    for body in servers.requests {
      let text = String(decoding: body, as: UTF8.self)
      #expect(text.contains(#""max_tokens":0"#) && !text.contains(#""stream""#) && !text.contains("Quaresma"))
    }
  }

  @Test func looksAgainOnlyAfterAnHour() async {
    let servers = Servers(quick: ""), once = Route.openings.count * 3
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { try await servers.answer($0) }, route: Route())
    let start = ContinuousClock.now
    await brain.findRoute(at: start)
    await brain.findRoute(at: start + .seconds(3500))
    #expect(servers.requests.count == once)
    await brain.findRoute(at: start + .seconds(3700))
    #expect(servers.requests.count > once)
  }

  private actor Watch {
    private var times: [String: Duration]
    private(set) var asked: [String] = []
    init(_ times: [Duration]) { self.times = Dictionary(uniqueKeysWithValues: zip(Route.openings, times)) }

    func set(_ time: Duration, for place: Int) { times[Route.openings[place]] = time }

    func time(_ opening: String) -> Duration? {
      asked.append(opening)
      return times[opening]
    }
  }

  @Test(arguments: [(60, 3, 3), (62, 3, 3), (63, 0, 3 + 4 * 3), (200, 0, 3 + 4 * 3)])
  func itLooksForAnotherOnlyWhenTheOneItHasGotSlow(now: Int, chosen: Int, asked: Int) async {
    let watch = Watch([.milliseconds(90), .milliseconds(80), .milliseconds(70), .milliseconds(50)]), route = Route(), start = ContinuousClock.now
    await route.look(for: Self.middle, among: 4, at: start) { await watch.time($0) }
    #expect(route.opening(for: Self.middle) == Route.openings[3])
    let before = await watch.asked.count
    await watch.set(.milliseconds(now), for: 3)
    await watch.set(.milliseconds(20), for: 0)
    await route.look(for: Self.middle, among: 4, at: start + .seconds(3600)) { await watch.time($0) }
    #expect(route.opening(for: Self.middle) == Route.openings[chosen])
    #expect(await watch.asked.count - before == asked)
    #expect(await watch.asked[before..<(before + 3)].allSatisfy { $0 == Route.openings[3] })
    #expect(!route.isDue(for: Self.middle, at: start + .seconds(7100)) && route.isDue(for: Self.middle, at: start + .seconds(7200)))
  }

  @Test func gettingSlowLittleByLittleIsNoticedToo() async {
    let watch = Watch([.milliseconds(90), .milliseconds(80), .milliseconds(70), .milliseconds(50)]), route = Route(), start = ContinuousClock.now
    for (hour, now) in [50, 60, 72].enumerated() {
      await watch.set(.milliseconds(now), for: 3)
      if hour == 2 { await watch.set(.milliseconds(20), for: 1) }
      await route.look(for: Self.middle, among: 4, at: start + .seconds(3600 * hour)) { await watch.time($0) }
      #expect(route.opening(for: Self.middle) == Route.openings[hour == 2 ? 1 : 3])
    }
  }

  @Test func withoutTheNetworkItKeepsTheOneItHasAndLooksAgainLater() async {
    let servers = Servers(quick: nil), route = Route()
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { try await servers.answer($0) }, route: route)
    await brain.findRoute()
    let once = servers.requests.count
    #expect(route.opening(for: Self.fast) == "")
    await brain.findRoute()
    #expect(servers.requests.count > once)
  }

  @Test func theFirstRequestIsNotHeldByTheSearch() async throws {
    let servers = Servers(quick: Route.openings[1]), route = Route()
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { try await servers.answer($0) }, route: route)
    try await finish(brain, request)
    #expect(try Self.sent(URLRequest(body: servers.requests[0])).stream == true)
    for _ in 0..<200 where route.opening(for: Self.fast).isEmpty { try await Task.sleep(for: .milliseconds(10)) }
    #expect(route.opening(for: Self.fast) == Route.openings[1])
  }

  private static let fast = ClaudeBrain.model(for: BrainRequest(utterance: "salva", snapshot: notes, history: [])), middle = ClaudeBrain.model(for: long)

  @Test func theModelOfLongTasksHasItsOwnRoute() async throws {
    let servers = Servers(quick: Route.openings[2], quickFarther: Route.openings[3]), route = Route()
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { try await servers.answer($0) }, route: route)
    try await finish(brain, Self.long)
    for _ in 0..<200 where route.opening(for: Self.middle).isEmpty { try await Task.sleep(for: .milliseconds(10)) }
    #expect(route.opening(for: Self.middle) == Route.openings[3] && route.opening(for: Self.fast) == "")
    let sent = try servers.requests.map { try Self.sent(URLRequest(body: $0)) }, real = try #require(sent.first), probes = sent.dropFirst()
    #expect(real.stream == true && real.system[0].text.hasPrefix("You operate"))
    #expect(probes.count == 4 * 3 && Set(probes.map { $0.system[0].text }) == Set(Route.openings.prefix(4).map { $0 + real.system[0].text }))
    #expect(probes.allSatisfy { $0.maxTokens == 0 && $0.model == real.model && $0.thinking == real.thinking && $0.outputConfig == real.outputConfig && $0.fallbacks == real.fallbacks })
    try await finish(brain, Self.long)
    #expect(try Self.sent(URLRequest(body: #require(servers.requests.last))).system[0].text == Route.openings[3] + real.system[0].text)
    #expect(servers.requests.count == probes.count + 2)
    await brain.findRoute()
    #expect(route.opening(for: Self.fast) == Route.openings[2] && route.opening(for: Self.middle) == Route.openings[3])
  }

  @Test(arguments: [true, false]) func theSearchForOneModelDoesNotCountForTheOther(startsWithTheLong: Bool) async throws {
    let servers = Servers(quick: Route.openings[2], quickFarther: Route.openings[3]), route = Route()
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { try await servers.answer($0) }, route: route)
    for isLong in [startsWithTheLong, !startsWithTheLong] {
      try await finish(brain, isLong ? Self.long : request)
      for _ in 0..<200 where route.opening(for: isLong ? Self.middle : Self.fast).isEmpty { try await Task.sleep(for: .milliseconds(10)) }
    }
    #expect(route.opening(for: Self.fast) == Route.openings[2] && route.opening(for: Self.middle) == Route.openings[3])
  }

  @Test func theEndOfTheAnswerDoesNotWaitForTheSearch() async throws {
    let servers = Servers(quick: "")
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { request in
      if try Self.sent(request).stream != true { try await Task.sleep(for: .seconds(20)) }
      return try await servers.answer(request)
    }, route: Route())
    let start = ContinuousClock.now
    try await finish(brain, request)
    #expect(.now - start < .seconds(10))
  }

  @Test func theOneThatWasFoundStaysWhenTheNextSearchFails() async {
    let route = Route(), start = ContinuousClock.now, later = start + .seconds(3600)
    await route.look(for: Self.fast, among: Route.openings.count, at: start) { .milliseconds($0 == Route.openings[3] ? 10 : 50) }
    await route.look(for: Self.fast, among: Route.openings.count, at: later) { _ in nil }
    #expect(route.opening(for: Self.fast) == Route.openings[3] && route.isDue(for: Self.fast, at: later))
  }

  @Test func aModelThatIsNoLongerServedIsNotSearched() async throws {
    let servers = Servers(quick: "", gone: Self.middle)
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { try await servers.answer($0) }, route: Route())
    try await finish(brain, Self.long)
    try await Task.sleep(for: .milliseconds(50))
    #expect(servers.requests.count == 2)
  }

  @Test(arguments: [doubtful, stuck]) func theModelsThatAreSeldomUsedAreNotSearched(_ request: BrainRequest) async throws {
    let servers = Servers(quick: ""), route = Route()
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { try await servers.answer($0) }, route: route)
    #expect(![Self.fast, Self.middle].contains(ClaudeBrain.model(for: request)))
    try await finish(brain, request)
    try await Task.sleep(for: .milliseconds(50))
    #expect(servers.requests.count == 1)
  }

  @Test func withoutARouteNothingIsSearched() async throws {
    let servers = Servers(quick: "")
    let brain = ClaudeBrain(credential: { .token("a") }, transport: { try await servers.answer($0) })
    try await finish(brain, request)
    try await Task.sleep(for: .milliseconds(50))
    #expect(servers.requests.count == 1)
  }
}

private extension URLRequest {
  init(body: Data) {
    self.init(url: URL(string: "https://api.anthropic.com/")!)
    httpBody = body
  }
}
