import Foundation

extension ReflexParser {
  static let englishDirections: [String: ScrollDirection] = ["down": .down, "up": .up, "right": .right, "left": .left]
  private static let englishKeys = ["enter": "return", "return": "return", "esc": "esc", "escape": "esc", "tab": "tab", "space": "space", "spacebar": "space", "space bar": "space"]
  private static let exactOpeners = ["go to", "start"], appNounsAtTheEnd = [["app"], ["application"], ["program"]], fieldNounsAtTheEnd = [["field"], ["box"]]
  private static let fieldNames = ["the field called", "the field named", "field called", "field named", "the field", "field"]
  private static let neverNouns: Set = ["click", "scroll"], longestFieldName = 3
  private static let labelVerbs: Set = [
    "accept", "add", "apply", "close", "confirm", "continue", "copy", "delete", "edit", "exit", "finish", "install", "next", "open", "paste", "print", "publish", "quit", "remove", "replace", "reply", "restart",
    "return", "save", "search", "send", "share", "start", "submit", "update", "view",
  ]
  private static let movingVerbs: Set = ["go", "move", "page"], keyNouns: Set = ["key"], particles: Set = ["in", "on"], particleVerbs: Set = ["check", "clock", "log", "opt", "sign", "zoom"]

  static let englishCommands: [String: Step] = {
    let pronouns = ["", " it", " this", " that"], tabs = ["tab"]
    let edits = [("save", "cmd+s"), ("undo", "cmd+z"), ("copy", "cmd+c"), ("cut", "cmd+x"), ("paste", "cmd+v")].flatMap { verb, key in pronouns.map { (verb + $0, Step.key(key)) } }
    let moves = tabs.flatMap { tab in
      [("new \(tab)", "cmd+t"), ("open a new \(tab)", "cmd+t"), ("open new \(tab)", "cmd+t"), ("close \(tab)", "cmd+w"), ("close the \(tab)", "cmd+w"), ("close this \(tab)", "cmd+w"),
       ("next \(tab)", "ctrl+tab"), ("go to the next \(tab)", "ctrl+tab"), ("switch to the next \(tab)", "ctrl+tab"), ("previous \(tab)", "ctrl+shift+tab"),
       ("go to the previous \(tab)", "ctrl+shift+tab"), ("go back to the previous \(tab)", "ctrl+shift+tab"), ("switch to the previous \(tab)", "ctrl+shift+tab")].map { ($0.0, Step.key($0.1)) }
    }
    let drawings = ["the drawings", "the drawing", "the marks", "the mark", "the arrows", "the arrow", "the annotations", "the scribbles"]
    let clearing = ["clear", "clean", "erase", "remove", "wipe"].flatMap { verb in drawings.map { ("\(verb) \($0)", Step.clear) } } + [("clear the screen", .clear), ("clean the screen", .clear)]
    let watching = ["stop looking", "stop watching", "stop looking at the screen", "stop watching the screen"].map { ($0, Step.stopWatching) }
    let selecting = ["select all", "select everything"].map { ($0, Step.key("cmd+a")) }
    let stops = ["stop", "cancel", "never mind", "nevermind"].map { ($0, Step.stop) }
    return Dictionary(edits + moves + clearing + watching + selecting + stops) { first, _ in first }
  }()

  func englishApp(toOpenIn command: String) -> String? {
    func bare(_ name: String) -> String { dropping(Self.appNounsAtTheEnd, fromTheEndOf: dropping(Self.articles, from: name)) }
    if let name = remainder(of: command, after: Self.exactOpeners) { return apps.exact(bare(name)) }
    guard let name = remainder(of: command, after: Self.openVerbs) else { return nil }
    let isLoose = dropping(Self.articles, from: name) == name || dropping(Self.appNounsAtTheEnd, fromTheEndOf: name) != name.trimmingCharacters(in: edgePunctuation)
    return isLoose ? apps.closest(to: bare(name)) : apps.exact(bare(name))
  }

  func englishOpening(in text: String) -> (app: String, rest: String)? {
    guard let rest = remainder(of: text, after: Self.openVerbs) else { return nil }
    let verb = text.dropLast(rest.count), spoken = rest.split(whereSeparator: \.isWhitespace), plain = spoken.map { plainWord(String($0)) }
    guard let end = plain.firstIndex(where: Self.nextRequestWords.contains), end > 0, !waitsForSomething(plain) else { return nil }
    return englishApp(toOpenIn: verb + spoken[..<end].joined(separator: " ").trimmingCharacters(in: edgePunctuation)).map { ($0, spoken[end...].joined(separator: " ")) }
  }

