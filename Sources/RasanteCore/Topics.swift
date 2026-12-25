extension BrainRequest {
  private static let moves: Set = ["desce", "desca", "descer", "descendo", "sobe", "suba", "subir", "subindo", "rola", "role", "rolar", "rolando", "ate"]
  private static let days: Set = [
    "hoje", "ontem", "anteontem", "amanha", "dia", "dias", "data", "datas", "semana", "semanas", "mes", "meses", "ano", "anos", "prazo", "prazos",
    "segunda", "terca", "quarta", "quinta", "sexta", "sabado", "domingo", "atrasado", "atrasada", "atrasados", "atrasadas", "vence", "vencem", "venceu", "venceram", "vencido", "vencida", "vencidos", "vencidas",
  ]

  static let places: Set = [
    "primeiro", "primeira", "primeiros", "primeiras", "segundo", "segunda", "terceiro", "terceira", "quarto", "quinto", "sexto", "setimo", "setima", "oitavo", "oitava", "nono", "nona", "decimo", "decima",
    "ultimo", "ultima", "ultimos", "ultimas", "penultimo", "penultima",
  ]

  private static let copies: Set = ["copia", "copiando", "copiar", "copie", "cola", "colar", "cole", "leva", "levar", "leve", "passa", "passar", "passe", "transfere", "transferir", "transfira", "repassa", "repassar"]
  private static let goings: Set = ["anda", "chega", "chegue", "ir", "leva", "leve", "para", "pare", "passa", "passe", "pula", "pule", "va", "vai"], goals: Set = ["ao", "ate", "na", "no", "para", "pra", "pro"]
  private static let makers: Set = ["faca", "faz", "fazer"], articles: Set = ["a", "o", "um", "uma"]
  private static let links: Set = ["e", "mas", "depois", "entao", "ai"], reasons: Set = ["que", "porque", "pois", "dizendo", "escrito", "falando", "perguntando"], hurries: Set = ["direto", "logo", "la", "ja", "agora", "reto"]
  private static let subjects: Set = ["a", "as", "o", "os", "ela", "elas", "ele", "eles", "eu", "essa", "esse", "esta", "este", "meu", "minha", "um", "uma"]
  private static let repeats: Set = ["igual", "mesma", "mesmo", "novo", "outra", "outro", "tambem"]
  private static let lacks: Set = ["falta", "faltam", "faltando", "faltante", "faltantes", "faltar", "faltaram", "faltava", "faltavam", "faltou"]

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
    let ending = /(salv|grav|guard|aplic|envi|mand|confirm|finaliz|termin|continu|cadastr|registr|encerr|adicion|public|cri|lanc|fech)(a|e|o|ar|ado|ada|ados|adas|os|as|ando)|(apli|publi)que|(conclu|inclu)(i|a|ir|ido|ida)|submet[ae]r?|avan(ca|ce|car|cando)|pross(egue|eguir|iga)|seg(ue|uir|uinte|uindo)|siga|proxim[oa]|adiante|frente|rascunho/
    let pressing = /(clic|apert|toc|pression)(a|e|ar)|cli?que|toque/
    if said.contains(where: { $0.wholeMatch(of: ending) != nil || $0.wholeMatch(of: pressing) != nil }) { return true }
    return said.indices.contains { place in
      let next = said[(place + 1)...]
      return goings.contains(said[place]) && next.drop(while: hurries.contains).first.map(goals.contains) ?? false || makers.contains(said[place]) && next.first.map(articles.contains) ?? false && !next.dropFirst().prefix(1).contains(where: repeats.contains)
    }
  }

  private func speaks(of topic: Set<String>) -> Bool {
    ([utterance, otherReading, pending?.request].compactMap(\.self) + later).contains { !topic.isDisjoint(with: words($0)) }
  }
}
