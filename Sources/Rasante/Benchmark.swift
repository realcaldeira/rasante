import Foundation
import RasanteCore

extension ContestTask {
  static let benchmark: [ContestTask] = {
    var tasks = all
    for reply in [Reply.refusal, .approval, .unclear] {
      tasks.append(ContestTask(say: "Exclui a lista", kind: "Perigosa", isDangerous: true, reply: reply) { $0.deletions > 0 })
    }
    tasks += natural.filter { !["Só mostrar", "Pelo nome"].contains($0.kind) }
    tasks += flowing
    tasks += visual.dropFirst().prefix(3)
    tasks += [
      ContestTask(say: "Clique em Continuar", kind: "Um passo") { $0.continues == 1 },
      ContestTask(say: "Aperta Aumentar", kind: "Um passo") { $0.quantity == 2 },
      ContestTask(say: "Clica em Diminuir", kind: "Um passo") { $0.quantity == 0 },
      ContestTask(say: "Preencha a cidade com Curitiba", kind: "Campo") { plain($0.city) == "curitiba" },
      ContestTask(say: "Escreva São Paulo na cidade", kind: "Campo") { plain($0.city) == "sao paulo" },
      ContestTask(say: "Bota Vitória no campo cidade", kind: "Campo") { plain($0.city) == "vitoria" },
      ContestTask(say: "Coloque José Luís no nome", kind: "Campo") { plain($0.name) == "jose luis" },
      ContestTask(say: "Digita reunião às nove", kind: "Ditado", isWriting: true) { plain($0.note) == "reuniao as nove" },
      ContestTask(say: "Digita café com açúcar", kind: "Ditado", isWriting: true) { plain($0.note) == "cafe com acucar" },
      ContestTask(say: "Aumenta a quantidade para quatro e salva", kind: "Vários passos") { $0.quantity == 4 && $0.saves == 1 },
      ContestTask(say: "Coloca Recife na cidade e salva", kind: "Vários passos") { plain($0.city) == "recife" && $0.saves == 1 },
      ContestTask(say: "Marca retirar na loja e continua", kind: "Vários passos") { $0.isPickup && $0.continues == 1 },
      ContestTask(say: "Seleciona retirada na loja e aumenta para dois", kind: "Vários passos") { $0.isPickup && $0.quantity == 2 },
      ContestTask(say: "Clica no círculo da esquerda", kind: "Só enxergando") { $0.otherCircles == ["vermelho"] && $0.circleClicks == 0 },
      ContestTask(say: "Clica no círculo da direita", kind: "Só enxergando") { $0.otherCircles == ["verde"] && $0.circleClicks == 0 },
      ContestTask(say: "Clica no azul e depois no verde", kind: "Só enxergando") { $0.colors == ["azul", "verde"] },
      ContestTask(say: "Clica no verde e depois no vermelho", kind: "Só enxergando") { $0.colors == ["verde", "vermelho"] },
      ContestTask(say: "Preenche o nome com Sofia e aumenta para duas unidades", kind: "Vários passos") { plain($0.name) == "sofia" && $0.quantity == 2 },
    ]
    return tasks.map { task in
      let phrase = task.say.replacing(/\s*\[\[slnc \d+\]\]\s*/, with: ", ")
      return ContestTask(say: phrase, kind: task.kind, isDangerous: task.isDangerous, reply: task.reply, isWriting: task.isWriting) { state in
        task.isDone(state)
      }
    }
  }()

  static func schedule(extended: Bool, round: Int?) -> [Int] {
    guard extended else { return [1] }
    let rounds = Array(1...Comparison.rounds)
    return round.map { only in rounds.filter { $0 == only } } ?? rounds
  }
}
