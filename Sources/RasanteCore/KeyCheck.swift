import Foundation

extension Provider {
  public typealias Web = @Sendable (URLRequest) async throws -> (status: Int, body: Data)

  public static let web: Web = { request in
    let (body, response) = try await URLSession.unrecorded.data(for: request)
    return ((response as? HTTPURLResponse)?.statusCode ?? 0, body)
  }

  public static func cleaned(_ key: String) -> String {
    key.trimmingCharacters(in: .whitespacesAndNewlines.union(CharacterSet(charactersIn: "\"'“”")))
  }

  public func accepts(_ key: String, web: Web = Provider.web) async throws -> Bool {
    let path = self == .gemini ? "v1beta/models" : "v1/models"
    var request = URLRequest(url: home.appending(path: path), timeoutInterval: 15)
    switch self {
    case .claude:
      request.setValue(key, forHTTPHeaderField: "x-api-key")
      request.setValue(ClaudeWire.version, forHTTPHeaderField: "anthropic-version")
    case .chatGPT: request.setValue("Bearer \(key)", forHTTPHeaderField: "authorization")
    case .gemini: request.setValue(key, forHTTPHeaderField: "x-goog-api-key")
    }
    let (status, body) = try await web(request)
    if status == 200 { return true }
    return switch wire.error(status: status, body: String(decoding: body, as: UTF8.self)) {
    case .unauthorized: false
    case .notAllowed: self != .gemini
    default: true
    }
  }
}
