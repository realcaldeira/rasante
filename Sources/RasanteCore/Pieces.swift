import Foundation

/// Uma frase comprida costuma ter vários pedidos: "Coloca Ana no nome, escolhe retirar na loja e clica em Continuar".
/// Aqui ela é cortada, para cada um ser feito assim que o próximo começa.
extension ReflexParser {
  /// Quem corta é o verbo, porque o reconhecedor perde as vírgulas e os "e". O que se dita ("escreve que…") vai inteiro.
  func pieces(in text: String) -> [String] { orders(in: text).flatMap(eachField) }

  private func orders(in text: String, hasEnded: Bool = true) -> [String] {
    let spoken = withoutOpening(text).split(whereSeparator: \.isWhitespace)
    let plain = spoken.map { plainWord(String($0)) }
    var start = 0, verb = 0, pieces: [ArraySlice<Substring>] = []
    for index in spoken.indices.dropFirst() {
      if Self.isDictation(plain[verb..<index]) {
        if Self.typeVerbs.contains(plain[verb]), let key = keyAtTheEnd(of: spoken[(verb + 1)...]) {
          pieces.append(spoken[start..<key])
          start = key
        }
        break
      }
      guard begins(at: index, of: plain, after: verb, hasStop: Self.stops(after: spoken[index - 1])) else { continue }
      if start < verb || hasAnOrder(spoken[start..<index].joined(separator: " ")) {
        let place = startOfPlace(before: index, of: plain, after: verb, in: spoken)
        if let text = textSoFar(in: plain[start..<place]), !isAClearOrder(spoken[place...], after: text, hasEnded: hasEnded) { continue }
        pieces.append(spoken[start..<place])
        start = place
      }
      verb = index
    }
    pieces.append(spoken[start...])
    return pieces.map { piece in
      var piece = piece.drop { Self.linkWords.contains(plainWord(String($0))) }
      while pieces.count > 1, let last = piece.last, Self.betweenOrders.contains(plainWord(String(last))) { piece.removeLast() }
      let text = piece.joined(separator: " ")
      return pieces.count > 1 ? text.trimmingCharacters(in: edgePunctuation) : text
    }.filter { !$0.isEmpty }
  }

  func hasAnOrder(_ text: String) -> Bool {
    parse(text) != nil || BrainRequest.clauses(in: [text]).contains { clause in
      clause.indices.contains { place in
        BrainRequest.isAnOrder(clause[place]) && (place == 0 || clause[place - 1] == "voce" || !Self.neverBeforeRequest.contains(clause[place - 1]) && !determiners.contains(clause[place - 1]))
      }
    }
  }

  func isOnlyAPlace(_ text: String) -> Bool {
    let said = words(text).drop(while: Self.linkWords.contains)
    return 2...Self.longestPlace + 1 ~= said.count && said.first.map(Self.beforePlaces.contains) ?? false && !hasAnOrder(text)
  }

  private func startOfPlace(before index: Int, of plain: [String], after verb: Int, in spoken: [Substring]) -> Int {
    let earliest = max(verb + 1, index - Self.longestPlace - 1)
    guard Self.placingVerbs.contains(plain[index]), earliest < index, let place = plain[earliest..<index].lastIndex(where: Self.insides.contains), place + 1 < index else { return index }
    let next = plain[(index + 1)...].prefix { !Self.linkWords.contains($0) }
    if zip(next, next.dropFirst()).contains(where: { Self.insides.contains($0) && Self.isAField($1) }) { return index }
    if Self.linkWords.contains(plain[place - 1]) || Self.stops(after: spoken[place - 1]) { return place }
    return Self.isAField(plain[place + 1]) && fieldOrder(spoken[verb..<place].joined(separator: " ")) != nil ? place : index
  }

  private static func isAField(_ word: String) -> Bool { formFields.contains(word) || containers.contains(word) }
  static func stops(after word: Substring) -> Bool { word.last.map(".,;!?".contains) ?? false }

