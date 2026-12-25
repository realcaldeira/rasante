/// Um atalho já interpretado. Quem compara atalhos compara isto, nunca o texto: "command+enter" e "cmd+return" são o mesmo.
public struct KeyCombo: Equatable, Hashable, Sendable {
  public enum Modifier: Sendable { case command, shift, option, control }

  public let keyCode: UInt16
  public let modifiers: Set<Modifier>

  public var pastes: Bool { modifiers.contains(.command) && keyCode == Self.keyCodes["v"] }

  public init(keyCode: UInt16, modifiers: Set<Modifier> = []) {
    self.keyCode = keyCode
    self.modifiers = modifiers
  }

  public init?(_ text: String) {
    var parts = text.lowercased().split(separator: "+", omittingEmptySubsequences: false).map { $0.trimming(while: \.isWhitespace) }
    // "cmd++": o último "+" é a tecla, que no teclado é ⇧ com "=".
    if parts.suffix(2) == ["", ""] { parts.replaceSubrange((parts.count - 2)..., with: ["shift", "="]) }
    guard let key = parts.last, let keyCode = Self.keyCodes[key] else { return nil }
    let modifiers = parts.dropLast().map { Self.modifiersByName[$0] }
    guard !modifiers.contains(nil) else { return nil }
    self.init(keyCode: keyCode, modifiers: Set(modifiers.compactMap(\.self)))
  }

  private static let modifiersByName: [String: Modifier] = [
    "cmd": .command, "command": .command, "⌘": .command,
    "shift": .shift, "⇧": .shift,
    "option": .option, "opt": .option, "alt": .option, "⌥": .option,
    "ctrl": .control, "control": .control, "⌃": .control,
  ]

  private static let keyCodes: [String: UInt16] = [
    "a": 0, "s": 1, "d": 2, "f": 3, "h": 4, "g": 5, "z": 6, "x": 7, "c": 8, "v": 9, "b": 11, "q": 12, "w": 13, "e": 14, "r": 15,
    "y": 16, "t": 17, "o": 31, "u": 32, "i": 34, "p": 35, "l": 37, "j": 38, "k": 40, "n": 45, "m": 46,
    "1": 18, "2": 19, "3": 20, "4": 21, "5": 23, "6": 22, "7": 26, "8": 28, "9": 25, "0": 29, ",": 43, ".": 47, "-": 27, "=": 24,
    "return": 36, "enter": 36, "tab": 48, "space": 49, "delete": 51, "backspace": 51, "forwarddelete": 117, "escape": 53, "esc": 53,
    "left": 123, "right": 124, "down": 125, "up": 126, "home": 115, "end": 119, "pageup": 116, "pagedown": 121,
    "f1": 122, "f2": 120, "f3": 99, "f4": 118, "f5": 96, "f6": 97, "f7": 98, "f8": 100, "f9": 101, "f10": 109, "f11": 103, "f12": 111,
  ]
}

private extension Substring {
  func trimming(while shouldTrim: (Character) -> Bool) -> String {
    String(drop(while: shouldTrim).reversed().drop(while: shouldTrim).reversed())
  }
}
