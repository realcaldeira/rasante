import Foundation
import Testing

/// Roda os scripts do projeto com um `open` de mentira, que anota onde o macOS gravaria o resultado.
struct ScriptsTests {
  private static let project = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()

  /// O macOS se recusa a abrir o app (erro -10810) quando a saída dele vai para Documentos, onde o projeto pode estar.
  @Test(arguments: ["test-real.sh", "compare.sh"]) func resultGoesWhereTheSystemMayWrite(script: String) throws {
    let files = FileManager.default
    let home = files.temporaryDirectory.appending(path: "rasante-\(UUID().uuidString)"), tools = home.appending(path: "bin")
    try files.createDirectory(at: tools, withIntermediateDirectories: true)
    defer { try? files.removeItem(at: home) }
    let fakes = ["open": "#!/bin/zsh\nprint -r -- \"$3\" > \"$HOME/pedido\"\nprint 'resultado de teste\\nfim' >> \"$3\"\n", "pkill": "#!/bin/zsh\n"]
    for (name, text) in fakes {
      let tool = tools.appending(path: name)
      try text.write(to: tool, atomically: true, encoding: .utf8)
      try files.setAttributes([.posixPermissions: 0o755], ofItemAtPath: tool.path)
    }
    let process = Process(), output = Pipe()
    process.executableURL = Self.project.appending(path: script)
    process.environment = ["HOME": home.path, "PATH": "\(tools.path):/usr/bin:/bin"]
    process.standardOutput = output
    try process.run()
    process.waitUntilExit()
    let shown = String(decoding: output.fileHandleForReading.availableData, as: UTF8.self)
    let result = try String(contentsOf: home.appending(path: "pedido"), encoding: .utf8)
    #expect(process.terminationStatus == 0)
    #expect(result.hasPrefix(home.appending(path: "Library/Logs/Rasante").path), "\(result)")
    #expect(shown.contains("resultado de teste"))
  }
}
