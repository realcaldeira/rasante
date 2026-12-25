struct Sound: Equatable, Sendable {
  let letters: [Character]

  private static let spellings: [(String, String)] = [
    ("sh", "x"), ("ch", "x"), ("th", "t"), ("ph", "f"), ("oo", "u"), ("ee", "i"), ("ck", "k"), ("qu", "k"), ("ss", "s"), ("rr", "r"),
    ("lh", "li"), ("nh", "ni"), ("ge", "je"), ("gi", "ji"), ("ce", "se"), ("ci", "si"), ("c", "k"), ("w", "u"), ("y", "i"), ("z", "s"),
    ("h", ""), ("ou", "o"), ("ei", "e"),
  ]
  private static let vowels = Set("aeiou")
  private static let kin: [Set<Character>] = [Set("bp"), Set("td"), Set("kg"), Set("fv"), Set("sxj"), Set("mn"), Set("lru")]

  init(_ words: [String]) {
    var text = words.joined().filter { $0.isLetter || $0.isNumber }
    for (written, spoken) in Self.spellings { text.replace(written, with: spoken) }
    if text.count > 4 { while let last = text.last, Self.vowels.contains(last) { text.removeLast() } }
    letters = text.reduce(into: []) { if $0.last != $1 { $0.append($1) } }
  }

  func distance(to other: Sound) -> Double {
    let longest = max(letters.count, other.letters.count)
    guard longest > 0 else { return 1 }
    var previous = other.letters.reduce(into: [0.0]) { $0.append($0[$0.count - 1] + Self.weight(of: $1)) }
    for letter in letters {
      var current = [previous[0] + Self.weight(of: letter)]
      for (column, target) in other.letters.enumerated() {
        current.append(min(previous[column] + Self.cost(letter, target), previous[column + 1] + Self.weight(of: letter), current[column] + Self.weight(of: target)))
      }
      previous = current
    }
    return previous[other.letters.count] / Double(longest)
  }

  private static func weight(of letter: Character) -> Double { vowels.contains(letter) ? 0.5 : 1 }

  private static func cost(_ first: Character, _ second: Character) -> Double {
    if first == second { return 0 }
    if vowels.contains(first), vowels.contains(second) { return 0.4 }
    return kin.contains { $0.contains(first) && $0.contains(second) } ? 0.4 : 1
  }
}

extension Snapshot {
  private static let farthestSound = 0.45
  private static let mostSounds = 4
  private static let openers = Worded(["clica", "clique", "clicar", "abre", "abra", "abrir", "aperta", "aperte", "seleciona", "escolhe", "marca", "entra", "vai"], english: ["click", "open", "press", "tap", "hit", "select", "choose", "pick", "go", "launch"])
  private static let links = Worded(["em", "no", "na", "nos", "nas", "o", "a", "os", "as", "ai", "de", "do", "da", "aqui", "ou", "com", "para", "pra"], english: ["on", "in", "at", "the", "a", "an", "to", "into", "here", "there", "or", "with", "for", "up"])
  private static let pressable: Set<String> = ["button", "link", "item", "menu", "radio", "toggle", "checkbox", "tab"]

  func soundingLike(_ spoken: [String]) -> [ScreenElement] {
    let names = spoken.compactMap { said -> [String]? in
      let said = words(said)
      guard let opener = said.first, Self.openers.contains(opener) else { return nil }
      let name = said.dropFirst().drop { Self.links.contains($0) }
      return name.isEmpty || name.count > 5 ? nil : Array(name)
    }
    let known = elements.filter { Self.pressable.contains($0.role) && $0.isEnabled && !$0.isSecure && (1...5).contains(words($0.label).count) }
    guard !names.isEmpty, !known.contains(where: { item in names.contains { $0.contains(words(item.label)) } }) else { return [] }
    let heard = names.map(Sound.init)
    let near = known.compactMap { item -> (item: ScreenElement, distance: Double)? in
      let sound = Sound(words(item.label))
      guard let distance = heard.map({ $0.distance(to: sound) }).min(), distance <= Self.farthestSound else { return nil }
      return (item, distance)
    }
    var seen: Set<[String]> = []
    return near.sorted { ($0.distance, $0.item.ref) < ($1.distance, $1.item.ref) }.map(\.item).filter { seen.insert(words($0.label)).inserted }.prefix(Self.mostSounds).map(\.self)
  }
}

extension BrainRequest {
  var soundalikes: [ScreenElement] {
    guard screens == 0, history.isEmpty, pending == nil, watching == nil else { return [] }
    return snapshot.soundingLike([utterance, otherReading].compactMap(\.self))
  }
}
