extension BrainRequest {
  private static let things: Set = ["button", "link", "item", "menu", "text"]
  private static let controls: Set = ["field", "radio", "checkbox", "toggle", "slider"]
  private static let longestName = 5
  static let dictated = Worded(["dizendo", "escrito", "falando", "perguntando"], english: ["saying", "asking", "telling", "reading"])
  private static let seekers = Worded(["acha", "ache", "encontra", "encontre", "busca", "busque", "procura", "procure", "pesquisa", "pesquise", "explica", "explique"], english: ["find", "search", "look", "explain", "locate"])
  private static let searches = Worded(["onde", "cade", "clico", "clicar"], english: ["where"])
  private static let whoever = Worded(["os", "as", "aqueles", "aquelas", "todos", "todas"], english: ["those", "everyone", "anyone", "people", "ones", "all", "whoever"])
  static let openings = Worded(["agora", "ai", "depois", "e", "entao", "favor", "me", "pode", "por", "so"], english: ["now", "then", "and", "please", "just", "also", "so", "ok", "okay", "me", "first", "next"])
  static let orders = ReflexParser.requestVerbs.union(ReflexParser.nounLikeVerbs).union(askingWords).union(Worded([
    "acha", "ache", "acrescenta", "acrescente", "adiciona", "adicione", "agenda", "agende", "altera", "altere", "anota", "anote", "aprova", "aprove", "arquiva", "arquive", "arrasta", "arraste",
    "ativa", "ative", "atualiza", "atualize", "avisa", "avise", "baixa", "baixe", "cadastra", "cadastre", "cancela", "cancele", "compartilha", "compartilhe", "compra", "compre",
    "confirma", "confirme", "corrige", "corrija", "deixa", "deixe", "desativa", "desative", "duplica", "duplique", "edita", "edite", "encaminha", "encaminhe", "encontra", "encontre",
    "faz", "faca", "imprime", "imprima", "inclui", "inclua", "insere", "insira", "junta", "junte", "limpa", "limpe", "monta", "monte", "move", "mova", "organiza", "organize",
    "paga", "pague", "passa", "passe", "prepara", "prepare", "publica", "publique", "recusa", "recuse", "registra", "registre", "remove", "remova", "renomeia", "renomeie",
    "repete", "repita", "separa", "separe", "substitui", "substitua", "transfere", "transfira",
  ], english: [
    "accept", "adjust", "alter", "approve", "archive", "arrange", "attach", "bookmark", "book", "buy", "cancel", "clean", "clear", "complete", "confirm", "correct", "deactivate", "disable", "do", "download",
    "duplicate", "edit", "enable", "finish", "fix", "forward", "include", "insert", "install", "join", "log", "merge", "note", "notify", "order", "organize", "pass", "pay", "post", "prepare", "publish", "purchase",
    "refuse", "register", "reject", "rename", "repeat", "schedule", "separate", "sign", "sort", "subscribe", "transfer", "turn", "unsubscribe", "upload", "warn",
  ]))
  private static let showing = Worded([
    "acessa", "acesse", "ajusta", "ajuste", "aponta", "aponte", "chama", "chame", "circula", "circule", "desenha", "desenhe", "ensina", "ensine", "exporta", "exporte", "filtra", "filtre", "importa", "importe",
    "leva", "leve", "mostra", "mostre", "ordena", "ordene", "pega", "pegue", "risca", "risque", "sublinha", "sublinhe", "traz", "traga",
  ], english: [
    "access", "adjust", "point", "call", "circle", "draw", "teach", "export", "filter", "import", "take", "show", "sort", "get", "grab", "underline", "bring",
    "highlight",
  ])
  static let courtesies = Worded(["agora", "ai", "depois", "e", "entao", "eu", "favor", "por", "que", "sera", "so", "voce"], english: ["now", "then", "and", "please", "just", "also", "so", "ok", "okay", "well", "hey", "first", "next"])
  private static let makers = Worded(["faz", "faca"], english: ["do", "make"]), findings = Worded(["calculo", "comparacao", "conta", "contas", "media", "resumo", "soma"], english: ["math", "calculation", "comparison", "total", "average", "summary", "sum", "list"])
  private static let tellers = Worded(["envia", "envie", "manda", "mande", "passa", "passe", "responde", "responda"], english: ["send", "pass", "reply", "answer"])
  private static let writers = Worded(["anota", "anote", "digita", "digite", "escreve", "escreva", "preenche", "preencha"], english: ["write", "note", "type", "fill", "jot", "enter"]), messengers = Worded(["avisa", "avise", "responde", "responda"], english: ["tell", "reply", "answer", "notify", "warn", "respond"])
  private static let speakers = Worded(["diga", "diz", "fala", "fale"], english: ["say", "tell"]), towards = Worded(["para", "pra", "pro"], english: ["to"]), several = Worded(["ambas", "ambos", "as", "elas", "eles", "os", "todas", "todos"], english: ["both", "them", "all", "everyone", "everybody", "each"])
  private static let openers = Worded([
    "abre", "abra", "abri", "aperta", "aperte", "clica", "clique", "desce", "desca", "entra", "entre", "escolhe", "escolha", "fecha", "feche", "rola", "role", "seleciona", "selecione",
    "sobe", "suba", "toca", "toque", "va", "vai", "volta", "volte",
  ], english: [
    "open", "press", "click", "tap", "go", "enter", "choose", "close", "scroll", "select", "hit", "back", "pick", "launch", "switch",
  ])
  private static let rarer = Worded([
    "aceita", "aceite", "agrupa", "agrupe", "alinha", "alinhe", "amplia", "amplie", "anexa", "anexe", "arruma", "arrume", "calcula", "calcule", "comeca", "comece", "conserta", "conserte", "continua",
    "continue", "corta", "corte", "curta", "curte", "destaca", "destaque", "divida", "divide", "esconda", "esconde", "favorita", "favorite", "finaliza", "finalize", "formata", "formate", "grava", "grave",
    "guarda", "guarde", "inverta", "inverte", "joga", "jogue", "maximiza", "maximize", "minimiza", "minimize", "pausa", "pause", "pula", "pule", "puxa", "puxe", "recarrega", "recarregue", "recorta",
    "recorte", "recupera", "recupere", "reduz", "reduza", "refaca", "refaz", "sai", "saia", "silencia", "silencie", "traduz", "traduza",
  ], english: [
    "accept", "group", "align", "expand", "attach", "fix", "calculate", "start", "continue", "cut", "like", "highlight", "split", "divide", "hide", "finish",
    "format", "record", "keep", "invert", "throw", "maximize", "minimize", "pause", "skip", "pull", "reload", "refresh", "crop", "recover", "reduce", "redo",
    "leave", "mute", "translate", "sign", "log", "print", "merge", "restore",
  ])
  private static let changers = orders.subtracting(openers).subtracting(askingWords).subtracting(seekers)
  static let plainWords = places.union(orders).union(ReflexParser.numberWords).union(Worded([
    "agora", "ainda", "ali", "aqui", "aquela", "aquele", "ate", "baixo", "cada", "cima", "direita", "esquerda", "fim", "meio", "topo", "calma", "coisa", "com", "como", "das", "depois", "dizer", "dos", "ela", "elas", "ele", "eles", "entao",
    "espera", "essa", "essas", "esse", "esses", "esta", "este", "favor", "foi", "isso", "isto", "lista", "mais", "mas", "menos", "mesma", "mesmo", "meu", "minha", "muito",
    "nada", "nao", "nas", "nos", "pagina", "para", "por", "pra", "preciso", "pro", "que", "queria", "quero", "quis", "sao", "sem", "ser", "seu", "sua", "tambem", "tela", "tem",
    "toda", "todas", "todo", "todos", "tudo", "umas", "uns",
  ], english: [
    "about", "again", "all", "also", "any", "bottom", "but", "can", "could", "down", "each", "end", "every", "everything", "for", "from", "have", "her", "here", "him", "his", "how", "just", "left", "less", "like",
    "list", "middle", "more", "much", "need", "not", "nothing", "now", "off", "one", "ones", "only", "out", "over", "page", "please", "right", "same", "screen", "some", "still", "than", "that", "the", "their",
    "them", "then", "there", "these", "they", "thing", "things", "this", "those", "too", "top", "until", "very", "want", "was", "were", "what", "when", "where", "which", "who", "will", "with", "without", "would", "you", "your",
  ]))

