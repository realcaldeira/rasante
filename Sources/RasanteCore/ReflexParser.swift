import Foundation

/// Resolve sem IA os comandos que cabem inteiros numa regra. O que sobrar, em dúvida, vai para o modelo.
public struct ReflexParser: Sendable {
  let apps: AppNames

  public init(installedApps: [String]) {
    apps = AppNames(installedApps)
  }

  public func parse(_ utterance: String) -> Step? {
    let spoken = withoutOpening(utterance.trimmingCharacters(in: .whitespacesAndNewlines))
    if let text = dictated(in: spoken) { return isOnlyText(text) ? .type(text) : namedField(in: text) }

    let command = withoutCourtesy(spoken), plain = withoutTail(command)
    if let step = byLanguage(Self.fixedCommands, Self.englishCommands)[fold(plain)] ?? key(in: plain) { return step }
    if Self.isStop(words(command)) { return .stop }
    if let label = remainder(of: command, after: Self.clickVerbs) {
      return .click(target(in: label))
    }
    if let label = remainder(of: command, after: Self.chooseVerbs) {
      return .choose(target(in: label))
    }
    if let name = remainder(of: plain, after: Self.openVerbs) { return (Language.isEnglish ? englishApp(toOpenIn: plain) : apps.closest(to: withoutNoun(name))).map(Step.openApp) }
    if let direction = remainder(of: plain, after: Self.scrollVerbs) {
      return byLanguage(Self.directions, Self.englishDirections)[fold(dropping(Self.articles, from: direction))].map(Step.scroll)
    }
    if let direction = Language.isEnglish ? englishScroll(plain) : looseScroll(plain) { return .scroll(direction) }
    if let step = fieldOrder(command) { return step }
    // "E clica em Salvar", depois de uma pausa, continua a frase anterior.
    guard let rest = remainder(of: command, after: Self.links.words.sorted()), let step = parse(rest), step != .stop else { return nil }
    return step
  }

  func dictated(in utterance: String) -> String? {
    remainder(of: withoutOpening(utterance.trimmingCharacters(in: .whitespacesAndNewlines)), after: Self.typeVerbs).map { remainder(of: $0, after: Self.typingCourtesies) ?? $0 }
  }

  private func target(in label: String) -> String {
    Language.isEnglish ? dropping(Self.articles, from: dropping(Self.prepositions, from: label)) : dropping(Self.elementNouns, from: dropping(Self.prepositions + Self.articles, from: label))
  }

  func withoutArticle(_ text: String) -> String { dropping(Self.articles, from: text) }

  private func namedField(in text: String) -> Step? {
    guard let step = fieldOrder(byLanguage("coloca ", "put ") + text), case .fillField(_, _, true) = step else { return nil }
    return step
  }

  func namings(in heard: Heard) -> [Naming] {
    guard heard.pending == nil, !heard.readings.contains(where: \.hasNo), !heard.forbidsSomething, commands(in: heard).allSatisfy(Self.mayBeNamed) else { return [] }
    return heard.wholeReadings.map {
      let said = withoutTail(withoutCourtesy($0.text))
      return Naming(names: names(toOpenIn: said), order: said)
    }
  }

  private func names(toOpenIn text: String) -> [String] {
    guard let said = remainder(of: text, after: Self.openVerbs + Self.goVerbs) else { return [] }
    let name = dropping(Self.articles, from: said)
    return [said, name, Language.isEnglish ? withoutEnglishNoun(name) : dropping(Self.elementNouns, from: name)].filter { !words($0).allSatisfy(Self.pointers.contains) }
  }

  private static func mayBeNamed(_ step: Step) -> Bool {
    switch step {
    case .choose, .fillField, .key("cmd+s"): true
    default: false
    }
  }

  func goesBack(_ heard: Heard) -> Bool {
    heard.pending == nil && !heard.wholeReadings.isEmpty && heard.wholeReadings.allSatisfy { Self.waysBack.contains(fold(withoutTail(withoutCourtesy($0.text)))) }
  }

  func key(in command: String) -> Step? {
    if Language.isEnglish { return englishKey(in: command) }
    let said = words(command)
    guard let verb = said.first, Self.keyVerbs.contains(verb), let name = said.last, let key = Self.keys[name], said.dropFirst().dropLast().allSatisfy(Self.keyFillers.contains) else { return nil }
    return .key(key)
  }

