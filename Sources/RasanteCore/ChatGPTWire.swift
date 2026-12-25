import Foundation

struct ChatGPTWire: Wire {
  private struct Body: Encodable {
    struct Part: Encodable {
      let type: String
      var text: String?
      var imageUrl: String?
      var detail: String?
    }
    struct Message: Encodable {
      let type = "message"
      let role: String
      let content: [Part]
    }
    struct Reasoning: Encodable { let effort: String }

    let model: String
    let input: [Message]
    let reasoning: Reasoning
    let store = false
    let stream = true
  }

  private struct Failure: Decodable {
    let code: String?
    let param: String?
  }

  private struct Event: Decodable {
    struct Response: Decodable {
      struct Usage: Decodable {
        struct Details: Decodable { let cachedTokens: Int? }
        let inputTokens: Int?
        let inputTokensDetails: Details?
        let outputTokens: Int?
      }
      struct Incomplete: Decodable { let reason: String? }
      let usage: Usage?
      let error: Failure?
      let incompleteDetails: Incomplete?
    }
    let type: String
    let delta: String?
    let code: String?
    let response: Response?

    private enum CodingKeys: CodingKey { case type, delta, code, response }

    init(from decoder: any Decoder) throws {
      let values = try decoder.container(keyedBy: CodingKeys.self)
      type = try values.decode(String.self, forKey: .type)
      delta = try? values.decode(String.self, forKey: .delta)
      code = try? values.decode(String.self, forKey: .code)
      response = try? values.decode(Response.self, forKey: .response)
    }
  }

  private struct Refusal: Decodable {
    let error: Failure?
    let detail: String?
  }

  private static let quickToAnswer: Set = ["gpt-6-luna", "gpt-6.1-terra"]

  let announcesTheEnd = true

  func urlRequest(for briefing: Briefing, credential: Credential) throws -> URLRequest {
    let secret = switch credential { case .apiKey(let secret), .token(let secret): secret }
    let effort = briefing.isShort && Self.quickToAnswer.contains(briefing.model) ? "none" : "low"
    let body = Body(model: briefing.model, input: [
      Body.Message(role: "developer", content: briefing.passages.map { Body.Part(type: "input_text", text: $0.text) }),
      Body.Message(role: "user", content: briefing.parts.map(Self.part)),
    ], reasoning: Body.Reasoning(effort: effort))
    return try post(body, to: Provider.chatGPT.home.appending(path: "v1/responses"), keys: .convertToSnakeCase, headers: ["authorization": "Bearer \(secret)"])
  }

  private static func part(_ part: Briefing.Part) -> Body.Part {
    switch part {
    case .text(let text): Body.Part(type: "input_text", text: text)
    case .photo(let photo): Body.Part(type: "input_image", imageUrl: "data:image/jpeg;base64,\(photo.jpeg.base64EncodedString())", detail: "auto")
    }
  }

  func received(from line: String) throws -> Received? {
    guard let event = try event(Event.self, in: line) else { return nil }
    switch event.type {
    case "response.output_text.delta": return Received(text: event.delta)
    case "response.completed":
      let usage = event.response?.usage, cached = usage?.inputTokensDetails?.cachedTokens ?? 0
      return Received(usage: usage.map { ModelCall.Usage(input: ($0.inputTokens ?? 0) - cached, cacheRead: cached) }, output: usage?.outputTokens, isLast: true)
    case "response.incomplete": return Received(failure: event.response?.incompleteDetails?.reason == "content_filter" ? .refused : .truncated)
    case "response.failed": return Received(failure: Self.problem(event.response?.error) ?? .service(event.response?.error?.code ?? "failed"))
    case "error": return Received(failure: Self.problem(Failure(code: event.code, param: nil)) ?? .service(event.code ?? "error"))
    case let type where type.hasPrefix("response.refusal"): return Received(failure: .refused)
    default: return nil
    }
  }

  func error(status: Int, body: String) -> BrainError {
    let refusal = details(Refusal.self, in: body)
    if let problem = Self.problem(refusal?.error) { return problem }
    let isAboutTheModel = refusal?.detail?.localizedCaseInsensitiveContains("model") == true
    return switch status {
    case 401: .unauthorized
    case 404: .unavailable
    case 400, 403: isAboutTheModel ? .unavailable : status == 403 ? .notAllowed(.chatGPT) : .http(status)
    default: .http(status)
    }
  }

  private static func problem(_ failure: Failure?) -> BrainError? {
    switch failure?.code {
    case "subscription_sharing_usage_limit_exceeded": .limit(.chatGPT)
    case "insufficient_quota": .noCredit(.chatGPT)
    case "subscription_sharing_user_not_eligible", "chatpass_v2_scope_not_authorized", "chatpass_v2_invalid_authorization_context": .notAllowed(.chatGPT)
    case "subscription_sharing_invalid_user", "invalid_api_key": .unauthorized
    case "model_not_found": .unavailable
    case "subscription_sharing_unsupported_capability" where failure?.param == "model": .unavailable
    default: nil
    }
  }
}
