import Foundation
import Testing
@testable import RasanteCore

struct Dice: RandomNumberGenerator {
  var state: UInt64

  mutating func next() -> UInt64 {
    state &+= 0x9E37_79B9_7F4A_7C15
    var mixed = state
    mixed = (mixed ^ (mixed >> 30)) &* 0xBF58_476D_1CE4_E5B9
    mixed = (mixed ^ (mixed >> 27)) &* 0x94D0_49BB_1331_11EB
    return mixed ^ (mixed >> 31)
  }
}

private struct Board {
  let header: [String], footer: [String], rows: [[String]], size: Int

  init(using dice: inout Dice) {
    let people = ["Ana Lima", "Bruno Reis", "Carla Dias", "Davi Rocha", "Elisa Prado", "Fábio Nunes", "Gil Moura", "Helena Sá"], states = ["Pago", "Pendente", "Vencido"]
    let count = Int.random(in: 20...90, using: &dice), hasCode = Bool.random(using: &dice), hasState = Bool.random(using: &dice), hasPrice = !hasCode || Bool.random(using: &dice)
    header = (0..<Int.random(in: 0...14, using: &dice)).map { "Menu \($0)" }
    footer = (0..<Int.random(in: 0...3, using: &dice)).map { "Rodapé \($0)" }
    size = Int.random(in: 4...12, using: &dice)
    rows = (0..<count).map { row in
      (hasCode ? ["Pedido \(2000 - row)"] : []) + [people.randomElement(using: &dice)!] + (hasState ? [states.randomElement(using: &dice)!] : []) + (hasPrice ? ["R$ \(row * 37 + Int.random(in: 1...30, using: &dice)),00"] : [])
    }
  }

  var lowest: Int { rows.count - size }

  func page(_ top: Int, notices: Int = 0, changed: Set<Int> = []) -> Snapshot {
    func fixed(_ labels: [String], _ base: Int) -> [ScreenElement] { labels.enumerated().map { ScreenElement(ref: base - $0.offset, role: "link", label: $0.element) } }
    let cells = (top..<min(top + size, rows.count)).flatMap { row in
      rows[row].enumerated().map { ScreenElement(ref: row * 100 + $0.offset, role: $0.offset == 0 ? "button" : "text", label: changed.contains(row) && $0.offset > 0 && $0.offset == rows[row].count - 1 ? "Conferido" : $0.element) }
    }
    return Snapshot(appID: "local.loja", appName: "Loja", windowTitle: "Pedidos", elements: fixed(header, -1) + fixed((0..<notices).map { "Aviso \($0)" }, -50) + cells + fixed(footer, -80))
  }

  func pages(from top: Int, _ direction: ScrollDirection, _ turns: Int, by step: Int) -> [Int] {
    var tops = [top]
    for _ in 0..<turns {
      let next = max(0, min(lowest, tops[tops.count - 1] + (direction == .down ? step : -step)))
      if next == tops[tops.count - 1] { break }
      tops.append(next)
    }
    return tops
  }
}

struct ListingTests {
  private func page(_ title: String, _ labels: [String]) -> Snapshot {
    Snapshot(appID: "local.loja", appName: "Loja", windowTitle: title, elements: (["Clientes"] + labels).enumerated().map { ScreenElement(ref: $0.offset, role: "button", label: $0.element) })
  }

  private func way(_ list: Listing, _ screen: Snapshot, _ item: String) -> ScrollDirection? {
    list.rows.firstIndex { $0.label == item }.flatMap { list.way(from: screen, to: $0) }
  }

