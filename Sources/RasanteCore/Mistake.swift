public enum Mistake: String, Codable, CaseIterable, Sendable {
  case hearing = "voz", meaning = "interpretação", planning = "planejamento", acting = "execução"

  public init(said: String, heard: [[String]]?, measures: [Measure], shouldAct: Bool = true) {
    if let heard, !Self.isSame(said, heard) {
      self = .hearing
    } else if !shouldAct {
      self = .meaning
    } else if measures.contains(where: { $0.failures + $0.unseen > 0 || $0.outcome == "failed" }) {
      self = .acting
    } else {
      self = measures.contains { $0.rounds > 0 && $0.actions > 0 } ? .planning : .meaning
    }
  }

  public static func summary(_ mistakes: [Mistake]) -> String {
    let counts = allCases.compactMap { cause in
      let times = mistakes.count { $0 == cause }
      return times == 0 ? nil : "\(times) de \(cause.rawValue)"
    }
    return counts.isEmpty ? "Nenhum erro." : "Erros: \(counts.joined(separator: ", "))."
  }

  private static func isSame(_ said: String, _ heard: [[String]]) -> Bool {
    let whole = sounds(said.replacing(/\[\[.*?\]\]/, with: " "))
    let ends = heard.reduce([0]) { places, readings in
      places.flatMap { place in
        readings.compactMap { reading in
          let part = sounds(reading)
          return whole.dropFirst(place).starts(with: part) ? place + part.count : nil
        }
      }
    }
    return ends.contains(whole.count)
  }

  private static func sounds(_ text: String) -> [String] {
    let spoken = words(text)
    return spoken.drop { $0 == "rasante" }.map { word in ReflexParser.amounts[word].map(String.init) ?? word }
  }
}
