import Synchronization

public enum Language: String, CaseIterable, Sendable {
  case portuguese = "pt-BR", english = "en-US"

  @TaskLocal public static var here: Language?
  private static let chosen = Mutex(Language.portuguese)

  public static var current: Language {
    get { here ?? chosen.withLock(\.self) }
    set { chosen.withLock { $0 = newValue } }
  }

  public var name: String { self == .english ? "English" : "Português (Brasil)" }

  public static var isEnglish: Bool { current == .english }
}

public func tr(_ portuguese: @autoclosure () -> String, _ english: @autoclosure () -> String) -> String {
  Language.isEnglish ? english() : portuguese()
}

func byLanguage<Value>(_ portuguese: @autoclosure () -> Value, _ english: @autoclosure () -> Value) -> Value {
  Language.isEnglish ? english() : portuguese()
}

struct Worded: Sendable {
  let portuguese: Set<String>
  let english: Set<String>

  init(_ portuguese: Set<String>, english: Set<String>) { (self.portuguese, self.english) = (portuguese, english) }
  init(_ words: Set<String>) { self.init(words, english: words) }

  var words: Set<String> { Language.isEnglish ? english : portuguese }

  func contains(_ word: String) -> Bool { words.contains(word) }
  func isDisjoint(with others: some Sequence<String>) -> Bool { words.isDisjoint(with: others) }
  func isSuperset(of others: some Sequence<String>) -> Bool { words.isSuperset(of: others) }
  func union(_ other: Worded) -> Worded { Worded(portuguese.union(other.portuguese), english: english.union(other.english)) }
  func subtracting(_ other: Worded) -> Worded { Worded(portuguese.subtracting(other.portuguese), english: english.subtracting(other.english)) }
}

struct Phrases: Sendable, Sequence {
  let portuguese: [String]
  let english: [String]

  init(_ portuguese: [String], english: [String]) { (self.portuguese, self.english) = (portuguese, english) }

  var phrases: [String] { Language.isEnglish ? english : portuguese }
  var asWords: Worded { Worded(Set(portuguese), english: Set(english)) }

  func makeIterator() -> IndexingIterator<[String]> { phrases.makeIterator() }
  static func + (_ first: Phrases, _ second: Phrases) -> Phrases { Phrases(first.portuguese + second.portuguese, english: first.english + second.english) }
}
