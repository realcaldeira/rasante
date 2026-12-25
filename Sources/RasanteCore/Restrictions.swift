struct Restrictions: Equatable, Sendable {
  private enum Ban: CaseIterable {
    case send, save, delete, buy

    var name: String {
      switch self {
      case .send: "enviar"
      case .save: "salvar"
      case .delete: "apagar"
      case .buy: "finalizar a compra"
      }
    }

    private static let english: [Ban: Set<String>] = [
      .send: [
        "send", "sending", "sends", "resend", "resending", "submit", "submitting", "publish", "publishing", "post", "posting", "share", "sharing", "forward", "forwarding", "email", "emailing",
        "mail", "mailing", "message", "messaging", "text", "texting", "reply", "replying", "tweet", "tweeting",
      ],
      .save: ["save", "saving", "saves"],
      .delete: ["delete", "deleting", "remove", "removing", "erase", "erasing", "discard", "discarding", "trash", "trashing", "clear", "clearing", "wipe", "wiping"],
      .buy: ["buy", "buying", "purchase", "purchasing", "pay", "paying", "checkout", "order", "ordering", "finalize", "finalizing", "finish", "finishing", "complete", "completing", "place", "placing"],
    ]

    var spoken: Set<String> {
      if Language.isEnglish { return Self.english[self] ?? [] }
      return switch self {
      case .send: [
        "envia", "envie", "enviar", "manda", "mande", "mandar", "publica", "publique", "publicar", "posta", "poste", "postar",
        "compartilha", "compartilhe", "compartilhar",
      ]
      case .save: ["salva", "salve", "salvar", "grava", "grave", "gravar"]
      case .delete: [
        "apaga", "apague", "apagar", "exclui", "exclua", "excluir", "deleta", "delete", "deletar", "remove", "remova", "remover",
        "descarta", "descarte", "descartar",
      ]
      case .buy: ["compra", "compre", "comprar", "paga", "pague", "pagar", "finaliza", "finalize", "finalizar"]
      }
    }

    var written: Set<String> {
      switch self {
      case .send: [
        "enviar", "reenviar", "mandar", "publicar", "postar", "compartilhar", "send", "resend", "submit", "publish", "post", "share",
      ]
      case .save: ["salvar", "gravar", "save"]
      case .delete: [
        "apagar", "excluir", "deletar", "remover", "descartar", "eliminar", "lixo", "lixeira", "delete", "remove", "discard", "erase", "trash",
      ]
      case .buy: ["comprar", "pagar", "finalizar", "buy", "pay", "purchase", "checkout", "order"]
      }
    }

    func covers(_ key: String, enterSends: Bool) -> Bool {
      guard let combo = KeyCombo(key) else { return false }
      return switch self {
      case .send: combo == KeyCombo("cmd+return") || combo == KeyCombo("cmd+shift+d") || enterSends && combo == KeyCombo("return")
      case .save: combo == KeyCombo("cmd+s") || combo == KeyCombo("cmd+shift+s")
      case .delete: combo.modifiers.contains(.command) && [KeyCombo("delete"), KeyCombo("forwarddelete")].contains { $0?.keyCode == combo.keyCode }
      case .buy: false
      }
    }
  }

  private struct Reading {
    var forbidden: Set<Ban> = [], asked: Set<Ban> = [], reconsidered: Set<Ban> = []
    var forbiddenLabels: Set<[String]> = [], askedLabels: Set<[String]> = [], correctedLabels: Set<[String]> = []
    var hasBan = false
  }

  typealias Word = (word: String, endsClause: Bool)

  private var bans: Set<Ban> = []
  private var labels: Set<[String]> = []
  private(set) var isEmpty = true

  private static let negations = Worded(["nao", "nem", "nunca", "jamais"], english: ["not", "never"])
  private static let connectors = Worded(["e", "mas", "porem", "so", "ainda", "entao", "ai", "favor", "ok"], english: [
    "and", "but", "just", "also", "so", "then", "please", "ok", "okay", "sure", "however", "still", "only", "careful", "remember", "yet",
  ])
  private static let helpers = Worded(["pode", "precisa", "deve", "quero", "vai", "e", "para", "pra", "me", "os", "as", "o", "a", "que", "voce", "eu"], english: [
    "you", "want", "need", "have", "should", "must", "to", "the", "a", "an", "me", "i", "we", "it", "that", "can", "could", "will", "would", "even", "ever",
    "actually", "just", "go", "and", "yet", "dare", "let", "try",
  ])
  private static let leadIns = Worded([
    "pode", "vai", "quero", "agora", "ja", "so", "depois", "entao", "ai", "tambem", "bom", "ok", "isso", "sim", "claro", "certo", "beleza", "por", "favor",
  ], english: [
    "you", "can", "could", "would", "please", "now", "just", "then", "also", "ok", "okay", "yes", "yeah", "sure", "right", "well", "so", "good", "great", "fine",
    "go", "ahead", "and", "i", "want", "need", "like", "d", "to", "let", "s", "do",
  ])
  private static let clicks = Worded(["clica", "clique", "clicar", "aperta", "aperte", "apertar", "pica", "quica"], english: ["click", "clicking", "press", "pressing", "tap", "tapping", "hit", "hitting", "push", "pushing"])
  private static let fillers = Worded(["em", "no", "na", "nos", "nas", "o", "a", "botao", "link", "ainda", "agora", "nada"], english: ["on", "in", "at", "the", "a", "an", "button", "link", "still", "now", "tab", "that", "this"])
  private static let links = Worded(["e", "mas", "porem", "depois", "entao", "so"], english: ["and", "but", "then", "so", "just"]), inside = Worded(["em", "no", "na", "nos", "nas"], english: ["on", "in"])
  private static let watching = Worded(["mostra", "mostre", "espera", "espere"], english: ["show", "wait"])
  private static let englishLeavings: Set = [
    ["until"], ["till"], ["while"], ["because"], ["since"], ["unless"], ["before"], ["after"], ["if"], ["when"], ["nor"], ["or"], ["but"], ["please"], ["yet"], ["anymore"], ["i", "want"], ["not"],
    ["and", "not"], ["ok"], ["okay"], ["alright"], ["for", "me"], ["right", "now"], ["at", "all"], ["any", "more"], ["no", "matter"], ["and", "in"], ["and", "on"], ["and", "nor"],
  ]
  private static let leavings: Set = [
    ["ate"], ["enquanto"], ["porque"], ["pois"], ["nem"], ["ou"], ["mas"], ["porem"], ["quero"], ["por", "favor"], ["ainda", "nao"], ["que", "eu"], ["sem", "eu"],
    ["nao"], ["e", "nao"], ["ta"], ["viu"], ["ok"], ["para", "mim"], ["pra", "mim"], ["de", "jeito"], ["e", "em"], ["e", "no"], ["e", "na"], ["e", "nos"], ["e", "nas"], ["e", "para"], ["e", "nem"],
  ]
  private static let turnsAround: Set = ["nao", "sem", "nunca", "don", "dont", "not", "without", "never"]
  private static let agreements = Worded(["sim", "pode", "claro", "quero", "isso", "ok", "certo", "beleza", "por", "favor", "ta", "bom", "com", "certeza", "confirmo", "ser"], english: [
    "yes", "yeah", "yep", "sure", "ok", "okay", "please", "go", "ahead", "do", "it", "of", "course", "right", "confirm", "confirmed", "fine", "good", "sounds",
    "you", "can", "now",
  ])

  init(said: [String]) {
    for text in said { listen(to: [text]) }
  }

  init(_ heard: Heard, later: [Heard] = []) {
    for turn in heard.pending?.turns ?? [] { listen(to: [turn.said], answering: turn.question) }
    listen(to: heard.sides, answering: heard.pending?.question)
    for heard in later { listen(to: heard.sides) }
  }

  private mutating func listen(to texts: [String], answering question: String? = nil) {
    let readings = texts.map(Self.reading), reconsidered = Set(readings.flatMap(\.reconsidered))
    if let question, texts.contains(where: { Self.agreements.isSuperset(of: words($0)) }), !texts.contains(where: { Language.isEnglish ? RasanteCore.Reading($0).hasEnglishNo : words($0).contains("nao") }) {
      let about = Set(words(question))
      bans = bans.filter { $0.spoken.isDisjoint(with: about) }
    }
    bans.subtract(readings.flatMap(\.asked))
    labels.subtract(readings.flatMap(\.askedLabels))
    bans.formUnion(Set(readings.flatMap(\.forbidden)).subtracting(reconsidered))
    labels.formUnion(Set(readings.flatMap(\.forbiddenLabels)).subtracting(readings.flatMap(\.correctedLabels)))
    if readings.contains(where: \.hasBan) { isEmpty = false }
  }

  private static func reading(_ text: String) -> Reading {
    let spoken = Language.isEnglish ? withEnglishNegations(spokenWords(text)) : spokenWords(text)
    let (neither, without, no) = byLanguage(("nem", "sem", "nao"), ("nor", "without", "no"))
    var reading = Reading()
    func forbid(_ bans: [Ban]) {
      guard !bans.isEmpty else { return }
      reading.forbidden.formUnion(bans)
      reading.asked.subtract(bans)
      reading.reconsidered.subtract(bans)
      reading.hasBan = true
    }
    func forbid(_ labels: Set<[String]>) {
      reading.forbiddenLabels.formUnion(labels)
      reading.askedLabels.subtract(labels)
      if !labels.isEmpty { reading.hasBan = true }
    }
    for (place, item) in spoken.enumerated() {
      let previous = place > 0 ? spoken[place - 1] : nil, next = spoken[(place + 1)...].drop { helpers.contains($0.word) }
      let said = spoken[..<place].droppingLast(while: { byLanguage(["eu", "voce"], ["i", "you", "we"]).contains($0.word) && !$0.endsClause }), isBut = !Language.isEnglish && said.suffix(2).map(\.word) == ["so", "que"]
      let startsClause = said.last.map { word in word.endsClause || isBut || connectors.contains(word.word) || reading.forbidden.contains { $0.spoken.contains(word.word) } } ?? true
      let isCorrection = previous?.word == no && previous?.endsClause == true && clicks.contains(item.word)
      let isNeither = item.word == neither || Language.isEnglish && item.word == "or" && reading.hasBan && !(reading.forbidden.isEmpty && reading.forbiddenLabels.isEmpty)
      if isNeither || negations.contains(item.word) && startsClause || forbidsAnywhere(item.word, after: previous) {
        guard let verb = next.first else { continue }
        forbid(Ban.allCases.filter { $0.spoken.contains(verb.word) })
        let isAnotherName = isNeither && inside.contains(verb.word) && !reading.forbiddenLabels.isEmpty
        if !item.endsClause { forbid(isAnotherName ? labels(in: next) : clickedLabels(at: next)) }
      } else if item.word == without, let verb = next.first {
        forbid(Ban.allCases.filter { $0.spoken.contains(verb.word) && verb.word.hasSuffix(byLanguage("r", "ing")) })
        forbid(clickedLabels(at: next))
      } else if Language.isEnglish ? keepsAsDraft(at: place, in: spoken) : ["rascunho", "rascunhos"].contains(item.word) && ["como", "de", "em", "no", "nos"].contains(previous?.word) {
        forbid([.send])
      } else if isOrder(at: place, in: spoken) || isCorrection {
        let bans = Ban.allCases.filter { $0.spoken.contains(item.word) }
        reading.reconsidered.formUnion(reading.forbidden.intersection(bans))
        reading.forbidden.subtract(bans)
        reading.asked.formUnion(bans)
        let labels = clickedLabels(at: spoken[place...])
        reading.forbiddenLabels.subtract(labels)
        reading.askedLabels.formUnion(labels)
        if isCorrection { reading.correctedLabels.formUnion(labels) }
      }
    }
    return reading
  }

  private static func isOrder(at place: Int, in spoken: [Word]) -> Bool {
    var before = place - 1
    if before >= 0, negations.contains(spoken[before].word) { return false }
    while before >= 0, !spoken[before].endsClause, leadIns.contains(spoken[before].word) || spoken[before].word == "ta" && leadIns.contains(spoken[before + 1].word) && before + 1 < place { before -= 1 }
    return before < 0 || !negations.contains(spoken[before].word) && (spoken[before].endsClause || connectors.contains(spoken[before].word))
  }

  private static func clickedLabels(at spoken: ArraySlice<Word>) -> Set<[String]> {
    guard let verb = spoken.first, clicks.contains(verb.word), !verb.endsClause else { return [] }
    return labels(in: spoken.dropFirst())
  }

  private static func labels(in spoken: ArraySlice<Word>) -> Set<[String]> {
    let end = spoken.firstIndex(where: \.endsClause).map { $0 + 1 } ?? spoken.endIndex
    let whole = spoken[..<end].drop { $0.word == byLanguage("mais", "more") }
    let ends = whole.indices.dropFirst().filter { startsAnotherOrder(whole[$0...]) || leavesTheName(whole[$0...]) }
    let names = ([whole.endIndex] + ends).map { whole[..<$0].map(\.word).filter { !fillers.contains($0) } }
    let others = whole.indices.filter { startsAnotherName(whole[$0...]) }
    return Set(names.filter { !$0.isEmpty }).union(others.flatMap { labels(in: whole[($0 + 1)...]) })
  }

  private static func startsAnotherName(_ spoken: ArraySlice<Word>) -> Bool {
    let said = spoken.prefix(2).map(\.word)
    return byLanguage(["nem", "ou"], ["nor", "or"]).contains(said[0]) || said[0] == byLanguage("e", "and") && said.count > 1 && inside.contains(said[1])
  }

  private static func startsAnotherOrder(_ spoken: ArraySlice<Word>) -> Bool {
    guard let link = spoken.first, links.contains(link.word) else { return false }
    let rest = spoken.dropFirst().map(\.word)
    func isOrder(_ word: String) -> Bool { BrainRequest.orders.contains(word) || watching.contains(word) }
    let next = rest.first { isOrder($0) || !helpers.contains($0) && !leadIns.contains($0) && $0 != byLanguage("voce", "you") }
    return BrainRequest.order(in: rest) != nil || next.map(isOrder) ?? false
  }

  private static func leavesTheName(_ spoken: ArraySlice<Word>) -> Bool {
    let leavings = byLanguage(leavings, englishLeavings)
    return leavings.contains(spoken.prefix(1).map(\.word)) || leavings.contains(spoken.prefix(2).map(\.word))
  }

  func forbids(_ step: Step, enterSends: Bool = false) -> String? {
    switch step {
    case .click(let name), .choose(let name): return forbids(name)
    case .clickAt(let spot): return forbids(spot.name)
    case .drag(_, let goal): return forbids(goal.name)
    case .key(let key): return Ban.allCases.first { bans.contains($0) && $0.covers(key, enterSends: enterSends) }?.name
    case .type(let text), .fill(_, let text), .fillField(_, let text, _):
      return enterSends && bans.contains(.send) && text.contains(where: \.isNewline) ? Ban.send.name : nil
    default: return nil
    }
  }

  private func forbids(_ name: String) -> String? {
    let label = words(name.replacing(/(?i)\bcheck out\b/, with: "checkout")).filter { $0 != "t" }
    let does = Set(label.indices.filter { $0 == 0 || !Self.turnsAround.contains(label[$0 - 1]) }.map { label[$0] })
    if let ban = Ban.allCases.first(where: { bans.contains($0) && !$0.written.isDisjoint(with: does) }) { return ban.name }
    return labels.contains(label.filter { !Self.fillers.contains($0) }) ? "clicar em “\(name)”" : nil
  }

  private static func spokenWords(_ text: String) -> [Word] {
    text.split(whereSeparator: \.isWhitespace).flatMap { piece in
      let parts = words(String(piece))
      return parts.enumerated().map { (word: $0.element, endsClause: $0.offset == parts.count - 1 && piece.last.map(",.;:!?…".contains) ?? false) }
    }
  }
}

extension Heard {
  fileprivate var sides: [String] { [sentence.text, dictation.text].filter { !$0.isEmpty } }

  var forbidsSomething: Bool { readings.contains { !Restrictions(said: [$0.text]).isEmpty } }
}

private extension ArraySlice {
  func droppingLast(while isDropped: (Element) -> Bool) -> ArraySlice { self[..<(lastIndex { !isDropped($0) }.map { $0 + 1 } ?? startIndex)] }
}
