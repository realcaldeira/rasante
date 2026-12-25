import Foundation

extension ReflexParser {
  func literal(_ value: String, in field: [String]) -> String? {
    let whole = words(value), isNote = Self.properFields.isDisjoint(with: field)
    guard whole.count <= Self.longestValue, Self.dateFields.isDisjoint(with: field) || !value.contains(where: \.isLetter) else { return nil }
    let bare = withoutArticle(value)
    if isNote, whole.contains("eu") { return bare }
    let ends = [whole.first { !Self.articles.contains($0) }, whole.last].compactMap(\.self)
    let text = Self.remarkWords.isDisjoint(with: ends) ? bare : withoutRemarks(bare), spoken = text.split(whereSeparator: \.isWhitespace), said = words(text)
    guard let first = spoken.first?.first, let start = said.first else { return nil }
    if text != bare { guard text.allSatisfy({ !$0.isLetter }) || !isNote && first.isUppercase else { return nil } }
    guard bare == value || !first.isLowercase, Self.marks.isDisjoint(with: said), !said.allSatisfy(Self.days.contains) || !Self.textFields.isDisjoint(with: field) else { return nil }
    if isNote { return Self.unclearAlone.contains(start) ? nil : text }
    let hasNameInside = first.isLowercase && spoken.dropFirst().contains { $0.first?.isUppercase ?? false }
    return Self.unclearAlone.isDisjoint(with: said) && (!hasNameInside || Self.titles.contains(start)) ? text : nil
  }

  func standsForAnother(_ value: String) -> Bool { words(value).first.map { Self.valueNouns.contains($0) || Self.pointing.contains($0) } ?? false }

  func isOnlyText(_ text: String, after typed: String = "") -> Bool {
    let spoken = withoutTail(text).split(whereSeparator: \.isWhitespace), said = spoken.map { plainWord(String($0)).replacing("e-mail", with: "email") }
    let isStatement = spoken.contains { $0.lowercased() == "é" }, isNamed = text.contains("@") || spoken.first?.first.map { $0.isUppercase || $0.isNumber } ?? false
    guard !said.contains("arroba"), !spellsASite(said), !endsInEnter(said), !typed.isEmpty || !Self.saidElsewhere.contains(where: said.starts) else { return false }
    return !givesAnOrder(said) && (isStatement || !isReference(said)) && !said.indices.contains { namesAPlace(said, at: $0, isNamed: isNamed) }
  }

  func places(in heard: Heard) -> [[String]] {
    dictations(in: heard).flatMap { text in
      let said = Numerals.wordsWithDigits(withoutLooseEnd(withoutTail(text))), ends = said.indices.dropFirst().filter { Self.insides.contains(said[$0]) && Self.talking.isDisjoint(with: said[..<$0]) }
      return ends.map { said[($0 + 1)...] }.flatMap { [Array($0), Array($0.prefix { !Self.linkWords.contains($0) })] }.filter { (1...Self.longValue).contains($0.count) }
    }
  }

  func isNamed(_ field: [String], by place: [String]) -> Bool {
    field.indices.contains { start in field[start...].starts(with: place) && (start == 0 || !Self.beforeComplements.contains(field[start - 1])) }
  }

  func freeText(in order: String) -> [String]? { freeText(in: plainWords(order)) }
  func textSoFar(in order: String) -> [String]? { textSoFar(in: plainWords(order)) }
  private func plainWords(_ text: String) -> ArraySlice<String> { text.split(whereSeparator: \.isWhitespace).map { plainWord(String($0)) }[...] }

  func freeText(in order: ArraySlice<String>) -> [String]? {
    let said = order.drop(while: Self.linkWords.contains), rest = said.dropFirst()
    guard let verb = said.first, let parts = fieldAndText(in: rest, after: verb) else { return nil }
    let field = parts.field.filter { !Self.aroundAField.contains($0) }, text = parts.text.filter { !Self.linkWords.contains($0) }
    guard let noun = field.first, !Self.exactFields.contains(noun) || noun == "nome" && field.count > 1 else { return nil }
    return text.isEmpty || text.contains { $0.contains(where: \.isLetter) } ? text : nil
  }

