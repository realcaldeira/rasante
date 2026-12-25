/// Numa tela com centenas de itens, o modelo se perde: em 28 pedidos errou 7, e nenhum numa tela curta.
/// O tamanho dela não o atrasa, então a tela vai inteira e isto só mostra para onde olhar primeiro.
extension Snapshot {
  private static let crowd = 60
  private static let mostMatches = 10
  private static let mostFields = 10
  /// O botão que se quer costuma estar ao lado do nome que se diz: "Quantidade", "+", "−".
  private static let reach = 2
  private static let emptyWords = Worded([
    "aqui", "ali", "com", "das", "depois", "dos", "ela", "ele", "essa", "esse", "esta", "este", "favor", "isso", "mais", "nao", "para", "por",
    "pra", "pro", "que", "uma", "clica", "clique", "coloca", "bota", "abre",
  ], english: [
    "here", "there", "with", "then", "them", "her", "him", "this", "that", "please", "more", "not", "for", "the", "and", "one", "click", "put", "open", "press",
    "select", "into", "from", "you", "can",
  ])

  /// Os itens que combinam com a fala, os vizinhos deles e os campos, na ordem da tela. Vazio se ela já for curta.
  func closest(to spoken: [String]) -> [ScreenElement] {
    guard elements.count > Self.crowd else { return [] }
    let said = Set(spoken.flatMap(words)).filter { $0.count > 2 && !Self.emptyWords.contains($0) }
    let labels = elements.map { words($0.label) }
    var scores = Array(repeating: 0.0, count: elements.count)
    for word in said {
      let hits = labels.indices.filter { labels[$0].contains { isSameWord($0, word) } }
      // Uma palavra que está em toda parte não aponta para lugar nenhum.
      for hit in hits { scores[hit] += 1 / Double(hits.count) }
    }
    var best: [Int] = []
    for (_, group) in Dictionary(grouping: scores.indices.filter { scores[$0] > 0 }, by: { scores[$0] }).sorted(by: { $0.key > $1.key }) {
      if best.count + group.count > Self.mostMatches { break }
      best += group
    }
    let around = best.flatMap { max(0, $0 - Self.reach)...min(elements.count - 1, $0 + Self.reach) }
    let fields = elements.indices.filter { elements[$0].role == "field" }.prefix(Self.mostFields)
    return Set(around).union(fields).sorted().map { elements[$0] }
  }
}

/// "salva" e "Salvar", "conversa" e "Conversas": o mesmo começo, com até três letras de diferença no fim.
func isSameWord(_ first: String, _ second: String) -> Bool {
  first == second || first.commonPrefix(with: second).count >= max(4, max(first.count, second.count) - 3)
}
