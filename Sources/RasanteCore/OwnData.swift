extension BrainRequest {
  enum OwnData { case name, other }

  private static let owned = Worded(["meu", "minha", "meus", "minhas"], english: ["my"])
  private static let names = Worded(["nome", "sobrenome"], english: ["name", "surname"])
  private static let others = Worded(["email", "mail", "telefone", "celular", "whatsapp", "endereco", "cpf", "cnpj", "rg", "cep", "nascimento", "aniversario", "idade"], english: [
    "email", "mail", "phone", "telephone", "cell", "cellphone", "mobile", "whatsapp", "address", "zip", "passport", "birthday", "birthdate", "birth", "age", "ssn",
  ])
  private static let writing = Worded([
    "assina", "assine", "bota", "bote", "coloca", "coloque", "completa", "complete", "digita", "digite", "escreve", "escreva", "informa", "informe", "insere", "insira", "poe", "ponha", "preenche", "preencha", "usa", "use",
  ], english: ["put", "enter", "write", "type", "fill", "complete", "sign", "insert", "add", "use", "set"])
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
