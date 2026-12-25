import Darwin
import Foundation
import Synchronization

public struct ModelCall: Codable, Equatable, Sendable {
  public struct Usage: Codable, Equatable, Sendable {
    public var input = 0, output = 0, cacheRead = 0, cacheWrite = 0

    var prompt: Int { input + cacheRead + cacheWrite }
  }

  public internal(set) var model: String
  public internal(set) var isInPlan: Bool?
  public var firstToken: Double?
  public var total = 0.0
  public var usage = Usage()
  var letters = 0

  init(model: String) { self.model = model }

  private enum CodingKeys: CodingKey { case model, isInPlan, firstToken, total, usage }

  public var cost: Double? { isInPlan == true ? 0 : Self.cost(of: usage, model: model) }

  private typealias Price = (input: Double, output: Double, cacheRead: Double, cacheWrite: Double)
  private static let longPrompt = 100_000

  static func cost(of usage: Usage, model: String) -> Double? {
    let price: Price
    switch model {
    case "claude-haiku-5-5": price = usage.prompt > longPrompt ? (0.5, 2.5, 0.05, 0.625) : (0.1, 0.5, 0.01, 0.125)
    case "claude-sonnet-5-5", "claude-sonnet-5-6": price = (2, 10, 0.1, 2.5)
    case "claude-opus-5-6": price = (4, 20, 0.2, 5)
    case "gpt-6-luna": price = (0.1, 0.5, 0.01, 0.1)
    case "gpt-6.1-terra": price = (1, 5, 0.05, 1)
    case "gpt-6.2-sol": price = (2, 10, 0.1, 2)
    case "gpt-6.3-astra": price = (8, 40, 0.4, 8)
    case "gemini-3.5-flash-lite": price = (0.3, 2.5, 0.03, 0.3)
    case "gemini-3.6-flash", "gemini-3.8-flash": price = (1.5, 7.5, 0.15, 1.5)
    default: return nil
    }
    let total = Double(usage.input) * price.input + Double(usage.output) * price.output + Double(usage.cacheRead) * price.cacheRead
      + Double(usage.cacheWrite) * price.cacheWrite
    return total / 1_000_000
  }
}

public struct Measure: Codable, Equatable, Sendable {
  public enum Mode: String, Codable, Sendable { case voice, text }
  public enum Kind: String, Codable, CaseIterable, Sendable {
    case local, model, visual, complex

    var name: String {
      switch self {
      case .local: "local"
      case .model: "com IA"
      case .visual: "visual"
      case .complex: "complexa"
      }
    }
  }
  public enum Stage: String, Codable, CaseIterable, Sendable { case screen, photo, plan, aim, act, confirm, settle }
  public struct Spent: Codable, Equatable, Sendable {
    public var times = 0
    public var total = 0.0
  }

  public let id: String
  public let date: Date
  public let build: String
  public let platform: String
  public let mode: Mode
  public let outcome: String
  public let total: Double
  public let firstPartial: Double?
  public let firstStep: Double?
  public let firstAction: Double?
  public let gaps: [Double]
  public let stages: [String: Spent]
  public let rounds: Int
  public let images: Int
  public let actions: Int
  public let failures: Int
  public let unseen: Int
  public let calls: [ModelCall]
  public let cpu: Double
  public let memory: Double
  public let energy: Double?

  private static let manyRounds = 3, manyActions = 5

  public var kind: Kind {
    if rounds >= Self.manyRounds || rounds > 0 && actions >= Self.manyActions { return .complex }
    if images > 0 { return .visual }
    return rounds > 0 ? .model : .local
  }
  public var isDone: Bool { outcome == "done" }
  public var isRecovered: Bool { isDone && failures + unseen > 0 }
  public var screenReads: Int { stages[Stage.screen.rawValue]?.times ?? 0 }
  public var cost: Double { calls.compactMap(\.cost).reduce(0, +) }
  public var tokens: (input: Int, output: Int) { (calls.map(\.usage.prompt).reduce(0, +), calls.map(\.usage.output).reduce(0, +)) }