  private func eachField(of piece: String) -> [String] {
    let spoken = piece.split(whereSeparator: \.isWhitespace), plain = spoken.map { plainWord(String($0)) }
    guard let verb = spoken.first, Self.fieldVerbs.contains(plain[0]) else { return [piece] }
    var known: [Int: [String]] = [:]
    func order(_ words: Range<Int>) -> String { ([verb] + spoken[words]).joined(separator: " ") }
    func startOfOrder(at index: Int) -> Int {
      guard index < spoken.count, let next = plain[index...].firstIndex(where: { !Self.betweenOrders.contains($0) }) else { return index }
      return spoken[next].first.map { $0.isUppercase || $0.isNumber } ?? false || namesAField(plain[next...]) ? next : index
    }
    func fields(from start: Int) -> [String] {
      if let found = known[start] { return found }
      var found = [order(start..<spoken.count)]
      for index in spoken.indices.dropFirst(start + 1) {
        let isLink = plain[index] == "e"
        guard isLink || spoken[index - 1].last == "," || namesAField(plain[index...]) else { continue }
        let first = order(start..<index).trimmingCharacters(in: edgePunctuation)
        guard fieldOrder(first) != nil else { continue }
        let others = fields(from: startOfOrder(at: isLink ? index + 1 : index))
        if others.allSatisfy(fillsAForm), !others.contains(where: writesANote) || writesANote(first) || fillsAForm(first) && !mayBeInANote(spoken[start..<index], after: plain[0]) {
          found = [first] + others
          break
        }
      }
      known[start] = found
      return found
    }
    return fields(from: 1)
  }

  private func namesAField(_ words: ArraySlice<String>) -> Bool {
    guard let article = words.first, Self.fieldArticles.contains(article) else { return false }
    let name = words.dropFirst().drop { $0 == "campo" }
    return name.first.map(Self.formFields.contains) ?? false && name.dropFirst().first.map(Self.valueLinks.contains) ?? false
  }

  private func fillsAForm(_ piece: String) -> Bool {
    guard case .fillField(let name, _, _)? = fieldOrder(piece) else { return false }
    return words(name).first.map(Self.formFields.contains) ?? false
  }

  private func mayBeInANote(_ value: ArraySlice<Substring>, after verb: String) -> Bool {
    guard Self.putVerbs.contains(verb) else { return false }
    return value.first { !isAside(plainWord(String($0))) }?.first.map { !$0.isUppercase && !$0.isNumber } ?? true
  }

  private func writesANote(_ piece: String) -> Bool {
    guard case .fillField(let name, _, _)? = fieldOrder(piece) else { return false }
    return words(name).first.map(Self.noteFields.contains) ?? false
  }

  /// Se um pedido novo começa nesta palavra.
  private func begins(at index: Int, of plain: [String], after start: Int, hasStop: Bool) -> Bool {
    let word = plain[index], previous = plain[index - 1]
    if previous == "me", ["explica", "explique"].contains(word) { return false }
    guard Self.requestVerbs.contains(word) || Self.nounLikeVerbs.contains(word) else { return false }
    if joinsTwoNames(at: index, of: plain, after: start) { return false }
    if Self.linkWords.contains(previous) || hasStop { return true }
    if Self.nounLikeVerbs.contains(word) || Self.neverBeforeRequest.contains(previous) { return false }
    // "Coloca abre no nome": um verbo sozinho ainda não é um pedido, a não ser "desce" ou "salva".
    return index - start > 1 || parse(plain[start]) != nil
  }

  private func joinsTwoNames(at index: Int, of plain: [String], after start: Int) -> Bool {
    guard index > 1, plain[index - 1] == "e", Self.nounLikeVerbs.contains(plain[index]) else { return false }
    if index - 2 > start, Self.pairs.contains([plain[index - 2], plain[index]]) { return true }
    let isSeeking = (start..<index).contains { Self.seekingVerbs.contains(plain[$0]) && ($0 == start || !Self.neverBeforeRequest.contains(plain[$0 - 1])) }
    return isSeeking && !(plain.dropFirst(index + 1).first.map(determiners.subtracting(Self.insides).contains) ?? false)
  }

