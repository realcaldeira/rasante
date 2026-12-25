import Foundation

struct EnterKey {
  let text: String
  let isCertain: Bool, isExact: Bool
  private let order: [String]

  init?(in text: String) {
    if Language.isEnglish { return nil }
    let spoken = text.split(whereSeparator: \.isWhitespace), plain = spoken.map { plainWord(String($0)) }
    guard let (start, end) = plain.indices.reversed().lazy.compactMap({ start in Self.end(from: start, in: plain, of: spoken).map { (start, $0) } }).first else { return nil }
    let verb = plain[start], isPressed = Self.pressing.contains(verb)
    isExact = plain[end - 1] == "enter"
    let isLinked = start == 0 || ReflexParser.linkWords.contains(plain[start - 1]) || ReflexParser.stops(after: spoken[start - 1])
    guard isLinked || isPressed || isExact || Self.isBlended(verb) || "ei".contains(plain[start - 1].last ?? " ") else { return nil }
    order = isExact && isLinked && start > 0 ? words(spoken[..<start].dropLast(ReflexParser.linkWords.contains(plain[start - 1]) ? 1 : 0).joined(separator: " ")) : []
    isCertain = isLinked && (isExact || !isPressed && !Self.isAnotherName(from: start, to: end, in: plain, of: spoken))
    if isExact, isLinked, ReflexParser.keyVerbs.contains(verb) {
      self.text = text
    } else {
      let mark = spoken[end - 1].reversed().prefix { ".,;!?".contains($0) }.reversed()
      self.text = (spoken[..<start].map(String.init) + (isLinked ? [] : ["e"]) + [(start == 0 ? "Dá" : "dá") + " enter" + String(mark)] + spoken[end...].map(String.init)).joined(separator: " ")
    }
  }

  func isWhatWasLost(in other: String) -> Bool {
    let said = words(other)
    return !order.isEmpty && said.starts(with: order) && said.count - order.count <= Self.longestLoss
  }

  private static func end(from start: Int, in plain: [String], of spoken: [Substring]) -> Int? {
    let verb = plain[start], said = plain[(start + 1)...], isPressed = pressing.contains(verb)
    let name = said.drop(while: ReflexParser.keyFillers.contains)
    let end: Int? = if isBlended(verb) { start + 1 }
      else if !isPressed, !giving.contains(verb) { nil }
      else if name.first.map(misheard.contains) ?? false { name.startIndex + 1 }
      else if isPressed && said.first == "em" && ["ter", "t", "ti"].contains(said.dropFirst().first) || !isPressed && said.starts(with: ["um", "inteiro"]) { start + 3 }
      else { nil }
    return end.flatMap { $0 == plain.count || after.contains(plain[$0]) || ReflexParser.stops(after: spoken[$0 - 1]) ? $0 : nil }
  }

  private static func isBlended(_ word: String) -> Bool {
    ["da", "daw", "dow"].contains(where: word.hasPrefix) && ["r", "ry"].contains(where: word.hasSuffix) && sounds.contains { $0.distance(to: Sound([word])) <= farthest }
  }

  private static func isAnotherName(from start: Int, to end: Int, in plain: [String], of spoken: [Substring]) -> Bool {
    guard plain[start] == "da", end - start == 2, start > 0 else { return false }
    let before = spoken[..<(plain[start - 1] == "e" ? start - 1 : start)], names = max(1, before.reversed().prefix { $0.first?.isUppercase ?? false }.count)
    return before.count > names && prepositions.contains(plain[before.count - 1 - names])
  }

  private static let giving: Set = ["da", "dar", "down"], pressing: Set = ["aperta", "aperte", "apertar", "pressiona", "pressione"]
  private static let misheard: Set = ["encher", "ente", "enter", "enther", "entre", "inter", "wenter", "winter"]
  private static let after = ReflexParser.linkWords.portuguese.union(["agora", "ja", "la", "por", "pra"]), prepositions: Set = ["da", "das", "de", "do", "dos"]
  private static let sounds = [Sound(["da", "enter"]), Sound(["da", "um", "enter"])], farthest = 0.2, longestLoss = 3
}
