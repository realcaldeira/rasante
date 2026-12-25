import CryptoKit
import Foundation
import RasanteCore
import Security
import Synchronization
import Testing
@testable import RasanteMac

struct ChatGPTSignInTests {
  private typealias Problem = ChatGPTSignIn.Problem
  private typealias Registration = ChatGPTSignIn.Registration

  private final class Drawer: Sendable {
    private let content: Mutex<Data?>
    init(_ registration: Registration? = nil) { content = Mutex(registration.flatMap { try? JSONEncoder().encode($0) }) }

    var shelf: ChatGPTSignIn.Shelf {
      ChatGPTSignIn.Shelf(read: { self.content.withLock(\.self) }, write: { data in
        self.content.withLock { $0 = data }
        return true
      })
    }
    var registration: Registration? { content.withLock(\.self).flatMap { try? JSONDecoder().decode(Registration.self, from: $0) } }
  }

  private final class Office: @unchecked Sendable {
    struct Lie: Sendable {
      var issuer = ChatGPTSignIn.issuer
      var audience: String?
      var nonce: String?
      var lifetime = 3600.0
      var isForged = false
    }

    let client = "oaiapp_novo"
    var lie = Lie()
    var scope = "openid chatgpt.tokens.use.direct"
    var refusal: (status: Int, error: String)?
    var isOffline = false
    private let key: SecKey, forger: SecKey
    private let state = Mutex<(asked: [[String: String]], nonce: String, count: Int)>(([], "", 0))

    init() throws {
      let rules = [kSecAttrKeyType: kSecAttrKeyTypeRSA, kSecAttrKeySizeInBits: 2048] as CFDictionary
      key = try #require(SecKeyCreateRandomKey(rules, nil))
      forger = try #require(SecKeyCreateRandomKey(rules, nil))
    }

    var asked: [[String: String]] { state.withLock(\.asked) }

    func note(nonce: String) { state.withLock { $0.nonce = nonce } }

