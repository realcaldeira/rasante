import Foundation
import Synchronization
import Testing
@testable import RasanteCore

struct ProviderTests {
  private typealias JSON = [String: Any]
  private static let done = #"{"do":"done","text":"Salvo."}"#

  private static let mail = Snapshot(appID: "com.apple.mail", appName: "Mail", elements: [ScreenElement(ref: 1, role: "button", label: "Salvar")])
  private static let photo = ScreenPhoto(jpeg: Data([1, 2, 3]), width: 1456, height: 910, frame: CGRect(x: 0, y: 0, width: 2912, height: 1820), grays: [])

  private final class Service: Sendable {
    typealias Answer = (status: Int, lines: [String])
    private let state: Mutex<(answers: [Answer], requests: [URLRequest])>

    init(_ answers: Answer...) { state = Mutex((answers, [])) }

    var requests: [URLRequest] { state.withLock(\.requests) }

    func answer(_ request: URLRequest) -> (status: Int, lines: AsyncThrowingStream<String, Error>) {
      let answer = state.withLock {
        $0.requests.append(request)
        return $0.answers.count > 1 ? $0.answers.removeFirst() : $0.answers[0]
      }
      return (answer.status, AsyncThrowingStream { stream in
        answer.lines.forEach { stream.yield($0) }
        stream.finish()
      })
    }
  }

  private func request(_ said: String = "grava o rascunho", failures: Int = 0, screens: Int = 0, photos: [ScreenPhoto] = []) -> BrainRequest {
    BrainRequest(utterance: said, snapshot: Self.mail, history: [], failures: failures, screens: screens, photos: photos)
  }

  private func brain(_ provider: Provider, model: String? = nil, _ service: Service, credential: Credential = .apiKey("chave")) -> ModelBrain {
    ModelBrain(provider, model: model, credential: { credential }, transport: { service.answer($0) }, renewal: .milliseconds(1))
  }

  @discardableResult private func ask(_ brain: ModelBrain, _ request: BrainRequest) async throws -> [PlanLine] {
    var lines: [PlanLine] = []
    for try await line in brain.plan(for: request) { lines.append(line) }
    return lines
  }

  private func body(_ request: URLRequest?) throws -> JSON {
    let data = try #require(request?.httpBody)
    return try #require(try JSONSerialization.jsonObject(with: data) as? JSON)
  }

  private static func data(_ event: JSON) -> String {
    "data: " + String(decoding: (try? JSONSerialization.data(withJSONObject: event)) ?? Data(), as: UTF8.self)
  }

  private static func stream(_ provider: Provider, _ pieces: String..., ending: Bool = true) -> [String] {
    switch provider {
    case .claude:
      pieces.map { data(["type": "content_block_delta", "delta": ["type": "text_delta", "text": $0]]) }
    case .chatGPT:
      ["event: response.created", data(["type": "response.created", "response": JSON()])] + pieces.map { data(["type": "response.output_text.delta", "delta": $0]) }
        + (ending ? [data(["type": "response.completed", "response": ["usage": ["input_tokens": 3000, "input_tokens_details": ["cached_tokens": 2600], "output_tokens": 42]]])] : [])
    case .gemini:
      pieces.map { data(["candidates": [["content": ["parts": [["text": $0]], "role": "model"]]]]) }
        + [data(["candidates": [["content": ["parts": [["text": ""]]], "finishReason": "STOP"]],
                 "usageMetadata": ["promptTokenCount": 3000, "cachedContentTokenCount": 2600, "candidatesTokenCount": 30, "thoughtsTokenCount": 12]])]
    }
  }

  private static func model(in request: URLRequest) throws -> String {
    if let path = request.url?.path, path.contains("/models/") { return String(path.split(separator: "/").last?.split(separator: ":").first ?? "") }
    return (try JSONSerialization.jsonObject(with: request.httpBody ?? Data()) as? JSON)?["model"] as? String ?? ""
  }

