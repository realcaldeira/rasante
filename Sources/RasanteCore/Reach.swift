extension BrainRequest {
  private static let things: Set = ["button", "link", "item", "menu", "text"]
  private static let controls: Set = ["field", "radio", "checkbox", "toggle", "slider"]
  private static let longestName = 5
  private static let dictated: Set = ["dizendo", "escrito", "falando", "perguntando"]
  private static let seekers: Set = ["acha", "ache", "encontra", "encontre", "busca", "busque", "procura", "procure", "pesquisa", "pesquise", "explica", "explique"]
  private static let searches: Set = ["onde", "cade", "clico", "clicar"]
  private static let whoever: Set = ["os", "as", "aqueles", "aquelas", "todos", "todas"]
  static let openings: Set = ["agora", "ai", "depois", "e", "entao", "favor", "me", "pode", "por", "so"]
  static let orders = ReflexParser.requestVerbs.union(ReflexParser.nounLikeVerbs).union(askingWords).union([
    "acha", "ache", "acrescenta", "acrescente", "adiciona", "adicione", "agenda", "agende", "altera", "altere", "anota", "anote", "aprova", "aprove", "arquiva", "arquive", "arrasta", "arraste",
    "ativa", "ative", "atualiza", "atualize", "avisa", "avise", "baixa", "baixe", "cadastra", "cadastre", "cancela", "cancele", "compartilha", "compartilhe", "compra", "compre",
    "confirma", "confirme", "corrige", "corrija", "deixa", "deixe", "desativa", "desative", "duplica", "duplique", "edita", "edite", "encaminha", "encaminhe", "encontra", "encontre",
    "faz", "faca", "imprime", "imprima", "inclui", "inclua", "insere", "insira", "junta", "junte", "limpa", "limpe", "monta", "monte", "move", "mova", "organiza", "organize",
    "paga", "pague", "passa", "passe", "prepara", "prepare", "publica", "publique", "recusa", "recuse", "registra", "registre", "remove", "remova", "renomeia", "renomeie",
    "repete", "repita", "separa", "separe", "substitui", "substitua", "transfere", "transfira",
  ])
  private static let showing: Set = [
    "acessa", "acesse", "ajusta", "ajuste", "aponta", "aponte", "chama", "chame", "circula", "circule", "desenha", "desenhe", "ensina", "ensine", "exporta", "exporte", "filtra", "filtre", "importa", "importe",
    "leva", "leve", "mostra", "mostre", "ordena", "ordene", "pega", "pegue", "risca", "risque", "sublinha", "sublinhe", "traz", "traga",
  ]
  private static let courtesies: Set = ["agora", "ai", "depois", "e", "entao", "eu", "favor", "por", "que", "sera", "so", "voce"]
  private static let makers: Set = ["faz", "faca"], findings: Set = ["calculo", "comparacao", "conta", "contas", "media", "resumo", "soma"]
  private static let tellers: Set = ["envia", "envie", "manda", "mande", "passa", "passe", "responde", "responda"]
  private static let writers: Set = ["anota", "anote", "digita", "digite", "escreve", "escreva", "preenche", "preencha"], messengers: Set = ["avisa", "avise", "responde", "responda"]
  private static let speakers: Set = ["diga", "diz", "fala", "fale"], towards: Set = ["para", "pra", "pro"], several: Set = ["ambas", "ambos", "as", "elas", "eles", "os", "todas", "todos"]
  private static let openers: Set = [
    "abre", "abra", "abri", "aperta", "aperte", "clica", "clique", "desce", "desca", "entra", "entre", "escolhe", "escolha", "fecha", "feche", "rola", "role", "seleciona", "selecione",
    "sobe", "suba", "toca", "toque", "va", "vai", "volta", "volte",
  ]
  private static let rarer: Set = [
    "aceita", "aceite", "agrupa", "agrupe", "alinha", "alinhe", "amplia", "amplie", "anexa", "anexe", "arruma", "arrume", "calcula", "calcule", "comeca", "comece", "conserta", "conserte", "continua",
    "continue", "corta", "corte", "curta", "curte", "destaca", "destaque", "divida", "divide", "esconda", "esconde", "favorita", "favorite", "finaliza", "finalize", "formata", "formate", "grava", "grave",
    "guarda", "guarde", "inverta", "inverte", "joga", "jogue", "maximiza", "maximize", "minimiza", "minimize", "pausa", "pause", "pula", "pule", "puxa", "puxe", "recarrega", "recarregue", "recorta",
    "recorte", "recupera", "recupere", "reduz", "reduza", "refaca", "refaz", "sai", "saia", "silencia", "silencie", "traduz", "traduza",
  ]
  private static let changers = orders.subtracting(openers).subtracting(askingWords).subtracting(seekers)
  static let plainWords = places.union(orders).union(ReflexParser.numberWords).union([
    "agora", "ainda", "ali", "aqui", "aquela", "aquele", "ate", "baixo", "cada", "cima", "direita", "esquerda", "fim", "meio", "topo", "calma", "coisa", "com", "como", "das", "depois", "dizer", "dos", "ela", "elas", "ele", "eles", "entao",
    "espera", "essa", "essas", "esse", "esses", "esta", "este", "favor", "foi", "isso", "isto", "lista", "mais", "mas", "menos", "mesma", "mesmo", "meu", "minha", "muito",
    "nada", "nao", "nas", "nos", "pagina", "para", "por", "pra", "preciso", "pro", "que", "queria", "quero", "quis", "sao", "sem", "ser", "seu", "sua", "tambem", "tela", "tem",
    "toda", "todas", "todo", "todos", "tudo", "umas", "uns",
  ])

  private static let last: Set = ["ultimo", "ultima", "ultimos", "ultimas", "penultimo", "penultima"], first: Set = ["primeiro", "primeira", "primeiros", "primeiras"]
  private static let wholes: Set = [
    "maior", "maiores", "menor", "menores", "melhor", "melhores", "pior", "piores", "quantos", "quantas", "quais", "todos", "todas", "algum", "alguma", "alguns", "algumas", "nenhum", "nenhuma",
  ]
  private static let exists: Set = ["existe", "existem", "ha", "tem"], comparisons: Set = ["mais", "menos"], whichOnes: Set = ["qual", "quem"]
  private static let amounts: Set = ReflexParser.numberWords.union([
    "abaixo", "acima", "alguem", "baixo", "cedo", "cima", "coisa", "coisas", "da", "de", "detalhe", "detalhes", "devagar", "do", "e", "em", "embaixo", "informacao", "informacoes", "isso", "nada", "ninguem",
    "ou", "para", "perto", "pouco", "pra", "que", "rapido", "tarde", "um", "uma", "umas", "uns", "vez", "vezes",
  ])

  var isAboutTheWholeList: Bool {
    let goesOn = snapshot.goesOn, spoken = [left ?? utterance] + later
    guard goesOn.contains(.down) || goesOn.contains(.up), screens == 0, history.isEmpty || left != nil, pending == nil, watching == nil, photos.isEmpty else { return false }
    let said = Self.asked(in: spoken)
    return Self.isAboutAll(spoken) || goesOn.contains(.down) && !Self.last.isDisjoint(with: said) || goesOn.contains(.up) && !Self.first.isDisjoint(with: said)
  }

  var isAboutAll: Bool { Self.isAboutAll([utterance] + later) }

  private static func isAboutAll(_ spoken: [String]) -> Bool {
    let said = asked(in: spoken)
    return !wholes.isDisjoint(with: said) || clauses(in: spoken).contains { $0.first.map(exists.contains) ?? false } || compares(said) || isAboutWhoever(said)
  }

  private static func compares(_ said: [String]) -> Bool {
    said.indices.contains { place in
      guard comparisons.contains(said[place]) else { return false }
      return place + 1 == said.count ? !whichOnes.isDisjoint(with: said) : !amounts.contains(said[place + 1])
    }
  }

  var isAboutWhoever: Bool { Self.isAboutWhoever(Self.asked(in: [utterance] + later)) }

  var isForEach: Bool {
    ([utterance] + later).contains { text in
      let said = words(text)
      return ["cada", "aos", "pras", "pros"].contains(where: said.contains) || zip(said, said.dropFirst()).contains { Self.towards.union(Self.messengers).contains($0) && Self.several.contains($1) }
    }
  }

  var asksForWords: Bool {
    later.isEmpty && Self.clauses(in: [utterance]).contains { clause in
      clause.indices.contains { place in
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
        let previous = place == 0 ? "e" : clause[place - 1]
        guard Self.changers.contains(clause[place]), Self.openings.contains(previous) else { return false }
        return !(previous == "me" && Self.tellers.contains(clause[place]) || Self.makers.contains(clause[place]) && clause[(place + 1)...].prefix(2).contains(where: Self.findings.contains))
      }
    }
  }

  static func startsWithAnOrder(_ clause: [String]) -> Bool {
    let said = Array(clause.drop(while: openings.contains))
    guard let first = said.first else { return false }
    let verb = said.indices.dropFirst().first { isOrder(said[$0]) && !determiners.contains(said[$0 - 1]) }
    return isOrder(first) || placing.contains(first) && verb.map { subjectWords.isDisjoint(with: said[..<$0]) } ?? false
  }

  private static let placing: Set = ["aqui", "ali", "em", "la", "na", "nas", "no", "nos"]
  static func isOrder(_ word: String) -> Bool { orders.contains(word) || showing.contains(word) }
  static func isAnOrder(_ word: String) -> Bool { isOrder(word) || openers.contains(word) || rarer.contains(word) }

  static func clauses(in spoken: [String]) -> [[String]] {
    spoken.flatMap { $0.replacing(/,?\s*por favor\b,?/.ignoresCase(), with: " ").split { ",.;:!?".contains($0) } }.map { plain(words(String($0))) }
  }

  private static func orders(in clause: [String]) -> [String] {
    clause.indices.filter { orders.contains(clause[$0]) && ($0 == 0 || openings.contains(clause[$0 - 1])) }.map { clause[$0] }
  }

  private static func plain(_ clause: [String]) -> [String] { order(in: clause).map { [$0.verb] + $0.rest } ?? clause }

  static func order(in clause: [String]) -> (verb: String, rest: [String])? {
    let start = clause.drop(while: courtesies.contains), said = start.joined(separator: " ")
    guard let wish = said.prefixMatch(of: /(?:(?:pode|poderia|podia|consegue|conseguiria|quero|queria|gostaria|preciso|precisava)(?: que| de)?|(?:da|daria) (?:para|pra)|(?:tem|teria) como)(?: voce)?(?: me)?(?: ja| ir)? (\w+)/) else { return nil }
    let verb = String(wish.output.1), ending = ["sse", "ndo", "r"].first(where: verb.hasSuffix) ?? "", stem = verb.dropLast(ending.count)
    let stems = verb == "por" ? ["poe"] : ending.isEmpty ? [verb] : [String(stem), String(stem.dropLast()), stem.dropLast() + "e"]
    return stems.first(where: orders.contains).map { ($0, Array(start.dropFirst(wish.output.0.split(separator: " ").count))) }
  }

  private static func asked(in spoken: [String]) -> [String] { spoken.flatMap { clauses(in: [$0]).flatMap(\.self).prefix { !dictated.contains($0) } } }

  private static func isAboutWhoever(_ said: [String]) -> Bool {
    said.contains("quem") || zip(said, said.dropFirst()).contains { whoever.contains($0) && $1 == "que" }
  }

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
      guard let first = item.first, first.count > 3, ["ar", "er", "ir"].contains(first.suffix(2)) else { return false }
      return !content.contains { isSameWord($0, first) }
    }
    guard !items.contains(where: { Self.controls.contains($0.role) && isSaid($0.words) }) else { return false }
    let isNamed = items.contains { Self.things.contains($0.role) && $0.isEnabled && $0.words.count <= Self.longestName && !isAct($0.words) && isSaid($0.words) }
    if leansOnTheLast { return isNamed }
    guard left != nil || isNamed || Self.isAboutWhoever(said) || verbs.prefix(2).contains(where: askingWords.contains) || !Self.places.isDisjoint(with: said) else { return false }
    return content.contains { word in !items.contains { $0.words.contains { isSameWord($0, word) } } }
  }
}
