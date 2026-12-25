import CryptoKit
import Foundation
import RasanteCore

/// Entrar na conta pelo navegador, com o programa oficial da Anthropic. Se ele não estiver no Mac, vem do endereço oficial.
/// Quem guarda o acesso é ele: o Rasante não vê senha nenhuma.
public enum LoginProgram {
  public struct Damaged: LocalizedError {
    public var errorDescription: String? { tr("O programa de login veio com defeito.", "The sign-in program arrived damaged.") }
  }

  private static let release = "https://github.com/anthropics/anthropic-cli/releases/download/v2.24.0/ant_2.24.0_macos_"
  #if arch(arm64)
  private static let (file, hash) = ("arm64.zip", "9785e3d9d694f4ad8761b438eaef9340d7f7a9aeaed62093cd120599ba0e36fe")
  #else
  private static let (file, hash) = ("amd64.zip", "3b6d8c3cbf58feeccefea015a6b1c574928ba067897b84d83ced1678dd9917f3")
  #endif
  /// Quem desiste no navegador só fecha a aba, e o programa ficaria esperando para sempre.
  private static let patience = Duration.seconds(600)
  private static let home = URL(filePath: NSHomeDirectory()).appending(path: ".local/bin")

  /// O que já está no Mac, instalado por você ou pelo Rasante.
  static var installed: URL? {
    [home.appending(path: "ant"), URL(filePath: "/opt/homebrew/bin/ant"), URL(filePath: "/usr/local/bin/ant")].first(where: isLoginProgram)
  }

  /// Existe outro programa chamado ant, o Apache Ant. Ele é um texto de comandos; o da Anthropic, não.
  public static func isLoginProgram(_ program: URL) -> Bool {
    guard FileManager.default.isExecutableFile(atPath: program.path), let file = try? FileHandle(forReadingFrom: program) else { return false }
    defer { try? file.close() }
    return (try? file.read(upToCount: 2)) != Data("#!".utf8)
  }

  /// Abre o navegador e termina quando a pessoa entra. false se ela desistiu ou não deu certo.
  public static func signIn() async throws -> Bool {
    if let installed { return await run(installed, ["auth", "login"], patience: patience) }
    guard let address = URL(string: release + file) else { throw URLError(.badURL) }
    let (zip, response) = try await URLSession.unrecorded.data(from: address)
    guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw URLError(.badServerResponse) }
    return try await run(install(zip, expecting: hash, in: home), ["auth", "login"], patience: patience)
  }

  public static func install(_ zip: Data, expecting hash: String, in folder: URL) throws -> URL {
    guard SHA256.hash(data: zip).map({ String(format: "%02x", $0) }).joined() == hash else { throw Damaged() }
    let files = FileManager.default, bench = files.temporaryDirectory.appending(path: "rasante-\(UUID().uuidString)")
    try files.createDirectory(at: bench, withIntermediateDirectories: true)
    defer { try? files.removeItem(at: bench) }
    let archive = bench.appending(path: "ant.zip"), program = bench.appending(path: "ant"), target = folder.appending(path: "ant")
    try zip.write(to: archive)
    let unzip = try Process.run(URL(filePath: "/usr/bin/unzip"), arguments: ["-o", "-q", "-j", archive.path, "ant", "-d", bench.path])
    unzip.waitUntilExit()
    guard unzip.terminationStatus == 0 else { throw Damaged() }
    try files.setAttributes([.posixPermissions: 0o755], ofItemAtPath: program.path)
    try files.createDirectory(at: folder, withIntermediateDirectories: true)
    // Só chega aqui quem não achou o programa, então o que houver nesse lugar não é ele.
    guard !files.fileExists(atPath: target.path) else { throw CocoaError(.fileWriteFileExists) }
    try files.moveItem(at: program, to: target)
    return target
  }

  /// true se o programa terminou bem dentro do prazo.
  public static func run(_ program: URL, _ arguments: [String], patience: Duration) async -> Bool {
    let process = Process()
    process.executableURL = program
    process.arguments = arguments
    process.standardInput = FileHandle.nullDevice
    process.standardOutput = FileHandle.nullDevice
    process.standardError = FileHandle.nullDevice
    let limit = Task {
      try await Task.sleep(for: patience)
      if process.isRunning { process.terminate() }
    }
    defer { limit.cancel() }
    return await withTaskCancellationHandler {
      await withCheckedContinuation { done in
        process.terminationHandler = { done.resume(returning: $0.terminationReason == .exit && $0.terminationStatus == 0) }
        do {
          try process.run()
          if Task.isCancelled { process.terminate() }
        } catch {
          process.terminationHandler = nil
          done.resume(returning: false)
        }
      }
    } onCancel: {
      if process.isRunning { process.terminate() }
    }
  }
}