  @Test(arguments: Provider.allCases) func everyServiceBringsTheSameSteps(provider: Provider) async throws {
    let service = Service((200, Self.stream(provider, #"{"do":"click","#, "\"ref\":1}\n", Self.done)))
    #expect(try await ask(brain(provider, service), request()) == [.step(.clickRef(1)), .done("Salvo.")])
    #expect(service.requests.count == 1)
  }

  @Test(arguments: Provider.allCases) func everyServiceGetsTheSameInstructionsAndWords(provider: Provider) async throws {
    let service = Service((200, Self.stream(provider, Self.done)))
    try await ask(brain(provider, service), request("grava o rascunho", photos: [Self.photo]))
    let sent = String(decoding: try #require(service.requests.first?.httpBody), as: UTF8.self)
    for words in ["You operate the user's Mac by yourself", "You can also see the screens", "<request>\\ngrava o rascunho\\n<\\/request>", "Salvar", "AQID"] {
      #expect(sent.contains(words), "\(provider) sem \(words)")
    }
  }

  @Test func chatGPTIsAskedAsItsPageSays() async throws {
    let service = Service((200, Self.stream(.chatGPT, Self.done)))
    try await ask(brain(.chatGPT, service, credential: .token("acesso")), request(photos: [Self.photo]))
    let sent = try #require(service.requests.first), body = try body(sent)
    #expect(sent.url?.absoluteString == "https://api.openai.com/v1/responses")
    #expect(sent.value(forHTTPHeaderField: "authorization") == "Bearer acesso")
    #expect(Set(body.keys) == ["model", "input", "reasoning", "store", "stream"])
    #expect(body["store"] as? Bool == false && body["stream"] as? Bool == true)
    let messages = try #require(body["input"] as? [JSON])
    #expect(messages.map { $0["role"] as? String } == ["developer", "user"])
    let picture = try #require((messages[1]["content"] as? [JSON])?.first { $0["type"] as? String == "input_image" })
    #expect(picture["image_url"] as? String == "data:image/jpeg;base64,AQID")
  }

  @Test func geminiIsAskedAsItsPageSays() async throws {
    let service = Service((200, Self.stream(.gemini, Self.done)))
    try await ask(brain(.gemini, service), request(photos: [Self.photo]))
    let sent = try #require(service.requests.first), body = try body(sent)
    #expect(sent.url?.absoluteString == "https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:streamGenerateContent?alt=sse")
    #expect(sent.value(forHTTPHeaderField: "x-goog-api-key") == "chave")
    #expect(Set(body.keys) == ["systemInstruction", "contents", "generationConfig"])
    let parts = try #require((body["contents"] as? [JSON])?.first?["parts"] as? [JSON])
    #expect(parts.compactMap { $0["inlineData"] as? [String: String] } == [["mimeType": "image/jpeg", "data": "AQID"]])
  }

  @Test(arguments: [(Provider.chatGPT, ["gpt-6-luna", "gpt-6.1-terra", "gpt-6.2-sol"]), (.gemini, ["gemini-3.5-flash-lite", "gemini-3.6-flash", "gemini-3.8-flash"])])
  func automaticMovesUpWithTheTask(provider: Provider, models: [String]) async throws {
    let service = Service((200, Self.stream(provider, Self.done)))
    for request in [request(), request(screens: 1), request(failures: 1)] { try await ask(brain(provider, service), request) }
    #expect(try service.requests.map(Self.model) == models)
  }

  @Test(arguments: Provider.allCases) func theChosenModelDoesEverything(provider: Provider) async throws {
    for model in provider.models {
      let service = Service((200, Self.stream(provider, Self.done)))
      for request in [request(), request(screens: 1), request(failures: 1)] { try await ask(brain(provider, model: model.id, service), request) }
      #expect(try service.requests.map(Self.model) == [model.id, model.id, model.id])
    }
  }

  @Test(arguments: [("gpt-6-luna", 0, "none"), ("gpt-6-luna", 1, "low"), ("gpt-6.1-terra", 0, "none"), ("gpt-6.2-sol", 0, "low"), ("gpt-6.3-astra", 0, "low")])
  func chatGPTThinksOnlyWhenItHelps(model: String, screens: Int, effort: String) async throws {
    let service = Service((200, Self.stream(.chatGPT, Self.done)))
    try await ask(brain(.chatGPT, model: model, service), request(screens: screens))
    #expect(try body(service.requests.first)["reasoning"] as? [String: String] == ["effort": effort])
  }

  @Test(arguments: [("gemini-3.5-flash-lite", 0, "minimal"), ("gemini-3.6-flash", 1, "low"), ("gemini-3.6-flash", 0, "minimal"), ("gemini-3.8-flash", 0, "low")])
  func geminiThinksOnlyWhenItHelps(model: String, screens: Int, level: String) async throws {
    let service = Service((200, Self.stream(.gemini, Self.done)))
    try await ask(brain(.gemini, model: model, service), request(screens: screens))
    let sent = try body(service.requests.first), config = try #require(sent["generationConfig"] as? JSON)
    #expect(config["thinkingConfig"] as? [String: String] == ["thinkingLevel": level])
  }

  @Test(arguments: [(Provider.claude, "[728,455]"), (.chatGPT, "[728,455]"), (.gemini, "[500,500]")])
  func aPlaceInAPictureIsTheSamePlaceOnTheScreen(provider: Provider, middle: String) async throws {
    let service = Service((200, Self.stream(provider, #"{"do":"click","name":"balão","at":\#(middle)}"#)))
    let lines = try await ask(brain(provider, service), request("clica no balão", photos: [Self.photo]))
    guard case .step(.clickAt(let spot)) = lines.first else { Issue.record("\(lines)"); return }
    #expect(abs(spot.area.midX - 1456) < 2 && abs(spot.area.midY - 910) < 2, "\(spot)")
    let sent = String(decoding: try #require(service.requests.first?.httpBody), as: UTF8.self)
    #expect(sent.contains("1456x910 pixels") == (provider != .gemini))
    #expect(sent.contains("from 0 at its left edge to 1000") == (provider == .gemini))
  }

  private static let thinking = data(["candidates": [["content": ["parts": [["text": "hum", "thought": true]]]]]])
  @Test func whatGeminiThinksIsNotAStep() async throws {
    let service = Service((200, [Self.thinking] + Self.stream(.gemini, Self.done)))
    #expect(try await ask(brain(.gemini, service), request()) == [.done("Salvo.")])
  }

  @Test func aChatGPTAnswerWithoutAnEndIsNotTrusted() async throws {
    let service = Service((200, Self.stream(.chatGPT, "\(Self.done)\n", ending: false)))
    await #expect(throws: BrainError.truncated) { try await ask(brain(.chatGPT, service), request()) }
  }

  @Test(arguments: [
    (Provider.chatGPT, data(["type": "response.failed", "response": ["error": ["code": "subscription_sharing_usage_limit_exceeded"]]]), BrainError.limit(.chatGPT)),
    (.chatGPT, data(["type": "response.failed", "response": ["error": ["code": "server_error"]]]), .service("server_error")),
    (.chatGPT, data(["type": "response.incomplete", "response": ["incomplete_details": ["reason": "content_filter"]]]), .refused),
    (.chatGPT, data(["type": "response.incomplete", "response": ["incomplete_details": ["reason": "max_output_tokens"]]]), .truncated),
    (.chatGPT, data(["type": "error", "code": "rate_limit_exceeded", "message": "x"]), .service("rate_limit_exceeded")),
    (.gemini, data(["promptFeedback": ["blockReason": "SAFETY"]]), .refused),
    (.gemini, data(["candidates": [["finishReason": "PROHIBITED_CONTENT"]]]), .refused),
    (.gemini, data(["candidates": [["finishReason": "MAX_TOKENS"]]]), .truncated),
    (.gemini, data(["candidates": [["finishReason": "OTHER"]]]), .service("OTHER")),
  ] as [(Provider, String, BrainError)])
  func anAnswerThatStopsHalfwayIsAnError(provider: Provider, line: String, expected: BrainError) async throws {
    await #expect(throws: expected) { try await ask(brain(provider, Service((200, [line]))), request()) }
  }

  @Test(arguments: [
    (Provider.chatGPT, 429, #"{"error":{"code":"subscription_sharing_usage_limit_exceeded"}}"#, BrainError.limit(.chatGPT)),
    (.chatGPT, 429, #"{"error":{"code":"insufficient_quota"}}"#, .noCredit(.chatGPT)),
    (.chatGPT, 429, #"{"error":{"code":"rate_limit_exceeded"}}"#, .http(429)),
    (.chatGPT, 403, #"{"error":{"code":"subscription_sharing_user_not_eligible"}}"#, .notAllowed(.chatGPT)),
    (.chatGPT, 403, #"{"detail":"Not available in this region."}"#, .notAllowed(.chatGPT)),
    (.chatGPT, 401, #"{"error":{"code":"invalid_api_key"}}"#, .unauthorized),
    (.chatGPT, 400, #"{"error":{"code":"invalid_request_error"}}"#, .http(400)),
    (.gemini, 400, #"{"error":{"code":400,"status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_INVALID"}]}}"#, .unauthorized),
    (.gemini, 400, #"{"error":{"code":400,"status":"INVALID_ARGUMENT"}}"#, .http(400)),
    (.gemini, 400, #"{"error":{"code":400,"status":"FAILED_PRECONDITION"}}"#, .notAllowed(.gemini)),
    (.gemini, 403, #"{"error":{"code":403,"status":"PERMISSION_DENIED"}}"#, .notAllowed(.gemini)),
    (.gemini, 429, #"{"error":{"code":429,"details":[{"violations":[{"quotaId":"GenerateRequestsPerDayPerProjectPerModel-FreeTier"}]}]}}"#, .limit(.gemini)),
    (.gemini, 429, #"{"error":{"code":429,"details":[{"violations":[{"quotaId":"GenerateRequestsPerMinutePerProjectPerModel"}]}]}}"#, .http(429)),
    (.claude, 400, #"{"type":"error","error":{"type":"invalid_request_error","message":"Your credit balance is too low to access the Anthropic API."}}"#, .noCredit(.claude)),
    (.claude, 400, #"{"type":"error","error":{"type":"invalid_request_error","message":"x"}}"#, .http(400)),
    (.claude, 429, #"{"type":"error","error":{"type":"rate_limit_error"}}"#, .http(429)),
  ] as [(Provider, Int, String, BrainError)])
  func saysWhatIsWrongWithTheAccount(provider: Provider, status: Int, body: String, expected: BrainError) async throws {
    await #expect(throws: expected) { try await ask(brain(provider, Service((status, body.split(separator: "\n").map(String.init)))), request()) }
  }

  @Test func everyProblemIsToldInWordsThatSayWhatToDo() throws {
    for provider in Provider.allCases {
      for error in [BrainError.limit(provider), .noCredit(provider), .notAllowed(provider)] {
        let text = try #require(error.errorDescription)
        #expect(text.contains(provider.name) && text.contains("Ajustes"))
      }
    }
    #expect(BrainError.unavailable.errorDescription?.contains("Ajustes") == true)
    #expect(BrainError.http(429).errorDescription?.contains("429") == false)
  }

  private static let missing = [#"{"error":{"code":"model_not_found","message":"The model does not exist or you do not have access to it."}}"#]
  private static let unsupported = [#"{"error":{"code":"subscription_sharing_unsupported_capability","param":"model"}}"#]
  private static let detailed = [#"{"detail":"The model is not supported when using a ChatGPT account."}"#]

  @Test(arguments: [(404, missing), (400, unsupported), (400, detailed)])
  func aPlanWithoutTheBiggerModelsStaysOnTheFirst(status: Int, answer: [String]) async throws {
    let service = Service((status, answer), (200, Self.stream(.chatGPT, Self.done)))
    #expect(try await ask(brain(.chatGPT, service), request(screens: 1)) == [.done("Salvo.")])
    #expect(try service.requests.map(Self.model) == ["gpt-6.1-terra", "gpt-6-luna"])
  }

  @Test func theChosenModelIsNeverSwappedInSilence() async throws {
    let service = Service((404, Self.missing), (200, Self.stream(.chatGPT, Self.done)))
    await #expect(throws: BrainError.unavailable) { try await ask(brain(.chatGPT, model: "gpt-6.3-astra", service), request()) }
    #expect(service.requests.count == 1)
  }

  @Test(arguments: [(Provider.chatGPT, "gpt-6-luna", 42), (.gemini, "gemini-3.5-flash-lite", 42)])
  func whatWasSpentIsCounted(provider: Provider, model: String, output: Int) async throws {
    let trace = Trace(mode: .text)
    try await Trace.$current.withValue(trace) { _ = try await ask(brain(provider, Service((200, Self.stream(provider, Self.done)))), request()) }
    let call = try #require(trace.finish(.done("")).calls.first)
    #expect(call.model == model)
    #expect(call.usage == ModelCall.Usage(input: 400, output: output, cacheRead: 2600, cacheWrite: 0))
    #expect(call.firstToken != nil)
    #expect((call.cost ?? 0) > 0)
  }

  @Test func whatThePlanCoversCostsNothingMore() async throws {
    let trace = Trace(mode: .text)
    try await Trace.$current.withValue(trace) {
      _ = try await ask(brain(.chatGPT, Service((200, Self.stream(.chatGPT, Self.done))), credential: .token("acesso")), request())
    }
    let measure = trace.finish(.done(""))
    #expect(measure.calls.first?.cost == 0)
    #expect(try Measure(line: measure.line).calls.first?.isInPlan == true)
  }

  @Test func everyModelHasAPriceAndAName() {
    let million = ModelCall.Usage(input: 1_000_000, output: 1_000_000)
    for provider in Provider.allCases {
      let tiers = [Tier.quick, .prompt, .steady, .strong].map(provider.model(for:))
      for id in tiers + provider.models.map(\.id) { #expect((ModelCall.cost(of: million, model: id) ?? 0) > 0, "\(id)") }
      #expect(provider.models.allSatisfy { !$0.name.isEmpty && !$0.detail.isEmpty })
    }
    #expect(abs((ModelCall.cost(of: million, model: "gpt-6.1-terra") ?? 0) - 6) < 0.001)
  }

  @Test func aModelThatNoLongerExistsGoesBackToAutomatic() {
    #expect(ModelChoice(.gemini, model: "gemini-1.0-pro").model == nil)
    #expect(ModelChoice(.gemini, model: "claude-opus-5-6").model == nil)
    #expect(ModelChoice(.gemini, model: "gemini-3.6-flash").model?.name == "Gemini 3.6 Flash")
  }

  @Test func theBrainInUseIsTheOneChosenNow() async throws {
    let services = [Provider.claude: Service((200, Self.stream(.claude, Self.done))), .gemini: Service((200, Self.stream(.gemini, Self.done)))]
    let chosen = Mutex(Provider.claude)
    let brain = ChosenBrain {
      let provider = chosen.withLock(\.self)
      return ModelBrain(provider, credential: { .apiKey("chave") }, transport: { request in
        guard let service = services[provider] else { throw URLError(.badURL) }
        return service.answer(request)
      })
    }
    for provider in [Provider.claude, .gemini, .claude] {
      chosen.withLock { $0 = provider }
      for try await _ in brain.plan(for: request()) {}
    }
    #expect(services[.claude]?.requests.count == 2)
    #expect(services[.gemini]?.requests.count == 1)
  }
}
