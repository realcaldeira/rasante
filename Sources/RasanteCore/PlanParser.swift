import CoreGraphics
import Foundation

/// Uma linha do plano que o modelo escreve.
public enum PlanLine: Equatable, Sendable {
  case step(Step)
  case look
  case tour([String])
  case seek(ScrollDirection, until: [String])
  /// O que está escrito não basta: o modelo quer a foto da tela.
  case see
  /// Quer um pedaço da foto mais de perto.
  case zoom(CGRect)
  /// Quer umas fotos seguidas, para ver o que se mexe.
  case film(Film)
  /// Ficar de olho até algo acontecer.
  case watch(Watch)
  /// Mostrar um passo e esperar a pessoa fazer.
  case yourTurn(Step)
  /// Algo que ele leu e vai precisar em outra tela.
  case note(String)
  case sight(String)
  /// O que foi ouvido não era para o computador.
  case ignore
  case ask(String)
  case done(String)

  var isAct: Bool {
    switch self {
    case .step, .tour, .seek, .yourTurn: true
    default: false
    }
  }

  /// O tipo da linha, sem nada do que foi dito ou está na tela: pode ir para o registro do sistema.
  var kind: String {
    let content = if case .step(let step) = self { String(describing: step) } else { String(describing: self) }
    return content.prefix { $0 != "(" }.description
  }
}

public struct InvalidPlanLine: LocalizedError, Equatable {
  public let line: String

  public var errorDescription: String? { tr("O modelo respondeu fora do formato combinado.", "The model's reply wasn't in the agreed format.") }
}

/// Lê o plano enquanto ele chega e devolve cada linha assim que ela se completa.
public struct PlanParser: Sendable {
  private var pending = ""
  private var hasPlan = false
  private static let mostClicks = 100
  /// A primeira frase solta. Só vira erro se não vier nenhum comando.
  private var talk: String?

  /// O que há na tela, para conferir se o número que o modelo deu é mesmo o do item que ele disse.
  private let elements: [ScreenElement]

  /// As fotos que o modelo recebeu, na ordem.
  private let photos: [ScreenPhoto]

  private let said: SaidValues

  private var counted: (ref: Int, value: Int)?

  public init(elements: [ScreenElement] = [], photos: [ScreenPhoto] = [], said: [String] = []) {
    self.elements = elements
    self.photos = photos
    self.said = SaidValues(said)
  }

  public mutating func feed(_ chunk: String) throws -> [PlanLine] {
    pending += chunk
    var lines: [PlanLine] = []
    while let lineEnd = pending.firstIndex(where: \.isNewline) {
      let text = String(pending[..<lineEnd])
      pending.removeSubrange(...lineEnd)
      lines += try read(text)
    }
    return lines
  }

  public mutating func finish() throws -> [PlanLine] {
    defer { pending = "" }
    let last = try read(pending)
    if !hasPlan, let talk {
      guard words(talk) == ["ignore"] else { throw InvalidPlanLine(line: talk) }
      return [.ignore]
    }
    return last
  }

  private mutating func read(_ text: String) throws -> [PlanLine] {
    let line = text.trimmingCharacters(in: .whitespaces)
    if line.isEmpty || line.hasPrefix("```") { return [] }
    guard let start = line.range(of: "{\"do\"")?.lowerBound ?? (line.hasPrefix("{") ? line.startIndex : nil) else {
      talk = talk ?? line
      return photos.isEmpty || hasPlan ? [] : [.sight(line)]
    }
    let command = String(line[start...])
    guard let raw = (try? JSONDecoder().decode(RawLine.self, from: Data(command.utf8)))?.countingOnAButton(of: elements), let planLine = raw.planLine(on: elements, photos, said), raw.times <= Self.mostClicks else {
      throw InvalidPlanLine(line: command)
    }
    hasPlan = true
    return Array(repeating: planLine, count: missing(raw))
  }

  private mutating func missing(_ raw: RawLine) -> Int {
    let before = counted
    counted = raw.count
    guard let before, let now = counted, before.ref == now.ref else { return raw.times }
    return min(raw.times, abs(now.value - before.value))
  }
}