  public var line: String {
    get throws {
      let encoder = JSONEncoder()
      encoder.outputFormatting = .sortedKeys
      encoder.dateEncodingStrategy = .iso8601
      return String(decoding: try encoder.encode(self), as: UTF8.self)
    }
  }
}

extension Measure {
  public init(line: String) throws {
    let decoder = JSONDecoder()
    decoder.dateDecodingStrategy = .iso8601
    self = try decoder.decode(Measure.self, from: Data(line.utf8))
  }
}

public final class Trace: Sendable {
  public typealias Stage = Measure.Stage

  @TaskLocal public static var current: Trace?

  private struct State {
    var began: ContinuousClock.Instant?
    var firstPartial: ContinuousClock.Instant?
    var firstStep: ContinuousClock.Instant?
    var acted: [ContinuousClock.Instant] = []
    var stages: [String: Measure.Spent] = [:]
    var rounds = 0, images = 0, failures = 0, unseen = 0
    var calls: [ModelCall] = []
  }

  private let id = UUID().uuidString
  private let mode: Measure.Mode
  private let use = Usage.now
  private let state = Mutex(State())

  public init(mode: Measure.Mode) { self.mode = mode }

  public func begin(after silence: Duration = .zero) { state.withLock { $0.began = .now - silence } }
  func heard() { state.withLock { $0.firstPartial = $0.firstPartial ?? .now } }
  func planned() { state.withLock { $0.firstStep = $0.firstStep ?? .now } }
  func asked(images: Int) {
    state.withLock {
      $0.rounds += 1
      $0.images += images
    }
  }
  func open(_ call: ModelCall) -> Int {
    state.withLock {
      $0.calls.append(call)
      return $0.calls.count - 1
    }
  }
  func update(_ call: ModelCall, at place: Int?) {
    guard let place else { return }
    state.withLock { $0.calls[place] = call }
  }
  public func acted() { state.withLock { $0.acted.append(.now) } }
  func stumbled(unseen: Bool) { state.withLock { if unseen { $0.unseen += 1 } else { $0.failures += 1 } } }

  var actions: Int { state.withLock { $0.acted.count } }

  public func spent(_ stage: Stage, _ time: Duration) {
    state.withLock {
      $0.stages[stage.rawValue, default: Measure.Spent()].times += 1
      $0.stages[stage.rawValue, default: Measure.Spent()].total += time / .milliseconds(1)
    }
  }

  public static func timing<Value>(_ stage: Stage, isolation: isolated (any Actor)? = #isolation, _ work: () async throws -> sending Value) async rethrows -> sending Value {
    guard let current else { return try await work() }
    let start = ContinuousClock.now
    defer { current.spent(stage, .now - start) }
    return try await work()
  }

  public func finish(_ outcome: Outcome) -> Measure {
    let end = ContinuousClock.now, used = Usage.now
    return state.withLock { state in
      let began = state.began ?? end
      func since(_ time: ContinuousClock.Instant?) -> Double? { time.map { ($0 - began) / .milliseconds(1) } }
      return Measure(
        id: id, date: .now, build: Self.build, platform: Self.platform, mode: mode, outcome: outcome.kind, total: (end - began) / .milliseconds(1),
        firstPartial: since(state.firstPartial), firstStep: since(state.firstStep), firstAction: since(state.acted.first),
        gaps: zip(state.acted.dropFirst(), state.acted).map { ($0 - $1) / .milliseconds(1) }, stages: state.stages, rounds: state.rounds,
        images: state.images, actions: state.acted.count, failures: state.failures, unseen: state.unseen, calls: state.calls,
        cpu: used.cpu - use.cpu, memory: used.memory, energy: used.energy - use.energy)
    }
  }

  static let platform = "macOS \(ProcessInfo.processInfo.operatingSystemVersion.majorVersion).\(ProcessInfo.processInfo.operatingSystemVersion.minorVersion)"
  static let build: String = {
    let changed = Bundle.main.executableURL.flatMap { try? $0.resourceValues(forKeys: [.contentModificationDateKey]).contentModificationDate }
    return changed.map { $0.formatted(.iso8601) } ?? "?"
  }()

  private struct Usage {
    let cpu: Double
    let memory: Double
    let energy: Double

