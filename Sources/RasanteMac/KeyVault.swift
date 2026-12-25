import Foundation
import RasanteCore
import Security

/// O que dá acesso a cada IA, guardado nas Chaves do macOS.
public enum KeyVault {
  public static func read(_ provider: Provider) -> String? { load(account(of: provider)).map { String(decoding: $0, as: UTF8.self) } }

  public static func remove(_ provider: Provider) { store(nil, account(of: provider)) }

  @discardableResult public static func save(_ key: String, for provider: Provider) -> Bool { store(Data(key.utf8), account(of: provider)) }

  private static func account(of provider: Provider) -> String {
    switch provider {
    case .claude: "anthropic-api-key"
    case .chatGPT: "openai-api-key"
    case .gemini: "gemini-api-key"
    }
  }

  private static func item(_ account: String) -> [CFString: Any] {
    [kSecClass: kSecClassGenericPassword, kSecAttrService: "Rasante", kSecAttrAccount: account]
  }

  static func load(_ account: String) -> Data? {
    var found: CFTypeRef?
    let query = item(account).merging([kSecReturnData: true]) { $1 }
    return SecItemCopyMatching(query as CFDictionary, &found) == errSecSuccess ? found as? Data : nil
  }

  @discardableResult static func store(_ data: Data?, _ account: String) -> Bool {
    let item = item(account)
    guard let data else { return [errSecSuccess, errSecItemNotFound].contains(SecItemDelete(item as CFDictionary)) }
    let status = SecItemUpdate(item as CFDictionary, [kSecValueData: data] as CFDictionary)
    return status == errSecSuccess || status == errSecItemNotFound && SecItemAdd(item.merging([kSecValueData: data]) { $1 } as CFDictionary, nil) == errSecSuccess
  }
}

/// O login feito no navegador com `ant auth login`. Quem guarda e renova o acesso é o próprio `ant`; aqui o token só passa pela memória.
public actor BrowserSignIn {
  private static let lifetime = Duration.seconds(60)
  private var cached: (token: String, readAt: ContinuousClock.Instant)?

  public init() {}

  /// Um acesso recusado não fica guardado: depois de um login novo, vale o novo na hora.
  func forget() { cached = nil }

  func token() async -> String? {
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
