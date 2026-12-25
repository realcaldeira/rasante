import AppKit
import CryptoKit
import Foundation
import RasanteCore
import RasanteMac
import Testing
@testable import Rasante

struct LoginProgramTests {
  private func folder() throws -> URL {
    let folder = FileManager.default.temporaryDirectory.appending(path: "rasante-login-\(UUID().uuidString)")
    try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    return folder
  }

  private func zip(_ script: String) throws -> Data {
    let folder = try folder(), archive = folder.appending(path: "ant.zip")
    try Data(script.utf8).write(to: folder.appending(path: "ant"))
    let process = try Process.run(URL(filePath: "/usr/bin/zip"), arguments: ["-q", "-j", archive.path, folder.appending(path: "ant").path])
    process.waitUntilExit()
    return try Data(contentsOf: archive)
  }

  /// Só entra no computador o arquivo oficial, byte por byte.
  @Test func installsOnlyTheExactProgram() async throws {
    let target = try folder(), zip = try zip("#!/bin/sh\nexit 0\n")
    let hash = SHA256.hash(data: zip).map { String(format: "%02x", $0) }.joined()
    #expect(throws: LoginProgram.Damaged.self) { try LoginProgram.install(zip + Data([0]), expecting: hash, in: target) }
    #expect(try FileManager.default.contentsOfDirectory(atPath: target.path).isEmpty)
    let program = try LoginProgram.install(zip, expecting: hash, in: target.appending(path: "bin"))
    #expect(FileManager.default.isExecutableFile(atPath: program.path))
    #expect(await LoginProgram.run(program, [], patience: .seconds(5)))
  }

  /// O Apache Ant tem o mesmo nome e não sabe entrar em conta nenhuma.
  @Test func doesNotMistakeAnotherAntForIt() throws {
    let other = try folder().appending(path: "ant")
    try Data("#!/bin/sh\n".utf8).write(to: other)
    try FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: other.path)
    #expect(!LoginProgram.isLoginProgram(other))
    #expect(LoginProgram.isLoginProgram(URL(filePath: "/bin/sleep")))
    #expect(!LoginProgram.isLoginProgram(URL(filePath: "/nao/existe")))
  }

  /// Quem desiste no navegador só fecha a aba, e o programa ficaria esperando para sempre.
  @Test func stopsWaitingForSomeoneWhoGaveUp() async {
    let start = ContinuousClock.now
    #expect(await !LoginProgram.run(URL(filePath: "/bin/sleep"), ["30"], patience: .milliseconds(200)))
    #expect(.now - start < .seconds(5))
    #expect(await !LoginProgram.run(URL(filePath: "/usr/bin/false"), [], patience: .seconds(5)))
  }

  /// Interromper a espera também encerra o programa.
  @Test func cancellingStopsTheProgram() async {
    let waiting = Task { await LoginProgram.run(URL(filePath: "/bin/sleep"), ["30"], patience: .seconds(20)) }
    try? await Task.sleep(for: .milliseconds(100))
    let start = ContinuousClock.now
    waiting.cancel()
    #expect(await !waiting.value)
    #expect(.now - start < .seconds(5))
  }
}

extension ScreenTests {
  @MainActor struct AccountTests {
    init() { _ = NSApplication.shared }

    @Test func enteringShowsThatItIsWaitingAndThenTheAccount() async throws {
      let model = SettingsModel()
      model.account = .none
      var isIn = false, entries = 0
      model.readAccount = { _ in isIn ? .token("t") : nil }
      model.signIn = { _ in
        entries += 1
        try? await Task.sleep(for: .milliseconds(60))
        isIn = true
      }
      model.enterAccount()
      // Um segundo clique não abre outra aba.
      model.enterAccount()
      #expect(model.isSigningIn)
      #expect(model.accountDetail == "Termine no navegador")
      for _ in 0..<100 where model.account != .browser { try await Task.sleep(for: .milliseconds(10)) }
      #expect(model.account == .browser)
      #expect(!model.isSigningIn)
      #expect(entries == 1)
    }
  }
}
