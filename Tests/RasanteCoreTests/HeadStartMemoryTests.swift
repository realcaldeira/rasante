import Foundation
import Testing
@testable import RasanteCore

private func button(_ ref: Int, _ label: String) -> ScreenElement { ScreenElement(ref: ref, role: "button", label: label) }
private func text(_ ref: Int, _ label: String) -> ScreenElement { ScreenElement(ref: ref, role: "text", label: label) }
private struct Quiet: Companion { func confirm(_ question: String) async -> Bool { false } }

private actor Pages: Hands {
  private let pages: [String: [ScreenElement]], delay: Duration
  private var page: String
  private(set) var performed: [HandAction] = []

  init(_ pages: [String: [ScreenElement]], start: String = "Lista", delay: Duration = .zero) { (self.pages, self.delay, page) = (pages, delay, start) }

  func frontmostAppID() -> String { "local.loja" }
  func peek() -> Snapshot? { snapshot() }
  func snapshot() -> Snapshot { Snapshot(appID: "local.loja", appName: "Loja", windowTitle: "Loja", elements: pages[page] ?? []) }

  func perform(_ action: HandAction) {
    performed.append(action)
    guard case .press(let ref, _) = action, let label = pages[page]?.first(where: { $0.ref == ref })?.label else { return }
    let next = label == "Voltar" ? "Lista" : pages[label] == nil ? page : label
    if delay == .zero { return page = next }
    Task {
      try? await Task.sleep(for: delay)
      page = next
    }
  }
}

private struct Dropped: Error {}

private final class DroppingBrain: Brain, @unchecked Sendable {
  private let lock = NSLock()
  private var received: [BrainRequest] = []
  var requests: [BrainRequest] { lock.withLock { received } }

  func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, any Error> {
    let turn = lock.withLock { received.append(request); return received.count }
    return AsyncThrowingStream { stream in
      if turn == 1 {
        stream.yield(.step(.type("chego às nove")))
        stream.finish(throwing: Dropped())
      } else {
        stream.yield(.done("Escrevi."))
        stream.finish()
      }
    }
  }
}

