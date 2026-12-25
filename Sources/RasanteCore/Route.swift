import Foundation
import Synchronization

public final class Route: Sendable {
  static let openings = (0..<8).map { String(repeating: "\n", count: $0) }
  private static let tries = 3
  private static let lifetime = Duration.seconds(3600)
  private static let slowdown = 1.25

  private struct State {
    var opening = ""
    var time: Duration?
    var lookedAt: ContinuousClock.Instant?

    func isOld(at now: ContinuousClock.Instant) -> Bool { lookedAt.map { now - $0 >= Route.lifetime } ?? true }
  }

  private let states = Mutex<[String: State]>([:])

  public init() {}

  func opening(for model: String) -> String { states.withLock { $0[model]?.opening ?? "" } }

  func isDue(for model: String, at now: ContinuousClock.Instant = .now) -> Bool {
    states.withLock { $0[model, default: State()].isOld(at: now) }
  }

  func look(for model: String, among count: Int, at now: ContinuousClock.Instant, timing: @escaping @Sendable (String) async -> Duration?) async {
    let current = states.withLock { states -> State? in
      guard states[model, default: State()].isOld(at: now) else { return nil }
      states[model, default: State()].lookedAt = now
      return states[model]
    }
    guard let current else { return }
    if let before = current.time, let time = await Self.best(of: Self.tries, timing: { await timing(current.opening) }), time / before <= Self.slowdown { return }
    let times = await withTaskGroup { group in
      for opening in Self.openings.prefix(count) {
        group.addTask { await (opening, Self.best(of: Self.tries) { await timing(opening) }) }
      }
      return await group.reduce(into: [(opening: String, time: Duration)]()) { found, next in
        if let time = next.1 { found.append((next.0, time)) }
      }
    }
    let quickest = times.min { $0.time < $1.time }
    states.withLock { states in
      guard let quickest else {
        states[model]?.lookedAt = nil
        return
      }
      states[model]?.opening = quickest.opening
      states[model]?.time = quickest.time
    }
  }

  private static func best(of tries: Int, timing: () async -> Duration?) async -> Duration? {
    var times: [Duration] = []
    for _ in 0..<tries {
      guard let time = await timing() else { return nil }
      times.append(time)
    }
    return times.dropFirst().min()
  }
}
