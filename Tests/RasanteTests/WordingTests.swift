import Foundation
import Testing

struct WordingTests {
  private static let sources = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().appending(path: "Sources")
  private static let screens = [
    "Rasante/Assistant", "Rasante/Badge", "Rasante/Board", "Rasante/Bubble", "Rasante/CaptionCard", "Rasante/Guide", "Rasante/KeySheet", "Rasante/LocalCommands", "Rasante/MainMenu", "Rasante/ModelMenu", "Rasante/Sea", "Rasante/Seascape",
    "Rasante/Settings", "Rasante/SettingsView", "RasanteMac/ChatGPTSignIn", "RasanteMac/LocalDoor", "RasanteMac/LoginProgram", "RasanteMac/MacHands", "RasanteMac/Recording", "RasanteCore/Provider", "RasanteCore/ModelBrain", "RasanteCore/Sight",
  ]
  private static var accented: Regex<Substring> { /"[^"]*[áàâãéêíóôõúçÁÀÂÃÉÊÍÓÔÕÚÇ][^"]*"/ }

  @Test(arguments: screens) func everythingShownExistsInBothLanguages(path: String) throws {
    let text = try String(contentsOf: Self.sources.appending(path: "\(path).swift"), encoding: .utf8)
    let pieces = text.components(separatedBy: "\"\"\""), code = stride(from: 0, to: pieces.count, by: 2).map { pieces[$0] }.joined(separator: "\n")
    for line in code.split(separator: "\n") where line.contains(Self.accented) {
      let plain = line.trimmingCharacters(in: .whitespaces)
      guard !plain.hasPrefix("//"), !plain.contains("tr("), !plain.contains("byLanguage("), !plain.contains("english"), !plain.contains("log.notice("), !plain.contains("Logger("), !plain.hasPrefix("(\"") else { continue }
      Issue.record("\(path): \(plain.prefix(200))")
    }
  }
}