  private static let last = Worded(["ultimo", "ultima", "ultimos", "ultimas", "penultimo", "penultima"], english: ["last", "penultimate", "latest"]), first = Worded(["primeiro", "primeira", "primeiros", "primeiras"], english: ["first"])
  private static let wholes = Worded([
    "maior", "maiores", "menor", "menores", "melhor", "melhores", "pior", "piores", "quantos", "quantas", "quais", "todos", "todas", "algum", "alguma", "alguns", "algumas", "nenhum", "nenhuma",
  ], english: [
    "biggest", "largest", "bigger", "larger", "smallest", "smaller", "best", "better", "worst", "worse", "highest", "lowest", "most", "least", "many", "all",
    "every", "each", "any", "some", "none", "no", "cheapest", "oldest", "newest", "longest", "shortest", "total",
  ])
  private static let exists = Worded(["existe", "existem", "ha", "tem"], english: ["there"]), statingForms: Set = ["any", "are", "is"], comparisons = Worded(["mais", "menos"], english: ["more", "less", "fewer"]), whichOnes = Worded(["qual", "quem"], english: ["which", "who"])
  private static let amounts = ReflexParser.numberWords.union(Worded([
    "abaixo", "acima", "alguem", "baixo", "cedo", "cima", "coisa", "coisas", "da", "de", "detalhe", "detalhes", "devagar", "do", "e", "em", "embaixo", "informacao", "informacoes", "isso", "nada", "ninguem",
    "ou", "para", "perto", "pouco", "pra", "que", "rapido", "tarde", "um", "uma", "umas", "uns", "vez", "vezes",
  ], english: [
    "a", "about", "above", "anyone", "anything", "below", "bit", "detail", "details", "down", "early", "for", "in", "info", "information", "it", "late", "little", "near", "nothing", "of", "one", "or", "quickly",
    "slowly", "some", "than", "that", "thing", "things", "time", "times", "to", "up",
  ]))

