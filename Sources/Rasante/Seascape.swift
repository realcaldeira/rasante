import SwiftUI

@MainActor private final class Flight {
  private(set) var awake: Double?
  private(set) var phase = 0.0
  private(set) var swell = 0.0
  private(set) var place = Seascape.home
  var pointer: Double?
  private var last: Double?

  func sink() { awake = 0 }

  func step(to now: Double, isAwake: Bool, voice: Double, isInstant: Bool) {
    let time = min(0.05, max(0, now - (last ?? now))), goal = isAwake ? 1.0 : 0
    last = now
    awake = isInstant ? goal : (awake ?? goal) + (goal - (awake ?? goal)) * (1 - exp(-time * 2.6))
    if isInstant { return }
    phase += time * (0.12 + 0.88 * (awake ?? goal))
    swell += (voice - swell) * (1 - exp(-time * 12))
    place += ((pointer ?? Seascape.home) - place) * (1 - exp(-time * 3.2))
  }
}

struct Seascape: View {
  static let height = 232.0, home = 0.5
  private static let waterline = 154.0
  let isAwake: Bool, level: VoiceLevel, arrivals: Int
  @Environment(\.colorScheme) private var scheme
  @Environment(\.accessibilityReduceMotion) private var reducesMotion
  @State private var flight = Flight()
  @State private var isSettling = false
  @State private var width = 540.0

  private struct Wave { let offset: Double, length: Double, speed: Double, reach: Double, shift: Double }
  private static let far = Wave(offset: -9, length: 66, speed: 1.1, reach: 6, shift: 0.4)
  private static let middle = Wave(offset: 2, length: 52, speed: 1.9, reach: 10, shift: 1.3)
  private static let near = Wave(offset: 15, length: 44, speed: 2.7, reach: 13, shift: 2.4)

  var body: some View {
    TimelineView(.animation(minimumInterval: 1 / 60, paused: reducesMotion || !isAwake && !isSettling)) { timeline in
      let _ = flight.step(to: timeline.date.timeIntervalSinceReferenceDate, isAwake: isAwake, voice: isAwake ? level.current : 0, isInstant: reducesMotion)
      Canvas { context, size in draw(in: context, size) }
    }
    .frame(height: Self.height)
    .onGeometryChange(for: CGFloat.self, of: \.size.width) { width = $0 }
    .onContinuousHover { hover in
      if case .active(let point) = hover { flight.pointer = min(0.86, max(0.14, point.x / width)) } else { flight.pointer = nil }
    }
    .task(id: [isAwake ? 1 : 0, arrivals]) {
      isSettling = true
      try? await Task.sleep(for: .seconds(3))
      if !Task.isCancelled { isSettling = false }
    }
    .onChange(of: arrivals) { if isAwake { flight.sink() } }
    .accessibilityHidden(true)
  }

  private func height(of wave: Wave, at x: Double) -> Double {
    let long = sin(x / wave.length - flight.phase * wave.speed), short = sin(x / (wave.length * 0.46) - flight.phase * wave.speed * 1.6 + wave.shift)
    return Self.waterline + wave.offset - (1.4 + flight.swell * wave.reach) * (0.68 * long + 0.32 * short)
  }

  private func path(of wave: Wave, _ size: CGSize) -> Path {
    var path = Path()
    path.move(to: CGPoint(x: 0, y: size.height))
    for x in stride(from: 0, through: size.width + 4, by: 4) { path.addLine(to: CGPoint(x: x, y: height(of: wave, at: x))) }
    path.addLine(to: CGPoint(x: size.width, y: size.height))
    path.closeSubpath()
    return path
  }

