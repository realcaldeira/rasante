import AppKit
import RasanteCore
import RasanteMac

extension Contestant {
  var bundleIdentifier: String? {
    switch self {
    case .rasante: Bundle.main.bundleIdentifier
    case .skydive: "com.openai.sky.dive"
    }
  }

  var opening: [Typist.Move] {
    switch self {
    case .rasante: [.tap(.rightOption)]
    case .skydive: [.reveal(.combo("ctrl+space")), .launch, .toggle(.combo("cmd+d"))]
    }
  }
}

extension Judge {
  func prepareTypist(for tool: Contestant, app: NSRunningApplication?) async {
    (typist, write) = (nil, nil)
    var target = app
    if tool == .skydive { target = await runningSkydive() }
    guard let target else { return print("Não consegui abrir o \(tool.rawValue).") }
    let typist = Typist(pid: target.processIdentifier, opening: tool.opening)
    self.typist = typist
    write = { try await typist.send($0, onSent: $1) }
  }

  func takeFront(_ window: NSWindow) async -> Bool {
    for attempt in 0..<3 where !isInFront() {
      if attempt == 0 {
        window.makeKeyAndOrderFront(nil)
        NSApp.activate()
      } else if let screen = NSScreen.screens.first {
        Typist.click(CGPoint(x: window.frame.midX, y: screen.frame.maxY - window.frame.maxY + 8))
      }
      for _ in 0..<20 where !isInFront() { try? await Task.sleep(for: .milliseconds(50)) }
    }
    return isInFront()
  }

  func reportTrouble(with tool: Contestant, in say: String, isLast: Bool) {
    print("Sem medida: \(tool.rawValue), “\(say)”: \(trouble?.rawValue ?? "motivo desconhecido").")
    if isLast { print("Parei no \(tool.rawValue). Peças da janela dele, sem os textos:\n" + (typist?.outline() ?? []).joined(separator: "\n")) }
  }

  private func runningSkydive() async -> NSRunningApplication? {
    guard let id = Contestant.skydive.bundleIdentifier else { return nil }
    if let open = NSRunningApplication.runningApplications(withBundleIdentifier: id).first { return open }
    guard let place = NSWorkspace.shared.urlForApplication(withBundleIdentifier: id) else { return nil }
    let opened = try? await NSWorkspace.shared.openApplication(at: place, configuration: NSWorkspace.OpenConfiguration())
    try? await Task.sleep(for: .seconds(3))
    return opened
  }
}