  private func fieldAndText(in rest: ArraySlice<String>, after verb: String) -> (field: ArraySlice<String>, text: ArraySlice<String>)? {
    func halves(at links: Set<String>) -> (ArraySlice<String>, ArraySlice<String>)? { rest.firstIndex(where: links.contains).map { (rest[..<$0], rest[($0 + 1)...]) } }
    if Self.beforePlaces.contains(verb) { return halves(at: Self.placingVerbs) }
    if Self.changeVerbs.contains(verb) || Self.renamingVerbs.contains(verb) { return halves(at: ["para", "pra", "por"]) }
    let isFilling = Self.fillVerbs.contains(verb) || Self.leavingVerbs.contains(verb)
    if isFilling, let parts = halves(at: ["com"]) { return parts }
    guard isFilling || Self.addingVerbs.contains(verb) && rest.first.map(Self.insides.contains) ?? false, let noun = rest.firstIndex(where: { !Self.aroundAField.contains($0) }) else { return nil }
    return Self.textFields.contains(rest[noun]) || Self.formFields.contains(rest[noun]) ? (rest[...noun], rest[(noun + 1)...]) : nil
  }

  func textSoFar(in order: ArraySlice<String>) -> [String]? {
    let said = order.drop(while: Self.linkWords.contains), text = said.dropFirst().filter { !Self.linkWords.contains($0) }
    guard let verb = said.first, Self.addingVerbs.contains(verb), Self.insides.isDisjoint(with: text) else { return freeText(in: order) }
    return text.contains { $0.contains(where: \.isLetter) } ? text : nil
  }

  func openText(in heard: Heard) -> Heard? {
    func isOpen(_ order: String) -> Bool { freeText(in: order) != nil && words(order).first { !Self.linkWords.contains($0) }.map(Self.replacingVerbs.contains) ?? false }
    let ends = [heard.sentence, heard.dictation].map { side in Reading(pieces(in: side.text).last.flatMap { isOpen($0) ? $0 : nil } ?? "", confidence: side.confidence) }
    return ends.allSatisfy { $0.length > 0 } ? Heard(sentence: ends[0], dictation: ends[1]) : nil
  }

  func joined(_ text: Heard, _ rest: Heard) -> Heard? {
    let isLinked = rest.readings.contains { reading in words(reading.text).first.map(Self.linkWords.contains) ?? false && reading.text.lowercased().first != "é" }
    let sides = zip([text.sentence, text.dictation], [rest.sentence, rest.dictation]).filter { $1.length > 0 }
    let isAnotherOrder = sides.allSatisfy { before, next in
      isAClearOrder(next.text.split(whereSeparator: \.isWhitespace).drop { Self.linkWords.contains(plainWord(String($0))) }, after: freeText(in: before.text) ?? [])
    }
    guard isLinked, !isAnotherOrder else { return nil }
    func whole(_ text: Reading, _ rest: Reading) -> Reading { Reading("\(text.text) \(rest.text.prefix(1).lowercased())\(rest.text.dropFirst())", confidence: min(text.confidence, rest.confidence)) }
    return Heard(sentence: whole(text.sentence, rest.sentence), dictation: whole(text.dictation, rest.dictation))
  }

  func isAClearOrder(_ next: ArraySlice<Substring>, after text: [String], hasEnded: Bool = true) -> Bool {
    let spoken = Array(next), plain = spoken.map { plainWord(String($0)) }
    guard let verb = plain.first, !hasAnOrder(text.joined(separator: " ").replacing(/\bvai (?=\w+r\b)/, with: "")) else { return false }
    if ["clica", "clique"].contains(verb) { return true }
    let start = Self.beforePlaces.contains(verb) ? plain.firstIndex(where: Self.placingVerbs.contains) ?? 0 : 0
    let end = plain.indices.dropFirst(start + 1).first { Self.linkWords.contains(plain[$0]) || Self.stops(after: spoken[$0 - 1]) }, isClosed = hasEnded || end != nil
    return switch parse(spoken[..<(end ?? spoken.count)].joined(separator: " ")) {
    case .key: Self.keyVerbs.contains(verb) || ["salva", "salve"].contains(verb) && isClosed
    case .openApp: isClosed
    case .scroll: plain.contains("pagina") || plain.contains("tela")
    case .fillField(let name, let value, _): !Self.surePlaces.isDisjoint(with: plain) || words(name).first.map(Self.formFields.contains) ?? false || !value.contains(where: \.isLetter)
    default: opening(in: spoken.joined(separator: " ")) != nil
    }
  }

  func withoutLooseEnd(_ text: String) -> String {
    let spoken = text.split(whereSeparator: \.isWhitespace)
    guard let last = spoken.last(where: { !Self.looseWords.contains(plainWord(String($0))) }) else { return "" }
    var settled = text[..<last.endIndex]
    while let mark = settled.last, mark.unicodeScalars.allSatisfy(edgePunctuation.contains) { settled.removeLast() }
    return String(settled)
  }