  /// O primeiro pedido da fala, se já dá para saber que ele acabou.
  func firstClosedPiece(of heard: Heard) -> Heard? {
    let closed = (closedPiece(in: heard.sentence.text), closedPiece(in: heard.dictation.text))
    let (sentence, dictation) = (firstField(of: closed.0, knowing: closed.1), firstField(of: closed.1, knowing: closed.0))
    guard sentence != nil || dictation != nil else { return nil }
    if sentence == nil || dictation == nil, [sentence, dictation].contains(where: { $0.flatMap(textSoFar) != nil }) { return nil }
    if let sentence, contradicts(sentence, heard.dictation.text) { return nil }
    if let dictation, contradicts(dictation, heard.sentence.text) { return nil }
    // Um dos dois costuma estar atrasado, e o que ele já ouviu deste pedido ainda pode ser o certo.
    return Heard(
      sentence: Reading(sentence ?? counterpart(of: dictation ?? "", in: heard.sentence.text), confidence: heard.sentence.confidence),
      dictation: Reading(dictation ?? counterpart(of: sentence ?? "", in: heard.dictation.text), confidence: heard.dictation.confidence))
  }

  private func firstField(of piece: String?, knowing other: String?) -> String? {
    guard let piece, let other, fieldOrder(other) != nil, words(piece).count > words(other).count, words(piece).starts(with: words(other)) else { return piece }
    return counterpart(of: other, in: piece)
  }

  /// A outra leitura já passou deste ponto e quase nada combina: uma das duas perdeu um pedaço, e só a frase inteira diz qual.
  private func contradicts(_ piece: String, _ text: String) -> Bool {
    let order = words(piece), other = words(withoutOpening(text))
    guard other.count >= order.count else { return false }
    let near = other.prefix(order.count + 2)
    return order.count { word in near.contains { isSameWord($0, word) } } * 2 < order.count
  }

  /// O começo da outra leitura que acaba na mesma palavra que este pedido. Vazio se elas não se parecem.
  private func counterpart(of piece: String, in text: String) -> String {
    let spoken = withoutOpening(text).split(whereSeparator: \.isWhitespace), length = words(piece).count
    guard let last = words(piece).last else { return "" }
    let ends = [length, length + 1, length - 1].filter { spoken.indices.contains($0 - 1) }
    guard let end = ends.first(where: { plainWord(String(spoken[$0 - 1])) == last }) else { return "" }
    return spoken[..<end].joined(separator: " ").trimmingCharacters(in: edgePunctuation)
  }

  private func closedPiece(in text: String) -> String? {
    let pieces = orders(in: text, hasEnded: false).flatMap(eachField)
    if pieces.count > 1 { return pieces[0] }
    if let opening = opening(in: text) { return "abre \(opening.app)" }
    // "Rola para baixo e…": nenhum nome na tela muda o sentido destes.
    guard let last = text.split(whereSeparator: \.isWhitespace).last, Self.linkWords.contains(plainWord(String(last))), !waitsForSomething(words(text)) else { return nil }
    let piece = text.dropLast(last.count).trimmingCharacters(in: edgePunctuation)
    return switch parse(piece) {
    case .openApp, .scroll, .key: piece
    default: nil
    }
  }

  /// O que falta da fala depois dos pedidos já entregues. nil quando ela não começa por eles: o reconhecedor mudou de ideia.
  func rest(of heard: Heard, after done: [Heard]) -> Heard? {
    if done.isEmpty { return heard }
    let sides = [heard.sentence, heard.dictation], found = sides.map { rest(of: $0.text, after: done) }
    guard found.contains(where: { $0 != nil }) else { return nil }
    let left = zip(sides, found).map { side, rest in Reading(rest ?? restAfterTheWords(of: done, in: side.text) ?? "", confidence: side.confidence) }
    return Heard(sentence: left[0], dictation: left[1])
  }

