import CoreGraphics
import Foundation

enum ScreenPanes {
  struct Pane {
    let owner: pid_t
    let frame: CGRect
    let isVisible: Bool
  }

  static func owners(at point: CGPoint, in panes: [Pane], except own: pid_t) -> [pid_t] {
    var seen: Set = [own]
    return panes.filter { $0.isVisible && $0.frame.contains(point) && seen.insert($0.owner).inserted }.map(\.owner)
  }

  static func owners(at point: CGPoint) -> [pid_t] {
    owners(at: point, in: onScreen(), except: ProcessInfo.processInfo.processIdentifier)
  }

  private static func onScreen() -> [Pane] {
    let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    return list.compactMap { info in
      guard let owner = info[kCGWindowOwnerPID as String] as? pid_t, let bounds = info[kCGWindowBounds as String] as? NSDictionary,
            let frame = CGRect(dictionaryRepresentation: bounds) else { return nil }
      return Pane(owner: owner, frame: frame, isVisible: (info[kCGWindowAlpha as String] as? Double ?? 1) > 0)
    }
  }
}
