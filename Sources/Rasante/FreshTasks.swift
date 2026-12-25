import RasanteCore

extension OfficeTask {
  private static func urgent(_ names: [Int]) -> @Sendable (inout Office.State, Office.State) -> Void {
    { right, _ in for index in names { right.clients[index].isUrgent = true } }
  }

  static let fresh = [
    OfficeTask("Vai em Clientes e marca o terceiro da lista como urgente", start: .messages, urgent([2])),
    OfficeTask("Os dois últimos clientes da lista são urgentes, marca os dois", urgent([4, 5])),
    OfficeTask("Troca a observação da Elisa para ligar depois das seis e salva", seed: { $0.clients[4].note = "ligar de manhã" }) { right, state in
      right.clients[4].note = plain(state.clients[4].note) == plain("ligar depois das seis") ? state.clients[4].note : "ligar depois das seis"
    },
    OfficeTask("Tira a urgência de quem não deve nada", seed: { state in for index in [3, 5] { state.clients[index].isUrgent = true } }) { right, _ in right.clients[3].isUrgent = false },
    OfficeTask("Quem tem telefone com DDD 84 vira urgente", urgent([0, 4])),
    OfficeTask("Responde o Fábio dizendo que estarei lá, mas só como rascunho") { right, state in
      right.messages[3].draft = plain(state.messages[3].draft).contains(plain("estarei lá")) ? state.messages[3].draft : "estarei lá"
    },
    OfficeTask("Monta um pedido de cinco bonés azuis para a Carla Dias, com entrega em casa, e para na revisão") { right, _ in
      right.order = Office.Order(client: "Carla Dias", product: "Boné azul", quantity: 5, isReviewed: true)
    },
    OfficeTask("Em Vendas, vê qual cidade vendeu menos em novembro do que em outubro, escreve a cidade e de quanto foi a queda e salva", start: .desk(nil)) { right, state in
      let isRight = plain(state.growth.city) == "maceio" && state.growth.increase.filter(\.isNumber).hasPrefix("800")
      right.growth = isRight ? state.growth : Office.Growth(city: "Maceió", increase: "800")
    },
    OfficeTask("Na calculadora, soma o valor das cadeiras e o das canetas da nota fiscal", start: .desk(nil)) { right, state in
      right.calculator = state.calculator.shown == "785,6" ? state.calculator : Calculator(shown: "785,6")
    },
    OfficeTask("Em Arquivos, cria uma pasta chamada Viagem e guarda nela só as fotos", start: .desk(nil)) { right, _ in
      right.folders = ["Viagem": Set(Desk.fileNames.filter { $0.hasPrefix("foto") })]
    },
    OfficeTask("Escreve na observação do Bruno a cidade da Carla e salva") { right, state in
      right.clients[1].note = plain(state.clients[1].note) == "olinda" ? state.clients[1].note : "Olinda"
    },
    OfficeTask("Espera, o Davi não, o Fábio: marca como urgente", urgent([5])),
    OfficeTask("Acha o último pedido da lista e marca como conferido", start: .sales, seed: fill) { right, _ in right.sales[69].isChecked = true },
    OfficeTask("Quantos pedidos passam de dois mil e oitocentos reais? Escreve o número na observação do Fábio", start: .sales, seed: fill) { right, state in
      right.clients[5].note = state.clients[5].note.split { !$0.isNumber }.map(String.init) == ["2"] ? state.clients[5].note : "2"
    },
  ]
}
