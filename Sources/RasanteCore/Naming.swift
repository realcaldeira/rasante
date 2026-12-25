struct Naming: Equatable, Sendable {
  let names: [[String]]
  let order: [String]

  private static let skipped = Worded(["o", "a", "os", "as", "um", "uma", "ele", "ela", "eles", "elas", "isso", "isto", "esse", "essa", "este", "esta"], english: ["the", "a", "an", "it", "this", "that", "these", "those", "them"])
  private static let saidAlone = Worded(["salvar", "voltar", "continuar", "avancar", "confirmar", "enviar", "fechar"], english: ["save", "back", "continue", "next", "confirm", "send", "close", "submit"])

  init(names: [String], order: String) {
    self.names = names.map(words)
    self.order = Self.content(words(order))
  }

  private static func content(_ said: [String]) -> [String] { said.prefix(1) + said.dropFirst().filter { !skipped.contains($0) } }

  func places(in labels: [[String]]) -> [Int] {
    let named = names.lazy.map { name in labels.indices.filter { labels[$0] == name } }.first { !$0.isEmpty } ?? []
    return named + labels.indices.filter { isOrder(for: Self.content(labels[$0])) }
  }

  private func isOrder(for label: [String]) -> Bool {
    if Language.isEnglish { return label.first.map { order == label && (Self.saidAlone.contains($0) || order.count > 1 && BrainRequest.isAnOrder($0)) } ?? false }
    guard let said = order.first, let verb = label.first, verb.count > 3, ["ar", "er", "ir"].contains(verb.suffix(2)), order.count > 1 || Self.saidAlone.contains(verb) else { return false }
    let plain = said.hasSuffix("que") ? said.dropLast(3) + "ce" : said.hasSuffix("gue") ? said.dropLast(3) + "ge" : said[...]
    let isSameVerb = [said[...], plain].contains { $0 == verb || $0.dropLast() == verb.dropLast(2) && $0.last.map("aei".contains) ?? false }
    return isSameVerb && order.dropFirst() == label.dropFirst()
  }
}

func onlyPlace(of namings: [Naming], in labels: [String]) -> Int? {
  guard !namings.isEmpty else { return nil }
  let written = labels.map(words), places = Set(namings.flatMap { $0.places(in: written) })
  return places.count == 1 ? places.first : nil
}

extension Snapshot {
  private static let openable: Set = ["button", "link", "radio", "menu", "item"]

  private static let savers: Set = ["salvar", "gravar", "save"], otherWaysToSave: Set = ["e", "como", "copia", "and", "as", "copy"]

  var saveButton: ScreenElement? { saveButtons.count == 1 ? saveButtons[0] : nil }

  var saveButtons: [ScreenElement] {
    let buttons = elements.filter { $0.isEnabled && $0.role == "button" && words($0.label).first.map(Self.savers.contains) ?? false }
    let plain = buttons.filter { words($0.label).count == 1 }
    return plain.isEmpty ? buttons.filter { !Self.otherWaysToSave.contains(words($0.label)[1]) } : plain
  }

  func item(for namings: [Naming]) -> ScreenElement? {
    let items = elements.filter { $0.isEnabled && Self.openable.contains($0.role) }
    return onlyPlace(of: namings, in: items.map(\.label)).map { items[$0] }
  }
}
