/// Entre "Ana Lima" e "Ana Souza", o modelo rápido abre a primeira mesmo com a instrução de perguntar. O mais forte acertou as 24
/// vezes em que o rápido tropeçou, então essa decisão é dele.
public extension BrainRequest {
  /// Se esta linha fica para o modelo mais forte: uma pergunta, que interrompe você, a escolha entre dois nomes parecidos, ou não
  /// fazer nada com um "não" dito logo depois de um pedido, que costuma ser uma correção.
  func isForTheStrongModel(_ line: PlanLine, hasActed: Bool = false) -> Bool {
    guard failures == 0 else { return false }
    if line.isAct, !hasActed, screens == 0, history.isEmpty, soundsLikeTalk, !namesTheThingFirst { return true }
    switch line {
    case .ask: return true
    case .ignore: return !recent.isEmpty && words(utterance).first == byLanguage("nao", "no") || hasAnOrderForThisScreen
    case .done: return !hasActed && (history.isEmpty || left != nil) && screens == 0 && (leansOnTheLast || !isAskingToBeTold)
    case .step(.pointRef), .step(.pointAt), .step(.draw): return !isAboutShowing && !isAskingToBeTold
    case .step(.clickRef(let ref, _)): return screens == 0 && hasRival(ref)
    default: return false
    }
  }

  internal var leansOnTheLast: Bool {
    let said = words(utterance)
    return !recent.isEmpty && (said.first == byLanguage("nao", "no") || said.contains(where: leaningWords.contains))
  }

  var soundsLikeTalk: Bool {
    let clauses = Self.clauses(in: [utterance] + later)
    return !clauses.contains(where: Self.startsWithAnOrder) && clauses.contains { clause in
      let verbs = clause.indices.filter { Self.orders.contains(clause[$0]) && !askingWords.contains(clause[$0]) }
      return clause.contains(where: reportingWords.contains) || verbs.contains { $0 > 0 && !Self.openings.contains(clause[$0 - 1]) } || !verbs.isEmpty && clause.first.map(subjectWords.contains) ?? false
    }
  }

  var namesTheThingFirst: Bool {
    guard failures == 0, screens == 0, history.isEmpty, soundsLikeTalk else { return false }
    return ([utterance] + later).contains { text in Self.clauses(in: [text]).contains { namesTheThingFirst($0, in: text) } }
  }

  private func namesTheThingFirst(_ clause: [String], in text: String) -> Bool {
    let said = Array(clause.drop { Self.openings.contains($0) || $0 == byLanguage("tambem", "also") })
    if !Language.isEnglish, said.first == "da", said.count > 1 { return true }
    guard let verb = said.indices.first(where: { Self.isAnOrder(said[$0]) && ($0 == 0 || !determiners.contains(said[$0 - 1])) }) else { return false }
    guard verb > 0 else { return true }
    let before = said[verb - 1], after = Array(said[(verb + 1)...].drop(while: allWords.contains)), isRecalled = verb > 3 && said[verb - 3...verb - 2] == byLanguage(["que", "eu"], ["that", "i"])
    guard before != byLanguage("voce", "you") else { return verb > 1 }
    guard !tellingWords.contains(before), isRecalled || !reportingWords.contains(before), !tellingWords.contains(said[0]), !(after.isEmpty && allWords.contains(said[said.count - 1])) else { return false }
    if startingWords.contains(said[0]), subjectWords.union(tellingWords).isDisjoint(with: said[1..<verb]) { return true }
    guard let next = after.first else { return true }
    if next == byLanguage("e", "and"), let other = after.dropFirst().first, Self.isAnOrder(other) { return true }
    if comebackWords.contains(next) || next.first?.isNumber ?? false || pointingWords.contains(said[0]) && nearbyWords.contains(before) { return true }
    if !Language.isEnglish, next == "que", let answer = after.dropFirst().first { return ["sim", "nao"].contains(answer) }
    return isAlreadyStated(before: said[verb], in: text) || ReflexParser.insides.contains(next) && after.dropFirst().prefix(3).contains(where: hereOnTheScreen())
  }

