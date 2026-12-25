struct OpenEnd: Sendable {
  private static let keepers: Set = ["salvar", "gravar", "guardar", "aplicar", "save", "apply"]
  private static let movers = Worded(["continuar", "avancar", "prosseguir", "continue"], english: ["continuar", "avancar", "prosseguir", "continue", "next", "proceed"])
  private static let choices: Set = ["radio", "checkbox", "toggle", "slider", "item"]
  private static let searches: Set = ["busca", "buscar", "filtrar", "filtro", "find", "pesquisa", "pesquisar", "procurar", "search"]

  private(set) var isUnsaved = false
  private(set) var isKept = false
  private(set) var hasLeftAChange = false
  private(set) var hasChanged = false
  private(set) var isSent = false
  private(set) var saved: Save?
  private var isListening = false

  var unanswered: Snapshot? { isKept && isListening ? saved?.before : nil }

  struct Save: Sendable {
    let line: Int
    let before: Snapshot
  }

  private var moved: Set<[String]> = [], refusals: Set<[String]> = []

  var wasRefused: Bool { !refusals.isEmpty }
  var isUntouched: Bool { !hasChanged && moved.isEmpty && !isSent }

  static func isEnding(_ verb: String) -> Bool { keepers.contains(verb) || movers.contains(verb) }

  static func isLast(_ item: ScreenElement) -> Bool {
    item.isEnabled && item.role == "button" && words(item.label).first.map(isEnding) ?? false
  }

  static func isLast(_ step: Step, on screen: Snapshot) -> Bool {
    switch step {
    case .key(let key): KeyCombo(key) == KeyCombo("cmd+s")
    case .click(let name): isLast(ScreenElement(ref: 0, role: "button", label: name))
    case .clickRef(let ref, _): screen.elements.first { $0.ref == ref }.map(isLast) ?? false
    default: false
    }
  }

  mutating func hear(_ step: Step, on screen: Snapshot?, line: Int) {
    let wasUnsaved = isUnsaved
    add(step, on: screen, line: line)
    isUnsaved = isUnsaved && wasUnsaved
  }

  mutating func add(_ step: Step, on screen: Snapshot?, since before: Snapshot? = nil, line: Int) {
    let items = screen?.elements ?? []
    defer {
      if isKept, let screen, Self.isLast(step, on: screen) { (saved, isListening) = (Save(line: line, before: before ?? screen), true) }
    }
    switch step {
    case .fill(let ref, _): if !Self.isSearch(items.first { $0.ref == ref }?.label) { change() }
    case .fillField(let name, _, _): if !Self.isSearch(name) { change() }
    case .type:
      change()
      isSent = step.pressesReturn
    case .key(let key) where KeyCombo(key) == KeyCombo("cmd+s"): keep()
    case .key where step.pressesReturn: isSent = true
    case .clickRef(let ref, _): press(items.first { $0.ref == ref })
    case .click(let name): press(items.first { $0.isEnabled && words($0.label) == words(name) })
    default: break
    }
  }

  func awaits(_ item: ScreenElement) -> Bool {
    let name = words(item.label)
    return moved.contains(name) || isUnsaved && name.first.map(Self.keepers.contains) ?? false
  }

  private mutating func press(_ item: ScreenElement?) {
    guard let item, let verb = words(item.label).first else { return }
    if Self.keepers.contains(verb) { return keep() }
    isKept = false
    if Self.choices.contains(item.role) { return change() }
    if Self.movers.contains(verb) { moved.insert(words(item.label)) } else { hasLeftAChange = hasLeftAChange || isUnsaved }
  }

  func wasRefused(at line: Int) -> Bool { wasRefused && !isKept && saved?.line == line }

  func isSaved(on screen: Snapshot, after passed: [Snapshot]) -> Bool { answer(on: screen, after: passed) == .kept }

  mutating func hearsRefusal(on screen: Snapshot, after passed: [Snapshot], in history: inout [String]) -> Bool {
    isListening = false
    guard let saved, history.indices.contains(saved.line), case .refused(let answer)? = answer(on: screen, after: passed) else { return false }
    history[saved.line] += ": a tela respondeu “\(shortName(answer))”"
    (isUnsaved, isKept) = (true, false)
    refusals.insert(words(answer))
    return true
  }

  private func answer(on screen: Snapshot, after passed: [Snapshot]) -> SaveAnswer? {
    guard isKept, let saved else { return nil }
    return SaveAnswer(on: screen, after: saved.before, since: passed, refusals: refusals)
  }

  private static func isSearch(_ field: String?) -> Bool { field.map { !searches.isDisjoint(with: words($0)) } ?? false }

  private mutating func change() { (isUnsaved, isKept, hasChanged, isSent) = (true, false, true, false) }
  private mutating func keep() { (isUnsaved, isKept, hasChanged) = (false, true, true) }
}

extension Step {
  var pressesReturn: Bool {
    switch self {
    case .key(let key): KeyCombo(key) == KeyCombo("return")
    case .type(let text): text.contains(where: \.isNewline)
    default: false
    }
  }
}
