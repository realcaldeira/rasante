import Foundation

struct ClaudeWire: Wire {
  private struct Body: Encodable {
    struct CacheControl: Encodable { let type = "ephemeral" }
    struct Text: Encodable {
      let type = "text"
      let text: String
      var cacheControl: CacheControl?

      init(_ passage: Briefing.Passage) {
        text = passage.text
        cacheControl = passage.isKept ? CacheControl() : nil
      }
    }
    struct Image: Encodable {
      struct Source: Encodable {
        let type = "base64", mediaType = "image/jpeg"
        let data: String
      }
      struct Transformations: Encodable { let oversizedImage = "error" }
      let type = "image"
      let source: Source
      /// Melhor um erro do que uma foto encolhida lá: os pontos sairiam todos do lugar.
      let transformations = Transformations()
    }
    struct Content: Encodable {
      let part: Briefing.Part

      func encode(to encoder: any Encoder) throws {
        switch part {
        case .text(let text): try Text(Briefing.Passage(text: text)).encode(to: encoder)
        case .photo(let photo): try Image(source: Image.Source(data: photo.jpeg.base64EncodedString())).encode(to: encoder)
        }
      }
    }
    struct Message: Encodable {
      let role = "user"
      let content: [Content]
    }
    struct OutputConfig: Encodable { let effort = "low" }
    /// Num pedido curto, pensar só atrasa: os acertos são os mesmos. Numa tarefa de várias telas, sem pensar ele parava no meio.
    struct Thinking: Encodable {
      static let off = Thinking(type: "disabled"), betweenSteps = Thinking(type: "between_tools")
      let type: String
    }

    let model: String
    var maxTokens = 4096
    var stream: Bool? = true
    let outputConfig = OutputConfig()
    var thinking: Thinking?
    let system: [Text]
    let messages: [Message]
    /// Se o modelo recusar por engano, a própria API repete o pedido em outro.
    var fallbacks: String?
  }

  private struct Event: Decodable {
    struct Delta: Decodable {
      let type: String?
      let text: String?
      let stopReason: String?
    }
    struct Failure: Decodable { let type: String }
    struct Message: Decodable { let usage: Usage? }
    struct Usage: Decodable {
      let inputTokens: Int?
      let cacheReadInputTokens: Int?
      let cacheCreationInputTokens: Int?
      let outputTokens: Int?
    }
    let type: String
    let message: Message?
    let usage: Usage?
    let delta: Delta?
    let error: Failure?
  }

  static let version = "2026-10-21"
  private static let quickModel = Provider.claude.model(for: .quick), promptModel = Provider.claude.model(for: .prompt)

  func urlRequest(for briefing: Briefing, credential: Credential) throws -> URLRequest {
    let thinking: Body.Thinking? = switch briefing.model {
    case Self.promptModel: .betweenSteps
    case Self.quickModel where briefing.isShort: .off
    default: nil
    }
    return try post(Body(model: briefing.model, thinking: thinking, system: briefing.passages.map(Body.Text.init),
                         messages: [Body.Message(content: briefing.parts.map(Body.Content.init))], fallbacks: Self.fallbacks(of: briefing.model)), credential)
  }

  func probe(of model: String, after passage: Briefing.Passage, credential: Credential) throws -> URLRequest {
    try post(Body(model: model, maxTokens: 0, stream: nil, thinking: model == Self.promptModel ? .betweenSteps : .off, system: [Body.Text(passage)],
                  messages: [Body.Message(content: [Body.Content(part: .text("ready"))])], fallbacks: Self.fallbacks(of: model)), credential)
  }

  private static func fallbacks(of model: String) -> String? { model == quickModel ? nil : "default" }

  private func post(_ body: Body, _ credential: Credential) throws -> URLRequest {
    var headers = ["anthropic-version": Self.version]
    switch credential {
    case .apiKey(let key): headers["x-api-key"] = key
    case .token(let token): headers["authorization"] = "Bearer \(token)"
    }
    if body.fallbacks != nil { headers["anthropic-beta"] = "server-side-fallback-2026-07-01" }
    return try post(body, to: Provider.claude.home.appending(path: "v1/messages"), keys: .convertToSnakeCase, headers: headers)
  }

  func received(from line: String) throws -> Received? {
    guard let event = try event(Event.self, in: line) else { return nil }
    var received = Received(text: event.delta?.type == "text_delta" ? event.delta?.text : nil, output: event.usage?.outputTokens)
    received.usage = event.message?.usage.map {
      ModelCall.Usage(input: $0.inputTokens ?? 0, cacheRead: $0.cacheReadInputTokens ?? 0, cacheWrite: $0.cacheCreationInputTokens ?? 0)
    }
    if let failure = event.error { received.failure = .service(failure.type) }
    switch event.delta?.stopReason {
    case "refusal": received.failure = .refused
    case "max_tokens": received.failure = .truncated
    default: break
    }
    return received
  }

  func error(status: Int, body: String) -> BrainError {
    switch status {
    case 400 where body.contains("credit balance"): .noCredit(.claude)
    case 401: .unauthorized
    case 404: .unavailable
    default: .http(status)
    }
  }
}
