import AppKit
import RasanteCore

@MainActor public struct Typist {
  public enum Key: Equatable, Sendable {
    case press(KeyCombo), rightOption

    public static let enter = combo("return"), escape = combo("escape")

    public static func combo(_ name: String) -> Key { .press(KeyCombo(name) ?? KeyCombo(keyCode: 53)) }

    var events: [CGEvent] {
      let (code, flags): (UInt16, CGEventFlags) = switch self {
      case .press(let combo): (combo.keyCode, combo.flags)
      case .rightOption: (61, .maskAlternate)
      }
      return [true, false].compactMap { isDown in
        let event = CGEvent(keyboardEventSource: nil, virtualKey: code, keyDown: isDown)
        event?.flags = self == .rightOption && !isDown ? [] : flags
        return event
      }
    }

    @MainActor public func post() { events.forEach { $0.post(tap: .cghidEventTap) } }
  }

  public enum Move: Equatable, Sendable {
    case tap(Key), launch, reveal(Key), toggle(Key)
  }

  public enum Failure: String, Error {
    case notOpened = "o painel dele não abriu"
    case noField = "não achei o campo de texto"
    case noFocus = "o cursor não entrou no campo de texto"
    case notWritten = "o texto não entrou no campo"
    case notSent = "a tecla Enter não enviou o pedido"
    case noFront = "a janela de teste não veio para a frente"
  }

  private static let deepest = 25, mostElements = 2000

  let pid: pid_t
  let opening: [Move]
  var patience = Duration.milliseconds(1500), openingPatience = Duration.seconds(4)
  var isShown: () -> Bool
  var launch: () async -> Void
  var activate: () -> Void
  var press: (Key) -> Void = { $0.post() }
  var type: (String) -> Void = InputEvents.type
  var isFocused: (AXUIElement) -> Bool
  var holdsKeyboard: () -> Bool
  var pushButton: (AXUIElement) -> Bool = { AXUIElementPerformAction($0, kAXPressAction as CFString) == .success }

  public init(pid: pid_t, opening: [Move]) {
    self.pid = pid
    self.opening = opening
    isShown = { !Self.panels(of: pid).isEmpty }
    launch = { await Self.reopen(pid) }
    activate = {
      guard let app = NSRunningApplication(processIdentifier: pid) else { return }
      NSApp.yieldActivation(to: app)
      app.activate()
    }
    holdsKeyboard = {
      let front = NSWorkspace.shared.frontmostApplication?.processIdentifier
      return front == pid || front == ProcessInfo.processInfo.processIdentifier && NSApp.keyWindow == nil
    }
    isFocused = { field in
      [AXUIElementCreateSystemWide(), AXUIElementCreateApplication(pid)].contains { elementAttribute(kAXFocusedUIElementAttribute, of: $0).map { CFEqual($0, field) } ?? false }
    }
  }

  public func send(_ text: String, onSent: () -> Void) async throws {
    guard var field = try await openField() else { return try await sendWithoutAField(text, onSent: onSent) }
    let needsKeyboard = opening.contains(.launch)
    if needsKeyboard, !holdsKeyboard() {
      activate()
      guard await soon({ holdsKeyboard() }) else { throw Failure.noFocus }
      guard let current = self.field() else { throw Failure.noField }
      field = current
    }
    func ready() -> Bool { (!needsKeyboard || holdsKeyboard()) && isFocused(field) }
    AXUIElementSetAttributeValue(field, kAXFocusedAttribute as CFString, kCFBooleanTrue)
    if !(await soon(ready)) {
      if let place = frame(of: field) { InputEvents.click(at: CGPoint(x: place.midX, y: place.midY)) }
      guard await soon(ready) else { throw Failure.noFocus }
    }
    if !written(in: field).isEmpty {
      press(.combo("cmd+a"))
      press(.combo("delete"))
      guard await soon({ written(in: field).isEmpty }) else { throw Failure.notWritten }
      guard ready() else { throw Failure.noFocus }
    }
    type(text)
    guard await soon({ written(in: field) == text }) else { throw Failure.notWritten }
    guard ready() else { throw Failure.noFocus }
    press(.enter)
    onSent()
    guard await soon({ written(in: field) != text || self.field() == nil }) else { throw Failure.notSent }
  }

  public static func click(_ place: CGPoint) { InputEvents.click(at: place) }

