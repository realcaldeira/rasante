import AppKit
import ApplicationServices
import RasanteCore

/// Quem desenha por cima da tela.
public protocol Canvas: Sendable {
  func mark(_ area: CGRect, as mark: Mark, on anchor: Anchor?) async
  func draw(_ sketch: Sketch, on anchor: Anchor?) async
  /// Tira tudo. false se não havia nada.
  func clear() async -> Bool
  func unmark() async
  func drawings() async -> [Sketch]
}

/// O item em que uma marca está presa, para ela ir junto quando a página rola ou a janela muda de lugar.
public struct Anchor: Sendable {
  public struct Place: Equatable, Sendable {
    public let area: CGRect
    /// Falso quando ele rolou para fora da vista ou outra janela o cobriu.
    public let isVisible: Bool

    public init(_ area: CGRect, isVisible: Bool = true) {
      self.area = area
      self.isVisible = isVisible
    }
  }

  /// Onde ele está agora. nil se não existe mais.
  public let find: @Sendable () async -> Place?

  public init(find: @escaping @Sendable () async -> Place?) { self.find = find }

  init(_ element: AXUIElement) {
    let follower = Follower(Held(element: element))
    find = { await follower.place() }
  }
}

/// As funções da Acessibilidade aceitam qualquer thread.
private struct Held: @unchecked Sendable { let element: AXUIElement }

private actor Follower {
  private static let mostParents = 40, checkTime = Duration.milliseconds(300)
  private static let clipping: Set = [kAXScrollAreaRole, kAXWindowRole, kAXSheetRole]

  private let held: Held
  private var containers: [AXUIElement]?
  private var isCovered = false
  private var checkedAt: ContinuousClock.Instant?

  init(_ held: Held) { self.held = held }

  func place() -> Anchor.Place? {
    guard let area = frame(of: held.element) else { return nil }
    let holders = containers ?? holders()
    containers = holders
    let center = CGPoint(x: area.midX, y: area.midY)
    guard !area.isEmpty, holders.allSatisfy({ frame(of: $0)?.contains(center) ?? true }) else { return Anchor.Place(area, isVisible: false) }
    if checkedAt.map({ .now - $0 > Self.checkTime }) ?? true {
      isCovered = isCovered(at: center)
      checkedAt = .now
    }
    return Anchor.Place(area, isVisible: !isCovered)
  }

  /// A janela e as áreas de rolagem em volta dele.
  private func holders() -> [AXUIElement] {
    var found: [AXUIElement] = [], next = elementAttribute(kAXParentAttribute, of: held.element)
    for _ in 0..<Self.mostParents {
      guard let current = next else { break }
      if let role = attribute(kAXRoleAttribute, of: current) as? String, Self.clipping.contains(role) { found.append(current) }
      next = elementAttribute(kAXParentAttribute, of: current)
    }
    return found
  }

  /// Se a janela mais à frente neste ponto é de outro app. Avisos e menus não contam: passam logo.
  private func isCovered(at point: CGPoint) -> Bool {
    var owner: pid_t = 0
    AXUIElementGetPid(held.element, &owner)
    let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    let front = windows.first { window in
      guard window[kCGWindowLayer as String] as? Int == 0, let bounds = window[kCGWindowBounds as String] as? NSDictionary,
            let frame = CGRect(dictionaryRepresentation: bounds) else { return false }
      return frame.contains(point)
    }
    return front.map { $0[kCGWindowOwnerPID as String] as? pid_t != owner } ?? false
  }
}
