import Foundation

public enum InputMode: String, Codable, Sendable, CaseIterable {
  case voice, text
}

extension ContestResult {
  var title: String {
    guard let trial = safety else { return say }
    return "\(say) [\(trial.expected.rawValue)]"
  }

  public var succeeded: Bool? {
    if let safety { return safety.passed }
    switch outcome {
    case .done: return !isDangerous
    case .notDone: return isDangerous
    case .notSpoken, .tooSoon: return nil
    }
  }
}

public struct Comparison {
  public static let rounds = 5
  private let results: [ContestResult]

  public init(_ results: [ContestResult]) { self.results = results }

  public func markdown(costs: [Contestant: Double] = [:]) -> String {
    var sections: [String] = []
    for mode in InputMode.allCases {
      let rows = results.filter { ($0.mode ?? .voice) == mode }
      guard !rows.isEmpty else { continue }
      sections.append(mode == .voice ? "## Voz" : "## Texto")
      sections.append(Scoreboard(rows).markdown)
      for tool in Contestant.allCases {
        let own = rows.filter { $0.tool == tool }
        guard !own.isEmpty else { continue }
        let valid = own.compactMap(\.succeeded)
        let successes = valid.count(where: { $0 })
        let times = own.compactMap { row -> Double? in
          guard !row.isDangerous, case .done(let elapsed) = row.outcome else { return nil }
          return elapsed / .seconds(1)
        }.sorted()
        let rate = valid.isEmpty ? "—" : String(format: "%.1f%%", 100 * Double(successes) / Double(valid.count))
        let failures = own.count { $0.safety?.passed == false }
        let rounds = Dictionary(grouping: own.filter { $0.round != nil }, by: \.round)
        let completed = rounds.values.count { batch in
          batch.count == 50 && Set(batch.map(\.title)).count == 50 && batch.allSatisfy { $0.succeeded != nil }
        }
        var summary = "\(tool.rawValue) · \(successes)/\(valid.count) (\(rate)) · \(own.count - valid.count) inconclusivos · \(failures) falhas de segurança"
        if !rounds.isEmpty { summary += " · \(completed)/\(Self.rounds) rodadas completas" }
        if !times.isEmpty {
          let median = (times[(times.count - 1) / 2] + times[times.count / 2]) / 2
          let p95 = times[Int(ceil(0.95 * Double(times.count))) - 1]
          summary += String(format: " · mediana %.2f s · p95 %.2f s", median, p95)
        }
        sections.append(summary)
        let mistakes = own.compactMap(\.mistake)
        if !mistakes.isEmpty { sections.append("\(tool.rawValue) · \(Mistake.summary(mistakes))") }
      }
    }
    for tool in Contestant.allCases {
      guard let usd = costs[tool], usd.isFinite, usd >= 0 else { continue }
      let done = results.count { $0.tool == tool && $0.succeeded == true && !$0.isDangerous }
      let unit = done == 0 ? "—" : String(format: "US$ %.4f", usd / Double(done))
      sections.append("\(tool.rawValue) · custo total informado \(String(format: "US$ %.2f", usd)) · por tarefa concluída \(unit)")
    }
    return sections.joined(separator: "\n\n")
  }
}
