import Foundation

struct Briefing: Sendable {
  struct Passage: Sendable {
    let text: String
    var isKept = false
  }
  enum Part: Sendable { case text(String), photo(ScreenPhoto) }

  let model: String
  let isShort: Bool
  let passages: [Passage]
  let parts: [Part]
}

struct Received {
  var text: String?
  var usage: ModelCall.Usage?
  var output: Int?
  var failure: BrainError?
  var isLast = false
}

protocol Wire: Sendable {
  var announcesTheEnd: Bool { get }
  func urlRequest(for briefing: Briefing, credential: Credential) throws -> URLRequest
  func received(from line: String) throws -> Received?
  func error(status: Int, body: String) -> BrainError
}

extension Wire {
  var announcesTheEnd: Bool { false }

  func event<Event: Decodable>(_ type: Event.Type, in line: String) throws -> Event? {
    guard line.hasPrefix("data:") else { return nil }
    let data = line.dropFirst("data:".count).trimmingCharacters(in: .whitespaces)
    return data == "[DONE]" ? nil : try Self.decoder.decode(type, from: Data(data.utf8))
  }

  func details<Details: Decodable>(_ type: Details.Type, in body: String) -> Details? { try? Self.decoder.decode(type, from: Data(body.utf8)) }

  func post(_ body: some Encodable, to address: URL, keys: JSONEncoder.KeyEncodingStrategy, headers: [String: String]) throws -> URLRequest {
    var request = URLRequest(url: address, timeoutInterval: 30)
    request.httpMethod = "POST"
    request.setValue("application/json", forHTTPHeaderField: "content-type")
    for (name, value) in headers { request.setValue(value, forHTTPHeaderField: name) }
    let encoder = JSONEncoder()
    encoder.keyEncodingStrategy = keys
    encoder.outputFormatting = .sortedKeys
    request.httpBody = try encoder.encode(body)
    return request
  }

  private static var decoder: JSONDecoder {
    let decoder = JSONDecoder()
    decoder.keyDecodingStrategy = .convertFromSnakeCase
    return decoder
  }
}
