/// A janela em uso, como o modelo a vê.
public struct Snapshot: Equatable, Sendable {
  public let appID: String
  public let appName: String
  public let windowTitle: String
  public let elements: [ScreenElement]
  /// Se a janela tem mais do que coube na leitura.
  public let isCut: Bool
  public let goesOn: Set<ScrollDirection>

  public init(appID: String, appName: String, windowTitle: String = "", elements: [ScreenElement] = [], isCut: Bool = false, goesOn: Set<ScrollDirection> = []) {
    self.appID = appID
    self.appName = appName
    self.windowTitle = windowTitle
    self.elements = elements
    self.isCut = isCut
    self.goesOn = goesOn
  }

  /// Cada leitura dá números novos aos elementos, então eles não contam.
  func looksLike(_ other: Snapshot) -> Bool {
    appID == other.appID && windowTitle == other.windowTitle && elements.count == other.elements.count
      && zip(elements, other.elements).allSatisfy {
        ($0.role, $0.label, $0.value, $0.isEnabled) == ($1.role, $1.label, $1.value, $1.isEnabled)
      }
  }

  /// O número que tem agora o item que na outra leitura tinha este. nil se não dá para ter certeza de qual é.
  func ref(of old: Int, from before: Snapshot) -> Int? {
    guard let item = before.elements.first(where: { $0.ref == old }), let now = twin(of: item, from: before), isInPlace(now, as: item, on: before) else { return nil }
    // Uma caixa que já não está como ele viu seria marcada ao contrário.
    return ["checkbox", "toggle"].contains(item.role) && now.value != item.value ? nil : now.ref
  }

  func twin(of item: ScreenElement, from before: Snapshot) -> ScreenElement? {
    func twins(_ screen: Snapshot) -> [ScreenElement] { screen.elements.filter { $0.role == item.role && words($0.label) == words(item.label) } }
    let then = twins(before), now = twins(self)
    guard then.count == now.count, let place = then.firstIndex(of: item) else { return nil }
    return now[place]
  }

  func isInPlace(_ item: ScreenElement, as old: ScreenElement, on before: Snapshot) -> Bool {
    guard let here = elements.firstIndex(of: item), let there = before.elements.firstIndex(of: old) else { return true }
    let names = before.elements.map(\.name), times = Dictionary(names.map { ($0, 1) }, uniquingKeysWith: +)
    let marks = names.indices.filter { $0 != there && !before.elements[$0].label.isEmpty && times[names[$0]] == 1 }
    let nearby = [marks.last { $0 < there }, marks.first { $0 > there }].compactMap(\.self)
    let isAmongTheSame = nearby.isEmpty || nearby.contains { mark in
      let place = here + mark - there
      return elements.indices.contains(place) && elements[place].name == names[mark]
    }
    if isAmongTheSame { return true }
    let places = Dictionary(grouping: elements.indices, by: { elements[$0].name })
    let hasTurned = marks.contains { mark in places[names[mark]].map { $0.count == 1 && ($0[0] < here) != (mark < there) } ?? false }
    return !hasTurned && (before.goesOn.isEmpty || !hasOtherContent(since: before) || !before.hasOtherContent(since: self))
  }

  static let otherContent = 3

  var names: Set<String> { Set(elements.filter { !$0.label.isEmpty }.map(\.name)) }

  func hasOtherContent(since before: Snapshot) -> Bool { names.subtracting(before.names).count >= Self.otherContent }

  /// Se este item já estava assim na outra leitura, e a página ainda é aquela: o que estava escrito nela continua aqui.
  func hasKept(_ item: ScreenElement, since before: Snapshot) -> Bool {
    func written(_ screen: Snapshot) -> Set<String> { Set(screen.elements.filter { !["button", "checkbox", "toggle", "radio"].contains($0.role) }.map(plainLine)) }
    return windowTitle == before.windowTitle && before.elements.contains { plainLine(for: $0) == plainLine(for: item) } && written(before).isSubset(of: written(self))
  }

  /// Uma linha por elemento. O texto da tela nunca abre linha, fecha aspas ou forma uma marca, para não se passar por
  /// outro elemento nem pelo pedido.
  public var outline: String { outline(line) }

  func outline(_ line: (ScreenElement) -> String) -> String {
    ([header] + elements.map(line) + (goesOn.contains(.up) ? ["more above"] : []) + (goesOn.contains(.down) ? ["more below"] : []) + (isCut ? ["cut"] : [])).joined(separator: "\n")
  }

