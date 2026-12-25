import CoreGraphics
import RasanteCore

public struct ScrollPane: Equatable {
  public let area: CGRect
  public var goesOn: Set<ScrollDirection>

  public init(area: CGRect, goesOn: Set<ScrollDirection> = []) { (self.area, self.goesOn) = (area, goesOn) }
}

public struct ScrollSpot: Equatable {
  public let place: CGPoint?
  public let distance: CGFloat
  private static let longest = 500.0
  private static let shareOfThePane = 0.8

  public init(_ direction: ScrollDirection, in window: CGRect?, panes: [ScrollPane], pointer: CGPoint?) {
    func size(_ area: CGRect) -> CGFloat { area.width * area.height }
    func distance(over area: CGRect?) -> CGFloat {
      guard let area, !area.isEmpty else { return Self.longest }
      return min(Self.longest, ([.up, .down].contains(direction) ? area.height : area.width) * Self.shareOfThePane)
    }
    let isInside = pointer.map { window?.contains($0) ?? true } ?? false
    let axis: Set<ScrollDirection> = [.up, .down].contains(direction) ? [.up, .down] : [.left, .right]
    let under = isInside ? panes.filter { pane in pointer.map(pane.area.contains) ?? false } : [], fitting = under.filter { $0.goesOn.isEmpty || !$0.goesOn.isDisjoint(with: axis) }
    if let pane = (fitting.isEmpty ? under : fitting).min(by: { size($0.area) < size($1.area) }) {
      (place, self.distance) = (nil, distance(over: pane.area))
    } else if let pane = panes.max(by: { ($0.goesOn.contains(direction) ? 1 : 0, size($0.area)) < ($1.goesOn.contains(direction) ? 1 : 0, size($1.area)) }) {
      (place, self.distance) = (CGPoint(x: pane.area.midX, y: pane.area.midY), distance(over: pane.area))
    } else {
      (place, self.distance) = (isInside ? nil : window.map { CGPoint(x: $0.midX, y: $0.midY) }, distance(over: window))
    }
  }
}
