import Foundation
import RasanteCore

/// Se um passo mudou alguma coisa. Quem responde é o próprio app ou, quando ele não sabe dizer, a foto do lugar.
enum Effect {
  private static let limit = Duration.milliseconds(650), pause = Duration.milliseconds(12), longestPause = Duration.milliseconds(48)
  private static let answersBeforePhoto = 3, timeBeforePhoto = Duration.milliseconds(45)

  static func confirm(isolation: isolated (any Actor)? = #isolation, within limit: Duration = limit, says: () -> Bool?, hasChanged: () async -> Bool?,
                      finally: () -> String? = { nil }) async throws {
    let start = ContinuousClock.now, deadline = start + limit
    var hasLooked = false, hasSeen = false, asked = 0, photos = 0, pause = pause
    func look() async -> Bool {
      photos += 1
      let answer = await hasChanged()
      if answer == false { hasLooked = true }
      hasSeen = answer == true
      return hasSeen
    }
    repeat {
      if asked > 0 {
        try await Task.sleep(for: pause)
        pause = min(pause * 1.5, longestPause)
      }
      asked += 1
      let said = says()
      if said == true { return }
      if said == false { hasLooked = true }
      if !hasSeen, said == nil || asked > answersBeforePhoto || .now - start > timeBeforePhoto, await look(), finally() == nil { return }
    } while .now < deadline
    if photos == 0, await look(), finally() == nil { return }
    if let found = finally() { throw UnexpectedValue(found: found) }
    if hasLooked, !hasSeen { throw UnconfirmedEffect() }
  }

  static func other(_ asked: String, now: String?) -> String? {
    guard let now else { return nil }
    let (wanted, shown) = (plain(asked), plain(now))
    if shown.isEmpty || numbers(asked) == numbers(now) && letters(shown, .letters) == letters(wanted, .letters) { return nil }
    if let first = amount(asked), let second = amount(now) { return first == second ? nil : now }
    return shown.contains(wanted) ? nil : now
  }

  private static func plain(_ text: String) -> String {
    String(text.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: nil).unicodeScalars.filter(CharacterSet.alphanumerics.contains).map(Character.init))
  }

  private static func letters(_ text: String, _ set: CharacterSet) -> String { String(text.unicodeScalars.filter(set.contains).map(Character.init)) }

  private static func numbers(_ text: String) -> [Int] { text.split { !$0.isNumber }.compactMap { Int($0) } }

  private static func amount(_ text: String) -> Double? {
    let digits = text.filter { $0.isNumber || $0 == "," || $0 == "." }
    guard digits.contains(where: \.isNumber), !text.contains(where: { $0.isLetter && !"rR$".contains($0) }) else { return nil }
    let parts = digits.split(whereSeparator: { ",.".contains($0) }).map(String.init)
    guard let last = parts.last, parts.count > 1, last.count < 3 else { return Double(parts.joined()) }
    return Double(parts.dropLast().joined() + "." + last)
  }

  /// O campo ficou com o texto? nil quando ele mudou, mas conta o que tem de outro jeito.
  static func isFilled(with text: String, from old: String?, now: String?) -> Bool? {
    guard let now else { return nil }
    if letters(now) == letters(text) { return true }
    return now == old ? false : nil
  }

  /// Editores e conversas devolvem quebras de linha, espaços e marcas que ninguém digitou.
  private static func letters(_ text: String) -> String {
    let invisible: Set<Unicode.Scalar> = ["\u{200B}", "\u{FEFF}", "\u{FFFC}"]
    return String(String.UnicodeScalarView(text.unicodeScalars.filter { !$0.properties.isWhitespace && !invisible.contains($0) }))
  }
}
