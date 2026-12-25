import Foundation

struct ItemName: Equatable, Sendable {
  let words: [String]
  let least: Int
  var label = ""

  fileprivate func isNamed(in label: [String]) -> Bool { !label.isEmpty && (label.starts(with: words) || words.starts(with: label)) }
  fileprivate func isMentioned(in label: [String]) -> Bool { isNamed(in: label) || !places(in: label).isEmpty }

  fileprivate func places(in said: [String]) -> [Range<Int>] {
    said.indices.compactMap { start in
      let count = zip(said[start...], words).prefix { $0 == $1 }.count
      return count >= least ? start..<(start + count) : nil
    }
  }
}

private extension Snapshot {
  private static let untouchable: Set = ["text", "field"]

  func names(in said: String) -> [[ItemName]] {
    let firsts = Set(words(said)), capitals = Set(said.split { !$0.isLetter && !$0.isNumber }.filter { $0.first?.isUppercase ?? false }.flatMap { words(String($0)) })
    let named = elements.filter { item in
      guard !Self.untouchable.contains(item.role), let first = words(item.label).first else { return false }
      return (item.label.first(where: \.isLetter)?.isUppercase ?? false ? capitals : firsts).contains(first)
    }
    let items = named.map { (role: $0.role, words: words($0.label), label: shortName($0.label)) }
    return Dictionary(grouping: items, by: \.role).values.map { items in
      items.map { item in
        let first = item.words[0], isOnlyOne = first.count > 2 && items.count { $0.words[0] == first } == 1
        return ItemName(words: item.words, least: isOnlyOne ? 1 : item.words.count, label: item.label)
      }
    }
  }
}

extension [String] {
  private static let readings: Set = ["percorri", "rolei"], changes: Set = ["apertar", "arrastar", "clicar", "digitar", "preencher"]
  private static let readyTexts: Set = ["colar", "encaminhar", "forward", "modelo", "modelos", "paste", "template", "templates"]
  private static let deeds: Set = ["abrir", "apertar", "arrastar", "clicar", "desenhar", "digitar", "limpar", "mostrar", "mostrei", "parar", "preencher", "rolar"]

  static let tourOpening = "percorri e só li, sem mudar nada: ", atTheEnd = "a tela já está no fim"

  var toured: [String] {
    flatMap { line -> [String] in
      guard line.hasPrefix(Self.tourOpening), let names = line.dropFirst(Self.tourOpening.count).prefixMatch(of: /(?:“.+?”(?:, )?)+/) else { return [] }
      return names.output.matches(of: /“(.+?)”/).map { String($0.1) }
    }
  }

  var hasRolled: Bool { contains { $0 == Self.atTheEnd || !Set(words($0)).isDisjoint(with: ["rolar", "rolei"]) } }
  var tellsOnlyWhatWasRead: Bool { lines(startingWith: Self.deeds).isEmpty }
  var hasWritten: Bool { !lines(startingWith: ["desenhar", "mostrar", "mostrei"]).isEmpty || contains(where: Self.writes) }
  var whatWasTried: [String] { lines(startingWith: Self.deeds.union(Self.readings)) }

  func hasTouched(_ item: ItemName, among names: [ItemName]) -> Bool {
    var isOpen = false, wasClicked = false
    for line in self {
      let (verb, quoted) = Self.parts(of: line)
      if verb == "percorri" {
        (isOpen, wasClicked) = (quoted.map(item.isNamed) ?? false, false)
      } else if verb == "clicar", let quoted, item.isNamed(in: quoted) {
        (isOpen, wasClicked) = (true, true)
      } else if verb == "clicar" && quoted?.first.map(Engine.waysBack.contains) ?? false || line.hasPrefix("apertar cmd+left") {
        (isOpen, wasClicked) = (false, false)
      } else if isOpen, Self.changes.contains(verb) {
        guard !wasClicked, verb == "clicar", let quoted, names.contains(where: { $0.isNamed(in: quoted) }) else { return true }
        isOpen = false
      }
    }
    return wasClicked
  }