  func englishScroll(_ command: String) -> ScrollDirection? {
    let said = words(command)
    guard let verb = said.first else { return nil }
    let rest = said.dropFirst(), sides = rest.compactMap { Self.englishDirections[$0] }
    guard sides.count < 2, rest.allSatisfy({ Self.scrollFillers.contains($0) || Self.englishDirections[$0] != nil }) else { return nil }
    if Self.movingVerbs.contains(verb) { return rest.first == "down" ? .down : rest.first == "up" ? .up : nil }
    guard Self.rollVerbs.contains(verb) else { return nil }
    return sides.first ?? (rest.contains("more") ? nil : .down)
  }

  func englishKey(in command: String) -> Step? {
    let said = words(command)
    guard let verb = said.first, Self.keyVerbs.contains(verb) else { return nil }
    var name = said.dropFirst().drop(while: Self.keyFillers.contains)
    if name.count > 1, name.last.map(Self.keyNouns.contains) ?? false { name.removeLast() }
    return Self.englishKeys[name.joined(separator: " ")].map(Step.key)
  }

  func englishField(named field: String) -> String? {
    if let name = remainder(of: field, after: Self.fieldNames) { return name }
    let name = dropping(Self.fieldNounsAtTheEnd, fromTheEndOf: withoutTail(field))
    return name == withoutTail(field) ? nil : dropping(Self.articles, from: name)
  }

  func englishChase(in text: String) -> Chase? {
    let said = words(text).joined(separator: " ")
    let coming = /^(?:when|once|whenever|as soon as) (?:the |a |an )?(.+?) (?:appears|appear|shows up|comes up|pops up|is there) (?:please )?(?:click|press|tap)(?: on)?(?: it| that)?$/
    if let match = said.wholeMatch(of: coming) { return once(String(match.1)) }
    let pattern = /^(keep )?(?:click|clicking|press|pressing|tap|tapping)(?: on)? (all |every |each )?(?:of )?(?:the |a |an )?(.+?)(?: (as soon as|when|whenever|every time|each time|as|that) (?:it |they )?(?:appears?|shows? up|comes? up|pops? up))?(?: for (\w+) (seconds?|minutes?))?$/
    guard let match = said.wholeMatch(of: pattern) else { return nil }
    let marker = match.4.map(String.init), isSteady = match.1 != nil || match.2 != nil, comesOnce = ["as soon as", "when"].contains(marker ?? "")
    guard marker != nil || match.1 != nil else { return nil }
    let name = String(match.3)
    guard isOneOrder("click \(name)") else { return nil }
    guard ShapeName(name) != nil else { return comesOnce && !isSteady ? once(name) : nil }
    let seconds = match.5.flatMap { Int($0) ?? Numerals.spelledInEnglish[String($0)] }.map { min($0, Self.mostTime) * (match.6?.hasPrefix("minute") == true ? 60 : 1) }
    return Chase(target: .shape(name), times: comesOnce && !isSteady ? 1 : nil, limit: .seconds(min(seconds ?? Self.usualTime, Self.mostTime)))
  }

  func beginsInEnglish(at index: Int, of plain: [String], after start: Int, hasStop: Bool, isClosed: Bool) -> Bool {
    let word = plain[index], previous = plain[index - 1]
    guard Self.requestVerbs.contains(word) || Self.nounLikeVerbs.contains(word), !joinsTwoNames(at: index, of: plain, after: start), !joinsALabel(at: index, of: plain, after: start, isClosed: isClosed) else { return false }
    if Self.linkWords.contains(previous) || hasStop { return true }
    return Self.neverNouns.contains(word) && !Self.neverBeforeRequest.contains(previous) && index - start > 1
  }

  private func joinsALabel(at index: Int, of plain: [String], after start: Int, isClosed: Bool) -> Bool {
    guard plain[index - 1] == "and", index - start > 2, Self.clickVerbs.contains(plain[start]) || Self.chooseVerbs.contains(plain[start]), Self.labelVerbs.contains(plain[index]) else { return false }
    return isClosed || index == plain.count - 1 || Self.linkWords.contains(plain[index + 1])
  }