  private func isAlreadyStated(before verb: String, in text: String) -> Bool {
    text.lowercased().split { !$0.isLetter && !$0.isNumber }.prefix { fold(String($0)) != verb }.contains { statingWords.contains(String($0)) }
  }

  private func hereOnTheScreen() -> (String) -> Bool {
    let names = snapshot.elements.flatMap { words($0.label) }.filter { $0.count > 3 && !Self.plainWords.contains($0) }
    return { word in controlWords.contains(word) || !Self.plainWords.contains(word) && names.contains { isSameWord($0, word) } }
  }

  private var hasAnOrderForThisScreen: Bool {
    let isHere = hereOnTheScreen()
    return ([utterance, otherReading ?? ""] + later).flatMap { $0.split(whereSeparator: \.isNewline) }.contains { text in
      let said = words(String(text))
      return said.indices.contains { place in
        Self.orders.contains(said[place]) && !askingWords.contains(said[place]) && !(place > 0 && tellingWords.contains(said[place - 1])) && said[(place + 1)...].contains(where: isHere)
      }
    }
  }

  private var isAskingToBeTold: Bool {
    ([utterance, otherReading ?? ""] + later).contains { text in
      let said = withoutNouns(words(text))
      return text.contains("?") || said.contains(where: askingWords.contains) || byLanguage([["como"], ["que"], ["o", "que"]], [["how"], ["what"], ["whats"], ["is"], ["are"], ["does"], ["do", "i"], ["did"]]).contains { said.starts(with: $0) }
    }
  }

  /// Se outro item do mesmo tipo começa igual e nada do que foi dito diz qual dos dois é.
  private func hasRival(_ ref: Int) -> Bool {
    let said = ([utterance, otherReading ?? ""] + later).flatMap(words)
    guard let chosen = snapshot.elements.first(where: { $0.ref == ref }), !said.contains(where: choosingWords.contains) else { return false }
    let name = words(chosen.label)
    func isSaid(_ word: String) -> Bool { said.contains { isSameWord($0, word) } }
    return snapshot.elements.contains { other in
      guard other.role == chosen.role, other.isEnabled else { return false }
      let shared = zip(name, words(other.label)).prefix { $0 == $1 }.count
      return shared < name.count && name[..<shared].contains { $0.count > 2 && isSaid($0) } && !name[shared...].contains(where: isSaid)
    }
  }
}

let askingWords = Worded([
  "onde", "cade", "qual", "quais", "quem", "quanto", "quanta", "quantos", "quantas", "quando", "porque", "diz", "diga", "fala", "fale", "conta", "conte",
  "le", "leia", "resume", "resuma", "olha", "olhe", "ve", "veja", "confere", "confira", "verifica", "verifique", "compara", "compare", "soma", "some",
], english: [
  "where", "which", "who", "whom", "whose", "what", "why", "how", "when", "say", "tell", "count", "read", "summarize", "look", "see", "check", "verify",
  "compare", "sum", "explain",
])

private let nounLikeAskingWords = Worded(["conta", "soma", "fala"], english: ["count", "sum", "look", "check"])
let determiners = Worded([
  "a", "as", "o", "os", "da", "das", "do", "dos", "na", "nas", "no", "nos", "um", "uma", "umas", "uns", "essa", "esta", "aquela", "dessa", "desta", "daquela", "nessa", "nesta", "naquela",
  "minha", "sua", "tua", "nossa", "cada", "toda", "outra", "mesma", "pela", "primeira", "segunda", "terceira", "ultima",
], english: [
  "the", "a", "an", "of", "in", "on", "this", "that", "these", "those", "my", "your", "his", "her", "our", "their", "each", "every", "another", "other", "same",
  "first", "second", "third", "last", "any", "some", "no",
])

func withoutNouns(_ said: [String]) -> [String] {
  said.enumerated().filter { $0.offset == 0 || !nounLikeAskingWords.contains($0.element) || !determiners.contains(said[$0.offset - 1]) }.map(\.element)
}