  /// "Coloca Ana no nome", "preenche o nome com Ana", "troca a cidade para Natal". Só quando não há dúvida sobre o que é nome
  /// e o que é valor: número por extenso, email ditado e dois campos juntos são com o modelo.
  func fieldOrder(_ command: String, isSure: Bool = true) -> Step? {
    func order(field: String, text whole: String, replaces: Bool) -> Step? {
      let name = words(withoutTail(Language.isEnglish ? dropping(Self.articles, from: field) : field))
      guard (1...4).contains(name.count), Self.unclearInValue.isDisjoint(with: name), let value = isSure ? literal(whole, in: name) : withoutArticle(whole) else { return nil }
      let text = value.replacing(/(?i)(\d) (?:por cento|percent)\b/) { "\($0.output.1)%" }, said = words(text)
      guard !said.isEmpty else { return nil }
      if isSure { guard said.count <= 6, Self.unclearInValue.isDisjoint(with: said), !Self.isWrittenInManyWays(text) else { return nil } }
      return .fillField(name: name.joined(separator: " "), text: Self.capitalized(text.trimmingCharacters(in: edgePunctuation), in: name), replaces: replaces)
    }
    func named(_ field: String) -> String? { Language.isEnglish ? englishField(named: field) : remainder(of: field, after: Self.fieldNouns).map { dropping(Array(Self.articles) + ["de", "do", "da"], from: $0) } }
    func halves(_ text: String, at links: Worded, last: Bool) -> (String, String)? {
      let spoken = text.split(whereSeparator: \.isWhitespace)
      let places = spoken.indices.dropFirst().dropLast().filter { links.contains(plainWord(String(spoken[$0]))) }
      return (last ? places.last : places.first).map { (spoken[..<$0].joined(separator: " "), spoken[($0 + 1)...].joined(separator: " ")) }
    }
    if let rest = remainder(of: command, after: Self.putVerbs), let (text, field) = halves(rest, at: Self.placeLinks, last: true) {
      // "No campo nome" diz qual é o campo; "na lista" pode ser para juntar ao que já está lá.
      let name = named(field)
      return order(field: name ?? field, text: text, replaces: name != nil)
    }
    if let (field, text) = placeSaidFirst(in: command) {
      let name = named(field)
      return order(field: name ?? field, text: text, replaces: name != nil)
    }
    let filling = remainder(of: command, after: Self.fillVerbs).flatMap { halves($0, at: Self.fillLinks, last: false) }
    let changing = remainder(of: command, after: Self.changeVerbs).flatMap { halves($0, at: Self.changeLinks, last: false) }
    guard let (field, text) = filling ?? changing else { return nil }
    let name = dropping(Self.articles, from: field)
    return order(field: named(name) ?? name, text: text, replaces: true)
  }

  private func placeSaidFirst(in command: String) -> (field: String, text: String)? {
    guard let rest = remainder(of: command, after: Self.beforePlaces.words.sorted()) else { return nil }
    let spoken = rest.split(whereSeparator: \.isWhitespace)
    guard let verb = spoken.indices.dropFirst().prefix(Self.longestPlace).first(where: { Self.placingVerbs.contains(plainWord(String(spoken[$0]))) }),
          let text = remainder(of: spoken[verb...].joined(separator: " "), after: Self.putVerbs + Self.typeVerbs) else { return nil }
    return (dropping(byLanguage([["voce"]], [["you"]]), fromTheEndOf: spoken[..<verb].joined(separator: " ")), text)
  }

  /// O reconhecedor às vezes escreve "ana lima". Num campo de nome ou lugar, vai com maiúscula.
  static func capitalized(_ text: String, in field: [String]) -> String {
    guard text == text.lowercased(), !properFields.isDisjoint(with: field), codeFields.isDisjoint(with: field) else { return text }
    return text.split(separator: " ").map { smallWords.contains(String($0)) ? String($0) : $0.prefix(1).uppercased() + $0.dropFirst() }.joined(separator: " ")
  }