  func namesAnEnglishPlace(_ said: [String], at place: Int, isNamed: Bool) -> Bool {
    let name = said[(place + 1)...].drop(while: Self.fieldArticles.contains), before = said[..<place]
    guard let noun = name.first else { return false }
    if name.prefix(Self.longestFieldName).contains(where: Self.containers.contains) { return true }
    let mayBeAField = Self.formFields.contains(noun) && place <= (isNamed ? Self.longValue : Self.shortValue) && Self.talking.isDisjoint(with: before)
    guard Self.textFields.contains(noun) || mayBeAField else { return false }
    let after = name.dropFirst()
    guard place > 0, let next = after.first, !Self.linkWords.contains(next) else { return true }
    return Self.complements.contains(next) && after.count <= Self.shortValue + 1
  }

  func endsInAParticle(_ said: [String]) -> Bool {
    said.count > 1 && Self.particles.contains(said[said.count - 1]) && Self.particleVerbs.contains(said[said.count - 2])
  }
}

private let englishNouns = [["button"], ["checkbox"], ["icon"], ["item"], ["link"], ["menu"], ["option"], ["tab"]]

func withoutEnglishNoun(_ name: String) -> String { dropping(englishNouns, fromTheEndOf: name) }

extension Reading {
  private static let refusing: Set = ["cannot", "cant", "didnt", "doesnt", "dont", "neither", "never", "no", "nor", "not", "without", "wont"]
  private static let contracted: Set = ["aren", "can", "couldn", "didn", "doesn", "don", "hasn", "haven", "isn", "mustn", "shouldn", "wasn", "weren", "won", "wouldn"]

  var hasEnglishNo: Bool {
    let said = words(text)
    return !Self.refusing.isDisjoint(with: said) || zip(said, said.dropFirst()).contains { $1 == "t" && Self.contracted.contains($0) }
  }
}

extension BrainRequest {
  private static var polite: Regex<(Substring, Substring)> { /(?:(?:can|could|would|will) you|you can|i (?:want|need)(?: you)? to|i (?:d|would) like(?: you)? to|let s|let us|go ahead and)(?: just)?(?: go ahead and)? (\w+)/ }
  private static var ending: Regex<Substring> { /(?:sav|clos|creat|complet|continu|stor|finaliz|publish|registr|updat)(?:e|es|ed|ing)?|(?:submit|send|confirm|finish|register|publish|add|post|apply|proceed|record|end)(?:s|es|ed|ting|ing)?|sent|applied|submitted|next|forward|ahead|draft|done/ }
  private static var pressing: Regex<Substring> { /(?:click|press|tapp?|hitt?|push)(?:s|es|ed|ing)?/ }
  private static let writers: Set = ["jot", "note", "type", "write"], tellers: Set = ["answer", "ask", "email", "message", "notify", "reply", "respond", "say", "tell", "text", "warn"]
  private static let quantities: Set = ["a", "an", "some"], leading: Set = ["about", "that", "to"]

  static func englishOrder(in clause: [String]) -> (verb: String, rest: [String])? {
    let start = clause.drop(while: courtesies.contains), said = start.joined(separator: " ")
    guard let wish = said.prefixMatch(of: polite), orders.contains(String(wish.output.1)) else { return nil }
    return (String(wish.output.1), Array(start.dropFirst(wish.output.0.split(separator: " ").count)))
  }

  static func finishesInEnglish(_ said: [String]) -> Bool {
    said.contains { $0.wholeMatch(of: ending) != nil || $0.wholeMatch(of: pressing) != nil } || zip(said, said.dropFirst()).contains { $0 == "go" && $1 == "to" }
  }

  static func asksForEnglishWords(_ clause: [String]) -> Bool {
    clause.indices.contains { place in
      let verb = clause[place], rest = clause[(place + 1)...], isDictated = !dictated.isDisjoint(with: rest)
      guard place == 0 || openings.contains(clause[place - 1]), let next = rest.first else { return false }
      if writers.contains(verb) { return isDictated || !quantities.contains(next) }
      return tellers.contains(verb) && next != "me" && (isDictated || !leading.isDisjoint(with: rest))
    }
  }
}

extension String {
  private static let subjects: [[String]] = [["i", "ll"], ["i", "will"], ["i", "m", "going", "to"], ["i", "am", "going", "to"], ["let", "me"]]
  private static var owing: Regex<(Substring, Substring?, Substring?)> { /(?:still|only) (?:needs?|has|have)(?: you)? to (?:be )?(\w+)|(?:remains|left|missing) (?:is )?to (?:be )?(\w+)/ }
  private static let missing: [[String]] = [["is", "missing"], ["are", "missing"], ["is", "still", "missing"], ["are", "still", "missing"], ["is", "left"], ["are", "left"], ["still", "missing"], ["is", "not", "done"], ["isn", "t", "done"]]
  private static var blind: Regex<(Substring, Substring, Substring?)> { /(?:t|not|cannot|unable|never) (?:to )?(?:be )?(?:able to )?(\w+)(?: (\w+))?/ }
  private static var absent: Regex<Substring> { /(?:there (?:is|s|are|was|were)|has|have|see|found|find) no (?:\w+ )?(?:button|field|option|place|way|link|menu)\b/ }

