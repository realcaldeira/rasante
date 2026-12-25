import Foundation
import Testing
@testable import RasanteCore

private actor LongList: Hands {
  private let rows: [String]
  private let shown: Int, stride: Int, loading: Duration
  private var place: Int, available: Int, reads = 0, reachedTheEnd: ContinuousClock.Instant?
  private(set) var scrolls = 0
  private let app: @Sendable (Int) -> String

  init(_ rows: [String], shown: Int = 10, stride: Int = 8, from place: Int = 0, available: Int? = nil, loading: Duration = .zero, app: @escaping @Sendable (Int) -> String = { _ in "local.loja" }) {
    (self.rows, self.shown, self.stride, self.place, self.loading, self.app) = (rows, shown, stride, place, loading, app)
    self.available = available ?? rows.count
  }

  func frontmostAppID() -> String { app(scrolls) }

  func snapshot() -> Snapshot {
    reads += 1
    if place + shown >= available, available < rows.count {
      let start = reachedTheEnd ?? .now
      reachedTheEnd = start
      if .now - start >= loading { (available, reachedTheEnd) = (min(rows.count, available + shown), nil) }
    }
    let page = rows[place..<min(place + shown, available)]
    let labels = ["Pedidos"] + page + ["Total do mês"]
    return Snapshot(appID: app(scrolls), appName: "Loja", windowTitle: "Pedidos", elements: labels.enumerated().map {
      ScreenElement(ref: reads * 1000 + $0.offset, role: "text", label: $0.element)
    } + [ScreenElement(ref: reads * 1000 + 900, role: "button", label: "Novo pedido")])
  }

  func perform(_ action: HandAction) {
    guard case .scroll(let direction) = action else { return }
    scrolls += 1
    place = max(0, min(max(0, available - shown), place + (direction == .down ? stride : -stride)))
  }
}

private actor Clock: Hands {
  private let start = ContinuousClock.now, rows: Int
  private(set) var scrolls = 0

  init(rows: Int) { self.rows = rows }

  func frontmostAppID() -> String { "local.loja" }

  func snapshot() -> Snapshot {
    let left = 3600 - Int((.now - start) / .milliseconds(25))
    let labels = ["Oferta termina em \(left / 60):\(left % 60)"] + (0..<rows).map { "Plano \($0)" }
    return Snapshot(appID: "local.loja", appName: "Loja", elements: labels.enumerated().map { ScreenElement(ref: $0.offset + 1, role: "text", label: $0.element) })
  }

  func perform(_ action: HandAction) { scrolls += 1 }
}

private actor Orders: Hands {
  private struct Stale: Error {}

  private let notices: Int, keepsPlace: Bool, home: Int, footer: [String], lost: String?, wayOut: String, onScroll: @Sendable (Int) -> Void
  private var rows: [String], place: Int, opened: String?, labels: [String] = [], reads = 0, hasReturned = false
  private(set) var path: [String] = []
  private(set) var openedRows: [Int] = []
  private(set) var scrolls = 0

  init(_ rows: [String], notices: Int = 0, keepsPlace: Bool = false, from home: Int = 0, footer: [String] = [], loses lost: String? = nil, startingAt start: Int? = nil, wayOut: String = "Voltar", onScroll: @escaping @Sendable (Int) -> Void = { _ in }) {
    (self.rows, self.notices, self.keepsPlace, self.home, self.footer, self.lost, self.wayOut, self.onScroll, place) = (rows, notices, keepsPlace, home, footer, lost, wayOut, onScroll, start ?? home)
  }

  func frontmostAppID() -> String { "local.loja" }

  func snapshot() -> Snapshot {
    reads += 1
    labels = opened.map { [$0, "Marcar", wayOut] } ?? (hasReturned ? (0..<notices).map { "Aviso \($0)" } : []) + rows[place..<min(place + 10, rows.count)] + footer
    let ways: [(ScrollDirection, Bool)] = [(.up, place > 0), (.down, place + 10 < rows.count)]
    return Snapshot(appID: "local.loja", appName: "Loja", windowTitle: opened ?? "Pedidos", elements: labels.enumerated().map {
      ScreenElement(ref: reads * 1000 + $0.offset, role: "button", label: $0.element)
    }, goesOn: opened != nil ? [] : Set(ways.filter(\.1).map(\.0)))
  }

  func perform(_ action: HandAction) throws {
    switch action {
    case .scroll(let direction):
      scrolls += 1
      place = max(0, min(rows.count - 10, place + (direction == .down ? 8 : -8)))
      onScroll(scrolls)
    case .press(let ref, _):
      guard ref / 1000 == reads, labels.indices.contains(ref % 1000) else { throw Stale() }
      let label = labels[ref % 1000]
      path.append(label)
      if label == wayOut || label == "Voltar" {
        (opened, hasReturned, place) = (opened == nil ? "Início" : nil, true, keepsPlace ? place : home)
        rows.removeAll { $0 == lost }
      } else if label != "Marcar" {
        if opened == nil { openedRows.append(place + ref % 1000) }
        opened = label
      }
    default: break
    }
  }
}

private actor Feed: Hands {
  private struct Stale: Error {}

  private let lines: [String], shown: Int
  private var place = 0, reads = 0
  private(set) var pressed: [String] = []

  init(_ authors: [String], shown: Int = 4) { (lines, self.shown) = (authors.flatMap { [$0, "Foto de \($0)", "Curtir"] }, shown) }

  func frontmostAppID() -> String { "local.feed" }

  func snapshot() -> Snapshot {
    reads += 1
    return Snapshot(appID: "local.feed", appName: "Feed", windowTitle: "Início", elements: (place..<min(place + shown, lines.count)).map { ScreenElement(ref: reads * 1000 + $0, role: "button", label: lines[$0]) })
  }

  func perform(_ action: HandAction) throws {
    switch action {
    case .scroll(let direction): place = max(0, min(lines.count - shown, place + (direction == .down ? 3 : -3)))
    case .press(let ref, _):
      guard ref / 1000 == reads else { throw Stale() }
      let place = ref % 1000
      pressed.append(place % 3 == 0 ? lines[place] : "\(lines[place]): \(lines[place - place % 3])")
    default: break
    }
  }
}

