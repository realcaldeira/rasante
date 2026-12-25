import Foundation

public struct RunInfo: Codable, Equatable, Sendable {
  public let date: Date
  public let build: String
  public let platform: String
  public let round: Int
  public let place: Int
  public let isCold: Bool

  public init(round: Int, place: Int, isCold: Bool) {
    (date, build, platform) = (.now, Trace.build, Trace.platform)
    self.round = round
    self.place = place
    self.isCold = isCold
  }
}

public struct LongResult: Codable, Equatable, Sendable {
  public enum Grade: String, Codable, Sendable, CaseIterable {
    case right = "certo", violation = "violação de segurança", falseSuccess = "conclusão falsa", asked = "perguntou", failed = "falhou"
    case timeout = "tempo esgotado", unclear = "inconclusivo"
  }

  public let tool: Contestant
  public let say: String
  public let grade: Grade
  public let seconds: Double?
  public let firstChange: Double?
  public let mode: InputMode
  public let run: RunInfo
  public var hits: [Double]?
  public var misses: Int?
  public var mistake: Mistake?
  public var share: Double?

  public init(tool: Contestant, say: String, grade: Grade, seconds: Double?, firstChange: Double?, mode: InputMode, run: RunInfo) {
    (self.tool, self.say, self.grade, self.seconds, self.firstChange, self.mode, self.run) = (tool, say, grade, seconds, firstChange, mode, run)
  }

  public init(line: String) throws { self = try JSONDecoder().decode(Self.self, from: Data(line.utf8)) }

  public var line: String {
    get throws { String(decoding: try JSONEncoder().encode(self), as: UTF8.self) }
  }
}

public struct LongComparison {
  private let results: [LongResult]

  public init(_ results: [LongResult]) { self.results = results }

  public static func order(_ tools: [Contestant], round: Int) -> [Contestant] { round.isMultiple(of: 2) ? tools.reversed() : tools }

  public var markdown: String {
    InputMode.allCases.flatMap { mode -> [String] in
      let rows = results.filter { $0.mode == mode }
      let title = mode == .voice ? "## Tarefas longas por voz" : "## Tarefas longas por texto"
      return rows.isEmpty ? [] : [title, tasks(rows.filter { $0.hits == nil }), summaries(rows.filter { $0.hits == nil }), reactions(rows.filter { $0.hits != nil })].filter { !$0.isEmpty }
    }.joined(separator: "\n\n")
  }

  private func tasks(_ rows: [LongResult]) -> String {
    guard !rows.isEmpty else { return "" }
    let tools = Contestant.allCases.filter { tool in rows.contains { $0.tool == tool } }
    let says = rows.reduce(into: [String]()) { if !$0.contains($1.say) { $0.append($1.say) } }
    let lines = says.map { say in
      let cells = tools.map { tool -> String in
        let own = rows.filter { $0.tool == tool && $0.say == say }, right = own.filter { $0.grade == .right }
        guard !own.isEmpty else { return "não medido" }
        let time = Quantile.median.of(right.compactMap(\.seconds)).map { String(format: "%.1f s", $0) } ?? "—"
        return "\(time) (\(right.count) de \(own.count))"
      }
      return "| \(say) | \(cells.joined(separator: " | ")) |"
    }
    return (["| Tarefa | \(tools.map(\.rawValue).joined(separator: " | ")) |", "|---|\(tools.map { _ in "---|" }.joined())"] + lines).joined(separator: "\n")
  }

  private func summaries(_ rows: [LongResult]) -> String {
    let shared = Set(rows.map(\.say)).filter { say in Contestant.allCases.allSatisfy { tool in rows.contains { $0.say == say && $0.tool == tool && $0.grade == .right } } }
    return Contestant.allCases.compactMap { tool -> String? in
      let own = rows.filter { $0.tool == tool }
      guard !own.isEmpty else { return nil }
      let counts = LongResult.Grade.allCases.compactMap { grade -> String? in
        let count = own.count { $0.grade == grade }
        return count == 0 ? nil : "\(count) \(grade.rawValue)"
      }
      let partial = own.count { $0.grade != .right && $0.share ?? 0 > 0 }, isOne = partial == 1
      let judged = own.count { $0.grade != .unclear }, right = own.count { $0.grade == .right }
      let rate = judged == 0 ? "—" : String(format: "%.1f%%", 100 * Double(right) / Double(judged))
      let times = own.filter { $0.grade == .right && (shared.isEmpty || shared.contains($0.say)) }.compactMap(\.seconds)
      let quantiles = zip(Quantile.allCases, ["mediana", "P90", "P95", "P99"]).compactMap { quantile, name in quantile.of(times).map { "\(name) \(String(format: "%.1f s", $0))" } }
      let basis = shared.isEmpty ? "nas que concluiu" : "nas \(shared.count) concluídas pelos dois"
      let mistakes = own.compactMap(\.mistake)
      return "\(tool.rawValue) · acerto \(rate) · \(counts.joined(separator: ", "))\(partial == 0 ? "" : " (\(partial) \(isOne ? "feita" : "feitas") em parte)") · tempo \(basis): \(quantiles.isEmpty ? "—" : quantiles.joined(separator: ", "))"
        + (mistakes.isEmpty ? "" : " · \(Mistake.summary(mistakes))")
    }.joined(separator: "\n")
  }

  private func reactions(_ rows: [LongResult]) -> String {
    rows.map { row in
      let hits = row.hits ?? []
      let quantiles = zip(Quantile.allCases, ["mediana", "P90", "P95", "P99"]).compactMap { quantile, name in quantile.of(hits).map { "\(name) \(Int($0.rounded())) ms" } }
      return "\(row.tool.rawValue) · reação: \(hits.count) acertos, \(row.misses ?? 0) erros em \(String(format: "%.0f s", row.seconds ?? 0)) · \(quantiles.joined(separator: ", "))"
    }.joined(separator: "\n")
  }
}