private struct RawLine: Decodable {
  let `do`: String
  var ref: Int?
  /// Como o modelo chama o item do clique ou do campo.
  var name: String?
  let text: String?
  let app: String?
  let key: String?
  /// O lado da rolagem, o número a que um clique deve chegar ou o lugar em que se solta o que foi arrastado.
  let to: Target?
  let from: Int?
  /// Um ponto da foto, ou os dois cantos de uma área dela.
  let at: [Double]?
  /// De qual tela é a foto, contando de 1.
  let screen: Int?
  let double: Bool?
  let right: Bool?
  /// Onde solta o que é arrastado.
  let onto: String?
  /// O que vai escrito ao lado de um item mostrado, e o jeito dele.
  let note: String?
  let shape: String?
  let color: String?
  /// Por onde passa um desenho.
  let path: [[Double]]?
  /// Se é para esperar a pessoa fazer.
  let wait: Bool?
  let seconds: Double?
  /// O que vigiar, e o que fazer depois.
  let `for`: String?
  let then: String?
  /// Se o que se vigia já aconteceu.
  let happened: Bool?
  let names: [String]?
  let until: Goal?

  enum Goal: Decodable {
    case end, texts([String])

    init(from decoder: any Decoder) throws {
      let value = try decoder.singleValueContainer()
      let texts = try (try? value.decode([String].self)) ?? [value.decode(String.self)]
      self = texts == ["end"] ? .end : .texts(texts.filter { !words($0).isEmpty })
    }
  }

  private func scrolling(_ side: ScrollDirection) -> PlanLine? {
    switch until {
    case nil: .step(.scroll(side))
    case .end: .seek(side, until: [])
    case .texts(let texts): texts.isEmpty ? nil : .seek(side, until: texts)
    }
  }

  enum Target: Decodable {
    case number(Int), side(String), place([Double])

    init(from decoder: any Decoder) throws {
      let value = try decoder.singleValueContainer()
      self = if let number = try? value.decode(Int.self) { .number(number) } else if let place = try? value.decode([Double].self) { .place(place) }
        else { .side(try value.decode(String.self)) }
    }
  }

  var count: (ref: Int, value: Int)? {
    guard `do` == "click", from != nil, let ref, case .number(let value)? = to else { return nil }
    return (ref, value)
  }

  private static let adding: Set = ["acrescentar", "add", "adicionar", "aumentar", "incrementar", "increase", "mais", "more", "plus", "somar"]
  private static let removing: Set = ["decrease", "diminuir", "less", "menos", "minus", "reduzir", "remove", "remover", "retirar", "tirar"]
  private static let nearby = 2

  func countingOnAButton(of elements: [ScreenElement]) -> RawLine {
    guard let count, let from, let place = elements.firstIndex(where: { $0.ref == corrected(count.ref, name: name ?? "", in: elements) }), elements[place].role == "text" else { return self }
    let isAdding = count.value > from, verbs = isAdding ? Self.adding : Self.removing, signs = isAdding ? ["+", "＋"] : ["-", "−", "–"]
    let buttons = elements.indices.filter { index in
      let item = elements[index]
      return abs(index - place) <= Self.nearby && item.role == "button" && item.isEnabled && (signs.contains(item.label.trimmingCharacters(in: .whitespaces)) || words(item.label).first.map(verbs.contains) ?? false)
    }
    guard let button = buttons.min(by: { abs($0 - place) < abs($1 - place) }) else { return self }
    var line = self
    (line.ref, line.name) = (elements[button].ref, elements[button].label)
    return line
  }

  /// Quem faz a conta é o app: o modelo rápido errava de 1 para 2.
  var times: Int {
    guard `do` == "click", let from, case .number(let to)? = to else { return 1 }
    // Dois números absurdos não cabem na conta exata, e estourar derrubaria o app.
    return Int(min(abs(Double(to) - Double(from)), 1_000_000))
  }

