/// O que um reconhecedor ouviu, e a certeza que ele declara, de 0 a 1.
public struct Reading: Equatable, Sendable {
  public let text: String
  public let confidence: Double

  public init(_ text: String, confidence: Double = 1) {
    self.text = text
    self.confidence = confidence
  }

  public init(pieces: [Reading]) {
    let lengths = pieces.map { piece in Double(piece.text.count { !$0.isWhitespace }) }, length = lengths.reduce(0, +)
    let certainty = zip(pieces, lengths).map { $0.confidence * $1 }.reduce(0, +)
    let apart = pieces.map(\.text).joined().replacing(/\b(\p{L}{2,})(\d{3,})/) { "\($0.output.1) \($0.output.2)" }
    self.init(apart.split(whereSeparator: \.isWhitespace).joined(separator: " "), confidence: length > 0 ? certainty / length : 0)
  }

  var length: Int { words(text).count }
  var hasNo: Bool { Language.isEnglish ? hasEnglishNo : words(text).contains("nao") }

  /// "Campo nome" às vezes vira "campo não me", e esse "não" que ninguém disse seguraria o pedido inteiro.
  fileprivate var withFieldName: Reading {
    Language.isEnglish ? self : Reading(text.replacing(/(?i)(campo) n[ãa]o me\b/) { "\($0.output.1) nome" }, confidence: confidence)
  }

  fileprivate func withoutEcho(unlike other: Reading) -> Reading {
    if Language.isEnglish { return self }
    var spoken = text.split(whereSeparator: \.isWhitespace).map(String.init)
    let said = spoken.map(plainWord), others = other.text.split(whereSeparator: \.isWhitespace).map { plainWord(String($0)) }
    let written = zip(others, others.dropFirst()).filter { ReflexParser.placingVerbs.contains($0.0) }.map(\.1)
    let echo = spoken.indices.dropFirst().dropLast().first { index in
      let verb = said[index - 1], next = said[index + 1]
      return spoken[index] == "e" && verb.hasSuffix("e") && ReflexParser.placingVerbs.contains(verb) && next.hasPrefix("e") && written.contains(next)
    }
    guard let echo else { return self }
    spoken.remove(at: echo)
    return Reading(spoken.joined(separator: " "), confidence: confidence)
  }

  /// "Quantos clientes" onde o ouvido entendeu "quando os clientes". nil se a frase não começa assim.
  var asCount: String? {
    Language.isEnglish ? nil : text.firstMatch(of: /^(?i)(quant|quand)o ([oa]s)\b/).map { "\($0.output.1.prefix(4))t\($0.output.2)" + text[$0.range.upperBound...] }
  }

  /// "Desenha uma seta" chega como "dizem é uma seta" ou "dizer uma seta". Só com algo que se desenha logo depois.
  /// E "preenche o nome com Ana", como "preenchi o nome com Ana".
  var withOrder: Reading {
    if Language.isEnglish { return self }
    if let match = text.firstMatch(of: /^(?i)preenchi( [oa] .+? com )/) {
      return Reading("Preenche\(match.output.1)" + text[match.range.upperBound...], confidence: confidence)
    }
    let blurred = /^(?i)(?:dizem|dizer|dizerem|disser|disserem|dizendo)(?: é)? (uma?) (?=(?:seta|setinha|linha|círculo|circulo|quadrado|retângulo|triângulo|estrela|coração|caixa|bolinha|casa|casinha|carinha)\b)/
    guard let match = text.firstMatch(of: blurred) else { return self }
    return Reading("Desenha \(match.output.1.lowercased()) " + text[match.range.upperBound...], confidence: confidence)
  }

  /// O pedido que vem depois do nome do app. nil se não começa por ele, que o reconhecedor também escreve "Razante".
  var afterTheName: Reading? {
    let spoken = text.split(whereSeparator: \.isWhitespace)
    let first = spoken.first.map { letters(String($0)) } ?? []
    let place = Self.greetings.contains(String(first)) ? 1 : 0
    guard spoken.count > place, editDistance(letters(String(spoken[place])), Self.name) < byLanguage(2, 3) else { return nil }
    return Reading(spoken[(place + 1)...].joined(separator: " "), confidence: confidence)
  }

  private static let name = Array("rasante")
  private static let greetings = Worded(["o", "oi", "ei", "ola", "ok", "hei"], english: ["hey", "hi", "hello", "ok", "okay", "oh", "yo"])
}

/// A mesma fala nos dois reconhecedores do Mac. O de frases entende melhor um pedido longo; o de ditado acerta mais os
/// comandos curtos e quase nunca tira palavra de um barulho.
public struct Heard: Equatable, Sendable {
  public let sentence: Reading
  public let dictation: Reading
  /// A pergunta que estava na tela quando isto foi dito. Pode ser a resposta dela ou outro assunto.
  var pending: PendingQuestion?
  /// Se começou pelo nome do app. As leituras já vêm sem ele.
  public let isCalled: Bool

