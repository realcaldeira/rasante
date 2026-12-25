import ApplicationServices

/// A permissão de Acessibilidade. Desde o macOS 27.3, você a dá para todos os apps ou só para alguns.
public enum Access: Sendable {
  case none, someApps, allApps

  public static var current: Access {
    guard AXIsProcessTrusted() else { return .none }
    return isGranted(for: nil) ? .allApps : .someApps
  }

  /// Mostra o pedido do próprio macOS: para um app ou, sem dizer qual, para todos de uma vez.
  public static func request(for app: String? = nil) {
    _ = isGranted(for: app, asking: true)
  }

  public static func covers(_ app: String) -> Bool { isGranted(for: app) }

  private static func isGranted(for app: String?, asking: Bool = false) -> Bool {
    var options: [CFString: Any] = ["AXTrustedCheckOptionPrompt" as CFString: asking]
    if #available(macOS 27.3, *) {
      options[kAXTrustedCheckOptionTargetBundleIdentifier] = app.map { $0 as CFString } ?? kAXTrustedCheckTargetAllApplications
    }
    return AXIsProcessTrustedWithOptions(options as CFDictionary)
  }
}