  public func dismiss() async {
    for _ in 1...2 {
      press(.escape)
      try? await Task.sleep(for: .milliseconds(200))
    }
  }

  public func outline() -> [String] {
    var lines = Self.panels(of: pid).map { "painel visível, \(Int($0.width)) x \(Int($0.height))" }
    if lines.isEmpty { lines = ["nenhum painel visível"] }
    lines.append("app da frente: \(NSWorkspace.shared.frontmostApplication?.bundleIdentifier ?? "nenhum"), teclado com ele: \(holdsKeyboard() ? "sim" : "não")")
    if let focused = focusedElement() { lines.append("com o cursor: \(attribute(kAXRoleAttribute, of: focused) as? String ?? "?")") }
    visit { element, depth in
      lines.append(String(repeating: "  ", count: depth) + summary(of: element))
      return lines.count >= 80
    }
    return lines
  }

  private func summary(of element: AXUIElement) -> String {
    let kinds = [kAXRoleAttribute, kAXSubroleAttribute].compactMap { attribute($0, of: element) as? String }
    let size = frame(of: element).map { "\(Int($0.width))x\(Int($0.height))" }
    let label = kinds.first == kAXButtonRole ? strings(of: element).first { !$0.isEmpty }.map { "“\($0.prefix(40))”" } : nil
    return (kinds + [size, label].compactMap { $0 }).joined(separator: " ")
  }

  private func strings(of element: AXUIElement) -> [String] {
    [kAXDescriptionAttribute, kAXTitleAttribute, kAXValueAttribute, kAXHelpAttribute].compactMap {
      let value = attribute($0, of: element)
      return value as? String ?? (value as? NSAttributedString)?.string
    }
  }

  private func sendWithoutAField(_ text: String, onSent: () -> Void) async throws {
    guard await writeWithoutAField(text) else { throw Failure.noField }
    guard holdsKeyboard() else { throw Failure.noFocus }
    let before = everything()
    press(.enter)
    onSent()
    guard await soon({ everything() != before }) else { throw Failure.notSent }
  }

  private func writeWithoutAField(_ text: String) async -> Bool {
    let toggle = opening.compactMap { if case .toggle(let key) = $0 { key } else { nil } }.first
    let ways: [() -> Bool] = [{ true }, { pressTypingButton() }, { toggle.map(press) != nil }]
    for prepare in ways where prepare() {
      guard await soon({ holdsKeyboard() }) else { continue }
      let before = count(of: text)
      type(text)
      if await soon({ count(of: text) > before }) { return true }
      for _ in text where holdsKeyboard() { press(.combo("delete")) }
    }
    return false
  }

  private func pressTypingButton() -> Bool {
    var hasPressed = false
    visit { element, _ in
      guard attribute(kAXRoleAttribute, of: element) as? String == kAXButtonRole, strings(of: element).contains(where: Self.opensTyping) else { return false }
      hasPressed = pushButton(element)
      return hasPressed
    }
    return hasPressed
  }

  private func count(of text: String) -> Int {
    var count = 0
    visit { element, _ in
      if strings(of: element).contains(where: { $0.contains(text) }) { count += 1 }
      return false
    }
    return count
  }

  private func everything() -> [String] {
    var lines: [String] = []
    visit { element, _ in
      lines.append(summary(of: element) + strings(of: element).joined(separator: "|"))
      return false
    }
    return lines
  }

  private func openField() async throws -> AXUIElement? {
    if let field = field() { return field }
    for move in opening {
      switch move {
      case .tap(let key): press(key)
      case .reveal(let key):
        if isShown() { continue }
        press(key)
        _ = await soon({ isShown() }, within: openingPatience)
      case .launch:
        if isShown() { continue }
        await launch()
        _ = await soon({ isShown() }, within: openingPatience)
      case .toggle(let key):
        guard isShown() else { continue }
        activate()
        press(key)
      }
      if await soon({ field() != nil }), let field = field() { return field }
    }
    guard opening.contains(.launch) else { throw Failure.noField }
    guard isShown() else { throw Failure.notOpened }
    return nil
  }

  static func opensTyping(_ label: String) -> Bool {
    label.contains(/\b(type|typing|keyboard|text|digitar|digite|teclado|escrever|escreva|texto)\b/.ignoresCase())
  }

  static func isPanel(_ frame: CGRect, on screen: CGSize) -> Bool {
    frame.width >= 150 && frame.height >= 36 && frame.width * frame.height < screen.width * screen.height / 2
  }