  /// "Desce um pouco a página", "sobe mais um pouquinho": o verbo já diz o lado, se o resto não pedir outra coisa.
  private func looseScroll(_ command: String) -> ScrollDirection? {
    let said = words(command)
    guard let verb = said.first else { return nil }
    let rest = said.dropFirst()
    if Self.downVerbs.contains(verb), rest.allSatisfy((Self.scrollFillers.words.union(["baixo"])).contains) { return .down }
    if Self.upVerbs.contains(verb), rest.allSatisfy((Self.scrollFillers.words.union(["cima"])).contains) { return .up }
    guard Self.rollVerbs.contains(verb) else { return nil }
    let sides = rest.compactMap { Self.directions[$0] }
    guard sides.count < 2, rest.allSatisfy({ Self.scrollFillers.contains($0) || Self.directions[$0] != nil }) else { return nil }
    return sides.first ?? (rest.contains("mais") ? nil : .down)
  }

  func lacksASide(_ text: String) -> Bool {
    let said = words(withoutCourtesy(text))
    return said.first.map(Self.rollVerbs.contains) ?? false && said.allSatisfy { byLanguage(Self.directions, Self.englishDirections)[$0] == nil }
  }

  /// "Abre o Mail, clica em Escrever e desce": os passos, quando cada pedaço é um comando direto. Vazio se algum não for.
  func sequence(in text: String) -> [Step] {
    let pieces = pieces(in: text), direct = pieces.compactMap { command(in: $0.split(whereSeparator: \.isWhitespace)[...]) }
    if pieces.last.flatMap(chase(in:)) != nil { return [] }
    if pieces.count > 1, direct.count == pieces.count { return direct }
    let steps = steps(in: text.split(whereSeparator: \.isWhitespace)[...]) ?? []
    return steps.count > 1 ? steps : []
  }

  private func steps(in spokenWords: ArraySlice<Substring>) -> [Step]? {
    for index in spokenWords.indices.dropFirst() {
      let isLink = Self.links.contains(fold(String(spokenWords[index])).trimmingCharacters(in: edgePunctuation))
      guard isLink || spokenWords[index - 1].last == ",", let first = command(in: spokenWords[..<index]) else { continue }
      // O que se digita vai até o fim da frase, com os "e" que tiver.
      if case .type = first { break }
      let next = spokenWords[index...].drop { Self.links.contains(fold(String($0)).trimmingCharacters(in: edgePunctuation)) }
      if index - 1 > spokenWords.startIndex, let after = next.first, Self.pairs.contains([spokenWords[index - 1], after].map { plainWord(String($0)) }) { continue }
      if let text = freeText(in: spokenWords[..<index].joined(separator: " ")), !isAClearOrder(next, after: text) { continue }
      if let others = steps(in: next) { return [first] + others }
    }
    return command(in: spokenWords).map { [$0] }
  }

  private func command(in spokenWords: ArraySlice<Substring>) -> Step? {
    guard let step = parse(spokenWords.joined(separator: " ").trimmingCharacters(in: edgePunctuation)), step != .stop else { return nil }
    return step
  }

  /// A frase para no meio, como "abre o" ou "manda um email para": a pessoa está pensando no resto.
  func isUnfinished(_ text: String) -> Bool {
    let said = words(text)
    if Language.isEnglish, endsInAParticle(said) { return false }
    return said.last.map(Self.danglingWords.contains) ?? false || (Self.typeVerbs + Self.clickVerbs + Self.openVerbs + Self.chooseVerbs + Self.putVerbs + Self.fillVerbs + Self.changeVerbs).contains(said.joined(separator: " "))
  }

  /// O app que a frase manda abrir antes de fazer o resto, como em "abre as Notas e escreve…".
  public func appToOpenFirst(in text: String) -> String? { opening(in: text)?.app }

  /// O app e o que vem depois dele. O "e" muitas vezes se perde na fala: "abre as notas procura o recibo".
  func opening(in text: String) -> (app: String, rest: String)? {
    if Language.isEnglish { return englishOpening(in: text) }
    guard let rest = remainder(of: text, after: Self.openVerbs) else { return nil }
    let spokenWords = withoutNoun(rest).split(whereSeparator: \.isWhitespace)
    let plain = spokenWords.map { plainWord(String($0)) }, end = plain.firstIndex(where: Self.nextRequestWords.contains)
    guard let end, end > 0, !waitsForSomething(plain) else { return nil }
    return apps.closest(to: spokenWords[..<end].joined(separator: " ").trimmingCharacters(in: edgePunctuation))
      .map { ($0, spokenWords[end...].joined(separator: " ")) }
  }

  private func withoutNoun(_ name: String) -> String {
    dropping(Self.appNouns, from: dropping(Self.articles, from: name))
  }