struct HeadStartMemoryTests {
  private let plans = [
    "Lista": [button(1, "Básico"), button(2, "Médio"), button(3, "Completo")],
    "Básico": [text(11, "Custa 90 reais"), button(12, "Voltar")], "Médio": [text(21, "Custa 45 reais"), button(22, "Voltar")], "Completo": [text(31, "Custa 120 reais"), button(32, "Voltar")],
  ]
  private let orders = [
    "Lista": [button(1, "Pedido 975"), button(2, "Pedido 974")],
    "Pedido 975": [text(20, "Pedido 975"), text(21, "Telefone: 3333-4444"), button(22, "Voltar")],
  ]
  private let price = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "field", label: "Valor"), button(2, "Salvar")])

  private func engine(_ hands: any Hands, _ brain: any Brain, patience: Duration = .milliseconds(20)) -> Engine {
    Engine(parser: ReflexParser(installedApps: ["Mail"]), hands: hands, brain: brain, companion: Quiet(), patience: patience)
  }

  @Test func whatWasReadWhileThePersonSpokeReachesTheModel() async {
    let hands = Pages(plans), brain = FakeBrain([[.tour(["Básico", "Médio", "Completo"])], [.done("É o Médio.")], [.done("É o Médio.")]])
    let engine = engine(hands, brain), start = engine.headStart(on: "Compara o preço dos três planos e abre o")
    #expect(start != nil)
    _ = await engine.run("Compara o preço dos três planos e abre o mais barato", after: start)
    #expect(brain.requests.dropFirst().first?.earlier.contains { $0.contains("45 reais") } == true)
  }

  private static let mark = "the user was on this screen when they made the request:"
  private let shop = [
    "Lista": [button(1, "Ana"), button(2, "Bruno")], "Ana": [button(11, "Compras"), button(12, "Voltar")],
    "Compras": [text(21, "Compra 12"), text(22, "Compra 15"), button(23, "Voltar")],
  ]

  @Test func theScreenWhereThePersonSpokeIsNotTheOneBeforeTheLastStep() async {
    let brain = FakeBrain([[.done("É a 15.")]])
    _ = await engine(Pages(shop), brain).run("Clica em Ana, clica em Compras e clica na mais cara")
    let earlier = brain.requests.first?.earlier ?? []
    #expect(earlier.prefix(4) == [Self.mark, #"app "Loja" window "Loja""#, #"button "Ana""#, #"button "Bruno""#])
    #expect(earlier.contains(#"button "Compras""#))
  }

  @Test func norWhenTheModelStartedWhileThePersonSpoke() async {
    let brain = FakeBrain([[.step(.click("Ana")), .step(.click("Compras")), .done("Abri.")], [.done("É a 15.")]])
    let engine = engine(Pages(shop), brain), start = engine.headStart(on: "Compara as compras da Ana com as de ontem e abre a")
    #expect(start != nil)
    _ = await engine.run("Compara as compras da Ana com as de ontem e abre a mais cara", after: start)
    let earlier = brain.requests.dropFirst().first?.earlier ?? []
    #expect(earlier.count { $0 == Self.mark } == 1)
    #expect(earlier.prefix(4) == [Self.mark, #"app "Loja" window "Loja""#, #"button "Ana""#, #"button "Bruno""#])
  }

  @Test func aScreenNobodyReadIsNotMarked() async {
    let brain = FakeBrain([[.step(.click("Ana")), .look], [.done("Pronto.")]])
    _ = await engine(Pages(shop), brain).run("Abre o Mail e arruma o cadastro da primeira cliente")
    #expect(brain.requests.count > 1)
    #expect(brain.requests.allSatisfy { !$0.earlier.contains(Self.mark) })
  }

  @Test func aStepDoneBeforeTheAnswerBrokeIsRemembered() async {
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "field", label: "Recado")])]), brain = DroppingBrain()
    let engine = engine(hands, brain), start = engine.headStart(on: "Arruma o recado da Ana. Clica")
    #expect(start != nil)
    _ = await engine.run("Arruma o recado da Ana. Clica em Fechar", after: start)
    #expect(await hands.performed.count == 1)
    #expect(brain.requests.last?.history.contains { $0.contains("chego às nove") } == true)
  }

  @Test func theEarlyPlanSeesTheScreenTheFirstStepOpened() async {
    let hands = Pages(orders, delay: .milliseconds(200)), brain = FakeBrain([[.done("É o 3333-4444.")]])
    let engine = engine(hands, brain, patience: .seconds(2)), said: Heard = "Abre o pedido 975 e procura o telefone do cliente"
    let start = engine.headStart(on: said, hasPaused: true)
    #expect(start != nil)
    let early = engine.anticipate(said, after: start, labels: ["Pedido 975", "Pedido 974"])
    #expect(early != nil)
    _ = await engine.run(said, after: start, early: early)
    #expect(brain.requests.first?.snapshot.elements.contains { $0.label.contains("Telefone") } == true)
  }

  @Test func aValueTheFieldChangedIsNotSaved() async {
    let hands = FakeHands([price], errors: [UnexpectedValue(found: "1,00")]), brain = FakeBrain([[.done("O campo ficou com 1,00.")]])
    let outcome = await engine(hands, brain).run("Preenche o valor com 100 e clica em Salvar")
    #expect(await hands.performed.isEmpty)
    #expect(outcome == .done("O campo ficou com 1,00."))
    #expect(brain.requests.first?.history.contains { $0.contains("1,00") } == true)
  }

  @Test func norWhenItWasFilledWhileThePersonSpoke() async {
    let hands = FakeHands([price], errors: [UnexpectedValue(found: "1,00")]), brain = FakeBrain([[.done("O campo ficou com 1,00.")]])
    let engine = engine(hands, brain), start = engine.headStart(on: "Preenche o valor com 100 e clica")
    let outcome = await engine.run("Preenche o valor com 100 e clica em Salvar", after: start)
    #expect(await hands.performed.isEmpty)
    #expect(outcome == .done("O campo ficou com 1,00."))
  }

  @Test func sayingItIsDoneAfterTheLocalStartWithoutTouchingAnythingIsChecked() async {
    let pages = ["Lista": orders["Lista"]!, "Pedido 975": [text(20, "Pedido 975"), button(21, "Marcar como conferido"), button(22, "Voltar")]]
    let hands = Pages(pages), brain = FakeBrain([[.done("Marquei o pedido 975 como conferido.")], [.step(.clickRef(21)), .done("Marquei.")]])
    _ = await engine(hands, brain).run("Abre o pedido 975 e marca ele como já conferido")
    #expect(await hands.performed == [.press(1), .press(21)])
    #expect(brain.requests.count > 1)
  }

  @Test func aQuestionAnsweredOnTheOpenedScreenIsNotCheckedAgain() async {
    let hands = Pages(orders), brain = FakeBrain([[.done("O telefone é 3333-4444.")]])
    #expect(await engine(hands, brain).run("Abre o pedido 975 e me diz qual é o telefone do cliente") == .done("O telefone é 3333-4444."))
    #expect(brain.requests.count == 1)
  }

  @Test(arguments: ["Abre o Mail depois de salvar o documento", "Abre o Mail depois que o download terminar", "abre o Mail depois da reunião", "Abre o Mail só depois do almoço"])
  func whatComesAfterSomethingElseWaits(_ said: String) async {
    let hands = FakeHands([Snapshot(appID: "com.apple.Notes", appName: "Notas"), Snapshot(appID: "com.apple.mail", appName: "Mail")]), brain = FakeBrain([[.done("Ok.")]])
    let engine = engine(hands, brain)
    #expect(engine.headStart(on: Heard(said)) == nil)
    _ = await engine.run(Heard(said))
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.first?.left == nil)
  }

  @Test(arguments: ["Abre o Mail depois", "Abre o Mail e depois"]) func aSentenceThatMayStillSayAfterWhatDoesNotStart(_ said: String) {
    #expect(engine(FakeHands([price]), FakeBrain([[.done("")]])).headStart(on: Heard(said)) == nil || said.hasSuffix("e depois"))
  }

  @Test(arguments: ["Abre o Mail e depois clica em Salvar", "Abre o Mail, depois clica em Salvar", "Abre o Mail e depois disso clica em Salvar"])
  func whatComesNextStillStarts(_ said: String) {
    #expect(engine(FakeHands([price]), FakeBrain([[.done("")]])).headStart(on: Heard(said)) != nil)
  }

  @Test(arguments: [
    ("Abre o Mail depois", false), ("Abre o Mail e depois", true), ("Abre o Mail e depois clica em Salvar", true), ("Abre o Mail, depois clica em Salvar", true), ("Abre o Mail e depois disso clica em Salvar", true),
  ])
  func onlyWhatComesNextStarts(said: String, starts: Bool) {
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: [button(1, "Salvar")])])
    let engine = Engine(parser: ReflexParser(installedApps: ["Mail"]), hands: hands, brain: FakeBrain([[.done("")]]), companion: Quiet(), patience: .zero)
    #expect((engine.headStart(on: Heard(said)) != nil) == starts)
  }
}