  private func restAfterTheWords(of done: [Heard], in text: String) -> String? {
    var spoken = withoutOpening(text).split(whereSeparator: \.isWhitespace)[...]
    for order in done {
      spoken = spoken.drop { Self.linkWords.contains(plainWord(String($0))) }
      guard let said = order.readings.map({ words($0.text) }).first(where: { !$0.isEmpty && spoken.prefix($0.count).map { plainWord(String($0)) } == $0 }) else { return nil }
      spoken = spoken.dropFirst(said.count)
    }
    return spoken.drop { Self.linkWords.contains(plainWord(String($0))) }.joined(separator: " ")
  }

  private func rest(of text: String, after done: [Heard]) -> String? {
    var left = orders(in: text).map { (whole: $0, fields: eachField(of: $0)) }[...]
    for order in done {
      guard let next = left.popFirst() else { return nil }
      func isDone(_ piece: String) -> Bool { order.readings.contains { isSameOrder(piece, $0.text) } || opensSameApp(piece, order) }
      if isDone(next.whole) { continue }
      if let opening = opening(in: next.whole), order.readings.contains(where: { parse($0.text) == .openApp(opening.app) }) {
        left = [(opening.rest, [opening.rest])] + left
        continue
      }
      guard isDone(next.fields[0]) else { return nil }
      let others = Array(next.fields.dropFirst())
      if !others.isEmpty { left = [(others.joined(separator: ", "), others)] + left }
    }
    return left.flatMap(\.fields).joined(separator: ", ")
  }

  private func opensSameApp(_ piece: String, _ done: Heard) -> Bool {
    guard case .openApp(let app)? = parse(piece) else { return false }
    return done.readings.contains { parse($0.text) == .openApp(app) }
  }

  /// O reconhecedor ainda troca "preenchi um nome" por "preenche o nome", e é o mesmo pedido. "Ana" por "Eva" não é.
  private func isSameOrder(_ first: String, _ second: String) -> Bool {
    let first = words(first), second = words(second)
    guard let verb = first.first, let other = second.first, editDistance(Array(verb), Array(other)) <= 2 else { return false }
    func content(_ order: [String]) -> [String] { order.dropFirst().filter { !Self.emptyWords.contains($0) } }
    return content(first) == content(second)
  }

  /// O texto a digitar e a tecla dita depois dele, quando a fala é só isso, sem o que já foi digitado. nil se o começo não for o mesmo.
  func textToType(in heard: Heard, after typed: String, hasEnded: Bool = true) -> (text: String, key: Step?)? {
    guard heard.orEnter == nil else { return nil }
    let left = heard.readings.compactMap { reading -> (text: String, key: Step?)? in
      let pieces = pieces(in: reading.text)
      return pieces.first.flatMap(dictated).flatMap { textLeft(of: $0, after: typed) }.map { ($0, pieces.dropFirst().last.flatMap(parse)) }
    }
    if !hasEnded, left.contains(where: { words($0.text).last.map(Self.insides.contains) ?? false }) { return nil }
    let texts = left.flatMap { hasEnded ? [$0.text] : [$0.text, withoutLooseEnd($0.text)] }
    guard texts.allSatisfy({ isOnlyText($0, after: typed) }), let best = left.first(where: { $0.key != nil }) ?? left.first else { return nil }
    return (hasEnded ? best.text : withoutLooseEnd(best.text), best.key)
  }

  private func textLeft(of text: String, after typed: String) -> String? {
    var left = words(typed)[...], place = text.startIndex
    while let next = left.first {
      guard let start = text[place...].firstIndex(where: { $0.isLetter || $0.isNumber }) else { return nil }
      let end = text[start...].firstIndex { !$0.isLetter && !$0.isNumber } ?? text.endIndex
      guard words(String(text[start..<end])) == [next] else { return nil }
      left.removeFirst()
      place = end
    }
    return String(text[place...])
  }

