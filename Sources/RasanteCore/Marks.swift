import CoreGraphics

/// A cor do que é desenhado por cima da tela.
public enum Ink: String, Sendable, CaseIterable {
  case orange, red, green, blue, yellow, purple, black, white
}

/// Como um item é mostrado: o contorno, a cor e o que vai escrito ao lado.
public struct Mark: Equatable, Sendable {
  public enum Shape: String, Sendable { case box, circle }

  static let longestNote = 120

  public let shape: Shape
  public let ink: Ink
  public let note: String

  public init(_ note: String = "", shape: Shape = .box, ink: Ink = .orange) {
    self.note = String(note.prefix(Self.longestNote))
    self.shape = shape
    self.ink = ink
  }
}

/// Um desenho por cima da tela. As medidas contam de cima para baixo, a partir da tela principal, como as do mouse.
public struct Sketch: Equatable, Sendable {
  public enum Shape: String, Sendable { case line, arrow, box, circle, text }

  static let mostPoints = 200

  public let shape: Shape
  /// A linha e a seta passam por todos. A caixa e o círculo cabem entre eles. O texto fica no primeiro.
  public let path: [CGPoint]
  public let ink: Ink
  public let note: String

  /// nil quando não há o que desenhar.
  public init?(_ shape: Shape, path: [CGPoint], ink: Ink = .orange, note: String = "") {
    guard path.count >= (shape == .text ? 1 : 2), path.count <= Self.mostPoints, shape != .text || !note.isEmpty else { return nil }
    self.shape = shape
    self.path = path
    self.ink = ink
    self.note = String(note.prefix(Mark.longestNote))
  }

  public var area: CGRect {
    let across = path.map(\.x), down = path.map(\.y)
    let left = across.min() ?? 0, top = down.min() ?? 0
    return CGRect(x: left, y: top, width: (across.max() ?? 0) - left, height: (down.max() ?? 0) - top)
  }
}

/// O que se pediu para vigiar na tela.
public struct Watch: Equatable, Sendable {
  public let goal: String
  /// O que fazer quando acontecer. Vazio se é só para avisar.
  public let then: String

  public init(_ goal: String, then: String = "") {
    self.goal = goal
    self.then = then
  }
}

/// Umas fotos seguidas, para entender o que se mexe.
public struct Film: Equatable, Sendable {
  static let frames = 6, longest = 10.0

  public let seconds: Double
  /// De qual tela, contando de 0.
  public let screen: Int

  public init(seconds: Double = 3, screen: Int = 0) {
    self.seconds = seconds.isFinite ? min(max(seconds, 1), Self.longest) : 3
    self.screen = screen
  }
}

/// Uma foto e quantos segundos antes de agora ela foi tirada.
public struct Frame: Equatable, Sendable {
  public let photo: ScreenPhoto
  public let age: Double

  public init(_ photo: ScreenPhoto, age: Double) {
    self.photo = photo
    self.age = age
  }
}

/// Onde o mouse está parado, para entender "isso aqui".
public struct Pointer: Equatable, Sendable {
  public let place: CGPoint
  /// O número do item embaixo dele, quando está entre os lidos.
  public let ref: Int?

  public init(_ place: CGPoint, ref: Int? = nil) {
    self.place = place
    self.ref = ref
  }
}

/// Onde escrever ao lado de um item. As medidas contam de cima para baixo.
public enum NotePlace {
  private static let gap = 10.0
  /// Até três alturas da nota, de meia em meia.
  private static let slides = 6

  /// O primeiro lado livre, na ordem direita, esquerda, baixo e cima. Sem nenhum, desliza ao lado do item, sem ir longe. Se nem assim, o que cobre menos.
  public static func beside(_ area: CGRect, size: CGSize, on screen: CGRect, covered: (CGRect) -> Double) -> CGRect {
    let left = min(max(area.minX, screen.minX), max(screen.minX, screen.maxX - size.width))
    let top = min(max(area.midY - size.height / 2, screen.minY), max(screen.minY, screen.maxY - size.height))
    let sides = [
      CGPoint(x: area.maxX + gap, y: top), CGPoint(x: area.minX - gap - size.width, y: top),
      CGPoint(x: left, y: area.maxY + gap), CGPoint(x: left, y: area.minY - gap - size.height),
    ].map { CGRect(origin: $0, size: size) }
    let fitting = sides.filter(screen.contains)
    // Um item do tamanho da tela não tem lado de fora.
    guard !fitting.isEmpty else { return CGRect(origin: CGPoint(x: screen.maxX - size.width - gap, y: screen.minY + gap), size: size) }
    let slid: [CGRect] = (1...slides).flatMap { step in [1.0, -1].flatMap { way in sides.prefix(2).map { $0.offsetBy(dx: 0, dy: way * Double(step) * size.height / 2) } } }
    return (fitting + slid.filter(screen.contains)).first { covered($0) == 0 } ?? fitting.min { covered($0) < covered($1) }!
  }
}
