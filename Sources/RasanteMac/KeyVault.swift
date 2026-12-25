import Foundation
import RasanteCore
import Security

/// A chave da API, guardada nas Chaves do macOS.
public enum KeyVault {
  private static var item: [CFString: Any] {
    [kSecClass: kSecClassGenericPassword, kSecAttrService: "Rasante", kSecAttrAccount: "anthropic-api-key"]
  }

  public static func read() -> String? {
    var found: CFTypeRef?
    let query = item.merging([kSecReturnData: true]) { $1 }
    guard SecItemCopyMatching(query as CFDictionary, &found) == errSecSuccess, let data = found as? Data else { return nil }
    return String(decoding: data, as: UTF8.self)
  }

  public static func remove() { SecItemDelete(item as CFDictionary) }

  public static func save(_ key: String) -> Bool {
    SecItemDelete(item as CFDictionary)
    return SecItemAdd(item.merging([kSecValueData: Data(key.utf8)]) { $1 } as CFDictionary, nil) == errSecSuccess
  }
}

/// O login feito no navegador com `ant auth login`. Quem guarda e renova o acesso é o próprio `ant`; aqui o token só passa pela memória.
public actor BrowserSignIn {
  private static let lifetime = Duration.seconds(60)
  private var cached: (token: String, readAt: ContinuousClock.Instant)?
  private let route: Route?

  public init(route: Route? = nil) { self.route = route }

  /// A chave da API salva nas Chaves, se houver; senão, o login do navegador.
  public func credential() async -> Credential? {
    if let key = KeyVault.read() { return .apiKey(key) }
    return await token().map(Credential.token)
  }

  /// O modelo com este acesso. Um acesso recusado não fica guardado: depois de um login novo, vale o novo na hora.
  public nonisolated var brain: ClaudeBrain {
    ClaudeBrain(credential: { await self.credential() }, onRejected: { await self.forget() }, owner: NSFullUserName, route: route)
  }

  private func forget() { cached = nil }

  private func token() async -> String? {
    if let cached, .now - cached.readAt < Self.lifetime { return cached.token }
    guard let program = LoginProgram.installed,
          let token = await Self.output(of: program, ["auth", "print-credentials", "--access-token"]) else { return nil }
    cached = (token, .now)
    return token
  }

  private static func output(of program: URL, _ arguments: [String]) async -> String? {
    let process = Process(), pipe = Pipe()
    process.executableURL = program
    process.arguments = arguments
    process.standardOutput = pipe
    process.standardError = FileHandle.nullDevice
    process.standardInput = FileHandle.nullDevice
    let status: Int32? = await withCheckedContinuation { done in
      process.terminationHandler = { done.resume(returning: $0.terminationStatus) }
      do { try process.run() } catch {
        process.terminationHandler = nil
        done.resume(returning: nil)
      }
    }
    guard status == 0, let data = try? pipe.fileHandleForReading.readToEnd() else { return nil }
    let text = String(decoding: data, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
    return text.isEmpty ? nil : text
  }
}