  func hasWritten(for item: ItemName, among names: [ItemName]) -> Bool {
    var isOpen = false, wasChosen = false, isForwarding = false
    return contains { line in
      let (verb, quoted) = Self.parts(of: line), isChosen = verb == "clicar" && quoted.map { label in names.contains { $0.isMentioned(in: label) } } ?? false
      if verb == "percorri" || isChosen { isOpen = quoted.map(item.isMentioned) ?? false || isOpen && wasChosen && isChosen }
      if isChosen || verb == "percorri" || Self.changes.contains(verb) { (wasChosen, isForwarding) = (isChosen, isForwarding && isChosen || Self.usesAReadyText(line)) }
      return (Self.writes(line) || isForwarding && isChosen) && (isOpen || !item.places(in: words(line)).isEmpty)
    }
  }

  private static func writes(_ line: String) -> Bool {
    ["digitar", "preencher"].contains(words(line).first) || line.wholeMatch(of: /apertar (?:cmd|ctrl)\+v/) != nil || usesAReadyText(line)
  }

  private static func usesAReadyText(_ line: String) -> Bool {
    let (verb, quoted) = parts(of: line)
    return verb == "clicar" && !readyTexts.isDisjoint(with: quoted ?? [])
  }

  private static func parts(of line: String) -> (verb: String, quoted: [String]?) {
    let verb = words(line).first ?? ""
    return (verb, line.firstMatch(of: verb == "percorri" ? /A tela de “(.+?)” ficou aberta/ : /“(.+?)”/).map { words(String($0.1)) })
  }

  private func lines(startingWith verbs: Set<String>) -> [String] { filter { words($0).first.map(verbs.contains) ?? false } }
}

extension String {
  static let connectors = Worded(["agora", "ai", "depois", "e", "entao", "ja"], english: ["now", "then", "and", "next", "so", "also"])
  private static let infinitives: Set<Substring> = ["ar", "er", "ir", "or"], clitics: Set = ["la", "lo", "las", "los"]
  private static let handedBack = Worded(["calcule", "cole", "coloque", "copie", "crie", "digite", "escolha", "escreva", "faca", "insira", "marque", "mova", "preencha", "selecione"], english: ["calculate", "choose", "create", "fill", "insert", "paste", "pick", "please", "put", "select", "write"])
  private static let lacks = Worded(["falta", "faltam", "faltou", "faltaram"], english: ["missing", "left", "remaining", "pending"]), denials = Worded(["nao", "nada", "ninguem", "nenhum", "nenhuma", "sem"], english: ["not", "nothing", "nobody", "no", "none", "without", "t", "isn", "aren"])
  static let findings = Worded(["achei", "aparece", "aparecem", "apareceu", "apareceram", "consegui", "encontrei", "localizei", "pude", "vejo", "vi"], english: [
    "able", "access", "find", "found", "get", "locate", "open", "possible", "reach", "read", "see", "spot", "visible",
  ])
  private static let absences = [["deu", "para"], ["deu", "pra"], ["foi", "possivel"]] + ["ha", "tem", "existe"].flatMap { verb in ["botao", "campo", "como", "lugar", "opcao"].map { [verb, $0] } }
  static let nobodyElse = Worded(["mais", "mudanca", "nada", "nenhum", "nenhuma", "ninguem", "outra", "outras", "outro", "outros"], english: ["another", "else", "more", "other", "others"])
  private static let links = Worded(["e", "and"], english: ["and"]), unsaid = joiners.union(links).union(Worded(["que", "quanto", "valor", "valores", "saldo", "saldos", "divida", "dividas", "preco", "precos"], english: [
    "that", "what", "how", "much", "value", "values", "amount", "amounts", "balance", "balances", "debt", "debts", "price", "prices",
  ]))
  private static let joiners = Worded(["o", "a", "os", "as", "do", "da", "dos", "das", "no", "na", "r", "reais"], english: ["the", "a", "an", "of", "in", "on", "dollars", "for", "with", "is", "are", "was", "were"])
  private static let fillers = joiners.union(Worded(["ainda", "apenas", "so", "tambem"], english: ["still", "only", "just", "also", "to", "do"])), sums = Worded(["somei", "soma", "comparei", "calculei", "total"], english: ["added", "sum", "compared", "calculated", "total", "summed"])

