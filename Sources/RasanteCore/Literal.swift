import Foundation

extension ReflexParser {
  func literal(_ value: String, in field: [String]) -> String? {
    let whole = words(value), isNote = Self.properFields.isDisjoint(with: field)
    guard whole.count <= Self.longestValue, Self.dateFields.isDisjoint(with: field) || !value.contains(where: \.isLetter) else { return nil }
    let bare = withoutArticle(value)
    if isNote, whole.contains(byLanguage("eu", "i")) { return bare }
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
    let isStatement = spoken.contains { Self.statements.contains($0.lowercased()) }, isNamed = text.contains("@") || spoken.first?.first.map { $0.isUppercase || $0.isNumber } ?? false
    guard Language.isEnglish || !said.contains("arroba"), !spellsASite(said), !endsInEnter(said), !typed.isEmpty || !byLanguage(Self.saidElsewhere, Self.englishSaidElsewhere).contains(where: said.starts) else { return false }
    return !givesAnOrder(said) && (isStatement || !isReference(said)) && !said.indices.contains { namesAPlace(said, at: $0, isNamed: isNamed) }
  }

  func places(in heard: Heard) -> [[String]] {
    dictations(in: heard).flatMap { text in
      let said = Numerals.wordsWithDigits(withoutLooseEnd(withoutTail(text))), ends = said.indices.dropFirst().filter { Self.insides.contains(said[$0]) && Self.talking.isDisjoint(with: said[..<$0]) }
      return ends.map { Self.fieldName(in: said[($0 + 1)...]) }.flatMap { [Array($0), Array($0.prefix { !Self.linkWords.contains($0) })] }.filter { (1...Self.longValue).contains($0.count) }
    }
  }

  private static func fieldName(in said: ArraySlice<String>) -> ArraySlice<String> {
    guard Language.isEnglish else { return said }
    let name = said.drop(while: fieldArticles.contains)
    return name.count > 1 && name.last.map(fieldNouns.contains) ?? false ? name.dropLast() : name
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
    guard let noun = field.first, !Self.exactFields.contains(noun) || noun == byLanguage("nome", "name") && field.count > 1 else { return nil }
    return text.isEmpty || text.contains { $0.contains(where: \.isLetter) } ? text : nil
  }

