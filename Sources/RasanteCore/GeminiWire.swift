import Foundation

struct GeminiWire: Wire {
  private struct Body: Encodable {
    struct Blob: Encodable {
      let mimeType = "image/jpeg"
      let data: String
    }
    struct Part: Encodable {
      var text: String?
      var inlineData: Blob?
    }
    struct Content: Encodable {
      var role: String?
      let parts: [Part]
    }
    struct Config: Encodable {
      struct Thinking: Encodable { let thinkingLevel: String }
      let maxOutputTokens = 8192
      let thinkingConfig: Thinking
    }

    let systemInstruction: Content
    let contents: [Content]
    let generationConfig: Config
  }

  private struct Event: Decodable {
    struct Candidate: Decodable {
      struct Content: Decodable {
        struct Part: Decodable {
          let text: String?
          let thought: Bool?
        }
        let parts: [Part]?
      }
      let content: Content?
      let finishReason: String?
    }
    struct Feedback: Decodable { let blockReason: String? }
    struct Usage: Decodable {
      let promptTokenCount: Int?
      let cachedContentTokenCount: Int?
      let candidatesTokenCount: Int?
      let thoughtsTokenCount: Int?
    }
    let candidates: [Candidate]?
    let promptFeedback: Feedback?
    let usageMetadata: Usage?
  }

  private struct Refusal: Decodable {
    struct Failure: Decodable { let status: String? }
    let error: Failure?
  }

  private static let alwaysThinks: Set = ["gemini-3.8-flash"]
  private static let refusals: Set = ["SAFETY", "RECITATION", "PROHIBITED_CONTENT", "BLOCKLIST", "SPII"]

  func urlRequest(for briefing: Briefing, credential: Credential) throws -> URLRequest {
    let secret = switch credential { case .apiKey(let secret), .token(let secret): secret }
    let level = briefing.isShort && !Self.alwaysThinks.contains(briefing.model) ? "minimal" : "low"
    let body = Body(systemInstruction: Body.Content(parts: briefing.passages.map { Body.Part(text: $0.text) }),
                    contents: [Body.Content(role: "user", parts: briefing.parts.map(Self.part))],
                    generationConfig: Body.Config(thinkingConfig: Body.Config.Thinking(thinkingLevel: level)))
    let address = Provider.gemini.home.appending(path: "v1beta/models/\(briefing.model):streamGenerateContent").appending(queryItems: [URLQueryItem(name: "alt", value: "sse")])
    return try post(body, to: address, keys: .useDefaultKeys, headers: ["x-goog-api-key": secret])
  }

  private static func part(_ part: Briefing.Part) -> Body.Part {
    switch part {
    case .text(let text): Body.Part(text: text)
    case .photo(let photo): Body.Part(inlineData: Body.Blob(data: photo.jpeg.base64EncodedString()))
    }
  }

  func received(from line: String) throws -> Received? {
    guard let event = try event(Event.self, in: line) else { return nil }
    let candidate = event.candidates?.first, said = candidate?.content?.parts?.filter { $0.thought != true }.compactMap(\.text).joined() ?? ""
    var received = Received(text: said.isEmpty ? nil : said)
    if let usage = event.usageMetadata {
      let cached = usage.cachedContentTokenCount ?? 0
      received.usage = ModelCall.Usage(input: (usage.promptTokenCount ?? 0) - cached, cacheRead: cached)
      received.output = (usage.candidatesTokenCount ?? 0) + (usage.thoughtsTokenCount ?? 0)
    }
    if event.promptFeedback?.blockReason != nil { received.failure = .refused }
    switch candidate?.finishReason {
    case nil: break
    case "STOP": received.isLast = true
    case "MAX_TOKENS": received.failure = .truncated
    case let reason?: received.failure = Self.refusals.contains(reason) ? .refused : .service(reason)
    }
    return received
  }

  func error(status: Int, body: String) -> BrainError {
    switch status {
    case 400 where body.contains("API_KEY_INVALID"): .unauthorized
    case 400 where details(Refusal.self, in: body)?.error?.status == "FAILED_PRECONDITION": .notAllowed(.gemini)
    case 401: .unauthorized
    case 403: .notAllowed(.gemini)
    case 404: .unavailable
    case 429 where body.contains("PerDay"): .limit(.gemini)
    default: .http(status)
    }
  }
}