  func keyAtTheEnd(of dictation: ArraySlice<Substring>) -> Int? {
    let said = dictation.map { plainWord(String($0)) }
    guard let verb = said.lastIndex(where: Self.keyVerbs.contains), verb > 0, said[..<verb].contains(where: { !Self.linkWords.contains($0) }) else { return nil }
    let place = dictation.startIndex + verb, isLinked = Self.linkWords.contains(said[verb - 1]) || dictation[place - 1].last == ","
    return isLinked && key(in: withoutTail(dictation[place...].joined(separator: " "))) != nil ? place : nil
  }

  private func endsInEnter(_ said: [String]) -> Bool {
    said.last == "enter" && said.dropLast().last { !Self.keyFillers.contains($0) }.map(Self.keyVerbs.contains) ?? false
  }

  func isAside(_ word: String) -> Bool { Self.articles.contains(word) || Self.remarkWords.contains(word) }

  private func spellsASite(_ said: [String]) -> Bool { said.contains("www") || zip(said, said.dropFirst()).contains { $0 == "ponto" && ["com", "br"].contains($1) } }

  private func withoutRemarks(_ value: String) -> String {
    var text = value
    while let word = text.first, word.isLowercase, let rest = remainder(of: text, after: Self.openingRemarks) { text = rest }
    return dropping(Self.closingRemarks, fromTheEndOf: text)
  }

  private func isReference(_ said: [String]) -> Bool {
    if Self.again.contains(said) || said.first.map(Self.spots.contains) ?? false { return true }
    let named = said.drop { Self.articles.contains($0) || Self.pointing.contains($0) }, isPointed = said.first.map(Self.pointing.contains) ?? false
    guard let noun = named.first, named.count < said.count else { return isPointed }
    return isPointed && (Self.insides.contains(noun) || Self.spots.contains(noun) || Self.again.contains(Array(named))) || said.count <= Self.shortReference && Self.valueNouns.contains(noun)
  }

  private func givesAnOrder(_ said: [String]) -> Bool {
    said.indices.dropFirst().contains { Self.screenVerbs.contains(said[$0]) || $0 == said.count - 1 && Self.linkWords.contains(said[$0 - 1]) && Self.lastOrders.contains(said[$0]) }
  }

  private func namesAPlace(_ said: [String], at place: Int, isNamed: Bool) -> Bool {
    guard Self.insides.contains(said[place]), place + 1 < said.count else { return false }
    let noun = said[place + 1], before = said[..<place], after = said[(place + 2)...]
    if Self.containers.contains(noun) { return true }
    let mayBeAField = Self.formFields.contains(noun) && place <= (isNamed ? Self.longValue : Self.shortValue) && Self.talking.isDisjoint(with: before)
    guard Self.textFields.contains(noun) || mayBeAField else { return false }
    guard place > 0, let next = after.first, !Self.linkWords.contains(next) else { return true }
    return Self.complements.contains(next) && after.count <= Self.shortValue + 1
  }

  private static let shortValue = 3, longValue = 6, longestValue = 8, shortReference = 6
  private static let again = [["de", "novo"], ["novamente"], ["outra", "vez"]]
  private static let spots: Set = ["ai", "ali", "la", "aqui"]
  static let insides: Set = ["no", "na", "nos", "nas", "em"]
  private static let beforeComplements = insides.union(["de", "do", "da", "dos", "das"])
  private static let complements: Set = ["de", "do", "da", "dos", "das"]
  static let containers: Set = ["campo", "canto", "caixa", "barra", "coluna", "celula"]
  private static let talking: Set = ["eu", "te", "me", "voce", "voces", "estou", "vou"]
  private static let textFields: Set = [
    "nome", "sobrenome", "cep", "cpf", "cnpj", "assunto", "titulo", "quantidade", "observacao", "recado", "mensagem", "descricao", "comentario", "destinatario", "senha", "login", "usuario", "busca", "pesquisa",
    "google", "youtube", "navegador",
  ]
  private static let screenVerbs: Set = [
    "clica", "clique", "aperta", "aperte", "pressiona", "pressione", "escolhe", "escolha", "seleciona", "selecione", "preenche", "preencha", "digita", "digite", "desmarca", "desmarque",
  ]
  private static let lastOrders = requestVerbs.union(nounLikeVerbs).union(["confirma", "confirme", "continua", "continue", "avanca", "avance"])
  private static let looseWords = danglingWords.union(linkWords).union(keyVerbs).union(["tecla", "ponto"])
  private static let saidElsewhere = [["o", "que"], ["aquilo", "que"]]

