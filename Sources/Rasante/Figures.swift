import AppKit
import RasanteCore

extension Ink {
  /// Tons que aparecem sobre claro e escuro, com o fio de contraste em volta.
  var color: NSColor {
    switch self {
    case .orange: NSColor(srgbRed: 1, green: 0.58, blue: 0, alpha: 1)
    case .red: NSColor(srgbRed: 0.85, green: 0.16, blue: 0.13, alpha: 1)
    case .green: NSColor(srgbRed: 0.08, green: 0.48, blue: 0.21, alpha: 1)
    case .blue: NSColor(srgbRed: 0.04, green: 0.4, blue: 0.85, alpha: 1)
    case .yellow: NSColor(srgbRed: 1, green: 0.84, blue: 0.1, alpha: 1)
    case .purple: NSColor(srgbRed: 0.5, green: 0.2, blue: 0.78, alpha: 1)
    case .black: NSColor(srgbRed: 0.08, green: 0.08, blue: 0.09, alpha: 1)
    case .white: .white
    }
  }

  var isLight: Bool { [.orange, .yellow, .white].contains(self) }
  /// O que se lê em cima desta cor.
  var text: NSColor { isLight ? NSColor(srgbRed: 0.12, green: 0.07, blue: 0, alpha: 1) : .white }
  /// O fio em volta do traço, para ele não sumir num fundo da mesma cor.
  var halo: NSColor { self == .white ? NSColor(white: 0, alpha: 0.75) : NSColor(white: 1, alpha: 0.9) }
}

/// As formas, em medidas da tela, contadas de cima para baixo.
enum Figures {
  static let stroke = 4.0
  private static let margin = 6.0, headLength = 20.0, headAngle = 0.5

  static func path(around area: CGRect, _ shape: Mark.Shape) -> CGPath {
    switch shape {
    case .box:
      let frame = area.insetBy(dx: -margin, dy: -margin), corner = min(10, frame.width / 2, frame.height / 2)
      return CGPath(roundedRect: frame, cornerWidth: corner, cornerHeight: corner, transform: nil)
    case .circle:
      // A elipse que passa pelos cantos do item, sem cortar o que está escrito.
      let extra = 2.0.squareRoot() - 1
      return CGPath(ellipseIn: area.insetBy(dx: -area.width * extra / 2 - margin, dy: -area.height * extra / 2 - margin), transform: nil)
    }
  }

  /// Por onde a caneta passa. Vazio para o texto.
  static func route(of sketch: Sketch) -> [CGPoint] {
    switch sketch.shape {
    case .text: return []
    case .line, .arrow: return sketch.path
    case .box, .circle:
      guard let path = path(of: sketch) else { return [] }
      var points: [CGPoint] = []
      path.copy(dashingWithPhase: 0, lengths: [12, 0.01]).applyWithBlock { step in
        if step.pointee.type == .moveToPoint { points.append(step.pointee.points[0]) }
      }
      return points + points.prefix(1)
    }
  }

  /// nil para o texto, que é só a nota.
  static func path(of sketch: Sketch) -> CGPath? {
    switch sketch.shape {
    case .text: return nil
    case .box: return CGPath(roundedRect: sketch.area, cornerWidth: min(8, sketch.area.width / 2), cornerHeight: min(8, sketch.area.height / 2), transform: nil)
    case .circle: return CGPath(ellipseIn: sketch.area, transform: nil)
    case .line, .arrow:
      let path = CGMutablePath()
      path.addLines(between: sketch.path)
      if sketch.shape == .arrow, let tip = sketch.path.last {
        // A direção é a do fim do traço, e não a do último pontinho dele.
        let tail = sketch.path.last { hypot($0.x - tip.x, $0.y - tip.y) >= headLength / 2 } ?? sketch.path[0]
        let angle = atan2(tip.y - tail.y, tip.x - tail.x), length = min(headLength, max(8, hypot(tip.x - tail.x, tip.y - tail.y) / 2))
        for side in [-headAngle, headAngle] {
          path.move(to: CGPoint(x: tip.x - length * cos(angle + side), y: tip.y - length * sin(angle + side)))
          path.addLine(to: tip)
        }
      }
      return path
    }
  }
}
