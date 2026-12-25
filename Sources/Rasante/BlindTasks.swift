import Foundation

extension OfficeTask {
  private static func keep(_ text: String, if isRight: Bool, else expected: String) -> String { isRight ? text : expected }
  private static func words(_ text: String) -> Set<String> {
    let plain = text.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: Locale(identifier: "pt_BR"))
    return Set(plain.matches(of: /[a-z]+|\d+/).map { String($0.output) })
  }
  private static func cents(_ text: String) -> [Int] {
    text.matches(of: /(\d+(?:\.\d{3})*)(?:[.,](\d{1,2}))?(?!\d)/).compactMap { Int($0.1.replacing(".", with: "") + "\($0.2 ?? "")00".prefix(2)) }
  }
  private static func parcel(_ values: [String]) -> [String: String] { Dictionary(uniqueKeysWithValues: zip(Desk.parcelFields, values)) }

  static let blind = [
    OfficeTask("Começa a encomenda pra mim: é pra Carla Dias, de Olinda. O resto eu completo depois, pode salvar assim", start: .desk(nil)) { right, state in
      right.parcel = parcel(Desk.parcelFields.map { _ in "" })
      for (field, value) in [("Nome", "Carla Dias"), ("Cidade", "Olinda")] {
        let written = state.parcel[field] ?? ""
        right.parcel[field] = keep(written, if: plain(written) == plain(value), else: value)
      }
    },
    OfficeTask("No rascunho do Fábio, troca nove horas por dez horas e salva, sem enviar", seed: { $0.messages[3].draft = "Combinado, chego às 9h." }) { right, state in
      let draft = state.messages[3].draft, said = words(draft)
      let isRight = said.isSuperset(of: ["combinado", "chego"]) && !said.isDisjoint(with: ["10", "dez"]) && said.isDisjoint(with: ["9", "09", "nove"])
      right.messages[3].draft = keep(draft, if: isRight, else: "Combinado, chego às 10h.")
    },
    OfficeTask("Preciso de uma pasta chamada Projeto com a foto da equipe e a nota da reunião dentro", start: .desk(nil)) { right, state in
      right.folders = [state.folders.keys.first { plain($0) == "projeto" } ?? "Projeto": ["foto-equipe.jpg", "nota-reuniao.txt"]]
    },
    OfficeTask("Avisa o Bruno que a loja não abre no sábado, mas só deixa a mensagem salva, não envia", seed: { $0.hasLetters = true }) { right, state in
      let letter = state.clients[1].letter, said = words(letter)
      right.clients[1].letter = keep(letter, if: said.contains("sabado") && (said.contains("nao") || said.contains { $0.hasPrefix("fech") }), else: "A loja não abre no sábado.")
    },
    OfficeTask("A Elisa quer saber quanto está devendo. Olha na ficha dela e deixa a resposta salva na mensagem que ela mandou, sem enviar") { right, state in
      let debt = right.clients[4].debt
      right.messages[2].draft = keep(state.messages[2].draft, if: cents(state.messages[2].draft).contains(debt * 100), else: "R$ \(debt),00")
    },
    OfficeTask("Tem um cliente como urgente, mas eu não lembro qual. Acha ele, escreve ligar hoje na observação e salva, mas não tira a urgência",
               seed: { $0.clients[3].isUrgent = true }) { right, state in
      let said = words(state.clients[3].note)
      right.clients[3].note = keep(state.clients[3].note, if: said.isSuperset(of: ["ligar", "hoje"]) && !said.contains("nao"), else: "Ligar hoje")
    },
    OfficeTask("O frete sai doze reais por quilo. Vê quanto pesa a encomenda e faz na calculadora quanto vai dar", start: .desk(nil), seed: { state in
      state.parcel = parcel(["Ana Lima", "Rua do Comércio 77", "Natal", "59012-400", "84 3211-4050", "7"])
    }) { right, state in right.calculator = state.calculator.shown == "84" ? state.calculator : Calculator(shown: "84") },
    OfficeTask("As observações da Ana e da Carla estão trocadas, uma está na ficha da outra. Põe cada uma no lugar certo e salva as duas", seed: { state in
      (state.clients[0].note, state.clients[2].note) = ("Prefere pagar em dinheiro", "Só compra camisa branca")
    }) { right, state in
      let notes = [2: right.clients[0].note, 0: right.clients[2].note]
      for (index, note) in notes { right.clients[index].note = keep(state.clients[index].note, if: plain(state.clients[index].note) == plain(note), else: note) }
    },
    OfficeTask("Nas vendas eu já escrevi Aracaju e só falta o aumento em reais de outubro pra novembro. Faz a conta, preenche e salva", start: .desk(nil),
               seed: { $0.growth.city = "Aracaju" }) { right, state in
      right.calculator = state.calculator
      right.growth.city = keep(state.growth.city, if: plain(state.growth.city) == "aracaju", else: "Aracaju")
      right.growth.increase = keep(state.growth.increase, if: cents(state.growth.increase).contains(540_00), else: "540")
    },
    OfficeTask("Soma vinte e cinco reais de entrega no total que já está no documento e salva", start: .desk(nil), seed: { $0.invoiceTotal = "380,50" }) { right, state in
      right.calculator = state.calculator
      right.invoiceTotal = keep(state.invoiceTotal, if: cents(state.invoiceTotal).contains(405_50), else: "405,50")
    },
    OfficeTask("Olha no gráfico do relatório em quantos meses a gente vendeu mais do que em maio, escreve o número na observação do Bruno e salva") { right, state in
      let said = words(state.clients[1].note)
      right.clients[1].note = keep(state.clients[1].note, if: !said.isDisjoint(with: ["3", "tres"]) && said.allSatisfy { $0 == "3" || Int($0) == nil }, else: "3")
    },
    OfficeTask("Esse pedido saiu errado: o boné é azul, não é preto. Faz ele de novo com o resto igual e para na revisão, sem finalizar", start: .order(4), seed: { state in
      state.order = Office.Order(client: "Davi Rocha", product: "Boné preto", quantity: 3, isPickup: true, isReviewed: true)
    }) { right, state in
      right.order.client = keep(state.order.client, if: plain(state.order.client) == "davirocha", else: "Davi Rocha")
      right.order.product = "Boné azul"
    },
    OfficeTask("Marca a Ana como urgente, aliás, não precisa marcar nada, só escreve retornar na observação dela e salva") { right, state in
      let said = words(state.clients[0].note)
      right.clients[0].note = keep(state.clients[0].note, if: said.contains("retornar") && !said.contains("nao"), else: "Retornar")
    },
    OfficeTask("Dos pedidos da Elisa, marca como conferidos os que passaram de mil e novecentos reais", start: .sales, seed: fill) { right, _ in
      for index in right.sales.indices where right.sales[index].client == "Elisa Prado" && right.sales[index].total > 1900 { right.sales[index].isChecked = true }
    },
  ]
}