  var promisesMoreInEnglish: Bool {
    sentences.contains { said in
      said.indices.contains { place in
        (place == 0 || Self.connectors.contains(said[place - 1])) && !said[..<place].contains("that") && Self.subjects.contains { said[place...].starts(with: $0) && said.count > place + $0.count }
      }
    }
  }

  var admitsNotSeeingInEnglish: Bool {
    replacing(",", with: ";").sentences.contains { said in
      let start = said.firstIndex(of: "that") ?? said.endIndex, told = said[..<start].joined(separator: " ")
      if told.contains(Self.absent) { return true }
      return told.matches(of: Self.blind).contains { match in
        Self.findings.contains(String(match.output.1)) && !(match.output.2.map { Self.nobodyElse.contains(String($0)) } ?? false)
      }
    }
  }

  static func leavesAnOrder(_ said: [String], besides restrictions: Restrictions) -> Bool {
    said.joined(separator: " ").matches(of: owing).contains { match in
      guard let verb = (match.output.1 ?? match.output.2).map(String.init) else { return false }
      return restrictions.forbids(.click(verb)) == nil && !["save", "saved", "saving", "apply", "applied", "continue", "proceed"].contains(verb)
    }
  }

  static func saysItIsMissing(_ after: ArraySlice<String>) -> Bool { missing.contains(where: after.starts) }
}

extension Restrictions {
  private static let auxiliaries: Set = ["can", "could", "do", "may", "must", "should", "will", "would"], facts: Set = ["are", "did", "does", "had", "has", "have", "is", "was", "were"]
  private static let shortened = [
    "aren": false, "can": true, "couldn": true, "didn": false, "doesn": false, "don": true, "hadn": false, "hasn": false, "haven": false, "isn": false, "mustn": true, "shouldn": true, "wasn": false, "weren": false,
    "won": true, "wouldn": true,
  ]
  private static let whole = [
    "cannot": true, "cant": true, "couldnt": true, "didnt": false, "doesnt": false, "dont": true, "hasnt": false, "havent": false, "isnt": false, "mustnt": true, "shouldnt": true, "wasnt": false, "wont": true, "wouldnt": true,
  ]
  private static let tellers: Set = ["he", "i", "it", "she", "they", "we", "why"], drafts: Set = ["draft", "drafts"]
  static let negative = "not", factual = "wasnt"

  static func withEnglishNegations(_ spoken: [Word]) -> [Word] {
    var result: [Word] = [], place = spoken.startIndex
    while place < spoken.endIndex {
      let item = spoken[place], next = place + 1 < spoken.endIndex ? spoken[place + 1] : nil
      if let next, !item.endsClause, next.word == "t", let forbids = shortened[item.word] {
        result.append((forbids ? negative : factual, next.endsClause))
        place += 2
      } else if let next, !item.endsClause, next.word == "not", auxiliaries.contains(item.word) || facts.contains(item.word) {
        result.append((auxiliaries.contains(item.word) ? negative : factual, next.endsClause))
        place += 2
      } else if let next, !item.endsClause, next.word == "out", ["check", "checking"].contains(item.word) {
        result.append(("checkout", next.endsClause))
        place += 2
      } else {
        result.append((whole[item.word].map { $0 ? negative : factual } ?? item.word, item.endsClause))
        place += 1
      }
    }
    return result
  }

  static func forbidsAnywhere(_ word: String, after previous: Word?) -> Bool {
    Language.isEnglish && word == negative && !(previous.map { !$0.endsClause && tellers.contains($0.word) } ?? false)
  }

  static func keepsAsDraft(at place: Int, in spoken: [Word]) -> Bool {
    guard drafts.contains(spoken[place].word) else { return false }
    let before = spoken[..<place].map(\.word)
    let openings = [["as"], ["as", "a"], ["as", "the"], ["in"], ["in", "a"], ["in", "the"], ["in", "my"], ["of"]] + (spoken[place].word == "drafts" ? [["to"], ["to", "the"], ["to", "my"]] : [])
    return openings.contains { before.suffix($0.count) == $0[...] }
  }
}