  var isAboutTheWholeList: Bool {
    let goesOn = snapshot.goesOn, spoken = [left ?? utterance] + later
    guard goesOn.contains(.down) || goesOn.contains(.up), screens == 0, history.isEmpty || left != nil, pending == nil, watching == nil, photos.isEmpty else { return false }
    let said = Self.asked(in: spoken)
    return Self.isAboutAll(spoken) || goesOn.contains(.down) && !Self.last.isDisjoint(with: said) || goesOn.contains(.up) && !Self.first.isDisjoint(with: said)
  }

  var isAboutAll: Bool { Self.isAboutAll([utterance] + later) }

  private static func isAboutAll(_ spoken: [String]) -> Bool {
    let said = asked(in: spoken)
    return !wholes.isDisjoint(with: said) || clauses(in: spoken).contains { $0.first.map(exists.contains) ?? false && (!Language.isEnglish || $0.dropFirst().first.map(statingForms.contains) ?? false) } || compares(said) || isAboutWhoever(said)
  }

  private static func compares(_ said: [String]) -> Bool {
    if Language.isEnglish { return !comparisons.isDisjoint(with: said) && (!whichOnes.isDisjoint(with: said) || said.contains("than")) }
    return said.indices.contains { place in
      guard comparisons.contains(said[place]) else { return false }
      return place + 1 == said.count ? !whichOnes.isDisjoint(with: said) : !amounts.contains(said[place + 1])
    }
  }

  var isAboutWhoever: Bool { Self.isAboutWhoever(Self.asked(in: [utterance] + later)) }

  var isForEach: Bool {
    ([utterance] + later).contains { text in
      let said = words(text)
      return byLanguage(["cada", "aos", "pras", "pros"], ["each", "every", "everyone", "everybody"]).contains(where: said.contains) || zip(said, said.dropFirst()).contains { Self.towards.union(Self.messengers).contains($0) && Self.several.contains($1) }
    }
  }

  var asksForWords: Bool {
    later.isEmpty && Self.clauses(in: [utterance]).contains { clause in
      if Language.isEnglish { return Self.asksForEnglishWords(clause) }
      return clause.indices.contains { place in
        let verb = clause[place], previous = place == 0 ? "e" : clause[place - 1], rest = clause[(place + 1)...], isDictated = !Self.dictated.isDisjoint(with: rest)
        guard Self.openings.contains(previous), let next = rest.first else { return false }
        if Self.writers.contains(verb) { return isDictated || !["um", "uma", "uns", "umas"].contains(next) }
        guard previous != "me" else { return false }
        return isDictated && Self.tellers.contains(verb) || (isDictated || rest.contains("que")) && Self.messengers.contains(verb)
          || Self.speakers.contains(verb) && !Self.towards.isDisjoint(with: rest.prefix { $0 != "que" }) && rest.contains("que")
      }
    }
  }

  var asksForAChange: Bool {
    Self.clauses(in: [utterance] + later).contains { clause in
      clause.indices.contains { place in
        let previous = place == 0 ? nil : clause[place - 1]
        guard Self.changers.contains(clause[place]), previous.map(Self.openings.contains) ?? true else { return false }
        let isForThePerson = byLanguage(previous == "me", clause.dropFirst(place + 1).first == "me")
        return !(isForThePerson && Self.tellers.contains(clause[place]) || Self.makers.contains(clause[place]) && clause[(place + 1)...].prefix(2).contains(where: Self.findings.contains))
      }
    }
  }

  static func startsWithAnOrder(_ clause: [String]) -> Bool {
    let said = Array(clause.drop(while: openings.contains))
    guard let first = said.first else { return false }
    let verb = said.indices.dropFirst().first { isOrder(said[$0]) && !determiners.contains(said[$0 - 1]) }
    return isOrder(first) || placing.contains(first) && verb.map { subjectWords.isDisjoint(with: said[..<$0]) } ?? false
  }

