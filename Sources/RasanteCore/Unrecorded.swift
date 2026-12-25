import Foundation

public extension URLSession {
  /// A rede comum do macOS grava em disco cada pedido, com a chave de acesso, o texto da tela e as fotos. Esta não grava nada.
  static let unrecorded: URLSession = {
    let settings = URLSessionConfiguration.ephemeral
    settings.urlCache = nil
    return URLSession(configuration: settings)
  }()
}

public extension URLCache {
  /// Apaga o que versões antigas do app gravaram pela rede comum.
  static func eraseRecords(in folder: URL = .cachesDirectory.appending(path: Bundle.main.bundleIdentifier ?? ProcessInfo.processInfo.processName)) {
    for name in ["Cache.db", "Cache.db-shm", "Cache.db-wal", "fsCachedData"] { try? FileManager.default.removeItem(at: folder.appending(path: name)) }
  }
}
