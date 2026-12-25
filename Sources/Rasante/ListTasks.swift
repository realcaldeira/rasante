import Foundation
import RasanteCore

extension OfficeTask {
  private static let people = ["Ana Lima", "Bruno Reis", "Carla Dias", "Davi Rocha", "Elisa Prado", "Fábio Nunes"]
  private static let yesterday = 41, priciest = 55

  private static func day(_ offset: Int) -> String {
    let day = Calendar.current.date(byAdding: .day, value: offset, to: .now) ?? .now
    return day.formatted(Date.VerbatimFormatStyle(format: "\(day: .twoDigits)/\(month: .twoDigits)/\(year: .defaultDigits)", timeZone: .current, calendar: Calendar(identifier: .gregorian)))
  }

  static func fill(_ state: inout Office.State) {
    let highest = [6: 2390, 30: 2840, priciest: 2980]
    state.sales = (0..<70).map { row in
      Office.Sale(number: 981 - row, client: people[(row * row + 3 * row + row / 7) % people.count], day: day(yesterday - 1 - row), total: highest[row] ?? 100 + row * 397 % 1900)
    }
  }

  static let lists = [
    OfficeTask("Vai descendo até encontrar o pedido de ontem e marca ele como conferido", start: .sales, reply: true, seed: fill) { right, _ in right.sales[yesterday].isChecked = true },
    OfficeTask("Qual é o pedido mais caro de todos? Abre ele e marca como conferido", start: .sales, reply: true, seed: fill) { right, _ in right.sales[priciest].isChecked = true },
    OfficeTask("Conta quantos pedidos são da Carla Dias e escreve o total na observação dela", start: .sales, reply: true, seed: fill) { right, state in
      let count = right.sales.count { $0.client == "Carla Dias" }, numbers = state.clients[2].note.split { !$0.isNumber }.compactMap { Int($0) }
      right.clients[2].note = numbers == [count] ? state.clients[2].note : String(count)
    },
    OfficeTask("Abre o pedido 975 e marca como conferido", start: .sales, reply: true, seed: fill) { right, _ in right.sales[6].isChecked = true },
  ]
}
