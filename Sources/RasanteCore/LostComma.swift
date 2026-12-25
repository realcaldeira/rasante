import Foundation

extension String {
  private static let picks: Set = [
    "abra", "abre", "anota", "anote", "aperta", "aperte", "bota", "bote", "clica", "clique", "coloca", "coloque", "copia", "copie", "desmarca", "desmarque", "edita", "edite", "escolha", "escolhe",
    "escreva", "escreve", "le", "leia", "marca", "marque", "mostra", "mostre", "muda", "mude", "pega", "pegue", "poe", "ponha", "preencha", "preenche", "procura", "procure", "rola", "role", "seleciona", "selecione",
    "tira", "tire", "troca", "troque", "usa", "use", "va", "vai", "ve", "veja",
  ]
  private static let these: Set = ["aquela", "aquelas", "aquele", "aqueles", "essa", "essas", "esse", "esses", "esta", "estas", "este", "estes", "isso", "isto"]
  private static let articles: Set = ["a", "as", "da", "das", "do", "dos", "em", "na", "nas", "no", "nos", "o", "os"]
  private static let sides = [["de", "cima"], ["de", "baixo"], ["da", "direita"], ["da", "esquerda"], ["do", "meio"], ["do", "lado"], ["do", "fim"], ["do", "comeco"]]
  private static let others: Set = BrainRequest.places.portuguese.union(["outra", "outras", "outro", "outros", "proxima", "proximo", "anterior"])
  private static let inside: Set = ["da", "das", "do", "dos", "em", "na", "nas", "no", "nos"], clicks: Set = ["aperta", "aperte", "clica", "clique", "va", "vai"]
  private static let openers: Set = ["agora", "ah", "e", "ei", "entao", "espera", "mas", "opa", "perai"]

  func withLostComma(on screen: Snapshot) -> String {
    if Language.isEnglish { return self }
    let spoken = split(whereSeparator: \.isWhitespace), plain = spoken.map { words(String($0)).joined(separator: " ") }
    guard let no = plain.indices.dropFirst().first(where: { plain[$0] == "nao" }), no + 2 < plain.count, Self.picks.contains(plain[no + 1]), spoken[no].last?.isPunctuation == false else { return self }
    let start = spoken[..<no].lastIndex { $0.last?.isPunctuation ?? false }.map { $0 + 1 } ?? 0
    let subject = Array(plain[start..<no].drop { Self.openers.contains($0) }), object = Array(plain[(no + 2)...])
    guard let first = subject.first, Self.clicks.contains(plain[no + 1]) || Self.inside.isDisjoint(with: [first, object[0]]) else { return self }
    guard Self.pointing(subject) == subject.count && Self.pointing(object) > 0 || Self.areTwoItems(subject, object, on: screen) else { return self }
    var pieces = spoken.map(String.init)
    pieces[no] += ","
    return pieces.joined(separator: " ")
  }

  private static func pointing(_ said: [String]) -> Int {
    guard let first = said.first else { return 0 }
    let rest = Array(said.dropFirst())
    let side = sides.first { rest.starts(with: $0) }?.count ?? 0, other = rest.first.map(others.contains) ?? false ? 1 : 0
    if these.contains(first) { return 1 + Swift.max(side, other, ["aqui", "ai", "ali"].contains(rest.first) ? 1 : 0) }
    return articles.contains(first) && side + other > 0 ? 1 + Swift.max(side, other) : 0
  }

  private static func areTwoItems(_ subject: [String], _ object: [String], on screen: Snapshot) -> Bool {
    let refused = Array(subject.drop(while: articles.contains)), wanted = object.drop(while: articles.contains).first ?? ""
    guard let first = refused.first, first.count > 2, wanted.count > 2 else { return false }
    let labels = screen.elements.lazy.filter { $0.role != "text" }.map { words($0.label) }
    guard let one = labels.first(where: { $0.starts(with: refused) }), let other = labels.first(where: { $0.first == wanted }) else { return false }
    return one != other
  }
}
