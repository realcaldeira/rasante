import Foundation

public enum WindowPlacement: String, Sendable {
  case left = "janela a esquerda"
  case right = "janela a direita"
  case full = "maximiza a janela"

  private static let english: [String: WindowPlacement] = [
    "window left": .left, "window to the left": .left, "window on the left": .left, "window right": .right, "window to the right": .right, "window on the right": .right,
    "maximize window": .full, "maximize the window": .full,
  ]

  public init?(command: String) {
    guard let placement = WindowPlacement(rawValue: fold(command)) ?? Self.english[fold(command)] else { return nil }
    self = placement
  }
}

public struct Routine: Codable, Equatable, Sendable {
  public let name: String
  public let commands: [String]

  public init(name: String, commands: [String]) {
    self.name = name.trimmingCharacters(in: .whitespacesAndNewlines)
    self.commands = commands.map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
  }

  public var key: String { words(name).joined(separator: " ") }

  public func isValid(using parser: ReflexParser) -> Bool {
    guard !key.isEmpty, name.count <= 48, !name.contains(where: \.isNewline), (1...12).contains(commands.count) else { return false }
    return commands.allSatisfy { command in
      guard command.count <= 100, !command.contains(where: \.isNewline), !Reading(command).hasNo else { return false }
      if WindowPlacement(command: command) != nil { return true }
      guard parser.sequence(in: command).isEmpty, let step = parser.parse(command) else { return false }
      switch step {
      case .openApp, .scroll, .click, .choose: return true
      default: return false
      }
    }
  }

  static func trigger(_ heard: Heard) -> String? {
    let keys = heard.readings.map { words($0.text) }
    let noun = byLanguage("rotina", "routine"), openings = byLanguage([["executar", noun], [noun]], [["run", "the", noun], ["run", noun], [noun]])
    guard keys.contains(where: { key in openings.contains { key.starts(with: $0) } }) else { return nil }
    let names = keys.map { key in openings.first { key.starts(with: $0) }.map { key.dropFirst($0.count).joined(separator: " ") } ?? "" }
    return Set(names).count == 1 ? names.first : ""
  }
}