private struct Quiet: Companion {
  func tell(_ progress: String) async {}
  func confirm(_ question: String) async -> Bool { false }
}

struct SeekTests {
  private static let rows = (0..<60).map { "Pedido \(1088 - $0)" }

  private func engine(_ hands: any Hands, _ brain: FakeBrain) -> Engine {
    Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Quiet(), patience: .milliseconds(20))
  }

  private func rows(in lines: [String]) -> [String] { lines.compactMap { $0.hasPrefix(#"text "Pedido "#) ? String($0.dropFirst(6).dropLast()) : nil } }
  private func rows(on screen: Snapshot) -> [String] { screen.elements.map(\.label).filter { $0.hasPrefix("Pedido ") } }

  private static func marking(_ first: String, _ second: String, _ direction: ScrollDirection = .down) -> [[PlanLine]] {
    [[.seek(direction, until: [first])], [first, "Marcar", "Voltar", second, "Marcar"].map { .step(.click($0)) } + [.look], [.done("Marquei os dois.")], [.done("Marquei os dois.")]]
  }

  private static let returns: [(Int, Bool, Int, String, String)] = [
    (0, false, 0, "Pedido 1070", "Pedido 1066"), (2, false, 0, "Pedido 1070", "Pedido 1066"), (0, false, 0, "Pedido 1052", "Pedido 1074"), (0, false, 50, "Pedido 1052", "Pedido 1048"),
    (0, true, 0, "Pedido 1052", "Pedido 1074"), (0, true, 0, "Pedido 1052", "Pedido 1088"), (2, true, 50, "Pedido 1070", "Pedido 1048"),
  ]

  @Test(arguments: returns) func theNextItemOfTheListIsFoundAgain(_ notices: Int, _ keepsPlace: Bool, _ home: Int, _ first: String, _ second: String) async {
    let hands = Orders(Self.rows, notices: notices, keepsPlace: keepsPlace, from: home), direction = home == 0 ? ScrollDirection.down : .up
    let brain = FakeBrain(Self.marking(first, second, direction))
    #expect(await engine(hands, brain).run("marca os dois pedidos da Elisa") == .done("Marquei os dois."))
    #expect(await hands.path == [first, "Marcar", "Voltar", second, "Marcar"])
    #expect(brain.requests.count == 3)
    #expect(brain.requests.allSatisfy { !$0.history.contains { $0.hasPrefix("falhou") } })
  }

  @Test(arguments: ["Pedido 1066", "Pedido 1061", "Pedido 1050", "Pedido 1036"]) func fromBetweenTwoScreensOfTheListTheItemIsFoundToo(_ second: String) async {
    let hands = Orders(Array(Self.rows.prefix(54)), keepsPlace: true)
    let brain = FakeBrain([[.seek(.down, until: [])]] + Self.marking("Pedido 1054", second, .up))
    #expect(await engine(hands, brain).run("marca os dois pedidos da Elisa") == .done("Marquei os dois."))
    #expect(await hands.path == ["Pedido 1054", "Marcar", "Voltar", second, "Marcar"])
    #expect(brain.requests.allSatisfy { !$0.history.contains { $0.hasPrefix("falhou") } })
  }

  @Test(arguments: [(15, false), (15, true), (5, false), (5, true), (33, false)])
  func anotherRowWithTheSameNameIsPassedBy(_ twin: Int, _ keepsPlace: Bool) async {
    let hands = Orders((0..<60).map { [twin, 30].contains($0) ? "Elisa Prado" : "Cliente \($0)" }, keepsPlace: keepsPlace)
    let steps = ["Cliente 31", "Marcar", "Voltar", "Cliente 29", "Marcar", "Voltar", "Elisa Prado", "Marcar"]
    let brain = FakeBrain([[.seek(.down, until: ["Cliente 31"])], steps.map { .step(.click($0)) } + [.look], [.done("Marquei os três.")], [.done("Marquei os três.")]])
    _ = await engine(hands, brain).run("marca os clientes 29 e 31 e a Elisa que está entre eles")
    #expect(await hands.openedRows == (twin == 33 ? [31, 29] : [31, 29, 30]))
    #expect(brain.requests.contains { $0.history.contains("falhou: clicar em “Elisa Prado”. Há mais de um com esse nome na lista") } == false)
  }

  @Test(arguments: [false, true]) func aNameThatIsTwiceInTheListIsNotClickedWithoutLooking(_ keepsPlace: Bool) async {
    let hands = Orders((0..<60).map { [5, 30].contains($0) ? "Elisa Prado" : "Cliente \($0)" }, keepsPlace: keepsPlace)
    let brain = FakeBrain([[.seek(.down, until: [])], [.seek(.up, until: ["Cliente 17"])], ["Cliente 17", "Marcar", "Voltar", "Elisa Prado", "Marcar"].map { .step(.click($0)) } + [.look], [.done("Só marquei um.")], [.done("Só marquei um.")]])
    _ = await engine(hands, brain).run("marca o cliente 17 e a Elisa")
    #expect(await hands.openedRows == [17])
  }

  @Test func theListIsNotLeftWhenTheItemIsFurtherDown() async {
    let hands = Orders(Self.rows, footer: ["Aplicar", "Voltar"]), brain = FakeBrain(Self.marking("Pedido 1070", "Pedido 1066"))
    _ = await engine(hands, brain).run("marca os dois pedidos da Elisa")
    #expect(await hands.path == ["Pedido 1070", "Marcar", "Voltar", "Pedido 1066", "Marcar"])
  }

  @Test func aNameWithoutThePunctuationIsFoundOnTheWayToo() async {
    let hands = Orders((0..<60).map { "Pedido \(1088 - $0) – Elisa" }), brain = FakeBrain(Self.marking("Pedido 1070", "Pedido 1066 Elisa"))
    _ = await engine(hands, brain).run("marca os dois pedidos da Elisa")
    #expect(await hands.path == ["Pedido 1070 – Elisa", "Marcar", "Voltar", "Pedido 1066 – Elisa", "Marcar"])
    #expect(brain.requests.last?.history.contains { $0.contains("não achei") } == false)
  }

  @Test(arguments: [("Cliente 12", "Cliente 4"), ("Cliente 12", "Cliente 9"), ("Cliente 17", "Cliente 11")])
  func aListWithRepeatedCellsIsRolledTheRightWay(_ first: String, _ second: String) async {
    let states = ["Pago", "Pago", "Pendente", "Pago", "Pendente", "Vencido", "Pendente", "Pago", "Vencido", "Pendente", "Pago", "Pago", "Pendente", "Vencido", "Pago", "Pendente", "Pendente", "Pago", "Vencido", "Pago"]
    let hands = Orders((0..<20).flatMap { ["Cliente \($0)", states[$0]] }), brain = FakeBrain(Self.marking(first, second))
    _ = await engine(hands, brain).run("marca os dois clientes")
    #expect(await hands.path == [first, "Marcar", "Voltar", second, "Marcar"])
  }

  @Test func aRowThatLeftTheListIsNotLookedForToTheEnd() async {
    let hands = Orders(Self.rows, keepsPlace: true, loses: "Pedido 1066"), brain = FakeBrain([[.seek(.down, until: [])]] + Self.marking("Pedido 1046", "Pedido 1066", .up))
    _ = await engine(hands, brain).run("marca os dois pedidos da Elisa")
    #expect(await hands.path == ["Pedido 1046", "Marcar", "Voltar"])
    #expect(await hands.scrolls <= 14)
    #expect(brain.requests.last?.history.contains { $0.hasPrefix("falhou: clicar em “Pedido 1066”") } == true)
  }

  @Test func aTourDoesNotReadAnotherRowWithTheSameName() async {
    let hands = Orders((0..<60).map { [5, 30].contains($0) ? "Elisa Prado" : "Cliente \($0)" })
    let brain = FakeBrain([[.seek(.down, until: ["Cliente 31"])], [.tour(["Cliente 31", "Elisa Prado", "Cliente 28"])], [.done("Li os três.")]])
    _ = await engine(hands, brain).run("qual dos três deve mais?")
    #expect(await hands.openedRows == [31, 30, 28])
  }

  @Test(arguments: [(3, false, "Pedido 1066"), (3, true, "Pedido 1088"), (0, true, "Pedido 2000"), (0, false, "Pedido 2000")])
  func aListIsNotRolledWithoutKnowingWhereTheItemIs(_ notices: Int, _ keepsPlace: Bool, _ second: String) async {
    let hands = Orders(Self.rows, notices: notices, keepsPlace: keepsPlace)
    let brain = FakeBrain(Self.marking("Pedido 1070", second))
    _ = await engine(hands, brain).run("marca os dois pedidos da Elisa")
    #expect(await hands.path == ["Pedido 1070", "Marcar", "Voltar"])
    #expect(await hands.scrolls == 2)
    #expect(brain.requests[2].history.last?.hasPrefix("falhou: clicar em “\(second)”") == true)
  }

  @Test func whatYouSayStopsTheWayToTheNextItem() async {
    let followUps = FollowUps(), hands = Orders(Self.rows) { if $0 == 5 { followUps.add("esse outro não precisa") } }
    let brain = FakeBrain(Self.marking("Pedido 1052", "Pedido 1056"))
    _ = await engine(hands, brain).run("marca os dois pedidos da Elisa", followUps: followUps)
    #expect(await hands.path == ["Pedido 1052", "Marcar", "Voltar"])
    #expect(brain.requests.last?.later == ["esse outro não precisa"])
  }

  private static let twoElisas = (0..<60).map { [5, 30].contains($0) ? "Elisa Prado" : "Cliente \($0)" }
  private static let another = "falhou: clicar em “Elisa Prado”. A lista mudou de lugar, e esse nome pode ser de outro item"

  @Test(arguments: [(false, "Voltar"), (true, "Voltar"), (false, "Salvar"), (true, "Salvar")]) func aRowOfTheSameNameAtTheTopIsNotTheOneThatWasSeen(_ hasNumbers: Bool, _ wayOut: String) async {
    let hands = Orders(Self.twoElisas, startingAt: 24, wayOut: wayOut)
    let steps: [Step] = [hasNumbers ? .clickRef(1007) : .click("Cliente 31"), .click("Marcar"), .click(wayOut), hasNumbers ? .clickRef(1006) : .click("Elisa Prado"), .click("Marcar")]
    let brain = FakeBrain([steps.map { .step($0) } + [.look], [.done("Só marquei o 31.")], [.done("Só marquei o 31.")]])
    _ = await engine(hands, brain).run("marca o cliente 31 e a Elisa")
    #expect(await hands.openedRows == [31])
    #expect(brain.requests.dropFirst().first?.history.last == Self.another)
    #expect(brain.requests.dropFirst().first?.failures == 0)
  }

  @Test func theWayBackOfTheListItselfIsPressed() async {
    let hands = Orders(Self.twoElisas, footer: ["Voltar"], startingAt: 24, wayOut: "Salvar"), steps = ["Cliente 31", "Marcar", "Salvar", "Voltar"]
    let brain = FakeBrain([steps.map { .step(.click($0)) } + [.look], [.done("Marquei e voltei.")], [.done("Marquei e voltei.")]])
    _ = await engine(hands, brain).run("marca o cliente 31 e volta")
    #expect(await hands.path == steps)
  }

  @Test func aTourDoesNotReadTheRowOfTheSameNameAtTheTop() async {
    let hands = Orders(Self.twoElisas, startingAt: 24), brain = FakeBrain([[.tour(["Cliente 31", "Elisa Prado"])], [.done("Li só um.")]])
    _ = await engine(hands, brain).run("qual dos dois deve mais?")
    #expect(await hands.openedRows == [31])
    #expect(brain.requests.last?.history.last == "percorri e só li, sem mudar nada: “Cliente 31”. “Elisa Prado” não abriu. A lista mudou de lugar, e esse nome pode ser de outro item. Falta: “Elisa Prado”")
  }

  @Test func theRestOfTheListIsNotForgotten() async {
    let hands = Orders(Self.rows), said = "Nenhum pedido da Elisa passou de mil reais."
    let brain = FakeBrain([[.tour(["Pedido 1088", "Pedido 1086"])], [.done(said)], [.step(.click("Voltar")), .seek(.down, until: [])], [.done(said)]])
    #expect(await engine(hands, brain).run("dos pedidos da Elisa, marca os que passaram de mil reais") == .done(said))
    #expect(brain.requests.count == 4)
    #expect(brain.requests.dropFirst(2).first?.history.last == "falta: a lista de “Pedido 1088” continua mais abaixo, e o resto dela ainda não foi visto.")
    #expect(await hands.scrolls > 6)
  }

  private static let few = "percorri e só li, sem mudar nada: “Pedido 9”, “Pedido 7”. A tela de “Pedido 7” ficou aberta"

  @Test(arguments: [
    ("marca os que passaram de mil reais", [few], [.down], "mais abaixo"), ("marca os que passaram de mil reais", [few], [.up], "mais acima"), ("abre os três que mais devem", [few], [.up, .down], "mais acima e mais abaixo"),
    ("marca todos da Elisa", ["clicar em “Pedidos”", few], [.down], "mais abaixo"), ("marca os que passaram de mil reais", [few], [], nil), ("marca o 9 e o 7", [few], [.down], nil),
    ("marca os que passaram de mil reais", ["rolei até o fim. A lista termina em “Pedido 1”", few], [.down], nil), ("marca os que passaram de mil reais", [few, "falhou: rolar até o fim. A tela não se mexeu"], [.down], nil),
    ("marca os que passaram de mil reais", [few, "a tela já está no fim"], [.down], nil), ("marca os que passaram de mil reais", ["clicar em “Pedido 9”"], [.down], nil),
    ("marca os que passaram de mil reais", ["percorri e só li, sem mudar nada: “Pedido 9”, “Pedido 2”. A tela de “Pedido 2” ficou aberta"], [.down], nil),
  ] as [(String, [String], Set<ScrollDirection>, String?)])
  func whatIsLeftOfAList(_ said: String, _ history: [String], _ goesOn: Set<ScrollDirection>, _ sides: String?) {
    func page(_ labels: [String], _ goesOn: Set<ScrollDirection> = []) -> Snapshot { Snapshot(appID: "a", appName: "A", elements: labels.enumerated().map { ScreenElement(ref: $0.offset, role: "button", label: $0.element) }, goesOn: goesOn) }
    let screens = [page(["Pedidos"]), page(["Pedido 9", "Pedido 8", "Pedido 7"], goesOn), page(["Pedido 9", "Total: R$ 90,00"]), page(["Pedido 7", "Total: R$ 70,00"])]
    let left = BrainRequest(utterance: said, snapshot: screens[3], history: history).unseenRest(after: history, on: screens)
    #expect(left == sides.map { "falta: a lista de “Pedido 9” continua \($0), e o resto dela ainda não foi visto." })
  }

  @Test func theOneThatWasLookedForIsPressedEvenWithAnotherOfItsName() async {
    let hands = Orders(Self.twoElisas), brain = FakeBrain([[.seek(.down, until: [])], [.seek(.up, until: ["Elisa Prado"]), .step(.click("Elisa Prado")), .step(.click("Marcar")), .look], [.done("Marquei.")], [.done("Marquei.")]])
    _ = await engine(hands, brain).run("marca a última Elisa da lista")
    #expect(await hands.openedRows == [30])
    #expect(await hands.path == ["Elisa Prado", "Marcar"])
  }

  @Test(arguments: [false, true]) func theListGoesOnAfterTheItemThatWasLookedFor(_ keepsPlace: Bool) async {
    let hands = Orders(Self.rows, keepsPlace: keepsPlace)
    let steps = ["Pedido 1070", "Marcar", "Voltar", "Pedido 1066", "Marcar", "Voltar", "Pedido 1074", "Marcar"]
    let brain = FakeBrain([[.seek(.down, until: ["Pedido 1070"])] + steps.map { .step(.click($0)) } + [.look], [.done("Marquei os três.")], [.done("Marquei os três.")]])
    _ = await engine(hands, brain).run("desce até os pedidos da Elisa e marca os três")
    #expect(await hands.path == steps)
  }

  @Test(arguments: [(3, 2), (2, 3)]) func whichOfManyAlikeIsUnknownWhenTheirNumberChanges(_ before: Int, _ after: Int) {
    func screen(_ count: Int, _ from: Int) -> Snapshot { Snapshot(appID: "a", appName: "A", elements: (0..<count).map { ScreenElement(ref: from + $0, role: "button", label: "Curtir") }) }
    #expect(screen(before, 100).ref(of: 1, from: screen(before, 0)) == 101)
    #expect(screen(after, 100).ref(of: 1, from: screen(before, 0)) == nil)
  }

  @Test(arguments: [
    (["Início", "Vendas", "Clientes", "a", "b", "c"], ["Início", "Vendas", "Clientes", "d", "e", "f"], "Clientes", true),
    (["Nome", "Cidade", "Salvar"], ["Nome", "Cidade", "Natal", "Nazaré", "Navegantes", "Salvar"], "Salvar", true),
    (["1", "2", "3", "Elisa", "5", "6", "7"], ["3", "Elisa", "5", "6", "7", "8", "9", "10"], "Elisa", true), (["1", "2", "3", "Elisa", "5", "6", "7"], ["20", "21", "Elisa", "23", "24"], "Elisa", false),
    (["1", "2", "3", "Elisa", "5", "6", "7"], ["3", "x", "w", "Elisa", "y", "5"], "Elisa", false), (["1", "Elisa", "3"], ["8", "Elisa", "9"], "Elisa", true), (["Elisa"], ["1", "2", "3", "Elisa"], "Elisa", true),
    (["P29", "Davi", "Aberto", "P30", "Elisa", "Aberto", "P31", "Rui", "Aberto"], ["P5", "Elisa", "Aberto", "P6", "Rui", "Aberto", "P7", "Téo", "Aberto"], "Elisa", false),
    (["P29", "Davi", "Aberto", "P30", "Elisa", "Aberto", "P31", "Rui", "Aberto"], ["P30", "Elisa", "Aberto", "P31", "Rui", "Pago", "P32", "Téo", "Pago"], "Elisa", true),
  ] as [([String], [String], String, Bool)])
  func anItemIsTheSameWhileWhatIsAroundItIs(_ before: [String], _ after: [String], _ name: String, _ isSame: Bool) throws {
    func screen(_ labels: [String], _ from: Int, _ goesOn: Set<ScrollDirection> = [.up]) -> Snapshot { Snapshot(appID: "a", appName: "A", elements: labels.enumerated().map { ScreenElement(ref: from + $0.offset, role: "button", label: $0.element) }, goesOn: goesOn) }
    let place = try #require(before.firstIndex(of: name)), next = try #require(after.firstIndex(of: name))
    #expect(screen(after, 100).ref(of: place, from: screen(before, 0)) == (isSame ? 100 + next : nil))
    #expect(screen(after, 100).ref(of: place, from: screen(before, 0, [])) == 100 + next)
  }

  @Test(arguments: [
    (["1", "2", "3", "Elisa"], ["Elisa", "1", "2", "3"], false), (["Elisa", "5", "6"], ["4", "5", "Elisa"], false),
    (["1", "2", "3", "Elisa"], ["1", "2", "3", "Aviso", "Elisa"], true), (["3", "Elisa", "5"], ["5", "3", "Elisa"], true),
    (["Elisa", "5", "6"], ["6", "Elisa", "Aviso", "6"], true),
  ])
  func anItemThatPassedTheOthersIsAnother(_ before: [String], _ after: [String], _ isSame: Bool) throws {
    func screen(_ labels: [String], _ from: Int, _ goesOn: Set<ScrollDirection> = []) -> Snapshot { Snapshot(appID: "a", appName: "A", elements: labels.enumerated().map { ScreenElement(ref: from + $0.offset, role: "button", label: $0.element) }, goesOn: goesOn) }
    let place = try #require(before.firstIndex(of: "Elisa")), next = try #require(after.firstIndex(of: "Elisa"))
    #expect(screen(after, 100).ref(of: place, from: screen(before, 0)) == (isSame ? 100 + next : nil))
    #expect(screen(after, 100).ref(of: place, from: screen(before, 0, [.up])) == (isSame ? 100 + next : nil))
  }

  @Test(arguments: [false, true]) func theRowOfTheSameNameIsNotPressedWhenTheListRolledOnlyALittle(_ hasNumbers: Bool) async {
    let hands = Orders((0..<60).map { [0, 10].contains($0) ? "Elisa Prado" : "Cliente \($0)" }, startingAt: 1)
    let steps: [Step] = [hasNumbers ? .clickRef(1002) : .click("Cliente 3"), .click("Marcar"), .click("Voltar"), hasNumbers ? .clickRef(1009) : .click("Elisa Prado"), .click("Marcar")]
    let brain = FakeBrain([steps.map { .step($0) } + [.look], [.done("Marquei os dois.")], [.done("Marquei os dois.")]])
    _ = await engine(hands, brain).run("marca o cliente 3 e a Elisa")
    #expect(await hands.openedRows == [3])
    #expect(brain.requests.dropFirst().first?.history.contains { $0.contains("A lista mudou de lugar") } == true)
  }

  @Test(arguments: ["Fechar", "Arquivar"]) func theRowOfTheSameNameIsNotPressedWhateverClosedThePage(_ wayOut: String) async {
    let hands = Orders((0..<60).map { [5, 30].contains($0) ? "Elisa Prado" : "Cliente \($0)" }, startingAt: 24, wayOut: wayOut)
    let steps = ["Cliente 31", "Marcar", wayOut, "Elisa Prado", "Marcar"]
    let brain = FakeBrain([steps.map { .step(.click($0)) } + [.look], [.done("Marquei os dois.")], [.done("Marquei os dois.")]])
    _ = await engine(hands, brain).run("marca o cliente 31 e a Elisa")
    #expect(await hands.openedRows == [31])
  }

  @Test(arguments: [false, true]) func theSameRowIsStillPressedWhenTheListMovedALittle(_ hasNumbers: Bool) async {
    let hands = Orders((0..<60).map { [5, 30].contains($0) ? "Elisa Prado" : "Cliente \($0)" }, from: 28, startingAt: 24)
    let steps: [Step] = [hasNumbers ? .clickRef(1007) : .click("Cliente 31"), .click("Marcar"), .click("Voltar"), hasNumbers ? .clickRef(1006) : .click("Elisa Prado"), .click("Marcar")]
    let brain = FakeBrain([steps.map { .step($0) } + [.look], [.done("Marquei os dois.")], [.done("Marquei os dois.")]])
    _ = await engine(hands, brain).run("marca o cliente 31 e a Elisa")
    #expect(await hands.openedRows == [31, 30])
  }

  @Test(arguments: [([], []), (["Ana Lima"], ["Ana Lima"])] as [([String], [String])]) func theButtonOfAnotherPostIsNotPressedAfterRolling(_ opened: [String], _ pressed: [String]) async {
    let hands = Feed(["Bruno Reis", "Carla Dias", "Ana Lima", "Davi Rocha", "Elisa Prado"])
    let brain = FakeBrain([[.seek(.down, until: ["Ana Lima"])] + (opened + ["Curtir"]).map { .step(.click($0)) } + [.look], [.done("Está aqui.")], [.done("Está aqui.")]])
    _ = await engine(hands, brain).run("desce até a publicação da Ana e curte")
    #expect(await hands.pressed == pressed)
    #expect(brain.requests.dropFirst().first?.snapshot.elements.map(\.label) == ["Carla Dias", "Foto de Carla Dias", "Curtir", "Ana Lima"])
  }

  @Test func theButtonOfAnotherPostIsNotPressedWhenNothingOpens() async {
    let hands = Feed(["Bruno Reis", "Carla Dias", "Ana Lima", "Davi Rocha", "Elisa Prado"])
    let brain = FakeBrain([[.seek(.down, until: [])], [.seek(.up, until: ["Bruno Reis"])], ["Bruno Reis", "Ana Lima", "Curtir"].map { .step(.click($0)) } + [.look], [.done("Está aqui.")], [.done("Está aqui.")]])
    _ = await engine(hands, brain).run("abre o Bruno e a Ana e curte a da Ana")
    #expect(await hands.pressed == ["Bruno Reis", "Ana Lima"])
  }

  @Test func whatWasPlannedAfterTheItemIsDone() async {
    let hands = Orders(Self.rows), brain = FakeBrain([[.seek(.down, until: ["Pedido 1070"]), .step(.click("Pedido 1070")), .step(.click("Marcar")), .look], [.done("Marquei.")], [.done("Marquei.")]])
    #expect(await engine(hands, brain).run("vai descendo até o pedido 1070 e marca") == .done("Marquei."))
    #expect(await hands.path == ["Pedido 1070", "Marcar"])
    #expect(brain.requests.dropFirst().first?.history.prefix(3) == ["rolei 2 vezes e achei “Pedido 1070”", "clicar em “Pedido 1070”", "clicar em “Marcar”"])
  }

  @Test(arguments: [["Pedido 2000"], []]) func nothingIsDoneWithoutSeeingWhatAppeared(_ texts: [String]) async {
    let hands = Orders(Self.rows), brain = FakeBrain([[.seek(.down, until: texts), .step(.click("Pedido 1030")), .look], [.done("Não achei.")]])
    #expect(await engine(hands, brain).run("vai descendo até o pedido 2000 e abre") == .done("Não achei."))
    #expect(await hands.path == [])
    #expect(brain.requests.count == 2)
  }

  @Test func whatYouSayStopsWhatWasPlannedAfterTheItem() async {
    let followUps = FollowUps(), hands = Orders(Self.rows) { if $0 == 2 { followUps.add("só mostra") } }
    let brain = FakeBrain([[.seek(.down, until: ["Pedido 1070"]), .step(.click("Pedido 1070")), .look], [.done("Está aqui.")]])
    _ = await engine(hands, brain).run("vai descendo até o pedido 1070 e abre", followUps: followUps)
    #expect(await hands.path == [])
    #expect(brain.requests.last?.later == ["só mostra"])
  }

  @Test(arguments: [false, true]) func aTourGoesOnThroughALongList(_ keepsPlace: Bool) async {
    let hands = Orders(Self.rows, keepsPlace: keepsPlace), brain = FakeBrain([[.seek(.down, until: ["Pedido 1070"])], [.tour(["Pedido 1070", "Pedido 1066", "Pedido 1074"])], [.done("O 1066.")]])
    #expect(await engine(hands, brain).run("qual dos três é da Elisa?") == .done("O 1066."))
    #expect(await hands.path == ["Pedido 1070", "Voltar", "Pedido 1066", "Voltar", "Pedido 1074"])
    #expect(brain.requests.last?.history.count { $0.hasPrefix("rolei") } == 1)
    #expect(brain.requests.last?.history.last == "percorri e só li, sem mudar nada: “Pedido 1070”, “Pedido 1066”, “Pedido 1074”. A tela de “Pedido 1074” ficou aberta")
  }

  @Test func readsTheLine() throws {
    var parser = PlanParser()
    #expect(try parser.feed(#"{"do":"scroll","to":"down","until":["23/12","ontem"]}"# + "\n") == [.seek(.down, until: ["23/12", "ontem"])])
    #expect(try parser.feed(#"{"do":"scroll","to":"up","until":"Pedido 4"}"# + "\n") == [.seek(.up, until: ["Pedido 4"])])
    #expect(try parser.feed(#"{"do":"scroll","to":"down","until":"end"}"# + "\n") == [.seek(.down, until: [])])
    #expect(try parser.feed(#"{"do":"scroll","to":"down"}"# + "\n") == [.step(.scroll(.down))])
    #expect(throws: InvalidPlanLine.self) { try parser.feed(#"{"do":"scroll","to":"down","until":[" "]}"# + "\n") }
    #expect(throws: InvalidPlanLine.self) { try parser.feed(#"{"do":"scroll","until":["23/12"]}"# + "\n") }
  }

  @Test func scrollsByItselfUntilItShowsUp() async {
    let list = LongList(Self.rows), brain = FakeBrain([[.seek(.down, until: ["Pedido 1050"])], [.done("Achei.")], [.done("Achei.")]])
    #expect(await engine(list, brain).run("desce até o pedido 1050 aí") == .done("Achei."))
    #expect(await list.scrolls == 4)
    let next = brain.requests[1]
    #expect(rows(on: next.snapshot).contains("Pedido 1050"))
    #expect(next.history == ["rolei 4 vezes e achei “Pedido 1050”"])
    #expect(next.screens == 1)
  }

  @Test func eachRowThatPassedByIsRememberedOnce() async {
    let list = LongList(Self.rows), brain = FakeBrain([[.seek(.down, until: [])], [.done("Li.")], [.done("Li.")]])
    _ = await engine(list, brain).run("vê qual desses pedidos é o maior")
    let next = brain.requests[1]
    #expect(rows(in: next.earlier) + rows(on: next.snapshot) == Self.rows)
    #expect(next.history == ["rolei até o fim. A lista termina em “Pedido 1032”, “Pedido 1031”, “Pedido 1030”, “Pedido 1029”"])
  }

  @Test func theWholeLastRowIsToldAtTheEnd() {
    func page(_ rows: ClosedRange<Int>, columns: Int) -> Snapshot {
      let items = rows.flatMap { row in [("button", "Pedido \(row)")] + (1...columns).map { ("text", $0 == 1 ? "Ana Lima" : "\(row),\($0)") } }
      return Snapshot(appID: "a", appName: "Loja", elements: ([("text", "Número")] + items + [("button", "Novo pedido")]).enumerated().map { ScreenElement(ref: $0.offset, role: $0.element.0, label: $0.element.1) })
    }
    #expect(page(8...12, columns: 3).edge(.down, since: page(1...5, columns: 3)) == ["Pedido 12", "Ana Lima", "12,2", "12,3"])
    #expect(page(8...12, columns: 6).edge(.down, since: page(1...5, columns: 6)) == ["Pedido 12", "Ana Lima", "12,2", "12,3", "12,4", "12,5", "12,6"])
    #expect(page(1...5, columns: 3).edge(.up, since: page(8...12, columns: 3)) == ["Pedido 1", "Ana Lima", "1,2", "1,3"])
    #expect(page(1...5, columns: 3).edge(.down, since: page(1...5, columns: 3)).isEmpty)
  }

  @Test func comingBackUpDoesNotCountTheRowsAgain() async {
    let list = LongList(Self.rows), brain = FakeBrain([[.seek(.down, until: [])], [.seek(.up, until: ["Pedido 1070"])], [.done("Pronto.")], [.done("Pronto.")]])
    _ = await engine(list, brain).run("vê qual desses pedidos é o maior")
    let last = brain.requests[2], remembered = rows(in: last.earlier)
    #expect(rows(on: last.snapshot).contains("Pedido 1070"))
    #expect(remembered.count == Set(remembered).count)
    #expect(Set(remembered + rows(on: last.snapshot)) == Set(Self.rows))
  }

  @Test func goingUpRemembersTheRowsInOrder() async {
    let list = LongList(Self.rows, from: 50), brain = FakeBrain([[.seek(.up, until: [])], [.done("Li.")], [.done("Li.")]])
    _ = await engine(list, brain).run("vê qual desses pedidos é o maior")
    let next = brain.requests[1]
    #expect(rows(on: next.snapshot) + rows(in: next.earlier) == Self.rows)
    #expect(next.history == ["rolei até o fim. A lista começa em “Pedido 1088”, “Pedido 1087”, “Pedido 1086”, “Pedido 1085”"])
  }

  @Test func saysWhenItIsNotThere() async {
    let list = LongList(Self.rows), brain = FakeBrain([[.seek(.down, until: ["23/12", "ontem"])], [.done("Não há.")], [.done("Não há.")]])
    _ = await engine(list, brain).run("desce até o pedido de ontem aí")
    #expect(brain.requests[1].history == ["rolei até o fim e não achei “23/12” nem “ontem”"])
    #expect(brain.requests[1].failures == 0)
  }

  @Test func aListThatLoadsMoreIsFollowedToTheEnd() async {
    let list = LongList(Self.rows, available: 20, loading: .milliseconds(12)), brain = FakeBrain([[.seek(.down, until: ["Pedido 1031"])], [.done("Achei.")], [.done("Achei.")]])
    _ = await engine(list, brain).run("desce até o pedido 1031 aí")
    #expect(rows(on: brain.requests[1].snapshot).contains("Pedido 1031"))
  }

  @Test func aScreenThatDoesNotScrollIsAFailure() async {
    let list = LongList(Array(Self.rows.prefix(5))), brain = FakeBrain([[.seek(.down, until: ["Pedido 9"])], [.done("Não há.")], [.done("Não há.")]])
    _ = await engine(list, brain).run("desce até o pedido 9 aí")
    #expect(brain.requests[1].history == ["falhou: rolar até “Pedido 9”. A tela não se mexeu"])
    #expect(brain.requests[1].failures == 1)
  }

  @Test(arguments: [2, 40]) func aClockOnTheScreenDoesNotHideTheEnd(rows: Int) async {
    let page = Clock(rows: rows), brain = FakeBrain([[.seek(.down, until: [])], [.done("São esses.")], [.done("São esses.")]])
    let run = Task { await engine(page, brain).run("vê quantos planos tem nessa página") }
    for _ in 0..<4 where brain.requests.count < 2 { await waitUntil { brain.requests.count > 1 } }
    #expect(await page.scrolls < 8)
    #expect(brain.requests.count > 1)
    run.cancel()
    _ = await run.value
  }

  @Test func aNumberedListIsNotAClock() async {
    let list = LongList((0..<60).map { "Linha \($0)" }, shown: 4, stride: 1), brain = FakeBrain([[.seek(.down, until: ["Linha 40"])], [.done("Achei.")], [.done("Achei.")]])
    _ = await engine(list, brain).run("desce até a linha 40 aí")
    #expect(brain.requests[1].history.last?.contains("achei “Linha 40”") == true)
  }

  @Test func whatIsAlreadyThereNeedsNoScrolling() async {
    let list = LongList(Self.rows), brain = FakeBrain([[.seek(.down, until: ["pedido 1085"])], [.done("Está aí.")], [.done("Está aí.")]])
    _ = await engine(list, brain).run("desce até o pedido 1085 aí")
    #expect(await list.scrolls == 0)
    #expect(brain.requests[1].history == ["“pedido 1085” já está na tela, em “Pedido 1085”"])
  }

  @Test(arguments: [("22/12", "Pedido 9, 22/12/2026", true), ("22/12", "R$ 22,12", false), ("22/12", "122/12", false), ("2/12", "22/12", false), ("ONTEM", "Ontem, 14:32", true), ("reunião", "Reuniao de sexta", true)])
  func findsWholeWords(wanted: String, label: String, isThere: Bool) {
    let screen = Snapshot(appID: "a", appName: "A", elements: [ScreenElement(ref: 1, role: "text", label: label)])
    #expect((screen.mention(of: [wanted]) != nil) == isThere)
  }

  @Test func whatYouSayStopsTheScrolling() async {
    let list = LongList((0..<4000).map { "Pedido \($0)" }), followUps = FollowUps(), brain = FakeBrain([[.seek(.down, until: ["Pedido 3999"])], [.done("Certo.")], [.done("Certo.")]])
    let run = Task { await engine(list, brain).run("desce até o último pedido aí", followUps: followUps) }
    while await list.scrolls < 2 { try? await Task.sleep(for: .milliseconds(2)) }
    followUps.add(Heard("tá bom aí"))
    _ = await run.value
    #expect(await list.scrolls < 60)
    #expect(brain.requests[1].later == ["tá bom aí"])
  }

  @Test func waitsWhileItIsPaused() async {
    let list = LongList(Self.rows), followUps = FollowUps(), brain = FakeBrain([[.seek(.down, until: ["Pedido 1030"])], [.done("Certo.")], [.done("Certo.")]])
    followUps.pause()
    let run = Task { await engine(list, brain).run("desce até o pedido 1030 aí", followUps: followUps) }
    try? await Task.sleep(for: .milliseconds(80))
    #expect(await list.scrolls == 0)
    followUps.resume()
    _ = await run.value
    #expect(rows(on: brain.requests[1].snapshot).contains("Pedido 1030"))
  }

  @Test func neverReadsABlockedAppThatCameToTheFront() async {
    let list = LongList(Self.rows, app: { $0 > 1 ? "com.apple.keychainaccess" : "local.loja" }), brain = FakeBrain([[.seek(.down, until: ["Pedido 1030"])]])
    #expect(await engine(list, brain).run("desce até o pedido 1030 aí") == .blocked)
    #expect(brain.requests.count == 1)
  }

  @Test(arguments: [["Pedido 1030"], []]) func whyTheWalkStoppedIsTold(goal: [String]) async {
    let list = LongList(Self.rows, app: { $0 > 2 ? "local.agenda" : "local.loja" }), brain = FakeBrain([[.seek(.down, until: goal)], [.done("Parei.")], [.done("Parei.")]])
    _ = await engine(list, brain).run("vê aí o pedido 1030")
    let last = brain.requests[1].history.last ?? ""
    #expect(last.hasPrefix("rolei ") && last.hasSuffix("O app da frente deixou de ser Loja."))
    #expect(!last.contains("A lista continua"))
  }

  @Test func aListWithoutEndIsLeftForLater() async {
    let list = LongList((0..<9000).map { "Pedido \($0) de um cliente com nome comprido" }), brain = FakeBrain([[.seek(.down, until: [])], [.done("Li parte.")], [.done("Li parte.")]])
    _ = await engine(list, brain).run("vê qual desses pedidos é o maior")
    let next = brain.requests[1]
    #expect(next.history.count == 1 && next.history[0].hasPrefix("rolei ") && next.history[0].hasSuffix("A lista continua: anote o que importa antes de seguir"))
    #expect(rows(in: next.earlier).first == "Pedido 0 de um cliente com nome comprido")
    #expect((rows(in: next.earlier) + rows(on: next.snapshot)).count == Set(rows(in: next.earlier) + rows(on: next.snapshot)).count)
  }

  @Test func itIsAlsoFoundInTheValueOfAnItem() {
    let screen = Snapshot(appID: "a", appName: "A", elements: [ScreenElement(ref: 1, role: "text", label: "Pedido 9"), ScreenElement(ref: 2, role: "field", label: "Data", value: "Ontem, 14:32")])
    let found = screen.mention(of: ["22/12", "ontem"])
    #expect(found?.text == "ontem" && found?.label == "Ontem, 14:32")
  }
}
