import Foundation
import Synchronization
import Testing
@testable import RasanteCore

struct KeyCheckTests {
  @Test(arguments: [
    (Provider.claude, 200, "{}", true), (.claude, 401, #"{"type":"error"}"#, false),
    (.chatGPT, 200, "{}", true), (.chatGPT, 401, #"{"error":{"code":"invalid_api_key"}}"#, false), (.chatGPT, 403, "{}", true),
    (.gemini, 200, "{}", true), (.gemini, 400, #"{"error":{"details":[{"reason":"API_KEY_INVALID"}]}}"#, false), (.gemini, 403, "{}", false), (.gemini, 503, "{}", true),
  ])
  func aKeyIsCheckedBeforeItIsKept(provider: Provider, status: Int, body: String, isGood: Bool) async throws {
    let asked = Mutex<URLRequest?>(nil)
    let answer = try await provider.accepts("chave", web: { request in
      asked.withLock { $0 = request }
      return (status, Data(body.utf8))
    })
    #expect(answer == isGood)
    let sent = asked.withLock { $0 }, request = try #require(sent)
    #expect(request.httpMethod == "GET" && request.httpBody == nil)
    #expect(request.url?.absoluteString.contains("chave") == false)
    #expect(request.allHTTPHeaderFields?.values.contains { $0.contains("chave") } == true)
  }

  @Test func withoutInternetTheKeyIsNeitherGoodNorBad() async {
    await #expect(throws: URLError.self) { try await Provider.gemini.accepts("chave", web: { _ in throw URLError(.notConnectedToInternet) }) }
  }

  @Test(arguments: ["chave", " chave\n", "\"chave\"", "“chave”"]) func whatCameAlongWithTheKeyIsLeftOut(pasted: String) {
    #expect(Provider.cleaned(pasted) == "chave")
  }
}
