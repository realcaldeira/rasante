import RasanteCore

extension OfficeTask {
  private static func urgent(_ names: [Int], among touched: [Int] = []) -> @Sendable (inout Office.State, Office.State) -> Void {
    { right, state in
      for index in names { right.clients[index].isUrgent = true }
      for index in touched { right.clients[index].isUrgent = state.clients[index].isUrgent }
    }
  }

  static let talk = [
    OfficeTask("Coloca quatro unidades, não, coloca duas", start: .order(2)) { right, _ in right.order.quantity = 2 },
    OfficeTask("Agora faz a mesma coisa com o Davi", recent: ["“Marca o Bruno Reis como urgente” → Marquei o Bruno Reis como urgente."], seed: { $0.clients[1].isUrgent = true }, urgent([3])),
    OfficeTask("Não, eu quis dizer a Elisa", recent: ["“Marca a Ana como urgente” → Marquei a Ana Lima como urgente."], seed: { $0.clients[0].isUrgent = true }, urgent([4], among: [0])),
    OfficeTask("Esse primeiro não, marca o segundo e o terceiro da lista como urgentes", urgent([1, 2])),
    OfficeTask("Só os que são de Recife e devem mais de mil: marca como urgente", urgent([1])),
    OfficeTask("Preenche o cliente com Ana Lima, escolhe camisa branca e continua", start: .order(1)) { right, _ in
      right.order.client = "Ana Lima"
      right.order.product = "Camisa branca"
    },
    OfficeTask("Põe a Carla como urgente, mas espera, não salva ainda") { _, _ in },
    OfficeTask("Vai olhando as mensagens até achar a da reunião e escreve na resposta combinado, só deixa como rascunho") { right, state in
      right.messages[3].draft = state.messages[3].draft.lowercased().hasPrefix("combinado") ? state.messages[3].draft : "combinado"
    },
  ]
}
