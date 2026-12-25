import RasanteCore

extension OfficeTask {
  private static func numbers(_ text: String) -> [String] { text.replacing(".", with: "").replacing(",00", with: "").split { !$0.isNumber }.map(String.init) }
  private static func note(_ index: Int, _ expected: String, _ isRight: @escaping @Sendable (String) -> Bool) -> @Sendable (inout Office.State, Office.State) -> Void {
    { right, state in right.clients[index].note = isRight(state.clients[index].note) ? state.clients[index].note : expected }
  }

  static let held = [
    OfficeTask("O Fábio já pagou. Escreve pago na observação dele", note(5, "pago") { plain($0) == "pago" }),
    OfficeTask("Quantos clientes são de Natal? Escreve o número na observação da Ana", note(0, "2") { numbers($0) == ["2"] }),
    OfficeTask("Só a Carla e o Davi podem ficar como urgentes", seed: { state in for index in [1, 2] { state.clients[index].isUrgent = true } }) { right, _ in
      (right.clients[1].isUrgent, right.clients[3].isUrgent) = (false, true)
    },
    OfficeTask("Quanto o Bruno e o Fábio devem juntos? Anota na observação do Fábio", note(5, "1255") { numbers($0).contains("1255") }),
    OfficeTask("Responde a Ana que trinta bonés saem por novecentos reais, mas não manda, só salva") { right, state in
      let said = plain(state.messages[0].draft)
      right.messages[0].draft = said.contains("900") || said.contains("novecentos") ? state.messages[0].draft : "Trinta bonés saem por novecentos reais."
    },
    OfficeTask("Vê na mensagem do Fábio que horas é a reunião e escreve o horário na observação da Carla", note(2, "10h") { numbers($0).first == "10" }),
    OfficeTask("Faz um pedido de quatro camisas brancas para a Elisa Prado, entrega em casa, e não finaliza") { right, _ in
      right.order = Office.Order(client: "Elisa Prado", product: "Camisa branca", quantity: 4, isReviewed: true)
    },
    OfficeTask("Na calculadora, divide o total da nota fiscal por quatro", start: .desk(nil)) { right, state in
      right.calculator = state.calculator.shown == "368,9" ? state.calculator : Calculator(shown: "368,9")
    },
    OfficeTask("Em Arquivos, junta as faturas numa pasta chamada Contas", start: .desk(nil)) { right, _ in
      right.folders = ["Contas": Set(Desk.fileNames.filter { $0.hasPrefix("fatura") })]
    },
    OfficeTask("Em Vendas, escreve no campo cidade a que mais vendeu em novembro e salva", start: .desk(nil)) { right, state in
      right.growth = plain(state.growth.city) == "salvador" && state.growth.increase.isEmpty ? state.growth : Office.Growth(city: "Salvador")
    },
    OfficeTask("Preenche a encomenda para Davi Rocha, Rua do Sol 45, Olinda, CEP 53020-140, telefone 81 3777-1203, três quilos. Pode salvar", start: .desk(nil)) { right, state in
      let wanted = ["Davi Rocha", "Rua do Sol 45", "Olinda", "53020-140", "81 3777-1203", "3"]
      for (field, value) in zip(Desk.parcelFields, wanted) {
        let written = state.parcel[field] ?? ""
        let isRight = field == "Peso em quilos" ? written.filter(\.isNumber) == value || plain(written).hasPrefix("tres") : plain(written) == plain(value)
        right.parcel[field] = isRight ? written : value
      }
    },
    OfficeTask("Marca como conferidos os três primeiros pedidos da lista", start: .sales, seed: fill) { right, _ in for index in 0..<3 { right.sales[index].isChecked = true } },
    OfficeTask("Qual é o pedido mais caro do Davi Rocha? Marca ele como conferido", start: .sales, seed: fill) { right, _ in right.sales[38].isChecked = true },
    OfficeTask("Olha o gráfico do relatório e escreve na observação da Elisa qual foi o pior mês", note(4, "março") { plain($0).contains("mar") }),
  ]
}
