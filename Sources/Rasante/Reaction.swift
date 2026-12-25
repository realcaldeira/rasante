import AppKit
import RasanteCore
import RasanteMac
@preconcurrency import ScreenCaptureKit

struct ReactionResult: Sendable {
  var hits: [Double] = []
  var misses = 0
  var seconds = 0.0

  var report: String {
    func shown(_ quantile: Quantile) -> String { quantile.of(hits).map { "\(Int($0.rounded())) ms" } ?? "poucas" }
    return "\(hits.count) acertos e \(misses) erros em \(String(format: "%.1f", seconds)) s · por alvo: mediana \(shown(.median)), P90 \(shown(.p90)), P95 \(shown(.p95)), P99 \(shown(.p99))"
  }
}

@MainActor final class ReactionBoard: NSView {
  private static let size = 640.0
  private let cells: Int
  private let isRound: Bool
  private var seed: UInt64
  private var target = (column: 0, row: 0)
  private var shownAt = ContinuousClock.now
  private var startedAt: ContinuousClock.Instant?
  private(set) var result = ReactionResult()
  let frameWindow: NSWindow
  var duration = Duration.seconds(60)
  var isOver: Bool { startedAt.map { .now - $0 > duration } ?? false }

  init(cells: Int, seed: UInt64 = 1, isRound: Bool = false) {
    self.cells = cells
    self.seed = seed
    self.isRound = isRound
    frameWindow = NSWindow(contentRect: NSRect(x: 0, y: 0, width: Self.size, height: Self.size), styleMask: [.titled], backing: .buffered, defer: false)
    super.init(frame: NSRect(x: 0, y: 0, width: Self.size, height: Self.size))
    frameWindow.title = "Teste de reação"
    frameWindow.isReleasedWhenClosed = false
    frameWindow.contentView = self
    frameWindow.appearance = NSAppearance(named: .aqua)
    move()
  }

  required init?(coder: NSCoder) { nil }

  private func random(below limit: Int) -> Int {
    seed ^= seed << 13
    seed ^= seed >> 7
    seed ^= seed << 17
    return Int(seed % UInt64(limit))
  }

  private func move() {
    let before = target
    repeat { target = (random(below: cells), random(below: cells)) } while target == before
    needsDisplay = true
    displayIfNeeded()
    CATransaction.flush()
    shownAt = .now
  }

  private var cell: Double { bounds.width / Double(cells) }
  private var targetArea: NSRect { NSRect(x: Double(target.column) * cell, y: Double(target.row) * cell, width: cell, height: cell).insetBy(dx: cell * 0.12, dy: cell * 0.12) }

  override func draw(_ dirtyRect: NSRect) {
    NSColor.white.setFill()
    bounds.fill()
    NSColor(white: 0.85, alpha: 1).setStroke()
    for line in 0...cells {
      let place = Double(line) * cell
      NSBezierPath.strokeLine(from: NSPoint(x: place, y: 0), to: NSPoint(x: place, y: bounds.height))
      NSBezierPath.strokeLine(from: NSPoint(x: 0, y: place), to: NSPoint(x: bounds.width, y: place))
    }
    NSColor(red: 0.1, green: 0.35, blue: 0.95, alpha: 1).setFill()
    isRound ? NSBezierPath(ovalIn: targetArea).fill() : targetArea.fill()
  }

  override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

  override func mouseDown(with event: NSEvent) {
    if startedAt == nil { startedAt = .now }
    guard let startedAt, !isOver else { return }
    result.seconds = (.now - startedAt) / .seconds(1)
    guard targetArea.contains(convert(event.locationInWindow, from: nil)) else { return result.misses += 1 }
    result.hits.append((.now - shownAt) / .milliseconds(1))
    move()
  }

  func show() {
    frameWindow.center()
    frameWindow.orderFrontRegardless()
    move()
  }

  func playItself(for limit: Duration, signal: @escaping @Sendable () -> ChaseSignal = { .go }) async throws -> ReactionResult {
    duration = limit
    show()
    try await Task.sleep(for: .milliseconds(300))
    defer { frameWindow.orderOut(nil) }
    guard let own = try await SCShareableContent.currentProcess.windows.first(where: { $0.windowID == CGWindowID(frameWindow.windowNumber) }),
          let pursuit = Pursuit(Chase(target: .shape(isRound ? "círculo azul" : "quadrado azul"), times: nil, limit: limit)) else { throw SightRefused.failed }
    let feed = try await FrameFeed.start(SCContentFilter(desktopIndependentWindow: own), area: own.frame)
    startedAt = .now
    shownAt = .now
    _ = try await pursuit.run(feed, signal: signal) { [self] point in await click(at: point) }
    await feed.stop()
    return result
  }

  private func click(at point: CGPoint) {
    let top = NSScreen.screens.first?.frame.maxY ?? 0
    let place = frameWindow.convertPoint(fromScreen: NSPoint(x: point.x, y: top - point.y))
    guard let event = NSEvent.mouseEvent(with: .leftMouseDown, location: place, modifierFlags: [], timestamp: ProcessInfo.processInfo.systemUptime,
                                         windowNumber: frameWindow.windowNumber, context: nil, eventNumber: 0, clickCount: 1, pressure: 1) else { return }
    frameWindow.sendEvent(event)
  }
}