  static func text(_ value: String?, hint: String?) -> String {
    guard let value, value != hint else { return "" }
    return value.trimmingCharacters(in: .newlines)
  }

  private static func panels(of pid: pid_t) -> [CGRect] {
    let screen = NSScreen.screens.first?.frame.size ?? CGSize(width: 1440, height: 900)
    let windows = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
    return windows.filter { $0[kCGWindowOwnerPID as String] as? pid_t == pid && ($0[kCGWindowAlpha as String] as? Double ?? 1) > 0 }
      .compactMap { ($0[kCGWindowBounds as String] as? NSDictionary).flatMap { CGRect(dictionaryRepresentation: $0) } }
      .filter { isPanel($0, on: screen) }
  }

  private static func reopen(_ pid: pid_t) async {
    guard let place = NSRunningApplication(processIdentifier: pid)?.bundleURL else { return }
    _ = try? await NSWorkspace.shared.openApplication(at: place, configuration: NSWorkspace.OpenConfiguration())
  }

  private func field() -> AXUIElement? {
    var found: AXUIElement?
    visit { element, _ in
      guard isField(element) else { return false }
      found = element
      return true
    }
    return found ?? focusedElement().flatMap { isField($0) ? $0 : nil } ?? fieldUnderThePanel()
  }

  private func isField(_ element: AXUIElement) -> Bool {
    guard let role = attribute(kAXRoleAttribute, of: element) as? String, [kAXTextFieldRole, kAXTextAreaRole, kAXComboBoxRole].contains(role) else { return false }
    return attribute(kAXEnabledAttribute, of: element) as? Bool ?? true
  }

  private func focusedElement() -> AXUIElement? { elementAttribute(kAXFocusedUIElementAttribute, of: AXUIElementCreateApplication(pid)) }

  private func fieldUnderThePanel() -> AXUIElement? {
    let app = AXUIElementCreateApplication(pid)
    AXUIElementSetMessagingTimeout(app, 0.5)
    let places = Self.panels(of: pid).flatMap { panel in
      [0.5, 0.7, 0.85, 0.3].flatMap { row in [0.5, 0.3, 0.7].map { CGPoint(x: panel.minX + panel.width * $0, y: panel.minY + panel.height * row) } }
    }
    for place in places {
      var found: AXUIElement?
      if AXUIElementCopyElementAtPosition(app, Float(place.x), Float(place.y), &found) == .success, let found, isField(found) { return found }
    }
    return nil
  }

  private func visit(_ stop: (AXUIElement, Int) -> Bool) {
    let app = AXUIElementCreateApplication(pid)
    AXUIElementSetMessagingTimeout(app, 0.5)
    let windows = attribute(kAXWindowsAttribute, of: app) as? [AXUIElement] ?? []
    let others = (attribute(kAXChildrenAttribute, of: app) as? [AXUIElement] ?? []).filter { child in !windows.contains { CFEqual($0, child) } }
    var line = (windows + others).map { ($0, 0) }, next = 0
    while next < line.count, next < Self.mostElements {
      let (element, depth) = line[next]
      next += 1
      if attribute(kAXRoleAttribute, of: element) as? String == kAXMenuBarRole { continue }
      if stop(element, depth) { return }
      if depth < Self.deepest { line += (attribute(kAXChildrenAttribute, of: element) as? [AXUIElement] ?? []).map { ($0, depth + 1) } }
    }
  }

  private func written(in field: AXUIElement) -> String {
    Self.text(attribute(kAXValueAttribute, of: field) as? String, hint: attribute(kAXPlaceholderValueAttribute, of: field) as? String)
  }

  private func soon(_ isReady: () -> Bool, within limit: Duration? = nil) async -> Bool {
    let end = ContinuousClock.now + (limit ?? patience)
    while !isReady() {
      if ContinuousClock.now >= end || Task.isCancelled { return false }
      try? await Task.sleep(for: .milliseconds(20))
    }
    return true
  }
}

private extension KeyCombo {
  var flags: CGEventFlags {
    modifiers.reduce(into: CGEventFlags()) { flags, modifier in
      switch modifier {
      case .command: flags.insert(.maskCommand)
      case .shift: flags.insert(.maskShift)
      case .option: flags.insert(.maskAlternate)
      case .control: flags.insert(.maskControl)
      }
    }
  }
}
