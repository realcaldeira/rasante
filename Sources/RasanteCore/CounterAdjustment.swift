struct CounterAdjustment {
  let label: String
  let target: Int
  let direction: Int

  init?(_ heard: Heard) {
    guard heard.pending == nil, heard.areEqual,
          let match = fold(heard.sentence.text).wholeMatch(of: /(aumenta|aumente|diminui|diminua|increase|decrease) (?:(?:as?|os?|the) )?([a-z ]+?) (?:para|pra|to) ([a-z]+|[0-9]+)\.?/),
          let target = Int(Numerals.wordsWithDigits(String(match.3)).joined()), target >= 0 else { return nil }
    label = String(match.2)
    self.target = target
    direction = ["aumenta", "aumente", "increase"].contains(match.1) ? 1 : -1
  }

  func read(_ screen: Snapshot) -> (value: Int, button: ScreenElement)? {
    guard !screen.isCut else { return nil }
    let elements = screen.elements
    let labels = elements.indices.filter { elements[$0].role == "text" && fold(elements[$0].label).hasPrefix(label + ":") }
    guard labels.count == 1, let index = labels.first,
          let value = Int(fold(elements[index].label).dropFirst(label.count + 1).drop(while: { $0 == " " })), value >= 0 else { return nil }
    let buttons = elements.dropFirst(index + 1).prefix(2).filter { $0.role == "button" && !$0.isSecure }
    let more = buttons.first { ["aumentar", "increase", "+", "＋"].contains(fold($0.label)) }
    let less = buttons.first { ["diminuir", "decrease", "-", "−"].contains(fold($0.label)) }
    guard let more, let less else { return nil }
    return (value, direction > 0 ? more : less)
  }
}