    func answer(_ request: URLRequest) throws -> (status: Int, body: Data) {
      if isOffline { throw URLError(.notConnectedToInternet) }
      let page = request.url?.lastPathComponent ?? ""
      if page == "jwks.json" { return (200, try JSONSerialization.data(withJSONObject: ["keys": [try publicKey()]])) }
      let fields = ChatGPTSignInTests.fields(String(decoding: request.httpBody ?? Data(), as: UTF8.self)).merging(["page": page]) { $1 }
      let (nonce, count) = state.withLock {
        $0.asked.append(fields)
        $0.count += 1
        return ($0.nonce, $0.count)
      }
      if page == "revoke" { return (200, Data()) }
      if let refusal { return (refusal.status, Data(#"{"error":"\#(refusal.error)"}"#.utf8)) }
      let grant: [String: Any] = ["access_token": "acesso-\(count)", "refresh_token": "renova-\(count)", "id_token": try identity(for: fields["client_id"] ?? "", nonce), "token_type": "Bearer",
                                  "expires_in": 3600, "scope": scope]
      return (200, try JSONSerialization.data(withJSONObject: grant))
    }

    private func identity(for client: String, _ nonce: String) throws -> String {
      let head = try JSONSerialization.data(withJSONObject: ["alg": "RS256", "kid": "um"]).base64URL
      let claims: [String: Any] = ["iss": lie.issuer, "aud": [lie.audience ?? client], "nonce": lie.nonce ?? nonce, "sub": "pessoa", "exp": Date.now.timeIntervalSince1970 + lie.lifetime]
      let signed = "\(head).\(try JSONSerialization.data(withJSONObject: claims).base64URL)"
      let signature = try #require(SecKeyCreateSignature(lie.isForged ? forger : key, .rsaSignatureMessagePKCS1v15SHA256, Data(signed.utf8) as CFData, nil) as Data?)
      return "\(signed).\(signature.base64URL)"
    }

    private func publicKey() throws -> [String: String] {
      let whole = try #require(SecKeyCopyPublicKey(key).flatMap { SecKeyCopyExternalRepresentation($0, nil) } as Data?)
      return ["kid": "um", "kty": "RSA", "alg": "RS256", "n": whole.dropFirst(9).prefix(256).base64URL, "e": whole.suffix(3).base64URL]
    }
  }

  private static func fields(_ query: String) -> [String: String] {
    Dictionary((URLComponents(string: "?\(query)")?.queryItems ?? []).map { ($0.name, $0.value ?? "") }) { $1 }
  }

  private static func visit(_ page: [String: String], with items: [String: String]) async throws -> Int {
    var address = try #require(URLComponents(string: page["redirect_uri"] ?? ""))
    address.queryItems = items.map { URLQueryItem(name: $0.key, value: $0.value) }
    let (_, response) = try await URLSession(configuration: .ephemeral).data(from: try #require(address.url))
    return (response as? HTTPURLResponse)?.statusCode ?? 0
  }

  private func signIn(_ drawer: Drawer, _ office: Office, answering answer: [String: String]? = nil, patience: Duration = .seconds(10)) async throws -> [String: String] {
    let opened = Mutex<[String: String]>([:])
    let person = ChatGPTSignIn(shelf: drawer.shelf, web: { try office.answer($0) }, patience: patience)
    try await person.signIn { page in
      let fields = Self.fields(page.query(percentEncoded: true) ?? "")
      opened.withLock { $0 = fields.merging(["page": page.absoluteString]) { $1 } }
      office.note(nonce: fields["nonce"] ?? "")
      Task { _ = try await Self.visit(fields, with: (answer ?? ["code": "codigo", "client_id": office.client]).merging(["state": fields["state"] ?? ""]) { $1 }) }
    }
    return opened.withLock(\.self)
  }

  @Test func theFirstTimeRegistersThisComputerAndKeepsTheAccess() async throws {
    let drawer = Drawer(), office = try Office()
    let page = try await signIn(drawer, office)
    #expect(page["page"]?.hasPrefix("https://auth.openai.com/api/accounts/authorize?") == true)
    #expect(page["client_id"] == "dynamic_agent_client" && page["agent_name_hint"] == "Rasante" && page["resource"] == "https://api.openai.com/v1")
    #expect(page["ext_agent_host_id"]?.wholeMatch(of: /urn:uuid:[0-9a-f-]{36}/) != nil)
    #expect(page["redirect_uri"]?.wholeMatch(of: /http:\/\/127\.0\.0\.1:\d+\/auth\/callback/) != nil)
    #expect(page["scope"]?.split(separator: " ").contains("chatgpt.tokens.use.direct") == true)
    let asked = try #require(office.asked.first)
    #expect(asked["grant_type"] == "authorization_code" && asked["code"] == "codigo" && asked["client_id"] == office.client && asked["redirect_uri"] == page["redirect_uri"])
    let verifier = try #require(asked["code_verifier"])
    #expect(page["code_challenge"] == Data(SHA256.hash(data: Data(verifier.utf8))).base64URL)
    #expect(page["page"]?.contains(verifier) == false)
    let kept = try #require(drawer.registration)
    #expect(kept.clientID == office.client && kept.session?.accessToken == "acesso-1" && kept.hostID == page["ext_agent_host_id"])
    #expect(await ChatGPTSignIn(shelf: drawer.shelf, web: { try office.answer($0) }).token() == "acesso-1")
  }

  @Test func theNextTimesUseTheSameRegistration() async throws {
    let drawer = Drawer(), office = try Office()
    let first = try await signIn(drawer, office), second = try await signIn(drawer, office, answering: ["code": "outro"])
    #expect(second["client_id"] == office.client && second["agent_name_hint"] == nil)
    #expect(second["ext_agent_host_id"] == first["ext_agent_host_id"])
    #expect(second["state"] != first["state"] && second["nonce"] != first["nonce"] && second["code_challenge"] != first["code_challenge"])
    #expect(drawer.registration?.session?.accessToken == "acesso-2")
  }

  @Test(arguments: [
    Office.Lie(isForged: true), .init(issuer: "https://exemplo.com"), .init(audience: "outro"), .init(nonce: "outro"), .init(lifetime: -10),
  ])
  private func anAnswerFromSomeoneElseIsNotUsed(lie: Office.Lie) async throws {
    let drawer = Drawer(), office = try Office()
    office.lie = lie
    await #expect(throws: Problem.untrusted) { _ = try await signIn(drawer, office) }
    #expect(drawer.registration?.session == nil)
  }

  @Test(arguments: [(["error": "access_denied"], Problem.refused), (["code": "a", "client_id": "b", "iss": "https://exemplo.com"], .untrusted), (["code": "a"], .untrusted)])
  func aLoginThatDidNotHappenSaysWhy(answer: [String: String], expected: ChatGPTSignIn.Problem) async throws {
    let drawer = Drawer(), office = try Office()
    await #expect(throws: expected) { _ = try await signIn(drawer, office, answering: answer) }
    #expect(drawer.registration?.session == nil && office.asked.isEmpty)
  }

  @Test func withoutThePlanThereIsNoAccess() async throws {
    let drawer = Drawer(), office = try Office()
    office.scope = "openid profile"
    await #expect(throws: Problem.notShared) { _ = try await signIn(drawer, office) }
    #expect(drawer.registration?.session == nil)
  }

  @Test func aVisitWithoutTheSecretIsIgnored() async throws {
    let door = try await LocalDoor.open(path: "/auth/callback", state: "certo")
    defer { door.close() }
    let page = ["redirect_uri": door.address.absoluteString], other = ["redirect_uri": door.address.absoluteString.replacing("/auth/callback", with: "/favicon.ico")]
    #expect(try await Self.visit(page, with: ["state": "errado", "code": "a"]) == 404)
    #expect(try await Self.visit(other, with: ["state": "certo", "code": "a"]) == 404)
    #expect(try await Self.visit(page, with: ["state": "certo", "code": "b"]) == 200)
    #expect(await door.visit(within: .seconds(5))?["code"] == "b")
  }

  @Test func someoneWhoClosesTheTabIsNotWaitedForever() async throws {
    let person = ChatGPTSignIn(shelf: Drawer().shelf, web: { _ in throw URLError(.badURL) }, patience: .milliseconds(100))
    await #expect(throws: Problem.gaveUp) { try await person.signIn { _ in } }
  }

  private func registered(for seconds: Double) -> Registration {
    Registration(hostID: "urn:uuid:a", clientID: "oaiapp_a", session: .init(idToken: "id", accessToken: "velho", refreshToken: "renova", expiresAt: .now + seconds))
  }

  @Test func anAccessAboutToEndIsRenewedOnlyOnce() async throws {
    let drawer = Drawer(registered(for: 60)), office = try Office()
    let person = ChatGPTSignIn(shelf: drawer.shelf, web: { request in
      try await Task.sleep(for: .milliseconds(50))
      return try office.answer(request)
    })
    let tokens = await withTaskGroup(of: String?.self) { group in
      for _ in 0..<8 { group.addTask { await person.token() } }
      return await group.reduce(into: Set<String?>()) { $0.insert($1) }
    }
    #expect(tokens == ["acesso-1"])
    #expect(office.asked.count == 1)
    #expect(office.asked.first?["grant_type"] == "refresh_token" && office.asked.first?["refresh_token"] == "renova")
    #expect(drawer.registration?.session?.refreshToken == "renova-1")
  }

  @Test func aGoodAccessIsNotRenewedUntilItIsRefused() async throws {
    let office = try Office(), person = ChatGPTSignIn(shelf: Drawer(registered(for: 3600)).shelf, web: { try office.answer($0) })
    #expect(await person.token() == "velho")
    #expect(office.asked.isEmpty)
    await person.reject()
    #expect(await person.token() == "acesso-1")
    #expect(await person.token() == "acesso-1")
    #expect(office.asked.count == 1)
  }

  @Test func withoutInternetTheAccessIsKept() async throws {
    let drawer = Drawer(registered(for: 60)), office = try Office()
    office.isOffline = true
    #expect(await ChatGPTSignIn(shelf: drawer.shelf, web: { try office.answer($0) }).token() == "velho")
    #expect(drawer.registration?.session?.refreshToken == "renova")
  }

  @Test(arguments: [("invalid_grant", "oaiapp_a"), ("refresh_token_reused", "oaiapp_a"), ("invalid_client", nil)])
  func anAccessTakenAwayAsksForANewLogin(error: String, client: String?) async throws {
    let drawer = Drawer(registered(for: 60)), office = try Office()
    office.refusal = (400, error)
    #expect(await ChatGPTSignIn(shelf: drawer.shelf, web: { try office.answer($0) }).token() == nil)
    #expect(drawer.registration?.session == nil && drawer.registration?.clientID == client && drawer.registration?.hostID == "urn:uuid:a")
  }

  @Test func leavingTakesTheAccessBack() async throws {
    let drawer = Drawer(registered(for: 3600)), office = try Office()
    let person = ChatGPTSignIn(shelf: drawer.shelf, web: { try office.answer($0) })
    #expect(await person.signOut())
    #expect(office.asked == [["page": "revoke", "token": "renova", "token_type_hint": "refresh_token", "client_id": "oaiapp_a"]])
    #expect(await person.token() == nil)
    #expect(drawer.registration?.session == nil)
  }

  @Test func leavingWithoutInternetSaysTheAccessWasNotTakenBack() async throws {
    let drawer = Drawer(registered(for: 3600)), office = try Office()
    office.isOffline = true
    #expect(await !ChatGPTSignIn(shelf: drawer.shelf, web: { try office.answer($0) }).signOut())
    #expect(drawer.registration?.session == nil)
  }
}
