/// Os apps do Mac pelo nome, do jeito que as pessoas dizem e que o reconhecedor escuta.
struct AppNames: Sendable {
  private let byFoldedName: [String: String]
  /// Os nomes que têm uma marca. Em "Captura de Imagem", a palavra solta é comum: "abre a imagem" não é esse app.
  private let brands: [(words: [String], app: String)]

  init(_ names: [String]) {
    byFoldedName = Dictionary(names.map { (fold($0), $0) }, uniquingKeysWith: { first, _ in first })
    brands = byFoldedName.map { (words($0.key), $0.value) }.filter { Set($0.0).isDisjoint(with: ["de", "do", "da", "dos", "das", "as"]) }
  }

  func exact(_ spoken: String) -> String? { byFoldedName[fold(spoken)] }

  /// O nome inteiro; senão o único app com essas palavras no nome; senão o único que soa quase igual.
  func closest(to spoken: String) -> String? {
    if let app = byFoldedName[fold(spoken)] { return app }
    let spokenWords = words(spoken)
    guard !spokenWords.isEmpty else { return nil }
    // A marca costuma vir no fim ("Google Chrome"); senão, no começo ("Visual Studio"). Entre dois apps, decide o modelo.
    let ending = brands.filter { $0.words.suffix(spokenWords.count) == spokenWords[...] }
    let matches = ending.isEmpty ? brands.filter { $0.words.starts(with: spokenWords) } : ending
    if !matches.isEmpty { return matches.count == 1 ? matches[0].app : nil }
    return soundalike(of: spoken)
  }

  /// Só vale para abrir: um clique errado pode não ter volta.
  private func soundalike(of spoken: String) -> String? {
    let heard = letters(spoken)
    guard heard.count >= Self.shortestMisheard else { return nil }
    let distances = byFoldedName.compactMap { name, app -> (app: String, distance: Int)? in
      let nameLetters = letters(name)
      let distance = editDistance(heard, nameLetters)
      // Duas letras de diferença só quando o reconhecedor as engoliu ("Fder"); trocadas, já é outra palavra ("site", "Siri").
      let onlySwallowed = distance == 2 && nameLetters.count == heard.count + 2
      return distance <= 1 || onlySwallowed ? (app, distance) : nil
    }
    guard let closest = distances.map(\.distance).min() else { return nil }
    let matches = distances.filter { $0.distance == closest }
    return matches.count == 1 ? matches[0].app : nil
  }

  private static let shortestMisheard = 4
}