  private static let openingRemarks = articles + ["tambem", "so", "somente", "apenas", "de novo", "novamente", "primeiro", "entao", "ja", "logo", "tipo", "assim", "ali", "la", "aqui"]
  private static let closingRemarks = [
    ["tambem"], ["de", "novo"], ["novamente"], ["so"], ["somente"], ["apenas"], ["primeiro"], ["entao"], ["ja"], ["logo"], ["antes"], ["depois"], ["direto"], ["ali"], ["la"], ["aqui"], ["ne"], ["ta"],
  ]
  private static let remarkWords = Set((openingRemarks.map { words($0) } + closingRemarks).joined()).subtracting(articles)
  private static let unclearAlone = valueNouns.union(pointing).union(remarks).union(things)
  private static let valueNouns: Set = [
    "nome", "nomes", "sobrenome", "apelido", "telefone", "telefones", "celular", "whatsapp", "email", "emails", "mail", "valor", "valores", "numero", "numeros", "data", "datas", "cidade", "endereco", "bairro", "estado", "pais",
    "cep", "cpf", "cnpj", "rg", "texto", "palavra", "frase", "conteudo", "titulo", "assunto", "recado", "mensagem", "observacao", "descricao", "comentario", "preco", "quantidade", "horario", "hora", "link", "codigo", "senha",
    "login", "usuario", "resposta", "resultado", "total", "soma", "media", "saldo", "diferenca", "resto", "restante", "metade", "dobro", "triplo", "maximo", "minimo", "maior", "menor", "coisa",
  ]
  private static let pointing: Set = [
    "meu", "minha", "meus", "minhas", "seu", "sua", "seus", "suas", "nosso", "nossa", "nossos", "nossas", "teu", "tua", "dele", "dela", "deles", "delas", "isso", "isto", "aquilo", "ele", "ela", "mesmo", "mesma",
    "esse", "essa", "esses", "essas", "este", "esta", "estes", "estas", "aquele", "aquela", "aqueles", "aquelas", "desse", "dessa", "deste", "desta", "daquele", "daquela",
    "qualquer", "outro", "outra", "outros", "outras", "algum", "alguma", "alguns", "algumas", "tudo", "nada", "todo", "toda", "todos", "todas", "algo", "alguem", "ninguem", "nenhum", "nenhuma", "cada",
    "proximo", "proxima", "anterior", "seguinte", "ultimo", "ultima", "primeiro", "primeira", "segundo", "terceiro", "terceira",
  ]
  private static let remarks: Set = [
    "tambem", "depois", "entao", "so", "somente", "apenas", "antes", "ja", "ainda", "logo", "direto", "assim", "tipo", "novamente", "enquanto", "favor", "la", "ali", "aqui", "ah", "ahn", "hum", "eh", "ne", "ta", "opa", "olha",
  ]
  private static let things: Set = ["vazio", "vazia", "cursor", "foco", "mouse", "foto", "imagem", "figurinha", "meio"]
  private static let marks: Set = [
    "maiuscula", "maiusculas", "maiusculo", "maiusculos", "minuscula", "minusculas", "minusculo", "minusculos", "acento", "acentos", "aspas", "negrito", "italico", "sublinhado", "espaco", "espacos", "letra", "letras", "emoji",
    "emojis", "virgula", "parenteses", "asterisco", "hashtag", "cifrao", "interrogacao", "exclamacao", "underscore",
  ]
  private static let days: Set = ["segunda", "terca", "quarta", "quinta", "sexta", "sabado", "domingo", "feira", "ontem", "anteontem"]
  private static let dateFields: Set = ["data", "dia", "prazo", "entrega", "vencimento", "validade", "nascimento"]
  private static let exactFields = properFields.union(dateFields).union(["numero", "cep", "telefone", "celular", "email", "e-mail", "cpf", "cnpj", "quantidade", "valor", "preco", "idade"])
  private static let surePlaces: Set = ["campo", "celula", "coluna", "linha"]
  private static let aroundAField = insides.union(["o", "a", "os", "as", "um", "uma", "de", "do", "da", "campo", "canto", "tanto", "voce"])
  private static let renamingVerbs: Set = ["renomeia", "renomeie", "altera", "altere", "substitui", "substitua"], leavingVerbs: Set = ["deixa", "deixe"]
  private static let replacingVerbs = beforePlaces.union(placingVerbs).union(fillVerbs).union(changeVerbs)
  private static let addingVerbs: Set = ["coloca", "coloque", "bota", "bote", "poe", "ponha", "adiciona", "adicione", "acrescenta", "acrescente", "inclui", "inclua", "insere", "insira"]
  static let seekingVerbs: Set = ["busca", "busque", "procura", "procure", "pesquisa", "pesquise"]
  private static let titles: Set = ["rua", "avenida", "av", "travessa", "praca", "alameda", "rodovia", "estrada", "largo", "vila", "dona", "doutor", "doutora", "dr", "dra", "sao", "santa", "santo"]
}
