import Foundation
import Testing
@testable import RasanteCore

struct TrailTests {
  private struct Dice: RandomNumberGenerator {
    var state: UInt64
    mutating func next() -> UInt64 {
      state = state &* 6_364_136_223_846_793_005 &+ 1_442_695_040_888_963_407
      return state ^ (state >> 29)
    }
  }

  private func screen(_ labels: [String]) -> Snapshot {
    Snapshot(appID: "local.loja", appName: "Loja", windowTitle: "Pedidos", elements: labels.enumerated().map { ScreenElement(ref: $0.offset, role: "text", label: $0.element) })
  }

  private func table(_ dice: inout Dice) -> [[String]] {
    let cities = ["Recife", "Natal", "Olinda"], states = ["Pago", "Aberto"], cells = Int.random(in: 1...4, using: &dice), startsWithState = Bool.random(using: &dice)
    return (0..<Int.random(in: 30...70, using: &dice)).map { row in
      let all = ["Pedido \(row)", cities.randomElement(using: &dice)!, states.randomElement(using: &dice)!, cities.randomElement(using: &dice)!]
      let kept = Array(all.prefix(cells))
      return startsWithState ? [states.randomElement(using: &dice)!] + kept : kept
    }
  }

  @Test(arguments: 0..<400) func everyCellPassesByOnce(seed: Int) {
    var dice = Dice(state: UInt64(seed) &* 977 &+ 13)
    let table = table(&dice), header = ["Pedidos", "Recife"].prefix(Int.random(in: 0...2, using: &dice)), footer = ["Pago", "Total"].prefix(Int.random(in: 0...2, using: &dice))
    let shown = Int.random(in: 5...20, using: &dice), stride = Int.random(in: 1..<shown, using: &dice), isUpward = seed % 2 == 1
    func page(_ place: Int) -> Snapshot { screen(header + table[place..<min(place + shown, table.count)].flatMap(\.self) + footer) }
    let last = table.count - shown
    var places = Array(Swift.stride(from: 0, to: last, by: stride)) + [last]
    if isUpward { places.reverse() }
    let end = table[places.last!..<(places.last! + shown)].flatMap(\.self), passed = trail(isUpward ? .up : .down, places.map(page)).map(\.label)
    let whole = header + table.flatMap(\.self) + footer, extra = passed.count + end.count + (isUpward ? header : footer).count - whole.count
    #expect((0..<table[0].count).contains(extra))
    #expect((isUpward ? header + end + passed.dropFirst(max(0, extra)) : passed.dropLast(max(0, extra)) + end + footer) == whole)
  }

  private func trail(_ direction: ScrollDirection, _ pages: [Snapshot], isWhole: Bool = true, without known: [Snapshot] = []) -> [ScreenElement] {
    var trail = Trail(direction, from: pages[0], isWhole: isWhole)
    pages.dropFirst().forEach { trail.add($0) }
    return trail.rows(without: known)
  }

  @Test func nothingIsLostWhenTwoPagesShareNothing() {
    let passed = trail(.down, [screen(["Pedido 1", "Recife", "Pedido 2", "Recife"]), screen(["Pedido 3", "Recife", "Pedido 4", "Recife"])])
    #expect(passed.map(\.label) == ["Pedido 1", "Recife", "Pedido 2", "Recife"])
  }

  @Test func onlyTheNewestRowsStayWhenTheyDoNotFit() {
    func page(_ place: Int) -> Snapshot { screen((place..<(place + 20)).map { "Pedido \($0) de um cliente com um nome bem comprido" }) }
    let rows = trail(.down, Swift.stride(from: 0, through: 1998, by: 18).map(page), isWhole: false)
    #expect(rows.last?.label == "Pedido 1997 de um cliente com um nome bem comprido")
    #expect(rows.count > 50 && rows.count < 400)
  }

  @Test func whatWasAlreadyRememberedIsNotRepeated() {
    let known = screen((0..<50).map { "Pedido \($0)" })
    func rows(_ rows: Range<Int>) -> [String] { trail(.up, [screen(rows.map { "Pedido \($0)" }), screen(["Outra coisa"])], without: [known]).map(\.label) }
    #expect(rows(28..<60) == (50..<60).map { "Pedido \($0)" })
    #expect(rows(10..<30) == [])
    #expect(rows(60..<80) == (60..<80).map { "Pedido \($0)" })
  }

  @Test func aLoneCellThatLooksTheSameIsNotForgotten() {
    let passed = trail(.down, [screen(["Pedido 7", "Recife"]), screen(["Outra coisa"])], without: [screen(["Pedido 1", "Recife"])])
    #expect(passed.map(\.label) == ["Pedido 7", "Recife"])
  }
}