  public init(sentence: Reading, dictation: Reading) {
    let (first, second) = (sentence.withFieldName.withOrder, dictation.withFieldName.withOrder)
    let (sentence, dictation) = (first.withoutEcho(unlike: second), second.withoutEcho(unlike: first))
    let rests = [sentence, dictation].map(\.afterTheName), heard = [rests[0] ?? sentence, rests[1] ?? dictation]
    let keys = heard.allSatisfy { $0.confidence == 1 } ? [nil, nil] : heard.map { EnterKey(in: $0.text) }, isKey = keys.contains { $0?.isCertain ?? false }
    let sides = zip(heard, keys).map { side, key in
      let known = key ?? keys.lazy.compactMap(\.self).first { $0.isWhatWasLost(in: side.text) }
      return isKey ? known.map { Reading($0.text, confidence: side.confidence) } ?? side : side
    }
    self.sentence = sides[0]
    self.dictation = sides[1]
    isCalled = rests.contains { $0 != nil }
  }

  /// Um texto sem dúvida, como o que foi escrito.
  public init(_ text: String) {
    self.init(sentence: Reading(text), dictation: Reading(text))
  }

  /// As leituras diferentes entre si, da melhor para a pior.
  public var readings: [Reading] {
    if areEqual {
      return sentence.length == 0 ? [] : [Reading(sentence.text, confidence: max(sentence.confidence, dictation.confidence))]
    }
    let spans = (sentence.span, dictation.span), digits = (Numerals(sentence.text).digits, Numerals(dictation.text).digits)
    let isSentenceBetter = abs(spans.0 - spans.1) < Self.missingWords
      ? sentence.confidence >= Self.sureSentence && (digits.1.isEmpty || digits.0 == digits.1)
      : spans.0 > spans.1
    return (isSentenceBetter ? [sentence, dictation] : [dictation, sentence]).filter { $0.length > 0 }
  }

  /// O que mais a fala pode ter sido, para a IA escolher.
  public var otherReading: String? {
    let count = readings.lazy.compactMap(\.asCount).first { count in !readings.contains { words($0.text) == words(count) } }
    let others = readings.dropFirst().map(\.text) + [count, orEnter].compactMap(\.self)
    return others.isEmpty ? nil : others.joined(separator: "\n")
  }

  var orEnter: String? {
    let isWritten = sentence.confidence == 1 && dictation.confidence == 1
    return readings.lazy.compactMap { EnterKey(in: $0.text) }.first { !$0.isCertain && ($0.isExact || !isWritten) }?.text
  }

  /// As que dá para obedecer direto. Uma leitura mais curta que a outra perdeu um pedaço, e segui-la faria meio pedido.
  var wholeReadings: [Reading] {
    readings.filter { max(sentence.span, dictation.span) - $0.span < Self.missingWords }.map { $0.withDigits(from: $0 == sentence ? dictation : sentence) }
  }

  /// Só um dos dois ouviu um "não". Ele se perde fácil, e sem ele o pedido vira o contrário.
  var disagreesOnNo: Bool { Set(readings.map(\.hasNo)).count > 1 }

  var safestText: String? { (disagreesOnNo ? readings.first(where: \.hasNo) : readings.first)?.text }

  var areEqual: Bool { words(sentence.text) == words(dictation.text) }

  private static let missingWords = 2
  /// Abaixo disto o reconhecedor de frases costuma ter trocado palavras, e o de ditado acerta mais.
  fileprivate static let sureSentence = 0.85

  /// Um dos dois reconhecedores ouviu, nas duas vezes, exatamente as mesmas palavras.
  func sharesReading(with other: Heard) -> Bool { readings.contains { one in other.readings.contains { words($0.text) == words(one.text) } } }

  func saysTheSame(as other: Heard) -> Bool { readings.map { words($0.text) } == other.readings.map { words($0.text) } }
}

extension Heard {
  /// "Bota quatro na quantidade não bota dois": sem a vírgula, que o reconhecedor perde, o modelo lia "e não dois". O mesmo
  /// verbo repetido depois do "não" mostra que é uma correção. "Clica em Salvar, não clica em Cancelar" pode ser um aviso e
  /// fica como foi dito.
  var correction: (first: String, then: String)? {
    readings.lazy.compactMap { reading in
      let spoken = reading.text.split(whereSeparator: \.isWhitespace)
      let plain = spoken.map { words(String($0)).joined() }
      guard let verb = plain.first, Self.valueVerbs.contains(verb),
            let no = plain.indices.dropFirst().first(where: { plain[$0] == byLanguage("nao", "no") && $0 + 2 < plain.count && Self.repeatsVerb(of: plain, at: $0 + 1) })
      else { return nil }
      return (spoken[..<no].joined(separator: " "), byLanguage("não, ", "no, ") + "\(spoken[0].lowercased()) " + spoken[(no + 2)...].joined(separator: " "))
    }.first
  }

