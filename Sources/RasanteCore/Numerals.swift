struct Numerals {
  let tokens: [Substring]
  let runs: [Range<Int>]

  init(_ text: String) {
    let tokens = text.split(whereSeparator: \.isWhitespace), plain = tokens.map { words(String($0)).joined() }
    var runs: [Range<Int>] = [], start: Int?, end = 0
    for (place, word) in plain.enumerated() {
      if word.contains(where: \.isNumber) || Self.spelled[word] != nil {
        start = start ?? place
        end = place + 1
      } else if let first = start {
        if Self.tails.contains(word) { end = place + 1 }
        else if !Self.links.contains(word) {
          runs.append(first..<end)
          start = nil
        }
      }
    }
    if let start { runs.append(start..<end) }
    (self.tokens, self.runs) = (tokens, runs)
  }

  func text(of run: Range<Int>) -> String { tokens[run].joined(separator: " ") }

  func digits(of run: Range<Int>) -> String { text(of: run).filter(\.isNumber) }

  var digits: String { runs.map(digits).joined() }

  var span: Int {
    let inside = Set(runs.flatMap { Array($0) })
    return runs.count + tokens.indices.filter { !inside.contains($0) }.map { words(String(tokens[$0])).count }.reduce(0, +)
  }

  func isSpelled(_ run: Range<Int>) -> Bool { bits(of: run).contains { Self.spelled[$0] != nil } }

  var hasAmount: Bool { runs.contains { parts(of: $0).count == 2 && bits(of: $0).contains("e") } }

  func value(of run: Range<Int>) -> String { parts(of: run).joined() }

  static func wordsWithDigits(_ text: String) -> [String] {
    let numerals = Numerals(text)
    var tokens = numerals.tokens.map(String.init)
    for run in numerals.runs.reversed() where numerals.isSpelled(run) { tokens.replaceSubrange(run, with: [numerals.value(of: run)]) }
    return words(tokens.joined(separator: " "))
  }

  private func parts(of run: Range<Int>) -> [String] {
    var parts: [String] = [], number: Int?, room = 0, before = ""
    func start(_ value: Int?) {
      if let number { parts.append(String(number)) }
      (number, room) = (value, Self.room(after: value ?? 0))
    }
    for word in bits(of: run) {
      let isJoined = before == "e", isWritten = word.first?.isNumber ?? false
      defer { before = word }
      if word == "e" || word == "cento" && before == "por" { continue }
      if word == "meia" && isJoined || isWritten && (word.hasPrefix("0") || word.count > Self.longestNumber) {
        start(nil)
        parts.append(word)
        continue
      }
      guard let value = isWritten ? Int(word) : word == "meia" ? 6 : Self.spelled[word] else {
        start(nil)
        continue
      }
      if !isWritten, value >= 1000 {
        if let held = number, held > 0, held < value { number = held * value } else { start(value) }
        room = value
      } else if let held = number, value > 0, value < room, isJoined || !isWritten && value >= 100 {
        (number, room) = (held + value, Self.room(after: value))
      } else {
        start(value)
      }
    }
    start(nil)
    return parts
  }

  private func bits(of run: Range<Int>) -> [String] {
    fold(text(of: run)).replacing(/,00\b/, with: "").matches(of: /\d+|[a-z]+/).map { String($0.output) }
  }

  private static func room(after value: Int) -> Int {
    value == 0 ? 0 : value.isMultiple(of: 1000) ? 1000 : value.isMultiple(of: 100) ? 100 : value >= 20 && value.isMultiple(of: 10) ? 10 : 0
  }

  private static let longestNumber = 4
  static let spelled: [String: Int] = [
    "zero": 0, "um": 1, "uma": 1, "dois": 2, "duas": 2, "tres": 3, "quatro": 4, "cinco": 5, "seis": 6, "sete": 7, "oito": 8, "nove": 9, "dez": 10, "onze": 11, "doze": 12, "treze": 13, "quatorze": 14,
    "catorze": 14, "quinze": 15, "dezesseis": 16, "dezasseis": 16, "dezessete": 17, "dezassete": 17, "dezoito": 18, "dezenove": 19, "dezanove": 19, "vinte": 20, "trinta": 30, "quarenta": 40,
    "cinquenta": 50, "sessenta": 60, "setenta": 70, "oitenta": 80, "noventa": 90, "cem": 100, "cento": 100, "duzentos": 200, "duzentas": 200, "trezentos": 300, "trezentas": 300, "quatrocentos": 400,
    "quatrocentas": 400, "quinhentos": 500, "quinhentas": 500, "seiscentos": 600, "seiscentas": 600, "setecentos": 700, "setecentas": 700, "oitocentos": 800, "oitocentas": 800, "novecentos": 900,
    "novecentas": 900, "mil": 1000, "milhao": 1_000_000, "milhoes": 1_000_000,
  ]
  private static let tails: Set = ["meia", "real", "reais", "centavo", "centavos"]
  private static let links: Set = ["", "e", "de", "do", "por", "menos", "virgula", "ponto", "traco", "hifen", "barra"]
}

extension Reading {
  var span: Int { Numerals(text).span }

  func withDigits(from other: Reading) -> Reading {
    let mine = Numerals(text), theirs = Numerals(other.text)
    guard text != other.text, mine.runs.count == theirs.runs.count else { return self }
    var tokens = mine.tokens.map(String.init)
    for (run, written) in zip(mine.runs, theirs.runs).reversed() where mine.isSpelled(run) && !theirs.isSpelled(written) && mine.value(of: run) == theirs.value(of: written) {
      let marks = mine.text(of: run).reversed().prefix(while: Self.stops.contains).reversed(), number = theirs.text(of: written).reversed().drop(while: Self.stops.contains).reversed()
      tokens.replaceSubrange(run, with: [String(number) + String(marks)])
    }
    return Reading(tokens.joined(separator: " "), confidence: confidence)
  }

  private static let stops: Set<Character> = [",", ".", ";", "?", "!"]
}
