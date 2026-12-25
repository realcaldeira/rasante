import Foundation
import Security

struct IdentityToken {
  struct Keys: Decodable {
    struct Key: Decodable {
      let kid: String?
      let kty: String
      let n: String?
      let e: String?
    }
    let keys: [Key]
  }

  private struct Head: Decodable {
    let alg: String
    let kid: String?
  }

  private struct Claims: Decodable {
    let iss: String
    let exp: Double
    let nonce: String?
    let audiences: [String]

    private enum CodingKeys: CodingKey { case iss, exp, nonce, aud }

    init(from decoder: any Decoder) throws {
      let values = try decoder.container(keyedBy: CodingKeys.self)
      iss = try values.decode(String.self, forKey: .iss)
      exp = try values.decode(Double.self, forKey: .exp)
      nonce = try values.decodeIfPresent(String.self, forKey: .nonce)
      audiences = try (try? values.decode([String].self, forKey: .aud)) ?? [values.decode(String.self, forKey: .aud)]
    }
  }

  let text: String

  func isGenuine(from issuer: String, to audience: String, nonce: String, signedBy keys: Keys, now: Date = .now) -> Bool {
    let pieces = text.split(separator: ".", omittingEmptySubsequences: false).map(String.init)
    guard pieces.count == 3, let head = Self.decoded(Head.self, pieces[0]), let claims = Self.decoded(Claims.self, pieces[1]), let signature = Data(base64URL: pieces[2]),
          head.alg == "RS256", claims.iss == issuer, claims.audiences.contains(audience), claims.nonce == nonce, claims.exp > now.timeIntervalSince1970 else { return false }
    let signed = Data("\(pieces[0]).\(pieces[1])".utf8)
    return keys.keys.contains { key in
      guard key.kty == "RSA", head.kid == nil || key.kid == head.kid, let secKey = Self.publicKey(key) else { return false }
      return SecKeyVerifySignature(secKey, .rsaSignatureMessagePKCS1v15SHA256, signed as CFData, signature as CFData, nil)
    }
  }

  private static func decoded<Value: Decodable>(_ type: Value.Type, _ piece: String) -> Value? {
    Data(base64URL: piece).flatMap { try? JSONDecoder().decode(type, from: $0) }
  }

  private static func publicKey(_ key: Keys.Key) -> SecKey? {
    guard let modulus = key.n.flatMap(Data.init(base64URL:)), let exponent = key.e.flatMap(Data.init(base64URL:)) else { return nil }
    let der = field(0x30, field(0x02, positive(modulus)) + field(0x02, positive(exponent)))
    return SecKeyCreateWithData(der as CFData, [kSecAttrKeyType: kSecAttrKeyTypeRSA, kSecAttrKeyClass: kSecAttrKeyClassPublic] as CFDictionary, nil)
  }

  private static func positive(_ number: Data) -> Data { (number.first ?? 0) >= 0x80 ? Data([0]) + number : number }

  private static func field(_ tag: UInt8, _ content: Data) -> Data {
    let size = withUnsafeBytes(of: UInt32(content.count).bigEndian) { Data($0.drop { $0 == 0 }) }
    return Data([tag]) + (content.count < 0x80 ? Data([UInt8(content.count)]) : Data([0x80 | UInt8(size.count)]) + size) + content
  }
}

extension Data {
  init?(base64URL text: String) {
    let plain = text.replacing("-", with: "+").replacing("_", with: "/")
    self.init(base64Encoded: plain + String(repeating: "=", count: (4 - plain.count % 4) % 4))
  }

  var base64URL: String { base64EncodedString().replacing("+", with: "-").replacing("/", with: "_").replacing("=", with: "") }

  static func random(_ count: Int) -> Data { Data((0..<count).map { _ in UInt8.random(in: .min ... .max) }) }
}