  private func draw(in context: GraphicsContext, _ size: CGSize) {
    let isDark = scheme == .dark, awake = flight.awake ?? 0, swell = flight.swell, line = Self.waterline
    func shade(_ asleep: Color, _ up: Color) -> Color { asleep.mix(with: up, by: awake) }
    let sky = isDark
      ? [shade(Color(red: 0.05, green: 0.08, blue: 0.1), Color(red: 0.02, green: 0.09, blue: 0.16)), shade(Color(red: 0.08, green: 0.12, blue: 0.15), Color(red: 0.08, green: 0.24, blue: 0.33)), shade(Color(red: 0.13, green: 0.18, blue: 0.21), Color(red: 0.72, green: 0.4, blue: 0.26))]
      : [shade(Color(red: 0.76, green: 0.81, blue: 0.84), Color(red: 0.56, green: 0.81, blue: 0.88)), shade(Color(red: 0.85, green: 0.88, blue: 0.89), Color(red: 0.83, green: 0.93, blue: 0.92)), shade(Color(red: 0.9, green: 0.92, blue: 0.92), Color(red: 1, green: 0.85, blue: 0.64))]
    context.fill(Path(CGRect(origin: .zero, size: size)), with: .linearGradient(Gradient(stops: [.init(color: sky[0], location: 0), .init(color: sky[1], location: 0.55), .init(color: sky[2], location: 1)]), startPoint: .zero, endPoint: CGPoint(x: 0, y: line)))

    let sun = CGPoint(x: size.width * 0.74, y: line + 46 - 66 * awake), radius = 31 + 4 * swell, halo = 130 + 70 * swell
    context.fill(Path(ellipseIn: CGRect(x: sun.x - halo, y: sun.y - halo, width: 2 * halo, height: 2 * halo)),
                 with: .radialGradient(Gradient(colors: [Sea.sun.opacity((isDark ? 0.5 : 0.62) * awake), Sea.sun.opacity(0)]), center: sun, startRadius: 0, endRadius: halo))
    context.fill(Path(ellipseIn: CGRect(x: sun.x - radius, y: sun.y - radius, width: 2 * radius, height: 2 * radius)),
                 with: .linearGradient(Gradient(colors: [Color(red: 1, green: 0.83, blue: 0.45), Sea.ember]), startPoint: CGPoint(x: sun.x, y: sun.y - radius), endPoint: CGPoint(x: sun.x, y: sun.y + radius)))

    let shallow = isDark ? Color(red: 0.11, green: 0.31, blue: 0.38) : Color(red: 0.4, green: 0.68, blue: 0.73)
    let deeper = isDark ? Color(red: 0.06, green: 0.24, blue: 0.3) : Color(red: 0.14, green: 0.49, blue: 0.57)
    context.fill(path(of: Self.far, size), with: .color(shade(shallow.mix(with: .gray, by: 0.35), shallow)))
    context.fill(path(of: Self.middle, size), with: .color(shade(deeper.mix(with: .gray, by: 0.25), deeper)))
    for index in 0..<4 {
      let step = Double(index), length = (44 - 8 * step) * (1 + 0.25 * sin(flight.phase * 2.6 + step * 1.9)), y = height(of: Self.far, at: sun.x) + 5 + 5.5 * step
      context.fill(Path(roundedRect: CGRect(x: sun.x - length / 2 + 3 * sin(flight.phase * 1.7 + step), y: y, width: length, height: 2.4), cornerRadius: 1.2),
                   with: .color(Color(red: 1, green: 0.86, blue: 0.6).opacity((0.75 - 0.13 * step) * awake)))
    }
    let water = path(of: Self.near, size)
    context.fill(water, with: .color(Sea.surface(isDark: isDark)))
    fly(over: water, in: context, size, awake: awake)
  }

  private func fly(over water: Path, in context: GraphicsContext, _ size: CGSize, awake: Double) {
    let x = size.width * flight.place, swell = flight.swell
    let slope = atan2(height(of: Self.near, at: x + 26) - height(of: Self.near, at: x - 26), 52) * 0.6
    let level = (height(of: Self.near, at: x - 26) + height(of: Self.near, at: x + 26)) / 2
    func altitude(_ phase: Double) -> Double { 12 + awake * (24 + 14 * swell + 4 * sin(phase * 1.9)) }
    func arrow(at y: Double, isReflected: Bool) -> Path {
      let place = CGAffineTransform(translationX: x + 26, y: y).scaledBy(x: 1.35, y: isReflected ? -0.5 : 1.35)
        .rotated(by: (isReflected ? -slope : slope) + 108 * .pi / 180).scaledBy(x: 1, y: -1)
      return Path(Guide.arrow).applying(place)
    }
    let flying = level - altitude(flight.phase)
    context.drawLayer { layer in
      layer.clip(to: water)
      layer.fill(arrow(at: level + 6 + 0.08 * (level - flying), isReflected: true), with: .color(.white.opacity(0.2 - 0.08 * awake)))
    }
    var from = CGPoint(x: x - 12, y: flying + 5)
    for index in 1...18 {
      let share = Double(index) / 18, back = CGPoint(x: x - 12 - 7.5 * Double(index), y: level - altitude(flight.phase - 0.09 * Double(index)) + 5 + 3 * share)
      var piece = Path()
      piece.move(to: from)
      piece.addLine(to: back)
      context.stroke(piece, with: .color(Sea.ember.opacity(0.62 * awake * pow(1 - share, 1.4))), style: StrokeStyle(lineWidth: 5.5 * (1 - share) + 0.6, lineCap: .butt))
      from = back
    }
    let body = arrow(at: flying, isReflected: false), box = body.boundingRect
    context.stroke(body, with: .color(.white), style: StrokeStyle(lineWidth: 5, lineJoin: .round))
    context.fill(body, with: .linearGradient(Gradient(colors: [Color.gray.mix(with: Sea.sun, by: awake), Color.gray.mix(with: Sea.ember, by: awake)]), startPoint: CGPoint(x: box.midX, y: box.minY), endPoint: CGPoint(x: box.midX, y: box.maxY)))
  }
}
