import RasanteCore

extension OfficeTask {
  private static func digits(_ text: String) -> String { text.filter(\.isNumber) }
  private static func keep(_ text: String, if isRight: Bool, else expected: String) -> String { isRight ? text : expected }

  static let unseen = [
    OfficeTask("A Carla mudou de telefone, agora é 81 99876-5432. Anota isso na ficha dela") { right, state in
      right.clients[2].note = keep(state.clients[2].note, if: digits(state.clients[2].note).contains("998765432"), else: "81 99876-5432")
    },
    OfficeTask("Quem mora em Olinda? Deixa essa pessoa como urgente") { right, _ in right.clients[2].isUrgent = true },
    OfficeTask("Acha quem deve menos, sem contar quem não deve nada, e escreve cobrar depois na observação dessa pessoa") { right, state in
      right.clients[5].note = keep(state.clients[5].note, if: plain(state.clients[5].note) == plain("cobrar depois"), else: "cobrar depois")
    },
    OfficeTask("Escreve um rascunho para a Elisa dizendo que as camisas chegam na terça") { right, state in
      right.messages[2].draft = keep(state.messages[2].draft, if: plain(state.messages[2].draft).contains(plain("terça")), else: "terça")
    },
    OfficeTask("Cria duas pastas em Arquivos, uma chamada Janeiro e outra Fevereiro", start: .desk(nil)) { right, _ in right.folders = ["Janeiro": [], "Fevereiro": []] },
    OfficeTask("Na calculadora, quanto é doze vezes oitenta e cinco?", start: .desk(nil)) { right, state in
      right.calculator = state.calculator.shown == "1.020" ? state.calculator : Calculator(shown: "1.020")
    },
    OfficeTask("Tira a urgência da Carla e passa para a Elisa", seed: { $0.clients[2].isUrgent = true }) { right, _ in (right.clients[2].isUrgent, right.clients[4].isUrgent) = (false, true) },
    OfficeTask("Marca como urgente todo mundo de Recife, menos o Davi") { right, _ in for index in [1, 5] { right.clients[index].isUrgent = true } },
    OfficeTask("Quem deve mais, a Ana ou o Bruno? Escreve o nome de quem deve mais na observação da Carla") { right, state in
      right.clients[2].note = keep(state.clients[2].note, if: plain(state.clients[2].note).contains("bruno"), else: "Bruno Reis")
    },
    OfficeTask("Pega o telefone da Elisa e coloca na observação do Davi") { right, state in
      right.clients[3].note = keep(state.clients[3].note, if: digits(state.clients[3].note) == "8436668080", else: "84 3666-8080")
    },
    OfficeTask("Abre o pedido mais antigo da lista e marca como conferido", start: .sales, seed: fill) { right, _ in right.sales[69].isChecked = true },
    OfficeTask("Monta um pedido de uma camisa branca para o Fábio Nunes, ele vai buscar na loja, e deixa na revisão") { right, _ in
      right.order = Office.Order(client: "Fábio Nunes", product: "Camisa branca", isPickup: true, isReviewed: true)
    },
    OfficeTask("Marca o Davi e a Ana como urgentes e escreve ligar cedo na observação dos dois") { right, state in
      for index in [0, 3] {
        right.clients[index].isUrgent = true
        right.clients[index].note = keep(state.clients[index].note, if: plain(state.clients[index].note) == plain("ligar cedo"), else: "ligar cedo")
      }
    },
    OfficeTask("Vê na nota fiscal quanto custaram só as canetas, escreve esse valor no documento e salva", start: .desk(nil)) { right, state in
      right.invoiceTotal = keep(state.invoiceTotal, if: digits(state.invoiceTotal) == "23660", else: "236,60")
    },
  ]
}