  static func isDictation(_ piece: ArraySlice<String>) -> Bool {
    piece.first { !linkWords.contains($0) }.map(dictationVerbs.contains) ?? false || piece.contains { dictationWords.contains($0) }
  }

  private static let fieldVerbs: Set = [
    "preenche", "preencha", "preenchi", "coloca", "coloque", "bota", "bote", "poe", "ponha", "troca", "troque", "muda", "mude",
  ]
  static let formFields: Set = [
    "nome", "sobrenome", "cidade", "bairro", "rua", "estado", "pais", "endereco", "numero", "complemento", "cep", "telefone", "celular", "email", "cpf", "cnpj",
    "data", "assunto", "titulo", "cargo", "empresa", "quantidade", "valor", "preco", "idade", "profissao", "observacao", "recado",
  ]
  private static let noteFields: Set = ["observacao", "recado"]
  static let longestPlace = 4
  static let placingVerbs: Set = ["coloca", "coloque", "bota", "bote", "poe", "ponha", "escreve", "escreva", "digita", "digite"]
  private static let fieldArticles: Set = ["o", "a", "os", "as"]
  private static let valueLinks: Set = ["com", "para", "pra", "por"]
  static let linkWords: Set = ["e", "depois", "ai", "entao"]
  private static let betweenOrders = linkWords.union(["tambem"])
  static let requestVerbs: Set = [
    "clica", "clique", "aperta", "aperte", "abre", "abra", "abri", "rola", "role", "vola", "enrola", "desce", "desca", "sobe", "suba", "salva", "salve",
    "desfaz", "desfaca", "digita", "digite", "escreve", "escreva", "preenche", "preencha", "coloca", "coloque", "bota", "bote", "poe", "ponha",
    "escolhe", "escolha", "escolho", "escolhi", "preenchi", "seleciona", "selecione", "marque", "desmarca", "desmarque", "aumenta", "aumente", "diminui", "diminua",
    "fecha", "feche", "manda", "mande", "envia", "envie", "responde", "responda", "vai", "apaga", "apague", "exclui", "exclua", "troque", "mude",
    "explica", "explique",
  ]
  /// Também são nomes: "a marca", "a busca", "uma volta". Só valem como verbo depois de "e", "depois" ou vírgula.
  static let nounLikeVerbs: Set = [
    "marca", "busca", "busque", "procura", "procure", "pesquisa", "pesquise", "troca", "muda", "volta", "volte", "cola", "cole", "copia", "copie",
    "cria", "crie", "liga", "ligue", "desliga", "desligue", "toca", "toque", "tira", "tire", "va",
  ]
  static let pairs: Set = [["ida", "volta"], ["copia", "cola"], ["corta", "cola"], ["liga", "desliga"]]
  private static let neverBeforeRequest: Set = [
    "o", "a", "os", "as", "um", "uma", "em", "no", "na", "nos", "nas", "de", "do", "da", "dos", "das", "para", "pra", "pro", "com", "por", "ou",
    "meu", "minha", "nao", "nem", "se", "quando", "botao", "link", "aba", "opcao", "menu", "campo", "eu", "ele", "ela", "voce", "gente",
  ]
  private static let dictationVerbs: Set = [
    "digita", "digite", "digitar", "escreve", "escreva", "manda", "mande", "envia", "envie", "responde", "responda", "anota", "anote",
    "fala", "fale", "diz", "diga", "avisa", "avise", "pergunta", "pergunte", "cria", "crie",
  ]
  private static let dictationWords: Set = ["que", "dizendo", "escrito", "falando", "perguntando"]
  /// O que muda de uma leitura para a outra sem mudar o pedido.
  private static let emptyWords: Set = [
    "o", "a", "os", "as", "um", "uma", "em", "no", "na", "nos", "nas", "de", "do", "da", "com", "para", "pra", "ai", "e", "campo", "canto", "tanto",
  ]
}

/// A palavra como ela é comparada, sem a pontuação em volta.
func plainWord(_ word: String) -> String { fold(word).trimmingCharacters(in: edgePunctuation) }