  /// "Não, bota dois" às vezes vira "não vota dois" ou "não volta dois". Só de número para número: "bota no recado que ele não
  /// volta hoje" fica como foi dito.
  private static func repeatsVerb(of plain: [String], at place: Int) -> Bool {
    func isNumber(_ word: String) -> Bool { Int(word) != nil || ReflexParser.numberWords.contains(word) }
    return plain[place] == plain[0]
      || plain[0] == "bota" && ["vota", "volta"].contains(plain[place]) && isNumber(plain[1]) && isNumber(plain[place + 1])
  }

  private static let valueVerbs = Worded(["bota", "poe", "coloca", "coloque", "escreve", "escreva", "muda", "troca", "deixa", "preenche", "marca", "escolhe"], english: ["put", "write", "enter", "set", "change", "choose", "select", "pick", "fill", "mark", "leave"])
}

extension ReflexParser {
  /// Vários comandos diretos numa frase só, em ordem. Vazio quando não é o caso.
  public func sequence(in heard: Heard) -> [Step] {
    if heard.disagreesOnNo || heard.forbidsSomething { return [] }
    let heardSteps = heard.wholeReadings.map { sequence(in: $0.text) }, steps = heardSteps.first { !$0.isEmpty } ?? []
    let isAgreed = heardSteps.allSatisfy { other in other.count == steps.count && zip(other, steps).allSatisfy(Self.haveSameValue) }
    if steps.contains(where: \.typesText), !isOnlyDictation(heard) { return [] }
    if heardSteps.count < heard.readings.count, heard.wholeReadings.contains(where: { pieces(in: $0.text).contains { freeText(in: $0) != nil } }) { return [] }
    return isAgreed || !steps.contains(where: \.fillsField) ? steps : []
  }

  func dictations(in heard: Heard) -> [String] { heard.wholeReadings.flatMap { pieces(in: $0.text).compactMap(dictated) } }

  private func isOnlyDictation(_ heard: Heard) -> Bool { heard.orEnter == nil && dictations(in: heard).allSatisfy { isOnlyText($0) } }

  private static func haveSameValue(_ one: Step, _ other: Step) -> Bool {
    guard case .fillField(let name, let text, _) = one else { return !other.fillsField }
    guard case .fillField(name, let value, _) = other else { return false }
    return words(text) == words(value)
  }

  /// Dá para fazer sem o modelo.
  public func isDirect(_ heard: Heard) -> Bool { !commands(in: heard).isEmpty || !sequence(in: heard).isEmpty }

  /// Os comandos diretos que a fala pode ser. São dois quando as leituras discordam ("clica em celular", "clica em salvar"):
  /// vale o que der para fazer na tela.
  public func commands(in heard: Heard) -> [Step] {
    let steps = (heard.wholeReadings.map(\.text) + [heard.orEnter].compactMap(\.self)).compactMap(parse)
    // "Não salva" não pode virar "salva". Já parar, na dúvida, nunca faz mal.
    if heard.disagreesOnNo || heard.forbidsSomething { return steps.contains(.stop) ? [.stop] : [] }
    if steps.contains(where: \.fillsField) { return agreedField(in: heard).map { [$0] } ?? [] }
    if steps.contains(where: \.typesText), !isOnlyDictation(heard) { return [] }
    return steps.count == 2 && steps[0] == steps[1] ? [steps[0]] : steps
  }

  /// Um valor errado entra no campo sem ninguém notar: ele só vai direto se os dois ouviram o mesmo, ou se o único que ouviu
  /// tem certeza.
  private func agreedField(in heard: Heard) -> Step? {
    let whole = heard.wholeReadings.map(\.text)
    guard whole.count == 2 else { return heard.areEqual || heard.wholeReadings.contains { $0.confidence >= Heard.sureSentence } ? whole.first.flatMap(parse) : nil }
    guard case .fillField(let name, let text, let replaces) = parse(restoringStart(in: whole[0], from: whole[1])),
          case .fillField(name, let other, let otherReplaces) = parse(restoringStart(in: whole[1], from: whole[0])), words(other) == words(text) else { return nil }
    return .fillField(name: name, text: text, replaces: replaces || otherReplaces)
  }

  /// "Coloca Ana" soa "coloca na": o fim de uma palavra engole a primeira letra da outra. Vale o reconhecedor que a ouviu.
  private func restoringStart(in text: String, from other: String) -> String {
    var spoken = text.split(separator: " ").map(String.init)
    let others = other.split(separator: " ").map(String.init)
    guard spoken.count == others.count else { return text }
    for index in spoken.indices.dropFirst() {
      let whole = letters(others[index])
      if letters(spoken[index]) == Array(whole.dropFirst()), letters(spoken[index - 1]).last == whole.first { spoken[index] = others[index] }
    }
    return spoken.joined(separator: " ")
  }
}

private extension Step {
  var fillsField: Bool { if case .fillField = self { true } else { false } }
  var typesText: Bool { if case .type = self { true } else { false } }
}