private let controlWords = Worded(["aba", "botao", "campo", "link", "menu", "opcao", "pagina", "tela"], english: ["tab", "button", "field", "link", "menu", "option", "page", "screen", "box"])
private let tellingWords = Worded(["alguem", "ela", "elas", "ele", "eles", "eu", "gente", "ja", "nao", "ninguem", "nunca", "quando", "que", "quem", "se", "sempre", "voce", "voces"], english: [
  "someone", "somebody", "she", "they", "he", "i", "we", "people", "already", "not", "don", "t", "nobody", "never", "when", "that", "who", "if", "always", "you",
  "it",
])
let subjectWords = Worded([
  "a", "alguem", "aquela", "aquele", "as", "cada", "ela", "elas", "ele", "eles", "essa", "esse", "esta", "este", "meu", "meus", "minha", "minhas", "ninguem", "nossa", "nosso", "o", "os", "quem", "seu", "sua", "toda", "todo", "um", "uma",
], english: [
  "the", "a", "an", "someone", "that", "this", "each", "she", "he", "they", "it", "my", "nobody", "our", "who", "his", "her", "your", "every", "i", "we",
])
private let reportingWords = Worded([
  "avisei", "avisou", "avisaram", "combinei", "combinou", "combinamos", "combinaram", "contei", "contou", "disse", "disseram", "esqueceu", "falei", "falou", "falaram", "mandei", "mandou", "mandaram",
  "pedi", "pediu", "pediram", "prometi", "prometeu", "prometeram", "resolveu", "resolveram", "esqueci", "esquecemos", "esqueceram", "lembrei", "lembrou", "tentei", "tentou", "tentaram", "consegui", "conseguiu",
], english: [
  "told", "warned", "agreed", "said", "forgot", "talked", "spoke", "sent", "asked", "promised", "decided", "remembered", "tried", "managed", "called",
  "mentioned",
])
private let comebackWords = Worded(["ai", "ali", "aqui", "como", "ela", "elas", "ele", "eles", "isso", "isto", "la", "nela", "nelas", "nele", "neles", "para", "pra", "pras", "pro", "pros", "tambem"], english: ["there", "here", "like", "it", "them", "him", "her", "this", "that", "to", "too", "also"])
private let pointingWords = Worded(["aquela", "aquelas", "aquele", "aqueles", "essa", "essas", "esse", "esses", "esta", "estas", "este", "estes"], english: ["that", "those", "this", "these"]), nearbyWords = Worded(["ai", "ali", "aqui"], english: ["there", "here"])
private let allWords = Worded(["toda", "todas", "todo", "todos", "tudo"], english: ["all", "every", "everything", "whole"])
private let startingWords = Worded(["abaixo", "acima", "dentro", "embaixo", "naquela", "naquele", "nessa", "nesse", "nesta", "neste", "pra", "pras", "pro", "pros"], english: ["below", "above", "inside", "under", "in", "on", "for"])
private let statingWords = Worded(["é", "está", "estão", "ficaram", "ficou", "são", "tá", "tão"], english: ["is", "are", "was", "were", "got"])
private let leaningWords = Worded(["mesma", "mesmo", "tambem", "igual", "quis"], english: ["same", "again", "also", "too", "another"])

/// Quem diz "o primeiro" ou "o mais novo" já escolheu, e quem diz "os contratos" quer mais de um.
private let choosingWords = Worded([
  "primeiro", "primeira", "segundo", "segunda", "terceiro", "terceira", "ultimo", "ultima", "cima", "baixo", "esquerda", "direita", "meio",
  "mais", "maior", "menor", "qualquer", "os", "as", "dos", "das", "nos", "nas", "todos", "todas", "cada",
], english: [
  "first", "second", "third", "last", "top", "bottom", "left", "right", "middle", "more", "most", "biggest", "smallest", "any", "all", "every", "each", "those",
  "both", "newest", "oldest",
])
