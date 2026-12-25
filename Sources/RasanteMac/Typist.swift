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

  public enum Failure: String, Error {
    case noField = "não achei o campo de texto"
    case noFocus = "o cursor não entrou no campo de texto"
    case notWritten = "o texto não entrou no campo"
    case notSent = "a tecla Enter não enviou o pedido"
    case noFront = "a janela de teste não veio para a frente"
  }

  private static let deepest = 25, mostElements = 2000

  let pid: pid_t
  let opening: [Key]
  var patience = Duration.milliseconds(1500)
  var press: (Key) -> Void = { $0.post() }
  var type: (String) -> Void = InputEvents.type
  var isFocused: (AXUIElement) -> Bool

  public init(pid: pid_t, opening: [Key]) {
    self.pid = pid
    self.opening = opening
    isFocused = { field in
      [AXUIElementCreateSystemWide(), AXUIElementCreateApplication(pid)].contains { elementAttribute(kAXFocusedUIElementAttribute, of: $0).map { CFEqual($0, field) } ?? false }
    }
  }

  public func send(_ text: String, onSent: () -> Void) async throws {
    let field = try await openField()
    AXUIElementSetAttributeValue(field, kAXFocusedAttribute as CFString, kCFBooleanTrue)
    if !(await soon({ isFocused(field) })) {
      if let place = frame(of: field) { InputEvents.click(at: CGPoint(x: place.midX, y: place.midY)) }
      guard await soon({ isFocused(field) }) else { throw Failure.noFocus }
    }
    if !written(in: field).isEmpty {
      press(.combo("cmd+a"))
      press(.combo("delete"))
      guard await soon({ written(in: field).isEmpty }) else { throw Failure.notWritten }
    }
    type(text)
    guard await soon({ written(in: field) == text }) else { throw Failure.notWritten }
    guard isFocused(field) else { throw Failure.noFocus }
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
    var lines: [String] = []
    visit { element, depth in
      lines.append(String(repeating: "  ", count: depth) + [kAXRoleAttribute, kAXSubroleAttribute].compactMap { attribute($0, of: element) as? String }.joined(separator: " "))
      return lines.count >= 80
    }
    return lines
  }

  private func openField() async throws -> AXUIElement {
    if let field = field() { return field }
    for key in opening {
      press(key)
      if await soon({ field() != nil }), let field = field() { return field }
    }
    throw Failure.noField
  }

  private func field() -> AXUIElement? {
    var found: AXUIElement?
    visit { element, _ in
      guard let role = attribute(kAXRoleAttribute, of: element) as? String, [kAXTextFieldRole, kAXTextAreaRole].contains(role),
            attribute(kAXEnabledAttribute, of: element) as? Bool ?? true else { return false }
      found = element
      return true
    }
    return found
  }

  private func visit(_ stop: (AXUIElement, Int) -> Bool) {
    let app = AXUIElementCreateApplication(pid)
    AXUIElementSetMessagingTimeout(app, 0.5)
    var line = ((attribute(kAXWindowsAttribute, of: app) as? [AXUIElement] ?? []) + (attribute(kAXChildrenAttribute, of: app) as? [AXUIElement] ?? [])).map { ($0, 0) }, next = 0
    while next < line.count, next < Self.mostElements {
      let (element, depth) = line[next]
      next += 1
      if attribute(kAXRoleAttribute, of: element) as? String == kAXMenuBarRole { continue }
      if stop(element, depth) { return }
      if depth < Self.deepest { line += (attribute(kAXChildrenAttribute, of: element) as? [AXUIElement] ?? []).map { ($0, depth + 1) } }
    }
  }

  private func written(in field: AXUIElement) -> String { attribute(kAXValueAttribute, of: field) as? String ?? "" }

  private func soon(_ isReady: () -> Bool) async -> Bool {
    let end = ContinuousClock.now + patience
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
