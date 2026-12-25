import CoreGraphics

/// Uma janela e onde há texto nela.
public struct TextLayer: Sendable {
  public let frame: CGRect
  public let texts: [CGRect]

  public init(frame: CGRect, texts: [CGRect]) {
    self.frame = frame
    self.texts = texts
  }
}

/// Onde a tela tem texto, em quadradinhos, para a legenda achar um lugar que não cubra nenhum.
public struct TextMap: Sendable {
  private static let cell = 8.0, edge = 12.0

  private let screen: CGRect
  private let columns: Int, rows: Int
  /// Quantos quadradinhos com texto há acima e à esquerda de cada ponto. Com isto, conferir um lugar são quatro leituras.
  private var sums: [Int32] = []

  /// layers vem da frente para trás: uma janela esconde o texto das que estão atrás dela.
  public init(screen: CGRect, layers: [TextLayer]) {
    self.screen = screen
    columns = max(1, Int((screen.width / Self.cell).rounded(.up)))
    rows = max(1, Int((screen.height / Self.cell).rounded(.up)))
    var hasText = [Bool](repeating: false, count: columns * rows)
    for layer in layers.reversed() {
      paint(&hasText, layer.frame, false, .up)
      for text in layer.texts { paint(&hasText, text.intersection(layer.frame), true, .down) }
    }
    sums = [Int32](repeating: 0, count: (columns + 1) * (rows + 1))
    for row in 0..<rows {
      var line: Int32 = 0
      for column in 0..<columns {
        line += hasText[row * columns + column] ? 1 : 0
        sums[(row + 1) * (columns + 1) + column + 1] = sums[row * (columns + 1) + column + 1] + line
      }
    }
  }

  /// O primeiro canto livre ou, sem nenhum, o vão mais perto do canto de cima à direita. nil se não couber sem cobrir texto.
  public func place(_ size: CGSize) -> CGRect? {
    if let corner = corners(size).first(where: isFree) { return corner }
    return spots(size).filter(isFree).min { distance($0) < distance($1) }
  }

  /// Onde menos texto fica coberto.
  public func leastCovered(_ size: CGSize) -> CGRect {
    let all = (corners(size) + spots(size)).map { (place: $0, texts: covered($0)) }
    return all.min { ($0.texts, distance($0.place)) < ($1.texts, distance($1.place)) }!.place
  }

  public func isFree(_ place: CGRect) -> Bool { screen.contains(place) && covered(place) == 0 }

  private func corners(_ size: CGSize) -> [CGRect] {
    let area = screen.insetBy(dx: Self.edge, dy: Self.edge), right = area.maxX - size.width, top = area.maxY - size.height
    return [(right, top), (right, area.minY), (area.minX, top), (area.minX, area.minY)].map { CGRect(origin: CGPoint(x: $0.0, y: $0.1), size: size) }
  }

  private func spots(_ size: CGSize) -> [CGRect] {
    let area = screen.insetBy(dx: Self.edge, dy: Self.edge), step = Self.cell * 2
    guard size.width <= area.width, size.height <= area.height else { return [] }
    return stride(from: area.minY, through: area.maxY - size.height, by: step).flatMap { y in
      stride(from: area.minX, through: area.maxX - size.width, by: step).map { CGRect(origin: CGPoint(x: $0, y: y), size: size) }
    }
  }

  private func distance(_ place: CGRect) -> Double { hypot(screen.maxX - place.maxX, screen.maxY - place.maxY) }

  /// Quanto texto um lugar cobriria.
  public func cover(_ place: CGRect) -> Double { Double(covered(place)) }

  private func covered(_ place: CGRect) -> Int32 {
    guard let (left, bottom, right, top) = cells(place, .down) else { return 0 }
    func sum(_ column: Int, _ row: Int) -> Int32 { sums[row * (columns + 1) + column] }
    return sum(right, top) - sum(left, top) - sum(right, bottom) + sum(left, bottom)
  }

  private func paint(_ map: inout [Bool], _ area: CGRect, _ value: Bool, _ start: FloatingPointRoundingRule) {
    guard let (left, bottom, right, top) = cells(area, start) else { return }
    for row in bottom..<top { for column in left..<right { map[row * columns + column] = value } }
  }

  /// Os quadradinhos de uma área: com start .down, também os que ela só encosta; com .up, só os inteiros.
  private func cells(_ area: CGRect, _ start: FloatingPointRoundingRule) -> (Int, Int, Int, Int)? {
    let area = area.intersection(screen)
    guard !area.isNull, !area.isEmpty else { return nil }
    let end: FloatingPointRoundingRule = start == .down ? .up : .down
    func cell(_ length: Double, _ rule: FloatingPointRoundingRule, _ most: Int) -> Int { min(max(Int((length / Self.cell).rounded(rule)), 0), most) }
    let left = cell(area.minX - screen.minX, start, columns), right = cell(area.maxX - screen.minX, end, columns)
    let bottom = cell(area.minY - screen.minY, start, rows), top = cell(area.maxY - screen.minY, end, rows)
    return left < right && bottom < top ? (left, bottom, right, top) : nil
  }
}