  func planLine(on elements: [ScreenElement], _ photos: [ScreenPhoto], _ said: SaidValues) -> PlanLine? {
    let ref = ref.map { corrected($0, name: name ?? "", in: elements) }
    return switch `do` {
    case "open": app.map { .step(.openApp($0)) }
    case "click", "double", "right": ref.map { .step(.clickRef($0, click)) } ?? spot(name, at, in: photos).map { .step(.clickAt($0)) } ?? itemName.map { .step(.click($0)) }
    case "show": (ref.map { .pointRef($0, mark) } ?? spot(name, at, in: photos).map { .pointAt($0, mark) }).map { wait ?? false ? .yourTurn($0) : .step($0) }
    case "draw": sketch(on: photos).map { .step(.draw($0)) }
    case "clear": .step(.clear)
    case "check": happened.map { $0 ? .done(text ?? "") : .ignore }
    case "zoom": at?.count == 4 ? spot("", at, in: photos).flatMap { $0.area.isEmpty ? nil : .zoom($0.area) } : nil
    case "film": .film(Film(seconds: seconds ?? 3, screen: max(0, (screen ?? 1) - 1)))
    case "watch": `for`.flatMap { $0.allSatisfy(\.isWhitespace) ? nil : .watch(Watch($0, then: then ?? "")) }
    case "drag": spot(name, at, in: photos).flatMap { from in spot(onto, goal, in: photos).map { .step(.drag(from, to: $0)) } }
    case "fill": written(on: elements, ref, said).flatMap { text in ref.map { .step(.fill(ref: $0, text: text)) } ?? itemName.map { .step(.fillField(name: $0, text: text, replaces: true)) } }
    case "type": text.map { .step(.type($0)) }
    case "key": key.map { .step(.key($0)) }
    case "scroll": if case .side(let side)? = to, let side = ScrollDirection(rawValue: side) { scrolling(side) } else { nil }
    case "look": .look
    case "tour": names.flatMap { names in names.count > 1 && names.allSatisfy { !words($0).isEmpty } ? .tour(names) : nil }
    case "see": .see
    case "note": text.map(PlanLine.note)
    case "ignore": .ignore
    case "ask": text.map(PlanLine.ask)
    case "done": .done(text ?? "")
    default: nil
    }
  }

  private func written(on elements: [ScreenElement], _ ref: Int?, _ said: SaidValues) -> String? {
    let field = elements.first { $0.ref == ref }?.label ?? name ?? ""
    return text.map { ReflexParser.capitalized(said.asSaid($0, in: field), in: words(field)) }
  }

  /// Sem número nem ponto, o item é achado pelo nome na tela que estiver aberta. Só para o clique simples, uma vez.
  private var itemName: String? {
    guard ref == nil, at == nil, from == nil, click == .single, let name, !name.allSatisfy(\.isWhitespace) else { return nil }
    return name
  }
  private var ink: Ink { color.flatMap(Ink.init) ?? .orange }
  private var mark: Mark { Mark(note ?? "", shape: shape.flatMap(Mark.Shape.init) ?? .box, ink: ink) }
  private var click: MouseClick { right ?? false || `do` == "right" ? .right : double ?? false || `do` == "double" ? .double : .single }
  private var goal: [Double]? { if case .place(let place)? = to { place } else { nil } }

  /// nil se algum ponto cair fora da foto: um desenho pela metade diria outra coisa.
  private func sketch(on photos: [ScreenPhoto]) -> Sketch? {
    let number = (screen ?? 1) - 1
    guard let path, photos.indices.contains(number) else { return nil }
    let places = path.compactMap { $0.count == 2 ? photos[number].place($0[0], $0[1]) : nil }
    guard places.count == path.count else { return nil }
    return Sketch(shape.flatMap(Sketch.Shape.init) ?? .line, path: places, ink: ink, note: note ?? "")
  }

  private func spot(_ name: String?, _ at: [Double]?, in photos: [ScreenPhoto]) -> Spot? {
    let number = (screen ?? 1) - 1
    guard let at, at.count == 2 || at.count == 4, photos.indices.contains(number),
          let start = photos[number].place(at[0], at[1]), let end = photos[number].place(at[at.count - 2], at[at.count - 1]) else { return nil }
    let area = CGRect(x: min(start.x, end.x), y: min(start.y, end.y), width: abs(end.x - start.x), height: abs(end.y - start.y))
    return Spot(name: name ?? "", area: area, click: click)
  }
}