  var sentences: [[String]] {
    replacing(/[“"][^”"]*[”"]/, with: "").split { ".!?;".contains($0) }.map { words(String($0)) }
  }

  private var lists: [[String]] {
    replacing(/\([^)]*\)/, with: " ").replacing(/(\d)\.(\d)/) { "\($0.1)\($0.2)" }.replacing(",", with: byLanguage(" e ", " and ")).sentences
  }

  var withAsides: String { "\(self). \(replacing("(", with: " ").replacing(")", with: ";"))" }

  var tellingItIsUnsaved: String {
    let said = trimmingCharacters(in: .whitespacesAndNewlines), notice = tr("Falta salvar.", "It isn't saved yet.")
    guard !words(said).contains(where: { word in byLanguage(["salv", "grav"], ["sav"]).contains(where: word.hasPrefix) }) else { return self }
    guard let last = said.last else { return notice }
    return said + (".!?…".contains(last) ? " " : ". ") + notice
  }

  var promisesMore: Bool {
    if Language.isEnglish { return promisesMoreInEnglish }
    return sentences.contains { said in
      said.indices.dropLast().contains { place in
        said[place] == "vou" && Self.infinitives.contains(said[place + 1].suffix(2)) && (place == 0 || Self.connectors.contains(said[place - 1])) && !said[..<place].contains("que")
      }
    }
  }

  var handsItBack: Bool {
    replacing(",", with: byLanguage(" e ", " and ")).sentences.contains { said in
      said.indices.contains { place in
        Self.handedBack.contains(said[place]) && (place == 0 || Self.connectors.contains(said[place - 1])) && !said[..<place].contains(byLanguage("que", "that"))
      }
    }
  }

  private var admitsNotSeeing: Bool {
    if Language.isEnglish { return admitsNotSeeingInEnglish }
    return replacing(",", with: ";").sentences.contains { said in
      said.indices.contains { place in
        guard said[place] == "nao", !said[..<place].contains("que") else { return false }
        let rest = said[(place + 1)...]
        if Self.absences.contains(where: rest.starts) { return true }
        return rest.first.map(Self.findings.contains) ?? false && !(rest.dropFirst().first.map(Self.nobodyElse.contains) ?? false)
      }
    }
  }

  func admitsALack(besides restrictions: Restrictions, on screens: [Snapshot] = []) -> Bool {
    admitsNotSeeing || sentences.contains { said in
      if Language.isEnglish { return Self.leavesAnOrder(said, besides: restrictions) }
      return said.indices.contains { place in
        guard Self.lacks.contains(said[place]), Self.denials.isDisjoint(with: said[..<place].suffix(2)) else { return false }
        let rest = said[(place + 1)...].drop { ["so", "apenas"].contains($0) }
        guard let first = rest.first else { return false }
        let verb = rest.dropFirst().first.map(Self.clitics.contains) ?? false ? first + "r" : first
        guard Self.infinitives.contains(verb.suffix(2)) else { return false }
        return restrictions.forbids(.click(verb)) == nil && !OpenEnd.isEnding(verb)
      }
    } || screens.contains { $0.names(in: self).joined().contains(where: lacks) }
  }

  private func lacks(_ name: ItemName) -> Bool {
    guard !(Language.isEnglish ? BrainRequest.isAnOrder(name.words[0]) : Self.infinitives.contains(name.words[0].suffix(2))) else { return false }
    return lists.contains { said in
      name.places(in: said).contains { place in
        let before = said[..<place.lowerBound].reversed().drop(while: Self.fillers.contains), after = said[place.upperBound...]
        if Language.isEnglish, Self.saysItIsMissing(after) { return true }
        let isMissing = before.first.map(Self.lacks.contains) ?? false && Self.denials.isDisjoint(with: before.dropFirst().prefix(2))
        return isMissing && after.first.map(Self.links.contains) ?? true || Array(after) == byLanguage(["ainda", "nao"], ["not", "yet"])
      }
    }
  }

  func lists(_ one: ItemName, with other: ItemName, among names: [ItemName] = []) -> Bool {
    lists.contains { said in
      let named = names.flatMap { $0.places(in: said) }
      return one.places(in: said).contains { first in
        other.places(in: said).contains { second in
          let (start, end) = first.lowerBound < second.lowerBound ? (first.upperBound, second.lowerBound) : (second.upperBound, first.lowerBound)
          guard start < end else { return false }
          let gap = said[start..<end]
          let lead = said[..<min(first.lowerBound, second.lowerBound)].indices.last { place in !Self.unsaid.contains(said[place]) && Int(said[place]) == nil && !named.contains { $0.contains(place) } }
          return !(lead.map { Self.sums.contains(said[$0]) } ?? false) && !Self.links.isDisjoint(with: gap) && gap.allSatisfy { Self.links.contains($0) || Self.joiners.contains($0) || Int($0) != nil }
        }
      }
    }
  }

  func tellsWhoReceivedNoText(after history: [String], on screens: [Snapshot]) -> String? {
    func told(_ names: [ItemName]) -> String {
      let labels = names.map(\.label).reduce(into: [String]()) { if !$0.contains($1) { $0.append($1) } }.map { "“\($0)”" }
      return labels.count > 1 ? "\(labels.dropLast().joined(separator: ", ")) e \(labels[labels.count - 1])" : labels.joined()
    }
    for names in screens.flatMap({ $0.names(in: self) }) {
      let written = names.filter { history.hasWritten(for: $0, among: names) }
      var together = written
      while let next = names.first(where: { name in !together.contains(name) && together.contains { lists($0, with: name, among: names) } }) { together.append(next) }
      let missing = names.filter { together.contains($0) && !written.contains($0) }
      guard !missing.isEmpty else { continue }
      return "falta: \(told(missing)) não \(Set(missing.map(\.label)).count > 1 ? "receberam" : "recebeu") texto nenhum. \(told(written)) \(Set(written.map(\.label)).count > 1 ? "receberam" : "recebeu")."
    }
    return nil
  }

  func listsUntouched(after history: [String], on screens: [Snapshot]) -> Bool {
    screens.contains { screen in
      screen.names(in: self).contains { names in
        names.contains { one in history.hasTouched(one, among: names) && names.contains { !history.hasTouched($0, among: names) && lists(one, with: $0, among: names) } }
      }
    }
  }
}

extension BrainRequest {
  private static let within = Worded(["em", "na", "nas", "no", "nos"], english: ["in", "on", "inside", "under"]), notPlaces: Set = ["text", "field"]