  static let typeVerbs = Phrases(["digita", "digite", "digitar"], english: ["type out", "type"])
  private static let typingCourtesies = Phrases(["ai", "pra mim", "para mim", "por favor"], english: ["please", "for me"])
  /// "Três, clica em" soa "três explica em".
  static let clickVerbs = Phrases([
    "clica", "clique", "clicar", "aperta", "aperte", "apertar", "explica em", "explica e", "explica ai", "explica no", "explica na",
  ], english: ["click on", "click", "tap on", "tap", "press on", "press", "hit", "push"])
  /// "Escolhi" e "escolho" são como o reconhecedor costuma ouvir "escolhe".
  static let chooseVerbs = Phrases([
    "escolhe", "escolha", "escolher", "escolhi", "escolho", "seleciona", "selecione", "selecionar", "marca", "marque", "marcar",
  ], english: ["select", "choose", "pick", "tick"])
  static let putVerbs = Phrases(["coloca ai", "coloca", "coloque", "bota ai", "bota", "bote", "poe ai", "poe", "ponha", "escreve", "escreva"], english: ["put", "enter", "write", "type in", "type"])
  static let fillVerbs = Phrases(["preenche", "preencha", "preencher", "preenchi"], english: ["fill in", "fill out", "fill"])
  static let changeVerbs = Phrases(["troca", "troque", "trocar", "muda", "mude", "mudar"], english: ["change", "set", "replace", "update", "switch"])
  /// "Canto" e "tanto" são como ele costuma ouvir "campo".
  static let fieldNouns = Phrases(["campo", "canto", "tanto"], english: ["field", "box"])
  static let beforePlaces = Worded(["no", "na", "em", "nesse", "nessa", "neste", "nesta"], english: ["in", "into", "on"])
  static let numberWords = Worded([
    "um", "uma", "dois", "duas", "tres", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "vinte", "trinta", "cem", "mil",
  ], english: [
    "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "twenty", "thirty", "hundred", "thousand",
  ])
  /// Com uma destas no meio, não dá para saber onde acaba o valor ou como ele se escreve.
  private static let unclearInValue = Worded(Set(Numerals.spelled.keys).union([
    "no", "na", "em", "com", "que", "e", "ou", "nao", "dizendo", "campo", "arroba", "ponto", "barra", "traco", "hifen", "underline", "mais", "menos",
    "isso", "isto", "aquilo", "ele", "ela", "mesmo", "mesma", "hoje", "amanha", "mim", "ai", "agora",
  ]), english: Set(Numerals.spelledInEnglish.keys).union([
    "in", "on", "into", "with", "to", "that", "and", "or", "not", "don", "saying", "field", "at", "dot", "slash", "dash", "hyphen", "underscore", "plus", "minus",
    "this", "it", "he", "she", "they", "same", "today", "tomorrow", "me", "there", "now",
  ]))
  static let placeLinks = Worded(["no", "na", "em"], english: ["in", "into", "on"]), fillLinks = Worded(["com"], english: ["with"])
  static let changeLinks = Worded(["para", "pra", "por"], english: ["to", "with"])
  private static func isWrittenInManyWays(_ number: String) -> Bool { (Language.isEnglish && number.contains(/(?i)\d (?:dollars?|cents?|hours?|o'clock|am|pm|a\.m|p\.m|of \p{L}+)\b|\d[ap]m\b/)) || number.contains(/(?i)\$|\d\)?[\s\/]+\d|\d (?:reais|real|centavos?|horas?|de \p{L}+)\b|\dh(?:\d\d)?\b/) }
  static let properFields = Worded(["nome", "sobrenome", "cidade", "bairro", "rua", "estado", "pais", "endereco"], english: ["name", "surname", "lastname", "city", "neighborhood", "street", "state", "country", "address"])
  private static let codeFields = Worded(["usuario", "arquivo", "pasta", "dominio", "login", "rede", "email", "mail", "computador", "servidor", "site", "url", "ip",
                                                 "barra", "busca", "buscar", "digitar", "pesquisa", "pesquisar", "procurar"], english: [
    "user", "username", "file", "folder", "domain", "login", "network", "email", "mail", "computer", "server", "site", "website", "url", "ip", "bar", "search",
    "find",
  ])
  private static let smallWords = Worded(["de", "da", "do", "das", "dos"], english: ["of", "the", "and", "de", "da", "van", "von"])
  /// "abri", "abriu" e "vola" são como o reconhecedor costuma ouvir "abre", "abre o" e "rola".
  static let openVerbs = Phrases(["abre", "abra", "abrir", "abri", "abriu", "vai para", "va para", "ir para", "muda para"], english: ["open up", "open", "launch", "go to", "switch to", "start", "bring up"])
  private static let goVerbs = Phrases(["entra em", "entra no", "entra na", "entre em", "entre no", "entre na", "vai no", "vai na", "vai pra", "va pra", "muda pra", "volta para", "volta pra", "volte para"], english: ["go into", "go back to", "enter", "get into", "move to"])
  private static let pointers = Worded([
    "o", "a", "os", "as", "primeiro", "primeira", "segundo", "segunda", "terceiro", "terceira", "ultimo", "ultima", "ele", "ela", "isso", "isto", "esse", "essa", "este", "esta", "aquele", "aquela", "outro", "outra",
  ], english: [
    "the", "a", "an", "first", "second", "third", "last", "it", "this", "that", "these", "those", "one", "other", "another", "them", "next", "previous",
  ])
  /// "Olhe para baixo" foi como ele ouviu "rola para baixo" numa voz de verdade, e "enrola", "e rola".
  private static let scrollVerbs = Phrases([
    "rola para", "rola pra", "role para", "role pra", "rolar para", "vola para", "enrola para", "enrola pra", "olha para", "olha pra", "olhe para", "olhe pra",
  ], english: ["scroll to the", "scroll towards the", "scroll toward the"])
  private static let downVerbs = Worded(["desce", "desca", "descer"], english: [])
  private static let upVerbs = Worded(["sobe", "suba", "subir"], english: [])
  static let rollVerbs = Worded(["rola", "role", "rolar"], english: ["scroll"])
  static let scrollFillers = Worded(["um", "pouco", "pouquinho", "mais", "a", "pagina", "tela", "para", "pra", "ai"], english: [
    "a", "an", "little", "bit", "more", "the", "this", "page", "screen", "some", "just", "for", "me", "further", "back",
  ])
  private static let directions: [String: ScrollDirection] = ["baixo": .down, "cima": .up, "direita": .right, "esquerda": .left]
  /// "e" e "ai" são como o reconhecedor costuma ouvir "em" antes de vogal.
  private static let prepositions = Phrases(["em", "no", "na", "nos", "nas", "e", "ai"], english: ["on", "at", "in"])
  static let articles = Phrases(["o", "a", "os", "as", "um", "uma"], english: ["the", "a", "an"])
  static let elementNouns = Phrases(["botao", "link", "aba", "opcao", "menu"], english: ["button", "link", "tab", "option", "menu"])
  static let appNouns = Phrases(["app", "aplicativo", "programa"], english: ["app", "application", "program"])
  /// O que costuma vir logo depois do nome do app. O "e" muitas vezes se perde na fala.
  static let nextRequestWords = Worded([
    "e", "depois", "ai", "entao", "procura", "procure", "pesquisa", "pesquise", "busca", "busque", "escreve", "escreva",
    "cria", "crie", "manda", "mande", "coloca", "coloque", "responde", "responda",
  ], english: ["and", "then", "search", "find", "look", "write", "create", "make", "send", "put", "reply", "type", "click"])

  private static let links = Worded(["e", "depois", "ai", "entao"], english: ["and", "then"])
  static let danglingWords = Worded([
    "o", "a", "os", "as", "um", "uma", "em", "no", "na", "nos", "nas", "de", "do", "da", "dos", "das", "para", "pra", "pro", "com", "por",
    "e", "ou", "que", "dizendo", "meu", "minha", "esse", "essa", "este", "esta",
  ], english: [
    "the", "a", "an", "in", "on", "into", "onto", "to", "of", "for", "with", "from", "by", "at", "and", "or", "that", "saying", "my", "your", "his", "her",
    "their", "our", "then",
  ])

  private static let fixedCommands: [String: Step] = clearing.merging([
    "para": .stop, "pare": .stop, "parar": .stop, "cancela": .stop, "cancelar": .stop,
    "para tudo": .stop, "pare tudo": .stop, "parar tudo": .stop, "cancela tudo": .stop, "cancele tudo": .stop, "para com isso": .stop,
    "parar com isso": .stop, "pare com isso": .stop,
    "salva": .key("cmd+s"), "salve": .key("cmd+s"), "salvar": .key("cmd+s"),
    "desfaz": .key("cmd+z"), "desfaca": .key("cmd+z"), "desfazer": .key("cmd+z"),
    "copia": .key("cmd+c"), "copie": .key("cmd+c"), "copiar": .key("cmd+c"), "recorta": .key("cmd+x"), "cola": .key("cmd+v"), "cole": .key("cmd+v"),
    "seleciona tudo": .key("cmd+a"), "selecione tudo": .key("cmd+a"), "nova aba": .key("cmd+t"), "abre uma nova aba": .key("cmd+t"),
    "fecha a aba": .key("cmd+w"), "fecha essa aba": .key("cmd+w"),
    "salva isso": .key("cmd+s"), "desfaz isso": .key("cmd+z"), "nova guia": .key("cmd+t"), "abre uma aba nova": .key("cmd+t"), "abre nova aba": .key("cmd+t"),
    "abre uma nova guia": .key("cmd+t"), "abre uma guia nova": .key("cmd+t"), "fecha a guia": .key("cmd+w"), "fecha essa guia": .key("cmd+w"),
    "proxima aba": .key("ctrl+tab"), "vai para a proxima aba": .key("ctrl+tab"), "proxima guia": .key("ctrl+tab"), "vai para a proxima guia": .key("ctrl+tab"),
    "aba anterior": .key("ctrl+shift+tab"), "volta para a aba anterior": .key("ctrl+shift+tab"), "guia anterior": .key("ctrl+shift+tab"), "volta para a guia anterior": .key("ctrl+shift+tab"),
    "para de olhar": .stopWatching, "pare de olhar": .stopWatching, "parar de olhar": .stopWatching,
    "para de vigiar": .stopWatching, "pare de vigiar": .stopWatching, "parar de vigiar": .stopWatching,
  ]) { first, _ in first }

  private static func isStop(_ said: [String]) -> Bool {
    let orders = said.filter { !stopFillers.contains($0) }
    return !orders.isEmpty && (orders.allSatisfy(stopVerbs.union(cancelVerbs).contains) || orders.contains(where: stopVerbs.contains) && orders.allSatisfy(stopVerbs.union(stopObjects).contains))
  }

  private static let stopVerbs = Worded(["para", "pare", "parar", "chega"], english: ["stop"])
  private static let stopObjects = Worded(["isso", "com"], english: ["it", "that", "this", "doing"])
  private static let cancelVerbs = Worded(["cancela", "cancele", "cancelar"], english: ["cancel"])
  private static let stopFillers = Worded(["nao", "opa", "ei", "ai", "ja", "agora", "tudo", "por", "favor", "ta", "ok", "bom", "pode"], english: [
    "no", "oh", "hey", "now", "please", "ok", "okay", "just", "right", "everything", "all", "wait", "you", "can", "whoa",
  ])
  static let keyVerbs = Worded(["aperta", "aperte", "apertar", "da", "pressiona", "pressione"], english: ["press", "hit", "push"])
  static let keyFillers = Worded(["o", "a", "um", "tecla"], english: ["the", "a", "key"])
  static let keys = ["enter": "return", "esc": "esc", "escape": "esc", "tab": "tab", "espaco": "space"]
  private static let waysBack = Worded([
    "volta", "volte", "voltar", "volta uma pagina", "volta uma tela", "volta para a pagina anterior", "volta pra pagina anterior", "volta para a tela anterior", "volta pra tela anterior", "pagina anterior", "tela anterior",
  ], english: [
    "back", "go back", "go back a page", "go back one page", "go back a screen", "go back one screen", "go back to the previous page", "go back to the last page",
    "go to the previous page", "go back to the previous screen", "previous page", "previous screen",
  ])

  /// Tirar da tela o que o Rasante desenhou.
  private static let clearing: [String: Step] = {
    let verbs = ["limpa", "limpe", "limpar", "apaga", "apague", "apagar", "tira", "tire", "tirar"]
    let drawings = ["os desenhos", "o desenho", "as marcas", "a marca", "as marcacoes", "a marcacao", "os rabiscos", "as setas", "a seta", "as anotacoes"]
    let all = verbs.flatMap { verb in drawings.map { "\(verb) \($0)" } } + ["limpa a tela", "limpe a tela", "limpar a tela"]
    return Dictionary(uniqueKeysWithValues: all.map { ($0, .clear) })
  }()
}

let edgePunctuation = CharacterSet(charactersIn: ".,;:!?… ")

private let openingCourtesies = Phrases(["por favor", "agora", "pode", "me"], english: [
  "please", "now", "okay", "ok", "alright", "so", "just", "can you", "could you", "would you", "will you", "you can", "go ahead and", "let's", "let’s",
  "i want you to", "i want to", "i need you to", "i need to", "i'd like you to", "i'd like to", "i’d like to", "i would like you to", "i would like to",
])
private let middleCourtesies = [["ai"], ["ali"], ["la"], ["aqui"], ["pra", "mim"], ["para", "mim"], ["por", "favor"], ["de", "novo"]], englishMiddleCourtesies = [["please"]]
private let closingCourtesies = [["por", "favor"], ["pra", "mim"], ["para", "mim"], ["ai"], ["agora"], ["tambem"], ["de", "novo"]]
private let englishClosingCourtesies = [["please"], ["for", "me"], ["right", "now"], ["now"], ["there"], ["too"], ["again"], ["thanks"], ["thank", "you"]]

private let explaining: Set = ["explica", "explique", "explicar"]

func withoutOpening(_ text: String) -> String {
  guard let rest = remainder(of: text, after: openingCourtesies) else { return text }
  let said = words(text)
  return !Language.isEnglish && said.first == "me" && said.dropFirst().first.map(explaining.contains) ?? false ? text : withoutOpening(rest)
}

func waitsForSomething(_ said: [String]) -> Bool {
  if Language.isEnglish { return said.contains(where: laterWords.contains) }
  return said.indices.contains { place in
    guard said[place] == "depois" else { return false }
    return place + 1 < said.count ? afterWhat.contains(said[place + 1]) : place > 0 && said[place - 1] != "e"
  }
}

private let laterWords: Set = ["after", "before", "once", "when", "until", "unless", "if"]
private let afterWhat: Set = ["de", "que", "do", "da", "dos", "das"]

private func withoutCourtesy(_ text: String) -> String {
  var spoken = withoutOpening(text.trimmingCharacters(in: edgePunctuation)).split(whereSeparator: \.isWhitespace)
  if spoken.first.map({ plainWord(String($0)) }) != "explica" {
    while let phrase = byLanguage(middleCourtesies, englishMiddleCourtesies).first(where: { spoken.count > $0.count + 1 && spoken[1...$0.count].map { plainWord(String($0)) } == $0 }) { spoken.removeSubrange(1...phrase.count) }
  }
  return dropping(byLanguage([["por", "favor"]], [["please"]]), fromTheEndOf: spoken.joined(separator: " "))
}

func withoutTail(_ text: String) -> String { dropping(byLanguage(closingCourtesies, englishClosingCourtesies), fromTheEndOf: text) }

func labels(saidAs name: String) -> [String] {
  Language.isEnglish ? [name, withoutTail(name)].flatMap { [$0, withoutEnglishNoun($0)] } : [name, withoutTail(name)]
}

func dropping(_ phrases: [[String]], fromTheEndOf text: String) -> String {
  var spoken = text.trimmingCharacters(in: edgePunctuation).split(whereSeparator: \.isWhitespace)
  while let phrase = phrases.first(where: { spoken.count > $0.count && spoken.suffix($0.count).map { plainWord(String($0)) } == $0 }) { spoken.removeLast(phrase.count) }
  return spoken.joined(separator: " ").trimmingCharacters(in: edgePunctuation)
}

/// O que vem depois de uma das frases, como foi dito. nil quando nenhuma abre o texto ou não sobra nada.
func remainder(of text: String, after phrases: some Sequence<String>) -> String? {
  let spokenWords = text.split(whereSeparator: \.isWhitespace)
  for phrase in phrases {
    let phraseWords = phrase.split(separator: " ").map(String.init)
    guard spokenWords.count > phraseWords.count else { continue }
    let opening = spokenWords.prefix(phraseWords.count).map { fold(String($0)).trimmingCharacters(in: edgePunctuation) }
    if opening == phraseWords { return String(text[spokenWords[phraseWords.count].startIndex...]) }
  }
  return nil
}

/// Tira a palavra de ligação do começo, a não ser que ela seja o texto inteiro ("clica no menu").
func dropping(_ fillers: some Sequence<String>, from text: String) -> String {
  remainder(of: text, after: fillers) ?? text
}
