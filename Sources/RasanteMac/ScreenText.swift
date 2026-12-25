import AppKit
import ApplicationServices
import os
import RasanteCore

/// Onde há texto na tela agora, em todas as janelas à vista, para a legenda não ficar em cima. Só guarda lugares, nunca o texto.
/// O que não dá para ler conta como texto: é melhor a legenda desviar à toa do que cobrir.
public enum ScreenText {
  private static let limit = Duration.milliseconds(700), windowLimit = Duration.milliseconds(400)
  private static let ownID = ProcessInfo.processInfo.processIdentifier

  private struct Window {
    let owner: pid_t
    let level: Int
    let frame: CGRect
  }

  /// Da janela da frente para a de trás, contado de cima para baixo, como o macOS entrega.
  @concurrent public static func read() async -> [TextLayer] {
    let start = ContinuousClock.now
    let screens = displays()
    var layers: [TextLayer] = [], known: [pid_t: [(frame: CGRect, element: AXUIElement)]] = [:]
    for window in windows() {
      let isHuge = screens.contains { $0.width * $0.height < window.frame.width * window.frame.height * 2 }
      if window.level != 0 || window.owner == ownID {
        // Avisos, menus e janelinhas flutuantes. As do tamanho da tela são camadas transparentes, como a do Dock.
        if window.owner == ownID ? window.level == 0 : !isHuge { layers.append(TextLayer(frame: window.frame, texts: [window.frame])) }
        continue
      }
      if layers.contains(where: { $0.frame.contains(window.frame) }) { continue }
      let app = NSRunningApplication(processIdentifier: window.owner)
      guard let app, let appID = app.bundleIdentifier, Access.covers(appID), !SafetyPolicy().blocks(app: appID), .now - start < limit else {
        layers.append(TextLayer(frame: window.frame, texts: [window.frame]))
        continue
      }
      let all = known[window.owner] ?? elements(of: window.owner)
      known[window.owner] = all
      guard let element = all.first(where: { isSame($0.frame, window.frame) })?.element else {
        // Uma janela que o próprio app não reconhece e que tem o tamanho da tela é uma camada invisível.
        if all.isEmpty || !isHuge { layers.append(TextLayer(frame: window.frame, texts: [window.frame])) }
        continue
      }
      var reader = WindowReader(firstRef: 0, limit: min(windowLimit, limit - (.now - start)), maxListed: 4000)
      reader.read(element)
      let isKnown = !reader.isCut && !reader.areas.isEmpty && (reader.hasPage || !app.isChromium)
      layers.append(TextLayer(frame: window.frame, texts: isKnown ? reader.areas : [window.frame]))
    }
    let all = layers + desktop(screens, before: start + limit)
    report(all, took: .now - start)
    return all
  }

  private static let log = Logger(subsystem: "local.rasante", category: "legenda")
  private static let reported = OSAllocatedUnfairLock(initialState: "")

  /// Só números, e só quando mudam.
  private static func report(_ layers: [TextLayer], took time: Duration) {
    let full = layers.count { $0.texts == [$0.frame] }, texts = layers.reduce(0) { $0 + $1.texts.count }
    let summary = "\(layers.count) janelas, \(full) contadas como cheias, \(texts) textos"
    guard reported.withLock({ last in defer { last = summary }; return last != summary }) else { return }
    log.notice("\(summary, privacy: .public), \(time.formatted(.units(allowed: [.milliseconds])), privacy: .public)")
  }

  private static func windows() -> [Window] {
    let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    return all.compactMap { window in
      guard let owner = window[kCGWindowOwnerPID as String] as? pid_t, let level = window[kCGWindowLayer as String] as? Int,
            let bounds = window[kCGWindowBounds as String] as? NSDictionary, let frame = CGRect(dictionaryRepresentation: bounds),
            window[kCGWindowAlpha as String] as? Double ?? 1 > 0, frame.width > 20, frame.height > 20 else { return nil }
      return Window(owner: owner, level: level, frame: frame)
    }
  }

  private static func displays() -> [CGRect] {
    var ids = [CGDirectDisplayID](repeating: 0, count: 8), count: UInt32 = 0
    CGGetActiveDisplayList(UInt32(ids.count), &ids, &count)
    return ids.prefix(Int(count)).map(CGDisplayBounds)
  }

  private static func elements(of pid: pid_t) -> [(frame: CGRect, element: AXUIElement)] {
    let app = AXUIElementCreateApplication(pid)
    // Um app travado seguraria a leitura por segundos.
    AXUIElementSetMessagingTimeout(app, 0.25)
    return (attribute(kAXWindowsAttribute, of: app) as? [AXUIElement] ?? []).compactMap { window in frame(of: window).map { ($0, window) } }
  }

  private static func isSame(_ one: CGRect, _ other: CGRect) -> Bool {
    abs(one.minX - other.minX) < 3 && abs(one.minY - other.minY) < 3 && abs(one.width - other.width) < 3 && abs(one.height - other.height) < 3
  }

  /// Os ícones da mesa, que ficam justamente no canto de cima à direita, com o nome embaixo.
  private static func desktop(_ screens: [CGRect], before deadline: ContinuousClock.Instant) -> [TextLayer] {
    guard Access.covers("com.apple.finder"), .now < deadline,
          let finder = NSRunningApplication.runningApplications(withBundleIdentifier: "com.apple.finder").first else { return [] }
    let app = AXUIElementCreateApplication(finder.processIdentifier)
    AXUIElementSetMessagingTimeout(app, 0.25)
    let areas = (attribute(kAXChildrenAttribute, of: app) as? [AXUIElement] ?? []).filter { attribute(kAXRoleAttribute, of: $0) as? String == kAXScrollAreaRole }
    return areas.compactMap { area in
      guard let frame = frame(of: area) else { return nil }
      var reader = WindowReader(firstRef: 0, limit: .milliseconds(150), maxListed: 1000)
      reader.read(area)
      let icons = reader.areas.map { CGRect(x: $0.minX - 24, y: $0.minY, width: $0.width + 48, height: $0.height + 40) }
      return TextLayer(frame: frame, texts: reader.isCut ? [frame] : icons)
    }
  }
}
