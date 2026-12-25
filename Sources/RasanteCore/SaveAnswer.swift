enum SaveAnswer: Sendable, Equatable {
  case kept, refused(String)

  private static let mostNews = 4
  private static let keptWords: Set = [
    "salvo", "salva", "salvos", "salvas", "gravado", "gravada", "gravados", "gravadas", "guardado", "guardada", "guardados", "guardadas",
    "atualizado", "atualizada", "atualizados", "atualizadas", "sucesso", "saved", "updated", "success", "successfully",
  ]
  private static let hopes: Set = [
    "salvar", "salvei", "salvou", "gravar", "gravei", "gravou", "guardar", "consegui", "conseguimos", "possivel", "permitido", "permissao", "autorizado", "certo", "conexao",
    "save", "connection", "possible", "allowed", "permission",
  ]
  private static let denials: Set = ["nao", "sem", "nenhum", "nenhuma", "not", "never", "without", "t", "0"]
  private static let refusals: Set = [
    "erro", "erros", "errado", "falha", "falhou", "problema", "problemas", "preencha", "informe", "corrija", "tente", "impossivel", "negado", "negada",
    "obrigatorio", "obrigatoria", "obrigatorios", "obrigatorias", "invalido", "invalida", "invalidos", "invalidas",
    "error", "errors", "failed", "failure", "problem", "wrong", "required", "missing", "invalid", "denied", "unable", "cannot", "try", "offline",
  ]

  init?(on screen: Snapshot, after before: Snapshot, since passed: [Snapshot] = [], refusals: Set<[String]> = []) {
    let there = Set(before.elements.map { words($0.label) }), known = there.union(passed.flatMap(\.elements).map { words($0.label) }).subtracting(refusals)
    let texts = screen.elements.filter { $0.role == "text" }.map(\.label), news = texts.filter { !known.contains(words($0)) }
    guard news.count <= Self.mostNews || screen.elements.contains(where: OpenEnd.isLast) else { return nil }
    if let refusal = news.first(where: { Self.isKept(in: $0) == false }) {
      self = .refused(refusal)
    } else if texts.contains(where: { !there.contains(words($0)) && Self.isKept(in: $0) == true }) {
      self = .kept
    } else { return nil }
  }

  private static func isKept(in text: String) -> Bool? {
    for said in text.sentences {
      if refuses(said) { return false }
      if !keptWords.isDisjoint(with: said) { return true }
    }
    return nil
  }

  private static func refuses(_ said: [String]) -> Bool {
    said.indices.contains { place in
      if refusals.contains(said[place]) { return place == 0 || !denials.contains(said[place - 1]) }
      return (keptWords.contains(said[place]) || hopes.contains(said[place])) && !denials.isDisjoint(with: said[..<place].suffix(3))
    }
  }
}
