import CoreGraphics

public struct Tones: OptionSet, Hashable, Sendable {
  public static let red = Tones(rawValue: 1), orange = Tones(rawValue: 2), yellow = Tones(rawValue: 4), green = Tones(rawValue: 8), blue = Tones(rawValue: 16)
  public static let purple = Tones(rawValue: 32), pink = Tones(rawValue: 64), black = Tones(rawValue: 128), white = Tones(rawValue: 256), gray = Tones(rawValue: 512)
  public static let each = (0..<10).map { Tones(rawValue: 1 << $0) }

  private static let hues: [(end: Double, tones: Tones)] = [
    (12, .red), (18, [.red, .orange]), (34, .orange), (44, [.orange, .yellow]), (66, .yellow), (80, [.yellow, .green]), (165, .green), (195, [.green, .blue]),
    (238, .blue), (268, [.blue, .purple]), (295, .purple), (318, [.purple, .pink]), (342, .pink), (351, [.pink, .red]), (361, .red),
  ]

  public let rawValue: Int
  public init(rawValue: Int) { self.rawValue = rawValue }

  public init(red: UInt8, green: UInt8, blue: UInt8) {
    let (r, g, b) = (Double(red) / 255, Double(green) / 255, Double(blue) / 255), high = max(r, g, b), spread = high - min(r, g, b)
    let saturation = high == 0 ? 0 : spread / high
    if high < 0.17 {
      self = .black
    } else if saturation < 0.1 {
      self = high > 0.95 ? .white : high > 0.88 ? [.white, .gray] : high < 0.26 ? [.black, .gray] : .gray
    } else if saturation < 0.35 {
      self = high < 0.26 ? [.black, .gray] : []
    } else {
      let turn = high == r ? (g - b) / spread : high == g ? (b - r) / spread + 2 : (r - g) / spread + 4
      let hue = (turn < 0 ? turn + 6 : turn) * 60, tones = Self.hues.first { hue < $0.end }?.tones ?? .red
      self = high < 0.35 ? tones.union(.black) : tones
    }
  }
}

public struct PaintedItem: Equatable, Sendable {
  public let ref: Int
  public let area: CGRect
  public let tones: Tones

  public init(ref: Int, area: CGRect, tones: Tones) {
    self.ref = ref
    self.area = area
    self.tones = tones
  }
}

struct PaintedName: Hashable, Sendable {
  enum Side: Sendable { case left, right, top, bottom }

  let tones: Tones
  let side: Side?
  let shape: ShapeName?

  private static let colors: [String: Tones] = [
    "azul": .blue, "vermelho": .red, "vermelha": .red, "verde": .green, "amarelo": .yellow, "amarela": .yellow, "laranja": .orange, "roxo": .purple, "roxa": .purple,
    "preto": .black, "branco": .white, "cinza": .gray,
  ]
  private static let sides: [String: Side] = [
    "baixo": .bottom, "embaixo": .bottom, "cima": .top, "topo": .top, "direita": .right, "direito": .right, "esquerda": .left, "esquerdo": .left,
  ]
  private static let englishColors: [String: Tones] = [
    "blue": .blue, "red": .red, "green": .green, "yellow": .yellow, "orange": .orange, "purple": .purple, "pink": .pink, "black": .black, "white": .white, "gray": .gray, "grey": .gray,
  ]
  private static let englishSides: [String: Side] = ["bottom": .bottom, "below": .bottom, "top": .top, "above": .top, "right": .right, "left": .left]
  private static let shapes = Worded(["circulo", "bola", "bolinha", "quadrado", "quadradinho"], english: ["circle", "ball", "dot", "square"])
  private static let fillers = Worded([
    "o", "a", "no", "na", "em", "de", "do", "da", "que", "ta", "esta", "fica", "aquele", "aquela", "naquele", "naquela", "ali", "la", "botao", "botaozinho", "lado", "canto", "parte",
  ], english: [
    "the", "a", "an", "on", "in", "at", "of", "that", "is", "this", "one", "over", "there", "here", "button", "little", "side", "corner", "part", "to", "s",
    "small", "big",
  ])

  init?(_ name: String) {
    let named = byLanguage(Self.colors, Self.englishColors), placed = byLanguage(Self.sides, Self.englishSides)
    let said = words(name), colors = said.compactMap { named[$0] }, sides = Set(said.compactMap { placed[$0] })
    guard colors.count == 1, sides.count < 2, said.allSatisfy({ named[$0] != nil || placed[$0] != nil || Self.shapes.contains($0) || Self.fillers.contains($0) }) else { return nil }
    let isShape = !Self.shapes.isDisjoint(with: said), shape = ShapeName(name)
    if isShape, shape == nil { return nil }
    (tones, side, self.shape) = (colors[0], sides.first, isShape ? shape : nil)
  }

  func only(of items: [PaintedItem]) -> PaintedItem? {
    let possible = items.filter { !$0.tones.isDisjoint(with: tones) }
    guard let chosen = chosen(from: possible.map(\.area), around: items.map(\.area)).map({ possible[$0] }), chosen.tones == tones else { return nil }
    return chosen
  }

  func only(of areas: [CGRect]) -> CGRect? { chosen(from: areas, around: areas).map { areas[$0] } }

  private func chosen(from areas: [CGRect], around all: [CGRect]) -> Int? {
    guard let side else { return areas.count == 1 ? 0 : nil }
    func place(_ area: CGRect) -> Double {
      switch side {
      case .left: -area.midX
      case .right: area.midX
      case .top: -area.midY
      case .bottom: area.midY
      }
    }
    let order = areas.indices.sorted { place(areas[$0]) > place(areas[$1]) }, whole = all.reduce(CGRect.null) { $0.union($1) }
    guard let first = order.first else { return nil }
    guard order.count > 1 else { return all.count == 1 || place(areas[first]) >= place(whole) ? first : nil }
    let size = side == .left || side == .right ? areas[first].width : areas[first].height
    return place(areas[first]) - place(areas[order[1]]) >= size / 2 ? first : nil
  }
}

extension Heard {
  private static let otherKinds = Worded(["link", "links", "aba", "abas", "opcao", "opcoes", "menu", "menus"], english: ["link", "links", "tab", "tabs", "option", "options", "menu", "menus"])

  var mentionsAnotherKind: Bool { readings.contains { !Self.otherKinds.isDisjoint(with: words($0.text)) } }
}

extension Snapshot {
  private static let clickable: Set = ["button", "link", "menu", "radio", "checkbox", "toggle"]

  public var clickableRefs: [Int] { elements.filter { $0.isEnabled && Self.clickable.contains($0.role) }.map(\.ref) }
}