  private func fieldAndText(in rest: ArraySlice<String>, after verb: String) -> (field: ArraySlice<String>, text: ArraySlice<String>)? {
    func halves(at links: Worded) -> (ArraySlice<String>, ArraySlice<String>)? { rest.firstIndex(where: links.contains).map { (rest[..<$0], rest[($0 + 1)...]) } }
    if Self.beforePlaces.contains(verb) { return halves(at: Self.placingVerbs) }
    if Self.changeVerbs.contains(verb) || Self.renamingVerbs.contains(verb) { return halves(at: Self.changeLinks) }
    let isFilling = Self.fillVerbs.contains(verb) || Self.leavingVerbs.contains(verb)
    if isFilling, let parts = halves(at: Self.fillLinks) { return parts }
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
    if Self.clearVerbs.contains(verb) { return true }
    let start = Self.beforePlaces.contains(verb) ? plain.firstIndex(where: Self.placingVerbs.contains) ?? 0 : 0
    let end = plain.indices.dropFirst(start + 1).first { Self.linkWords.contains(plain[$0]) || Self.stops(after: spoken[$0 - 1]) }, isClosed = hasEnded || end != nil
    return switch parse(spoken[..<(end ?? spoken.count)].joined(separator: " ")) {
    case .key: Self.keyVerbs.contains(verb) || Self.savingVerbs.contains(verb) && isClosed
    case .openApp: isClosed
    case .scroll: !Self.scrolledThings.isDisjoint(with: plain)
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
    said.last.map(Self.enterNames.contains) ?? false && said.dropLast().last { !Self.keyFillers.contains($0) }.map(Self.keyVerbs.contains) ?? false
  }

  func isAside(_ word: String) -> Bool { Self.articles.contains(word) || Self.remarkWords.contains(word) }

  private func spellsASite(_ said: [String]) -> Bool { said.contains("www") || zip(said, said.dropFirst()).contains { $0 == byLanguage("ponto", "dot") && Self.siteEndings.contains($1) } }

  private func withoutRemarks(_ value: String) -> String {
    var text = value
    while let word = text.first, word.isLowercase, let rest = remainder(of: text, after: Self.openingRemarks) { text = rest }
    return dropping(byLanguage(Self.closingRemarks, Self.englishClosingRemarks), fromTheEndOf: text)
  }

  private func isReference(_ said: [String]) -> Bool {
    let again = byLanguage(Self.again, Self.englishAgain)
    if again.contains(said) || said.first.map(Self.spots.contains) ?? false { return true }
    let named = said.drop { Self.articles.contains($0) || Self.pointing.contains($0) }, isPointed = said.first.map(Self.pointing.contains) ?? false
    guard let noun = named.first, named.count < said.count else { return isPointed }
    return isPointed && (Self.insides.contains(noun) || Self.spots.contains(noun) || again.contains(Array(named))) || said.count <= Self.shortReference && Self.valueNouns.contains(noun)
  }

  private func givesAnOrder(_ said: [String]) -> Bool {
    said.indices.dropFirst().contains { Self.screenVerbs.contains(said[$0]) || $0 == said.count - 1 && Self.linkWords.contains(said[$0 - 1]) && Self.lastOrders.contains(said[$0]) }
  }

  private func namesAPlace(_ said: [String], at place: Int, isNamed: Bool) -> Bool {
    guard Self.insides.contains(said[place]), place + 1 < said.count else { return false }
    if Language.isEnglish { return namesAnEnglishPlace(said, at: place, isNamed: isNamed) }
    let noun = said[place + 1], before = said[..<place], after = said[(place + 2)...]
    if Self.containers.contains(noun) { return true }
    let mayBeAField = Self.formFields.contains(noun) && place <= (isNamed ? Self.longValue : Self.shortValue) && Self.talking.isDisjoint(with: before)
    guard Self.textFields.contains(noun) || mayBeAField else { return false }
    guard place > 0, let next = after.first, !Self.linkWords.contains(next) else { return true }
    return Self.complements.contains(next) && after.count <= Self.shortValue + 1
  }

  static let shortValue = 3, longValue = 6
  private static let longestValue = 8, shortReference = 6
  private static let again = [["de", "novo"], ["novamente"], ["outra", "vez"]], englishAgain = [["again"], ["once", "more"], ["one", "more", "time"]]
  private static let statements = Worded(["é"], english: ["is", "are", "was", "were"]), clearVerbs = Worded(["clica", "clique"], english: ["click"]), savingVerbs = Worded(["salva", "salve"], english: ["save"])
  private static let scrolledThings = Worded(["pagina", "tela"], english: ["page", "screen"]), enterNames = Worded(["enter"], english: ["enter", "return"]), siteEndings = Worded(["com", "br"], english: ["com", "org", "net", "io", "co"])
  private static let spots = Worded(["ai", "ali", "la", "aqui"], english: ["there", "here"])
  static let insides = Worded(["no", "na", "nos", "nas", "em"], english: ["in", "into", "on", "inside"])
  private static let beforeComplements = insides.union(complements)
  static let complements = Worded(["de", "do", "da", "dos", "das"], english: ["of"])
  static let containers = Worded(["campo", "canto", "caixa", "barra", "coluna", "celula"], english: ["field", "box", "bar", "column", "cell", "textbox"])
  static let talking = Worded(["eu", "te", "me", "voce", "voces", "estou", "vou"], english: ["i", "you", "me", "we", "he", "she", "they", "am", "will", "ll", "m"])
  static let textFields = Worded([
    "nome", "sobrenome", "cep", "cpf", "cnpj", "assunto", "titulo", "quantidade", "observacao", "recado", "mensagem", "descricao", "comentario", "destinatario", "senha", "login", "usuario", "busca", "pesquisa",
    "google", "youtube", "navegador",
  ], english: [
    "name", "surname", "lastname", "zip", "zipcode", "subject", "title", "quantity", "note", "notes", "message", "description", "comment", "comments", "recipient",
    "password", "login", "username", "user", "search", "google", "youtube", "browser", "chat", "reply", "caption",
  ])
  private static let screenVerbs = Worded([
    "clica", "clique", "aperta", "aperte", "pressiona", "pressione", "escolhe", "escolha", "seleciona", "selecione", "preenche", "preencha", "digita", "digite", "desmarca", "desmarque",
  ], english: ["click", "press", "tap", "hit", "choose", "select", "fill", "type", "uncheck", "untick", "scroll"])
  private static let lastOrders = requestVerbs.union(nounLikeVerbs).union(Worded(["confirma", "confirme", "continua", "continue", "avanca", "avance"], english: ["confirm", "continue", "proceed"]))
  private static let looseWords = danglingWords.union(linkWords).union(keyVerbs).union(Worded(["tecla", "ponto"], english: ["key", "period"]))
  private static let saidElsewhere = [["o", "que"], ["aquilo", "que"]], englishSaidElsewhere = [["what"], ["whatever"]]

  private static let openingRemarks = articles + Phrases(["tambem", "so", "somente", "apenas", "de novo", "novamente", "primeiro", "entao", "ja", "logo", "tipo", "assim", "ali", "la", "aqui"], english: ["also", "just", "only", "again", "first", "then", "like", "there", "here"])
  private static let englishClosingRemarks = [["also"], ["again"], ["too"], ["only"], ["first"], ["then"], ["already"], ["directly"], ["there"], ["here"], ["right"], ["okay"], ["ok"]]
  private static let closingRemarks = [
    ["tambem"], ["de", "novo"], ["novamente"], ["so"], ["somente"], ["apenas"], ["primeiro"], ["entao"], ["ja"], ["logo"], ["antes"], ["depois"], ["direto"], ["ali"], ["la"], ["aqui"], ["ne"], ["ta"],
  ]
  private static let remarkWords = Worded(
    Set((openingRemarks.portuguese.map { words($0) } + closingRemarks).joined()), english: Set((openingRemarks.english.map { words($0) } + englishClosingRemarks).joined())
  ).subtracting(articles.asWords)
  private static let unclearAlone = valueNouns.union(pointing).union(remarks).union(things)
  private static let valueNouns = Worded([
    "nome", "nomes", "sobrenome", "apelido", "telefone", "telefones", "celular", "whatsapp", "email", "emails", "mail", "valor", "valores", "numero", "numeros", "data", "datas", "cidade", "endereco", "bairro", "estado", "pais",
    "cep", "cpf", "cnpj", "rg", "texto", "palavra", "frase", "conteudo", "titulo", "assunto", "recado", "mensagem", "observacao", "descricao", "comentario", "preco", "quantidade", "horario", "hora", "link", "codigo", "senha",
    "login", "usuario", "resposta", "resultado", "total", "soma", "media", "saldo", "diferenca", "resto", "restante", "metade", "dobro", "triplo", "maximo", "minimo", "maior", "menor", "coisa",
  ], english: [
    "name", "names", "surname", "nickname", "phone", "telephone", "cell", "mobile", "email", "emails", "mail", "value", "values", "amount", "number", "numbers",
    "date", "dates", "city", "address", "neighborhood", "state", "country", "zip", "text", "word", "words", "sentence", "phrase", "content", "contents", "title",
    "subject", "message", "note", "notes", "description", "comment", "price", "quantity", "time", "hour", "link", "code", "password", "login", "username",
    "answer", "result", "total", "sum", "average", "balance", "difference", "rest", "remainder", "half", "double", "triple", "maximum", "minimum", "highest",
    "lowest", "biggest", "smallest", "thing",
  ])
  private static let pointing = Worded([
    "meu", "minha", "meus", "minhas", "seu", "sua", "seus", "suas", "nosso", "nossa", "nossos", "nossas", "teu", "tua", "dele", "dela", "deles", "delas", "isso", "isto", "aquilo", "ele", "ela", "mesmo", "mesma",
    "esse", "essa", "esses", "essas", "este", "esta", "estes", "estas", "aquele", "aquela", "aqueles", "aquelas", "desse", "dessa", "deste", "desta", "daquele", "daquela",
    "qualquer", "outro", "outra", "outros", "outras", "algum", "alguma", "alguns", "algumas", "tudo", "nada", "todo", "toda", "todos", "todas", "algo", "alguem", "ninguem", "nenhum", "nenhuma", "cada",
    "proximo", "proxima", "anterior", "seguinte", "ultimo", "ultima", "primeiro", "primeira", "segundo", "terceiro", "terceira",
  ], english: [
    "my", "your", "his", "her", "hers", "its", "our", "their", "this", "that", "these", "those", "it", "he", "she", "they", "them", "him", "same", "any", "other",
    "another", "others", "some", "something", "everything", "nothing", "all", "every", "each", "someone", "everyone", "nobody", "none", "next", "previous",
    "following", "last", "first", "second", "third", "whatever",
  ])
  private static let remarks = Worded([
    "tambem", "depois", "entao", "so", "somente", "apenas", "antes", "ja", "ainda", "logo", "direto", "assim", "tipo", "novamente", "enquanto", "favor", "la", "ali", "aqui", "ah", "ahn", "hum", "eh", "ne", "ta", "opa", "olha",
  ], english: [
    "also", "then", "just", "only", "before", "after", "already", "still", "right", "directly", "like", "again", "while", "please", "there", "here", "uh", "um",
    "hmm", "huh", "well", "okay", "ok", "oh", "look",
  ])
  private static let things = Worded(["vazio", "vazia", "cursor", "foco", "mouse", "foto", "imagem", "figurinha", "meio"], english: ["empty", "blank", "cursor", "focus", "mouse", "photo", "picture", "image", "sticker", "middle"])
  private static let marks = Worded([
    "maiuscula", "maiusculas", "maiusculo", "maiusculos", "minuscula", "minusculas", "minusculo", "minusculos", "acento", "acentos", "aspas", "negrito", "italico", "sublinhado", "espaco", "espacos", "letra", "letras", "emoji",
    "emojis", "virgula", "parenteses", "asterisco", "hashtag", "cifrao", "interrogacao", "exclamacao", "underscore",
  ], english: [
    "uppercase", "lowercase", "capital", "capitals", "caps", "accent", "accents", "quotes", "quote", "bold", "italic", "italics", "underlined", "space", "spaces",
    "letter", "letters", "emoji", "emojis", "comma", "parentheses", "brackets", "asterisk", "hashtag", "underscore", "exclamation",
  ])
  private static let days = Worded(["segunda", "terca", "quarta", "quinta", "sexta", "sabado", "domingo", "feira", "ontem", "anteontem"], english: [
    "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday", "yesterday", "today", "tomorrow",
  ])
  private static let dateFields = Worded(["data", "dia", "prazo", "entrega", "vencimento", "validade", "nascimento"], english: ["date", "day", "deadline", "due", "delivery", "birth", "birthday", "expiration", "expiry"])
  private static let exactFields = properFields.union(dateFields).union(Worded(["numero", "cep", "telefone", "celular", "email", "e-mail", "cpf", "cnpj", "quantidade", "valor", "preco", "idade"], english: [
    "number", "zip", "zipcode", "postcode", "phone", "telephone", "mobile", "cell", "email", "e-mail", "quantity", "amount", "price", "age",
  ]))
  private static let surePlaces = Worded(["campo", "celula", "coluna", "linha"], english: ["field", "box", "cell", "column", "row"])
  private static let aroundAField = insides.union(Worded(["o", "a", "os", "as", "um", "uma", "de", "do", "da", "campo", "canto", "tanto", "voce"], english: ["the", "a", "an", "of", "my", "field", "box", "you"]))
  private static let renamingVerbs = Worded(["renomeia", "renomeie", "altera", "altere", "substitui", "substitua"], english: ["rename", "alter", "replace"]), leavingVerbs = Worded(["deixa", "deixe"], english: ["leave"])
  private static let replacingVerbs = beforePlaces.union(placingVerbs).union(fillVerbs.asWords).union(changeVerbs.asWords)
  private static let addingVerbs = Worded(["coloca", "coloque", "bota", "bote", "poe", "ponha", "adiciona", "adicione", "acrescenta", "acrescente", "inclui", "inclua", "insere", "insira"], english: ["put", "add", "include", "insert", "append"])
  static let seekingVerbs = Worded(["busca", "busque", "procura", "procure", "pesquisa", "pesquise"], english: ["search", "find", "look"])
  private static let titles = Worded(["rua", "avenida", "av", "travessa", "praca", "alameda", "rodovia", "estrada", "largo", "vila", "dona", "doutor", "doutora", "dr", "dra", "sao", "santa", "santo"], english: [
    "street", "avenue", "road", "saint", "st", "mr", "mrs", "ms", "dr", "doctor", "san", "santa", "new", "north", "south", "east", "west", "port", "fort", "mount",
    "lake", "los", "las",
  ])
}