  @Test func theWayIsOnlyKnownInsideTheListThatWasRolled() {
    let list = Listing([page("Pedidos", ["1", "2", "3", "4"]), page("Pedidos", ["4", "5", "6", "7"]), page("Pedidos", ["7", "8", "9", "10"])], .down)
    #expect(list.rows.map(\.label) == (1...10).map(String.init))
    #expect(way(list, page("Pedidos", ["3", "4", "5", "6"]), "9") == .down)
    #expect(way(list, page("Pedidos", ["3", "4", "5", "6"]), "7") == .down)
    #expect(way(list, page("Pedidos", ["5", "6", "7", "8"]), "4") == .up)
    #expect(way(list, page("Pedidos", ["5", "6", "7", "8"]), "1") == .up)
    #expect(way(list, page("Pedidos", ["5", "6", "8", "9"]), "7") == nil)
    #expect(way(list, page("Pedidos", ["5", "6", "7", "8"]), "Clientes") == nil)
    #expect(way(list, page("Pedidos", []), "9") == nil)
    #expect(way(list, page("Faturas", ["3", "4", "5", "6"]), "9") == nil)
    #expect(way(list, page("Pedidos", ["3", "4", "a", "b", "c"]), "9") == nil)
  }

  @Test func eachRowIsKnownOnceHoweverTheListWasRolled() {
    let pages = [1...10, 9...18, 17...26].map { page("Pedidos", $0.map { "Pedido \($0)" }) }, whole = (1...26).map { "Pedido \($0)" }
    #expect(Listing(pages, .down).rows.map(\.label) == whole)
    #expect(Listing(pages.reversed(), .up).rows.map(\.label) == whole)
    var lists: [Listing] = []
    lists.remember(Array(pages.prefix(2)), .down)
    lists.remember(Array(pages.suffix(2)), .down)
    lists.remember(pages.reversed(), .up)
    #expect(lists.map { $0.rows.map(\.label) } == [whole])
    lists.remember([page("Pedidos", (60...69).map { "Fatura \($0)" }), page("Pedidos", (68...77).map { "Fatura \($0)" })], .down)
    #expect(lists.map(\.rows.count) == [26, 18])
    lists.remember(Array(pages.prefix(2)), .right)
    #expect(lists.count == 2)
  }

  @Test func aRowThatRepeatsANameIsToldFromTheOther() {
    var dice = Dice(state: 24), known = 0, asked = 0, ways = 0, away = 0
    for _ in 0..<300 {
      let board = Board(using: &dice), step = Int.random(in: max(1, board.size / 2)...board.size, using: &dice)
      var lists: [Listing] = [], seen: Set<Int> = [], top = Int.random(in: 0...board.lowest, using: &dice), changed: Set<Int> = []
      for _ in 0..<Int.random(in: 1...3, using: &dice) {
        let direction = Bool.random(using: &dice) ? ScrollDirection.down : .up, tops = board.pages(from: top, direction, Int.random(in: 1...6, using: &dice), by: step)
        guard tops.count > 1 else { continue }
        lists.remember(tops.map { board.page($0, changed: changed) }, direction)
        tops.forEach { seen.formUnion($0..<$0 + board.size) }
        top = tops[tops.count - 1]
        if Bool.random(using: &dice) { changed.insert(Int.random(in: top..<top + board.size, using: &dice)) }
      }
      guard let list = lists.last else { continue }
      let now = Int.random(in: 0...board.lowest, using: &dice), notices = Int.random(in: 0...2, using: &dice), screen = board.page(now, notices: notices, changed: changed)
      let isWithin = (now..<now + board.size).allSatisfy(seen.contains)
      for item in screen.elements where item.ref >= 0 {
        let row = item.ref / 100, isPlain = isWithin && changed.isDisjoint(with: row - 1...row + 1) && (row > now || notices == 0)
        asked += isPlain ? 1 : 0
        guard let place = list.index(of: item, on: screen) else { continue }
        known += isPlain ? 1 : 0
        #expect(list.rows[place].ref == item.ref)
      }
      for goal in list.rows.indices {
        let row = list.rows[goal].ref / 100, isAway = !(now..<now + board.size).contains(row)
        away += isWithin && isAway ? 1 : 0
        guard let way = list.way(from: screen, to: goal) else { continue }
        ways += isWithin && isAway ? 1 : 0
        #expect(isAway ? way == (row < now ? .up : .down) : board.rows[row].count > 1)
      }
    }
    #expect(asked > 2000 && known * 100 >= asked * 90)
    #expect(away > 2000 && ways * 100 >= away * 90)
  }
}