  var stillShowsWhatWasClicked: Bool {
    guard screens > 0, claim == nil, let click = history.last?.wholeMatch(of: /clicar em “([^”]*)”(: deu certo, a tela mudou)?/) else { return false }
    return click.output.2 != nil || snapshot.elements.contains { $0.isEnabled && shortName($0.label) == click.output.1 }
  }

  func unseenRest(after history: [String], on screens: [Snapshot]) -> String? {
    let toured = history.toured
    guard isAboutAll, !history.hasRolled, let first = toured.first else { return nil }
    let list = screens.last { screen in toured.allSatisfy { name in screen.elements.contains { $0.role != "text" && $0.label.mentions(name) } } }
    let sides = [(ScrollDirection.up, "mais acima"), (.down, "mais abaixo")].filter { list?.goesOn.contains($0.0) ?? false }.map(\.1)
    return sides.isEmpty ? nil : "falta: a lista de “\(first)” continua \(sides.joined(separator: " e ")), e o resto dela ainda não foi visto."
  }

  func skipsThePlace(after history: [String], on screens: [Snapshot]) -> Bool {
    let clauses = Self.clauses(in: [utterance] + later).map { $0.drop(while: Self.openings.contains) }
    let places = clauses.filter { $0.first.map(Self.within.contains) ?? false }.map { Array($0.dropFirst()) }
    guard !places.isEmpty else { return false }
    let visited = history.whatWasTried.map { words($0) } + screens.map { words($0.windowTitle) }
    return Set(screens.flatMap(\.elements).filter { !Self.notPlaces.contains($0.role) }.map { words($0.label) }).contains { name in
      let place = ItemName(words: name, least: name.count)
      return !name.isEmpty && places.contains { $0.starts(with: name) } && !visited.contains { !place.places(in: $0).isEmpty }
    }
  }
}