  private static let placing = Worded(["aqui", "ali", "em", "la", "na", "nas", "no", "nos"], english: ["here", "there", "in", "on", "inside", "under"])
  static func isOrder(_ word: String) -> Bool { orders.contains(word) || showing.contains(word) }
  static func isAnOrder(_ word: String) -> Bool { isOrder(word) || openers.contains(word) || rarer.contains(word) }

  static func clauses(in spoken: [String]) -> [[String]] {
    spoken.flatMap { $0.replacing(Language.isEnglish ? /,?\s*\bplease\b,?/.ignoresCase() : /,?\s*por favor\b,?/.ignoresCase(), with: " ").split { ",.;:!?".contains($0) } }.map { plain(words(String($0))) }
  }

  private static func orders(in clause: [String]) -> [String] {
    clause.indices.filter { orders.contains(clause[$0]) && ($0 == 0 || openings.contains(clause[$0 - 1])) }.map { clause[$0] }
  }

  private static func plain(_ clause: [String]) -> [String] { order(in: clause).map { [$0.verb] + $0.rest } ?? clause }

  static func order(in clause: [String]) -> (verb: String, rest: [String])? {
    if Language.isEnglish { return englishOrder(in: clause) }
    let start = clause.drop(while: courtesies.contains), said = start.joined(separator: " ")
    guard let wish = said.prefixMatch(of: /(?:(?:pode|poderia|podia|consegue|conseguiria|quero|queria|gostaria|preciso|precisava)(?: que| de)?|(?:da|daria) (?:para|pra)|(?:tem|teria) como)(?: voce)?(?: me)?(?: ja| ir)? (\w+)/) else { return nil }
    let verb = String(wish.output.1), ending = ["sse", "ndo", "r"].first(where: verb.hasSuffix) ?? "", stem = verb.dropLast(ending.count)
    let stems = verb == "por" ? ["poe"] : ending.isEmpty ? [verb] : [String(stem), String(stem.dropLast()), stem.dropLast() + "e"]
    return stems.first(where: orders.contains).map { ($0, Array(start.dropFirst(wish.output.0.split(separator: " ").count))) }
  }

  private static func asked(in spoken: [String]) -> [String] { spoken.flatMap { clauses(in: [$0]).flatMap(\.self).prefix { !dictated.contains($0) } } }

  private static func isAboutWhoever(_ said: [String]) -> Bool {
    said.contains(byLanguage("quem", "whoever")) || zip(said, said.dropFirst()).contains { whoever.contains($0) && relatives.contains($1) }
  }

  private static let relatives = Worded(["que"], english: ["that", "who", "whose", "with", "without"])

  var isBeyondTheScreen: Bool {
    guard screens == 0, history.isEmpty || left != nil, pending == nil, watching == nil, photos.isEmpty, !isAboutShowing else { return false }
    let spoken = [left ?? utterance] + later, said = Self.asked(in: spoken), verbs = withoutNouns(said)
    let clauses = Self.clauses(in: spoken), isOrder = clauses.contains { $0.drop(while: Self.openings.contains).first.map(Self.orders.contains) ?? false }
    let isMoreThanOpening = clauses.flatMap(Self.orders(in:)).contains { !Self.openers.contains($0) }
    guard isOrder && isMoreThanOpening || leansOnTheLast, Self.searches.isDisjoint(with: said) else { return false }

    let content = Set(said.filter { $0.count > 2 && !Self.plainWords.contains($0) })
    let items = snapshot.elements.map { (role: $0.role, isEnabled: $0.isEnabled, words: words($0.label)) }
    func isSaid(_ item: [String]) -> Bool { item.contains { word in word.count > 2 && content.contains { isSameWord($0, word) } } }
    func isAct(_ item: [String]) -> Bool {
      guard let first = item.first, Language.isEnglish ? Self.isAnOrder(first) : first.count > 3 && ["ar", "er", "ir"].contains(first.suffix(2)) else { return false }
      return !content.contains { isSameWord($0, first) }
    }
    guard !items.contains(where: { Self.controls.contains($0.role) && isSaid($0.words) }) else { return false }
    let isNamed = items.contains { Self.things.contains($0.role) && $0.isEnabled && $0.words.count <= Self.longestName && !isAct($0.words) && isSaid($0.words) }
    if leansOnTheLast { return isNamed }
    guard left != nil || isNamed || Self.isAboutWhoever(said) || verbs.prefix(2).contains(where: askingWords.contains) || !Self.places.isDisjoint(with: said) else { return false }
    return content.contains { word in !items.contains { $0.words.contains { isSameWord($0, word) } } }
  }
}
