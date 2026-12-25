import Foundation

struct SaidValues: Sendable {
  private struct Order {
    let field: Set<String>
    let value: String
  }

  private static let shortest = 3

  private let orders: [Order]
  private let spoken: Set<String>

  init(_ said: [String]) {
    let parser = ReflexParser(installedApps: [])
    spoken = Set(said.flatMap(words))
    orders = said.flatMap(parser.pieces).compactMap { piece in
      guard case .fillField(let name, let value, _)? = parser.parse(piece) ?? parser.fieldOrder(piece, isSure: false), !parser.standsForAnother(value) else { return nil }
      return Order(field: Set(words(name)), value: value)
    }
  }

  private func adds(_ text: String) -> Bool {
    text.split(whereSeparator: \.isWhitespace).contains { piece in
      let word = piece.trimmingCharacters(in: .punctuationCharacters)
      return word.count > Self.shortest && word.allSatisfy(\.isLetter) && word.first?.isLowercase == true && !words(word).allSatisfy(spoken.contains)
    }
  }

  func asSaid(_ text: String, in label: String) -> String {
    let written = words(text), field = Set(words(label)), hasAdditions = adds(text)
    return orders.first { order in
      let value = words(order.value)
      guard order.field.isSubset(of: field), written != value else { return false }
      return written.sorted() == value.sorted() || hasAdditions && value.count < written.count && written.contains(value)
    }?.value ?? text
  }
}