    static var now: Usage {
      var info = rusage_info_v6()
      _ = withUnsafeMutablePointer(to: &info) { pointer in
        pointer.withMemoryRebound(to: rusage_info_t?.self, capacity: 1) { proc_pid_rusage(getpid(), RUSAGE_INFO_V6, $0) }
      }
      return Usage(cpu: seconds(info.ri_user_time + info.ri_system_time) * 1000, memory: Double(info.ri_phys_footprint) / 1_048_576,
                   energy: Double(info.ri_energy_nj) / 1_000_000)
    }

    private static func seconds(_ ticks: UInt64) -> Double {
      var base = mach_timebase_info_data_t()
      mach_timebase_info(&base)
      return Double(ticks) * Double(base.numer) / Double(base.denom) / 1_000_000_000
    }
  }
}

struct MeasuredHands: Hands {
  private let hands: any Hands

  init(_ hands: any Hands) { self.hands = hands }

  func frontmostAppID() async -> String { await hands.frontmostAppID() }
  func windowTitle() async -> String { await hands.windowTitle() }
  func snapshot() async throws -> Snapshot { try await Trace.timing(.screen) { try await hands.snapshot() } }
  func peek() async -> Snapshot? { await Trace.timing(.screen) { await hands.peek() } }
  func canSee() async -> Bool { await hands.canSee() }
  func allowSight() async { await hands.allowSight() }
  func look() async throws -> [ScreenPhoto] { try await Trace.timing(.photo) { try await hands.look() } }
  func look(at area: CGRect) async throws -> ScreenPhoto { try await Trace.timing(.photo) { try await hands.look(at: area) } }
  func look(around mouse: CGPoint) async throws -> ScreenPhoto { try await Trace.timing(.photo) { try await hands.look(around: mouse) } }
  func pointer() async -> Pointer? { await hands.pointer() }
  func drawings() async -> [Sketch] { await hands.drawings() }
  func name(at point: CGPoint) async -> String { await hands.name(at: point) }
  func inspect(_ spot: Spot) async throws -> (Spot, ScreenPhoto?) { try await hands.inspect(spot) }
  func painted(_ refs: [Int]) async throws -> [PaintedItem] { try await Trace.timing(.photo) { try await hands.painted(refs) } }
  func shapes(_ name: ShapeName) async throws -> [CGRect] { try await Trace.timing(.photo) { try await hands.shapes(name) } }
  func placeWindow(_ placement: WindowPlacement) async throws { try await measured { try await hands.placeWindow(placement) } }
  func chase(_ chase: Chase, signal: @escaping @Sendable () -> ChaseSignal, mayClick: @escaping @Sendable (String) -> Bool) async throws -> Int? {
    try await hands.chase(chase, signal: signal, mayClick: mayClick)
  }
  func perform(_ action: HandAction) async throws {
    switch action {
    case .clear, .flag, .unflag: try await hands.perform(action)
    default: try await measured { try await hands.perform(action) }
    }
  }

  private func measured(_ work: () async throws -> Void) async throws {
    guard let trace = Trace.current else { return try await work() }
    let before = trace.actions
    do {
      try await work()
      if trace.actions == before { trace.acted() }
    } catch {
      if !(error is CancellationError) { trace.stumbled(unseen: error is UnconfirmedEffect || error is UnexpectedValue) }
      throw error
    }
  }
}

struct MeasuredBrain: Brain {
  private let brain: any Brain

  init(_ brain: any Brain) { self.brain = brain }

  func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, Error> {
    guard let trace = Trace.current else { return brain.plan(for: request) }
    let start = ContinuousClock.now, lines = brain.plan(for: request)
    trace.asked(images: request.photos.count)
    return AsyncThrowingStream { stream in
      let work = Task {
        var isFirst = true
        do {
          for try await line in lines {
            if case .sight = line {
              stream.yield(line)
              continue
            }
            if isFirst { trace.spent(.plan, .now - start) }
            isFirst = false
            if case .step = line { trace.planned() }
            stream.yield(line)
          }
          stream.finish()
        } catch {
          stream.finish(throwing: error)
        }
      }
      stream.onTermination = { _ in work.cancel() }
    }
  }
}
