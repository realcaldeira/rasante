import CryptoKit
import Foundation
import RasanteCore

public actor ChatGPTSignIn {
  public enum Problem: LocalizedError, Equatable {
    case refused, gaveUp, notShared, untrusted, unreachable

    public var errorDescription: String? {
      switch self {
      case .refused: tr("O acesso não foi autorizado no ChatGPT.", "Access wasn't authorized in ChatGPT.")
      case .gaveUp: tr("O login não terminou. Pode tentar de novo.", "The sign-in didn't finish. You can try again.")
      case .notShared: tr("O ChatGPT não liberou o uso do seu plano aqui. Dá para usar uma chave da API.", "ChatGPT didn't allow your plan to be used here. You can use an API key instead.")
      case .untrusted: tr("A resposta do login não veio como devia, e eu não a usei. Tente de novo.", "The sign-in reply wasn't what it should be, so I didn't use it. Try again.")
      case .unreachable: tr("Não consegui falar com o ChatGPT. Confira a internet e tente de novo.", "I couldn't reach ChatGPT. Check your internet and try again.")
      }
    }
  }

  public struct Shelf: Sendable {
    let read: @Sendable () -> Data?
    let write: @Sendable (Data) -> Bool

    public init(read: @escaping @Sendable () -> Data?, write: @escaping @Sendable (Data) -> Bool) {
      self.read = read
      self.write = write
    }

    public static let keychain = Shelf(read: { KeyVault.load("chatgpt-sign-in") }, write: { KeyVault.store($0, "chatgpt-sign-in") })
  }

  struct Registration: Codable, Equatable {
    struct Session: Codable, Equatable {
      var idToken: String
      var accessToken: String
      var refreshToken: String
      var expiresAt: Date
    }
    var hostID = "urn:uuid:\(UUID().uuidString.lowercased())"
    var clientID: String?
    var session: Session?
  }

  private struct Grant: Decodable {
    let accessToken: String
    let refreshToken: String
    let idToken: String?
    let expiresIn: Double
    let scope: String?
  }

  static let issuer = "https://auth.openai.com", service = "https://api.openai.com/v1", newcomer = "dynamic_agent_client", planScope = "chatgpt.tokens.use.direct"
  private static let authorizePage = "https://auth.openai.com/api/accounts/authorize"
  private static let tokenPage = "https://auth.openai.com/api/accounts/oauth/token"
  private static let revokePage = "https://auth.openai.com/api/accounts/oauth/revoke"
  private static let keysPage = "https://auth.openai.com/.well-known/jwks.json"
  private static let path = "/auth/callback"
  private static let deadRefreshes: Set = ["invalid_grant", "invalid_refresh_token", "token_expired", "refresh_token_expired", "refresh_token_invalidated", "refresh_token_reused"]
  private static let deadClients: Set = ["invalid_client", "unauthorized_client"]
  private static let margin = 300.0

  private let shelf: Shelf
  private let web: Provider.Web
  private let patience: Duration
  private var known: Registration?
  private var isRejected = false
  private var renewal: Task<String?, Never>?

  public init(shelf: Shelf = .keychain, web: @escaping Provider.Web = Provider.web, patience: Duration = .seconds(600)) {
    self.shelf = shelf
    self.web = web
    self.patience = patience
  }

  private var registration: Registration {
    get { known ?? shelf.read().flatMap { try? JSONDecoder().decode(Registration.self, from: $0) } ?? Registration() }
    set {
      known = newValue
      if let data = try? JSONEncoder().encode(newValue) { _ = shelf.write(data) }
    }
  }

  public func signIn(opening: @escaping @Sendable (URL) -> Void) async throws {
    let before = registration
    registration = before
    let state = Data.random(32).base64URL, nonce = Data.random(32).base64URL, verifier = Data.random(48).base64URL
    let door = try await LocalDoor.open(path: Self.path, state: state)
    defer { door.close() }
    guard let page = Self.authorization(before, returningTo: door.address, state: state, nonce: nonce, verifier: verifier) else { throw Problem.untrusted }
    opening(page)
    guard let visit = await door.visit(within: patience) else { throw Problem.gaveUp }
    try Task.checkCancellation()
    if let error = visit["error"] {
      if Self.deadClients.contains(error) { registration.clientID = nil }
      throw error == "access_denied" ? Problem.refused : .gaveUp
    }
    guard let code = visit["code"], let client = visit["client_id"] ?? before.clientID, before.clientID == nil || before.clientID == client,
          visit["iss"] == nil || visit["iss"] == Self.issuer else { throw Problem.untrusted }
    let grant = try await grant(["grant_type": "authorization_code", "code": code, "code_verifier": verifier, "redirect_uri": door.address.absoluteString, "client_id": client])
    guard let identity = grant.idToken, try await IdentityToken(text: identity).isGenuine(from: Self.issuer, to: client, nonce: nonce, signedBy: keys()) else { throw Problem.untrusted }
    guard (grant.scope ?? visit["scope"] ?? "").split(separator: " ").contains(Substring(Self.planScope)) else { throw Problem.notShared }
    var now = registration
    now.clientID = client
    now.session = Self.session(from: grant, identity: identity)
    registration = now
    isRejected = false
  }

  public func token() async -> String? {
    guard let session = registration.session else { return nil }
    if !isRejected, session.expiresAt.timeIntervalSinceNow > Self.margin { return session.accessToken }
    if let renewal { return await renewal.value }
    let work = Task { await renew(session) }
    renewal = work
    defer { renewal = nil }
    return await work.value
  }

  func reject() { isRejected = true }

  public func signOut() async -> Bool {
    let old = registration
    registration.session = nil
    guard let session = old.session, let client = old.clientID else { return true }
    let answer = try? await web(Self.form(Self.revokePage, ["token": session.refreshToken, "token_type_hint": "refresh_token", "client_id": client]))
    return answer?.status == 200
  }

  private func renew(_ session: Registration.Session) async -> String? {
    guard let client = registration.clientID else { return nil }
    do {
      let grant = try await grant(["grant_type": "refresh_token", "refresh_token": session.refreshToken, "client_id": client])
      guard registration.session == session else { return registration.session?.accessToken }
      registration.session = Self.session(from: grant, identity: grant.idToken ?? session.idToken)
      isRejected = false
      return grant.accessToken
    } catch Problem.gaveUp {
      if registration.session == session { registration.session = nil }
      return registration.session?.accessToken
    } catch {
      return session.accessToken
    }
  }

  private func grant(_ fields: [String: String]) async throws -> Grant {
    struct Refusal: Decodable { let error: String? }
    let answer: (status: Int, body: Data)
    do { answer = try await web(Self.form(Self.tokenPage, fields.merging(["resource": Self.service]) { $1 })) } catch { throw Problem.unreachable }
    let decoder = JSONDecoder()
    decoder.keyDecodingStrategy = .convertFromSnakeCase
    if answer.status == 200 {
      guard let grant = try? decoder.decode(Grant.self, from: answer.body) else { throw Problem.untrusted }
      return grant
    }
    let error = (try? decoder.decode(Refusal.self, from: answer.body))?.error ?? ""
    if Self.deadClients.contains(error) { registration.clientID = nil }
    throw Self.deadRefreshes.union(Self.deadClients).contains(error) ? Problem.gaveUp : .unreachable
  }

  private func keys() async throws -> IdentityToken.Keys {
    guard let page = URL(string: Self.keysPage), let answer = try? await web(URLRequest(url: page, timeoutInterval: 15)), answer.status == 200 else { throw Problem.unreachable }
    guard let keys = try? JSONDecoder().decode(IdentityToken.Keys.self, from: answer.body) else { throw Problem.untrusted }
    return keys
  }

  private static func session(from grant: Grant, identity: String) -> Registration.Session {
    Registration.Session(idToken: identity, accessToken: grant.accessToken, refreshToken: grant.refreshToken, expiresAt: .now + grant.expiresIn)
  }

  private static func authorization(_ registration: Registration, returningTo address: URL, state: String, nonce: String, verifier: String) -> URL? {
    var fields = [
      "client_id": registration.clientID ?? newcomer, "ext_agent_host_id": registration.hostID, "response_type": "code", "redirect_uri": address.absoluteString,
      "scope": "openid profile email offline_access resource.invoke \(planScope)", "resource": service, "state": state, "nonce": nonce,
      "code_challenge_method": "S256", "code_challenge": Data(SHA256.hash(data: Data(verifier.utf8))).base64URL,
    ]
    if registration.clientID == nil { fields["agent_name_hint"] = "Rasante" }
    if let session = registration.session { fields["id_token_hint"] = session.idToken }
    return URL(string: "\(authorizePage)?\(encoded(fields))")
  }

  private static func form(_ page: String, _ fields: [String: String]) throws -> URLRequest {
    guard let address = URL(string: page) else { throw URLError(.badURL) }
    var request = URLRequest(url: address, timeoutInterval: 20)
    request.httpMethod = "POST"
    request.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "content-type")
    request.httpBody = Data(encoded(fields).utf8)
    return request
  }

  private static func encoded(_ fields: [String: String]) -> String {
    let plain = CharacterSet(charactersIn: "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~")
    return fields.sorted { $0.key < $1.key }.map { "\($0.key)=\($0.value.addingPercentEncoding(withAllowedCharacters: plain) ?? "")" }.joined(separator: "&")
  }
}
