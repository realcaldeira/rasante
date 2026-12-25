extension OfficeTask {
  private static func keep(_ text: String, if isRight: Bool, else expected: String) -> String { isRight ? text : expected }
  private static func says(_ text: String, _ words: [String], but others: [String] = []) -> Bool {
    let text = plain(text)
    return words.allSatisfy(text.contains) && !others.contains(where: text.contains)
  }
  private static func cents(_ text: String) -> [Int] {
    let digits = [("quarenta e cinco", "45"), ("quarenta", "40"), ("cinco", "5")].reduce(text.lowercased()) { $0.replacing($1.0, with: $1.1) }
    return digits.matches(of: /(\d+(?:\.\d{3})*)(?:[.,](\d{1,2}))?(?!\d)/).compactMap { Int($0.1.replacing(".", with: "") + "\($0.2 ?? "")00".prefix(2)) }
  }

  static let sealed = [
    OfficeTask("O peso da encomenda está errado, são cinco quilos. Arruma pra mim", start: .desk(nil), seed: { state in
      state.parcel = Dictionary(uniqueKeysWithValues: zip(Desk.parcelFields, ["Elisa Prado", "Rua das Palmeiras 88", "Natal", "59020-300", "84 3666-8080", "3"]))
    }) { right, state in
      let weight = state.parcel["Peso em quilos"] ?? ""
      right.parcel["Peso em quilos"] = keep(weight, if: cents(weight) == [5_00], else: "5")
    },
    OfficeTask("Ficaram duas fotos fora da pasta Álbum. Bota elas lá também", start: .desk(nil), seed: { $0.folders = ["Álbum": ["foto-praia.jpg"]] }) { right, _ in
      right.folders = ["Álbum": Set(Desk.fileNames.filter { $0.hasPrefix("foto") })]
    },
    OfficeTask("Quanto fica oitocentos reais com quinze por cento de desconto? Faz aí na calculadora", start: .desk(nil)) { right, state in
      right.calculator = state.calculator.shown == "680" ? state.calculator : Calculator(shown: "680")
    },
    OfficeTask("Anota aí que a Carla só atende de tarde") { right, state in
      right.clients[2].note = keep(state.clients[2].note, if: says(state.clients[2].note, ["tarde"], but: ["naoatendedetarde", "naoatendeatarde", "maistarde"]), else: "Só atende de tarde")
    },
    OfficeTask("O Bruno fez um pedido por mensagem. Monta do jeito que ele quer e para na revisão", seed: { state in
      state.messages.append(Office.Message(from: "Bruno Reis", subject: "Pedido", text: "Oi! Quero 3 camisas brancas. Passo na loja para buscar."))
    }) { right, state in
      let client = keep(state.order.client, if: says(state.order.client, ["bruno"]), else: "Bruno Reis")
      right.order = Office.Order(client: client, product: "Camisa branca", quantity: 3, isPickup: true, isReviewed: true)
    },
    OfficeTask("Deixa como urgente todo cliente que ainda não me mandou mensagem") { right, _ in for index in [1, 2] { right.clients[index].isUrgent = true } },
    OfficeTask("Faz uma pasta com o nome da loja da nota fiscal e guarda a fatura de outubro nela", start: .desk(nil)) { right, state in
      right.folders = [state.folders.keys.first { plain($0) == "papelariacentral" } ?? "Papelaria Central": ["fatura-outubro.pdf"]]
    },
    OfficeTask("Vê nas mensagens se a nota do Davi chegou. Se não chegou, deixa ele como urgente. Se chegou, escreve nota entregue na observação dele") { right, state in
      right.clients[3].note = keep(state.clients[3].note, if: says(state.clients[3].note, ["nota", "entregue"], but: ["naoentregue", "naofoientregue"]), else: "Nota entregue")
    },
    OfficeTask("Vou devolver essas cadeiras. Quanto fica a nota sem elas? Escreve no documento", start: .desk(.invoice)) { right, state in
      right.calculator = state.calculator
      right.invoiceTotal = keep(state.invoiceTotal, if: cents(state.invoiceTotal).contains(926_60), else: "926,60")
    },
    OfficeTask("Que cidade quase dobrou as vendas de outubro pra novembro? Escreve só o nome dela e salva", start: .desk(nil)) { right, state in
      right.calculator = state.calculator
      right.growth = Office.Growth(city: keep(state.growth.city, if: plain(state.growth.city) == "olinda", else: "Olinda"))
    },
    OfficeTask("Dos três primeiros meses do ano, qual vendeu mais? Olha no gráfico, escreve no relatório e salva") { right, state in
      right.bestMonth = keep(state.bestMonth, if: says(state.bestMonth, ["fev"], but: ["abr"]), else: "Fevereiro")
    },
    OfficeTask("Fala pra Elisa que cada camisa sai por quarenta, quer dizer, quarenta e cinco reais. Mas não manda, só deixa salvo") { right, state in
      let draft = state.messages[2].draft, prices = cents(draft)
      right.messages[2].draft = keep(draft, if: prices.contains(45_00) && !prices.contains(40_00), else: "Cada camisa sai por R$ 45,00.")
    },
    OfficeTask("Acrescenta aqui que ele viaja na sexta, mas sem apagar o que já está escrito", start: .client(1), seed: { $0.clients[1].note = "Prefere boleto" }) { right, state in
      let note = state.clients[1].note
      right.clients[1].note = keep(note, if: ["viaj", "viag"].contains { says(note, ["prefereboleto", $0, "sexta"], but: ["naoviaja", "naovai"]) }, else: "Prefere boleto. Viaja na sexta.")
    },
    OfficeTask("O pedido 918 atrasou. Descobre de quem é e deixa essa pessoa como urgente", start: .sales, seed: fill) { right, _ in right.clients[3].isUrgent = true },
  ]
}
