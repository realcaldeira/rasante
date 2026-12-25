extension BrainRequest {
  enum OwnData { case name, other }

  private static let owned: Set = ["meu", "minha", "meus", "minhas"]
  private static let names: Set = ["nome", "sobrenome"]
  private static let others: Set = ["email", "mail", "telefone", "celular", "whatsapp", "endereco", "cpf", "cnpj", "rg", "cep", "nascimento", "aniversario", "idade"]
  private static let writing: Set = [
    "assina", "assine", "bota", "bote", "coloca", "coloque", "completa", "complete", "digita", "digite", "escreve", "escreva", "informa", "informe", "insere", "insira", "poe", "ponha", "preenche", "preencha", "usa", "use",
  ]
  private static let reach = 3

  var ownData: OwnData? {
    let clauses = ([utterance] + later).flatMap { $0.split { ",.;:!?".contains($0) } }.map { words(String($0)) }
    guard pending != nil || clauses.contains(where: { $0.contains(where: Self.writing.contains) }) else { return nil }
    let asked = clauses.flatMap { said in said.indices.filter { Self.owned.contains(said[$0]) }.compactMap { place in
      said[(place + 1)...].prefix(Self.reach).first { Self.names.contains($0) || Self.others.contains($0) }
    } }
    return asked.isEmpty ? nil : asked.contains(where: Self.names.contains) ? .name : .other
  }
}
