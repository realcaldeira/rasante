extension BrainRequest {
  private static let moves = Worded(["desce", "desca", "descer", "descendo", "sobe", "suba", "subir", "subindo", "rola", "role", "rolar", "rolando", "ate"], english: ["scroll", "scrolling", "scrolled", "down", "up", "until", "bottom", "top"])
  private static let days = Worded([
    "hoje", "ontem", "anteontem", "amanha", "dia", "dias", "data", "datas", "semana", "semanas", "mes", "meses", "ano", "anos", "prazo", "prazos",
    "segunda", "terca", "quarta", "quinta", "sexta", "sabado", "domingo", "atrasado", "atrasada", "atrasados", "atrasadas", "vence", "vencem", "venceu", "venceram", "vencido", "vencida", "vencidos", "vencidas",
  ], english: [
    "today", "yesterday", "tomorrow", "day", "days", "date", "dates", "week", "weeks", "month", "months", "year", "years", "deadline", "deadlines", "monday",
    "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday", "late", "overdue", "due", "expires", "expire", "expired", "tonight", "weekend",
  ])

  static let places = Worded([
    "primeiro", "primeira", "primeiros", "primeiras", "segundo", "segunda", "terceiro", "terceira", "quarto", "quinto", "sexto", "setimo", "setima", "oitavo", "oitava", "nono", "nona", "decimo", "decima",
    "ultimo", "ultima", "ultimos", "ultimas", "penultimo", "penultima",
  ], english: [
    "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "last", "penultimate",
  ])

  private static let copies = Worded(["copia", "copiando", "copiar", "copie", "cola", "colar", "cole", "leva", "levar", "leve", "passa", "passar", "passe", "transfere", "transferir", "transfira", "repassa", "repassar"], english: [
    "copy", "copies", "copying", "copied", "paste", "pasting", "bring", "transfer", "transferring", "move", "carry",
  ])
  private static let goings = Worded(["anda", "chega", "chegue", "ir", "leva", "leve", "para", "pare", "passa", "passe", "pula", "pule", "va", "vai"], english: ["go", "get", "take", "bring", "move", "skip", "jump", "stop", "head", "going"]), goals = Worded(["ao", "ate", "na", "no", "para", "pra", "pro"], english: ["to", "until", "till"])
  private static let makers = Worded(["faca", "faz", "fazer"], english: ["make", "do", "create"]), articles: Set = ["a", "o", "um", "uma"]
  private static let links = Worded(["e", "mas", "depois", "entao", "ai"], english: ["and", "but", "then"]), reasons = Worded(["que", "porque", "pois", "dizendo", "escrito", "falando", "perguntando"], english: ["that", "because", "since", "saying", "asking", "telling", "reading"]), hurries = Worded(["direto", "logo", "la", "ja", "agora", "reto"], english: ["straight", "right", "directly", "now", "over", "back", "on"])
  private static let subjects = Worded(["a", "as", "o", "os", "ela", "elas", "ele", "eles", "eu", "essa", "esse", "esta", "este", "meu", "minha", "um", "uma"], english: ["the", "a", "an", "it", "he", "she", "they", "i", "we", "this", "that", "my", "his", "her", "their"])
  private static let repeats = Worded(["igual", "mesma", "mesmo", "novo", "outra", "outro", "tambem"], english: ["same", "again", "another", "also", "too", "new", "other"])
  private static let lacks = Worded(["falta", "faltam", "faltando", "faltante", "faltantes", "faltar", "faltaram", "faltava", "faltavam", "faltou"], english: ["missing", "lack", "lacks", "lacking", "remaining", "remains", "left", "incomplete", "unfinished"])

  var isAboutCopying: Bool { speaks(of: Self.copies) }
  var isAboutAmounts: Bool { ([utterance, otherReading].compactMap(\.self) + later).contains { Numerals($0).hasAmount } }
  var isAboutLacks: Bool { speaks(of: Self.lacks) }
  var isAboutPlaces: Bool { speaks(of: Self.places) }
  var isAboutScrolling: Bool { speaks(of: Self.moves) }
  var isAboutDays: Bool { speaks(of: Self.days) }

  func leaves(_ item: ScreenElement) -> Bool {
    let spoken = [utterance, otherReading].compactMap(\.self) + later
    return OpenEnd.isLast(item) && (!asksToFinish || Restrictions(said: spoken).forbids(.click(item.label)) != nil)
  }

  private var asksToFinish: Bool {
    let told = [pending?.request, pending?.question].compactMap(\.self) + (speaks(of: Self.repeats) ? recent : [])
    let orders = Self.clauses(in: [utterance, otherReading].compactMap(\.self) + later).flatMap { $0.split(whereSeparator: Self.links.contains) }
    return told.contains { Self.finishes(words($0)) } || orders.contains { part in
      (part.count < 3 || !Self.subjects.contains(part[part.startIndex])) && Self.finishes(Array(part.prefix { !Self.reasons.contains($0) }))
    }
  }

  private static func finishes(_ said: [String]) -> Bool {
    if Language.isEnglish { return finishesInEnglish(said) }
    let ending = /(salv|grav|guard|aplic|envi|mand|confirm|finaliz|termin|continu|cadastr|registr|encerr|adicion|public|cri|lanc|fech)(a|e|o|ar|ado|ada|ados|adas|os|as|ando)|(apli|publi)que|(conclu|inclu)(i|a|ir|ido|ida)|submet[ae]r?|avan(ca|ce|car|cando)|pross(egue|eguir|iga)|seg(ue|uir|uinte|uindo)|siga|proxim[oa]|adiante|frente|rascunho/
    let pressing = /(clic|apert|toc|pression)(a|e|ar)|cli?que|toque/
    if said.contains(where: { $0.wholeMatch(of: ending) != nil || $0.wholeMatch(of: pressing) != nil }) { return true }
    return said.indices.contains { place in
      let next = said[(place + 1)...]
      return goings.contains(said[place]) && next.drop(while: hurries.contains).first.map(goals.contains) ?? false || makers.contains(said[place]) && next.first.map(articles.contains) ?? false && !next.dropFirst().prefix(1).contains(where: repeats.contains)
    }
  }

  private func speaks(of topic: Worded) -> Bool {
    ([utterance, otherReading, pending?.request].compactMap(\.self) + later).contains { !topic.isDisjoint(with: words($0)) }
  }
}
