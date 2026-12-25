import AppKit

/// O app que você está usando. Com uma janela do próprio Rasante na frente, é o que está logo atrás dela.
enum AppInUse {
  private static let ownID = ProcessInfo.processInfo.processIdentifier
  private static let switchLimit = Duration.milliseconds(600)

  static var current: NSRunningApplication? {
    let front = NSWorkspace.shared.frontmostApplication
    return front?.processIdentifier == ownID ? behind : front
  }

  private static var behind: NSRunningApplication? {
    let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    return appBehind(ownID, in: windows) { NSRunningApplication(processIdentifier: $0)?.activationPolicy == .regular }
      .flatMap(NSRunningApplication.init)
  }

  /// Traz esse app para a frente, porque o teclado e o mouse agem em quem está nela.
  static func bringForward() async {
    guard NSWorkspace.shared.frontmostApplication?.processIdentifier == ownID, let app = behind else { return }
    let isAllowed = await MainActor.run {
      // No meio de uma pergunta do próprio app, como a da chave, ninguém troca a janela.
      guard NSApp.modalWindow == nil else { return false }
      NSApp.yieldActivation(to: app)
      return app.activate()
    }
    let start = ContinuousClock.now
    while isAllowed, NSWorkspace.shared.frontmostApplication?.processIdentifier == ownID, .now - start < switchLimit {
      try? await Task.sleep(for: .milliseconds(10))
    }
  }
}

/// windows vem da frente para trás. Só valem as janelas comuns, sem barras nem avisos.
func appBehind(_ own: pid_t, in windows: [[String: Any]], isOrdinary: (pid_t) -> Bool) -> pid_t? {
  windows.lazy.filter { $0[kCGWindowLayer as String] as? Int == 0 }
    .compactMap { $0[kCGWindowOwnerPID as String] as? pid_t }
    .first { $0 != own && isOrdinary($0) }
}
