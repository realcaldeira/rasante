import Foundation
import Testing
@testable import RasanteCore

/// A rede comum do macOS grava em disco cada pedido à IA: a chave de acesso, o texto da tela e as fotos.
struct PrivacyTests {
  private static let project = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()

  @Test func noRequestIsWrittenToDisk() throws {
    #expect(URLSession.unrecorded.configuration.urlCache == nil)
    let sources = try #require(FileManager.default.enumerator(at: Self.project.appending(path: "Sources"), includingPropertiesForKeys: nil))
    let files = sources.compactMap { $0 as? URL }.filter { $0.pathExtension == "swift" }
    #expect(files.count > 20)
    for file in files { #expect(try !String(contentsOf: file, encoding: .utf8).contains("URLSession.shared"), "\(file.lastPathComponent)") }
  }

  @Test func erasesWhatOldVersionsWrote() throws {
    let files = FileManager.default, folder = files.temporaryDirectory.appending(path: "rasante-\(UUID().uuidString)")
    try files.createDirectory(at: folder.appending(path: "fsCachedData"), withIntermediateDirectories: true)
    defer { try? files.removeItem(at: folder) }
    for name in ["Cache.db", "Cache.db-shm", "Cache.db-wal", "fsCachedData/foto", "outra-coisa"] { try Data("x".utf8).write(to: folder.appending(path: name)) }
    URLCache.eraseRecords(in: folder)
    #expect(try files.contentsOfDirectory(atPath: folder.path) == ["outra-coisa"])
    // Na primeira vez que o app abre, não há nada para apagar.
    URLCache.eraseRecords(in: folder.appending(path: "não existe"))
  }
}
