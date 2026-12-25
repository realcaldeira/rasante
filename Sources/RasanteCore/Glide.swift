import Foundation

/// O caminho do cursor: uma curva leve, como a de uma mão, e não uma reta de máquina.
public enum Glide {
  private static let bend = 0.14, mostBend = 70.0

  /// Sempre começa e termina nos pontos pedidos. count diz em quantos pedaços ela é cortada.
  public static func curve(from start: CGPoint, to end: CGPoint, count: Int = 14) -> [CGPoint] {
    let run = CGVector(dx: end.x - start.x, dy: end.y - start.y), length = hypot(run.dx, run.dy)
    guard length > 1, count > 1 else { return [start, end] }
    // A curva passa por cima da reta, para os dois lados.
    let side = run.dx < 0 ? 1.0 : -1, rise = side * 2 * min(mostBend, length * bend)
    let middle = CGPoint(x: (start.x + end.x) / 2 - run.dy / length * rise, y: (start.y + end.y) / 2 + run.dx / length * rise)
    return (0...count).map { step in
      let share = Double(step) / Double(count), rest = 1 - share
      return CGPoint(x: rest * rest * start.x + 2 * rest * share * middle.x + share * share * end.x,
                     y: rest * rest * start.y + 2 * rest * share * middle.y + share * share * end.y)
    }
  }

  /// Onde se está depois de andar esta parte do caminho, de 0 a 1.
  public static func place(along path: [CGPoint], at share: Double) -> CGPoint {
    guard let first = path.first, let last = path.last else { return .zero }
    let steps = zip(path, path.dropFirst()).map { hypot($1.x - $0.x, $1.y - $0.y) }
    var left = steps.reduce(0, +) * max(0, share)
    guard share < 1, left > 0 else { return share < 1 ? first : last }
    for (index, step) in steps.enumerated() {
      if left <= step, step > 0 {
        let (a, b) = (path[index], path[index + 1])
        return CGPoint(x: a.x + (b.x - a.x) * left / step, y: a.y + (b.y - a.y) * left / step)
      }
      left -= step
    }
    return last
  }

  /// Sai depressa e chega devagar.
  public static func pace(_ time: Double) -> Double { 1 - pow(1 - min(1, max(0, time)), 3) }
}
