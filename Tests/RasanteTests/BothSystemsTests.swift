import Foundation
import Testing

/// O Mac e o Windows têm códigos separados, e as instruções da IA só são medidas no Mac: as duas cópias têm de dizer o mesmo.
struct BothSystemsTests {
  private static let project = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()

  /// As linhas que estão entre aspas triplas.
  private func instructions(in path: String) throws -> [String] {
    let pieces = try String(contentsOf: Self.project.appending(path: path), encoding: .utf8).components(separatedBy: "\"\"\"")
    return stride(from: 1, to: pieces.count, by: 2).flatMap { pieces[$0].split(separator: "\n") }.map { $0.trimmingCharacters(in: .whitespaces) }.filter { !$0.isEmpty }
  }

  @Test func theInstructionsSayTheSame() throws {
    let names = [("the user's Mac", "the user's Windows PC"), ("on this Mac", "on this PC"), ("Finder", "Explorer"), ("cmd+down", "ctrl+end"), ("cmd+", "ctrl+")]
    let mac = try instructions(in: "Sources/RasanteCore/ClaudeBrain.swift").map { line in names.reduce(line) { $0.replacing($1.0, with: $1.1) } }
    // Só no Windows a legenda e a seta do próprio app podem sair na foto.
    let windows = try instructions(in: "windows/Rasante.Core/ClaudeBrain.cs").filter { !$0.hasPrefix("- An orange arrow") }
    #expect(mac.count == windows.count && mac.count > 40)
    for (one, other) in zip(mac, windows) { #expect(one == other) }
  }
}
