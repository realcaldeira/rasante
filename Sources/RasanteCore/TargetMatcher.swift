public struct ScreenElement: Equatable, Sendable {
  public let ref: Int
  public let role: String
  public let label: String
  public let value: String
  public let isEnabled: Bool
  public let isSecure: Bool

  public init(ref: Int, role: String, label: String, value: String = "", isEnabled: Bool = true, isSecure: Bool = false) {
    self.ref = ref
    self.role = role
    self.label = label
    self.value = value
    self.isEnabled = isEnabled
    self.isSecure = isSecure
  }
}

extension ScreenElement {
  var name: String { role + "\n" + label }
}

public enum TargetMatch: Equatable, Sendable {
  case found(ScreenElement)
  case ambiguous([ScreenElement])
  case disabled(ScreenElement)
  case missing
}

/// Vence o rótulo igual ao pedido; sem ele, o que contém o pedido em palavras inteiras. Entre iguais, não adivinha.
public func matchTarget(_ query: String, in elements: [ScreenElement]) -> TargetMatch {
  let wanted = words(query)
  guard !wanted.isEmpty else { return .missing }
  let labeled = elements.map { (element: $0, words: words($0.label)) }
  let exact = labeled.filter { $0.words == wanted }
  let candidates = (exact.isEmpty ? labeled.filter { $0.words.contains(wanted) } : exact).map(\.element)
  let enabled = candidates.filter(\.isEnabled)
  if enabled.count > 1 { return .ambiguous(enabled) }
  if let only = enabled.first { return .found(only) }
  return candidates.first.map(TargetMatch.disabled) ?? .missing
}

/// O modelo acerta o nome do item e às vezes copia o número do vizinho. Quando os dois não batem, vale o nome.
/// Sem nenhum item com esse nome, não há como conferir, e fica o número.
func corrected(_ ref: Int, name: String, in elements: [ScreenElement]) -> Int {
  let wanted = words(name)
  guard !wanted.isEmpty else { return ref }
  if let chosen = elements.first(where: { $0.ref == ref }).map({ words($0.label) }), chosen.isEmpty || chosen.contains(wanted) || wanted.contains(chosen) { return ref }
  return elements.filter { words($0.label) == wanted }.min { abs($0.ref - ref) < abs($1.ref - ref) }?.ref ?? ref
}