  /// O que cabe das telas anteriores. Mais do que isso atrasaria a resposta.
  static let longestMemory = 12_000

  /// O que estava escrito nas telas anteriores, da mais antiga à mais nova. Sem os números: ali já não dá para clicar.
  func memory(of earlier: [Snapshot], saidOn first: Snapshot? = nil) -> [String] {
    var kept = [self], distinct: [Snapshot] = []
    for screen in earlier.reversed() where !kept.contains(where: screen.looksLike) {
      kept.append(screen)
      distinct.append(screen)
    }
    let whole = recall(distinct, without: [], saidOn: first)
    if whole.isComplete { return whole.lines }
    var times: [String: Int] = [:]
    for screen in distinct { Set(screen.elements.map(plainLine)).forEach { times[$0, default: 0] += 1 } }
    let common = times.filter { $0.value >= Self.manyScreens && $0.value * 5 >= distinct.count * 3 }
    let short = recall(distinct, without: Set(common.keys), saidOn: first)
    let shared = distinct.first.map { $0.elements.map(plainLine).filter { common[$0] != nil } } ?? []
    var room = Self.longestMemory / 6
    let fitting = shared.prefix { line in
      room -= line.count
      return room >= 0
    }
    return (fitting.isEmpty ? [] : ["on most of the screens below"] + fitting) + short.lines
  }

  private static let manyScreens = 3

  private static let whereTheUserSpoke = "the user was on this screen when they made the request:"

  private func recall(_ distinct: [Snapshot], without common: Set<String>, saidOn first: Snapshot?) -> (lines: [String], isComplete: Bool) {
    var known = Set(elements.filter { $0.role != "text" }.map(plainLine))
    var room = common.isEmpty ? Self.longestMemory : Self.longestMemory * 5 / 6, screens: [[String]] = []
    for screen in distinct {
      // Um botão repetido é só o menu do site. Já um texto repetido pode ser de outra coisa: dois clientes na mesma cidade.
      let same = edges(of: screen), middle = screen.elements.dropFirst(same.top).dropLast(same.bottom)
      let lines = middle.filter { $0.role == "text" || !$0.value.isEmpty || known.insert(plainLine(for: $0)).inserted }.map(plainLine).filter { !common.contains($0) }
      if lines.isEmpty { continue }
      let heading = (first.map(screen.looksLike) == true ? [Self.whereTheUserSpoke] : []) + [screen.header] + (same.top > 0 ? ["starts with the same \(same.top) items as <screen>"] : [])
      let fitting = (heading + lines + (same.bottom > 0 ? ["ends with the same \(same.bottom) items as <screen>"] : [])).prefix { line in
        room -= line.count
        return room >= 0
      }
      if fitting.count > heading.count { screens.append(Array(fitting)) }
      if room < 0 { break }
    }
    return (screens.reversed().flatMap(\.self), room >= 0)
  }

  private static let shortestEdge = 8

  private func edges(of screen: Snapshot) -> (top: Int, bottom: Int) {
    func isSame(_ pair: (ScreenElement, ScreenElement)) -> Bool { pair.0.value.isEmpty && plainLine(for: pair.0) == plainLine(for: pair.1) }
    let top = zip(screen.elements, elements).prefix(while: isSame).count
    let bottom = zip(screen.elements.dropFirst(top).reversed(), elements.dropFirst(top).reversed()).prefix(while: isSame).count
    return (top < Self.shortestEdge ? 0 : top, bottom < Self.shortestEdge ? 0 : bottom)
  }

  private var header: String { "app \(quoted(appName))" + (windowTitle.isEmpty ? "" : " window \(quoted(windowTitle))") }

  func line(for element: ScreenElement) -> String { "\(element.ref) \(plainLine(for: element))" }

  func plainLine(for element: ScreenElement) -> String {
    var line = "\(element.role) \(quoted(element.label))"
    if element.isSecure { line += " secure" } else if !element.value.isEmpty { line += " = \(quoted(element.value))" }
    if !element.isEnabled { line += " off" }
    return line
  }
}

/// O que veio da tela ou do modelo, numa linha só e sem nada que forme uma marca.
func tamed(_ text: String) -> String {
  text.split(whereSeparator: \.isWhitespace).joined(separator: " ").replacing("<", with: "‹").replacing(">", with: "›")
}

/// O nome de um elemento, que num site pode ser um parágrafo inteiro.
func shortName(_ label: String) -> String { String(tamed(label).prefix(120)) }

private func quoted(_ text: String) -> String { "\"\(shortName(text).replacing("\"", with: "'"))\"" }
