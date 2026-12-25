import Foundation

public enum WindowPlacement: String, Sendable {
  case left = "janela a esquerda"
  case right = "janela a direita"
  case full = "maximiza a janela"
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
      guard command.count <= 100, !command.contains(where: \.isNewline), !words(command).contains("nao") else { return false }
      if WindowPlacement(rawValue: fold(command)) != nil { return true }
      guard parser.sequence(in: command).isEmpty, let step = parser.parse(command) else { return false }
      switch step {
      case .openApp, .scroll, .click, .choose: return true
      default: return false
      }
    }
  }

  static func trigger(_ heard: Heard) -> String? {
    let keys = heard.readings.map { words($0.text) }
    guard keys.contains(where: { $0.first == "rotina" || $0.starts(with: ["executar", "rotina"]) }) else { return nil }
    let names = keys.map { key in
      if key.first == "rotina" { return key.dropFirst().joined(separator: " ") }
      if key.starts(with: ["executar", "rotina"]) { return key.dropFirst(2).joined(separator: " ") }
      return ""
    }
    return Set(names).count == 1 ? names.first : ""
  }
}
