import CoreGraphics
import Foundation
import Testing
@testable import RasanteCore

private actor LateButton: Hands {
  private(set) var looks = 0
  private(set) var signals: [ChaseSignal] = []
  private(set) var clicks: [HandAction] = [], chased: [Chase] = []
  private let shownAt: Int, label: String, sees: Bool
  init(shownAt: Int, label: String = "Baixar", sees: Bool = true) { (self.shownAt, self.label, self.sees) = (shownAt, label, sees) }

  func frontmostAppID() -> String { "local.loja" }
  func canSee() -> Bool { sees }
  func snapshot() -> Snapshot {
    looks += 1
    let shown = looks < shownAt ? [] : [ScreenElement(ref: looks * 100 + 1, role: "button", label: label)]
    return Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: looks * 100, role: "text", label: "Preparando")] + shown)
  }
  func perform(_ action: HandAction) { clicks.append(action) }
  func chase(_ chase: Chase, signal: @escaping @Sendable () -> ChaseSignal, mayClick: @escaping @Sendable (String) -> Bool) -> Int? {
    chased.append(chase)
    signals.append(signal())
    return mayClick("") && !mayClick("Excluir conta") ? 7 : 0
  }
}

private actor Download: Hands {
  private(set) var clicked: [String] = []
  private var front = "local.loja", looksAfter = 0, screen = Snapshot(appID: "", appName: "")
  private let opensAnotherApp: Bool
  init(opensAnotherApp: Bool = false) { self.opensAnotherApp = opensAnotherApp }

  func frontmostAppID() -> String { front }
  func snapshot() -> Snapshot {
    var labels = ["Baixar", "Ajuda"]
    if !clicked.isEmpty {
      looksAfter += 1
      if looksAfter > 1, opensAnotherApp { front = "local.baixador" }
      labels = ["Baixando", "Ajuda"] + (looksAfter > 6 ? ["Abrir"] : [])
    }
    screen = Snapshot(appID: front, appName: front, elements: labels.enumerated().map { ScreenElement(ref: looksAfter * 10 + $0.offset + 1, role: "button", label: $0.element) })
    return screen
  }
  func perform(_ action: HandAction) {
    guard case .press(let ref, _) = action, let item = screen.elements.first(where: { $0.ref == ref }) else { return }
    clicked.append(item.label)
  }
}

private actor Refusing: Hands {
  private let problem: any Error
  init(_ problem: any Error) { self.problem = problem }
  func frontmostAppID() -> String { "local.loja" }
  func snapshot() -> Snapshot { Snapshot(appID: "local.loja", appName: "Loja") }
  func canSee() -> Bool { true }
  func perform(_ action: HandAction) {}
  func chase(_ chase: Chase, signal: @escaping @Sendable () -> ChaseSignal, mayClick: @escaping @Sendable (String) -> Bool) throws -> Int? { throw problem }
}

private struct Reply: Companion {
  let yes: Bool
  func confirm(_ question: String) async -> Bool { yes }
}

struct ChaseTests {
  private let parser = ReflexParser(installedApps: ["Safari"])

  @Test(arguments: [
    ("Clica no quadrado azul sempre que aparecer", "quadrado azul", nil, 60),
    ("Clica nos quadrados azuis que aparecerem", "quadrados azuis", nil, 60),
    ("Fica clicando no círculo verde", "circulo verde", nil, 60),
    ("Vai clicando nos círculos verdes por trinta segundos", "circulos verdes", nil, 30),
    ("clique em todos os quadrados vermelhos que forem aparecendo durante 2 minutos", "quadrados vermelhos", nil, 120),
    ("Clica no círculo azul assim que aparecer", "circulo azul", 1, 60),
  ])
  func understandsAChaseByShape(_ said: String, _ name: String, _ times: Int?, _ seconds: Int) {
    #expect(parser.chase(in: Heard(said)) == Chase(target: .shape(name), times: times, limit: .seconds(seconds)))
  }

  @Test(arguments: ["Clica em Baixar assim que aparecer", "clica no botão Baixar quando aparecer", "Assim que aparecer o Baixar, clica nele", "Quando aparecer Baixar clica"])
  func understandsAButtonThatIsStillToCome(_ said: String) {
    #expect(parser.chase(in: Heard(said)) == Chase(target: .named("baixar"), times: 1, limit: .seconds(300)))
  }

  @Test(arguments: ["Clica em Baixar", "Clica no quadrado azul", "Me avisa quando aparecer o Baixar", "Não clica em Baixar quando aparecer", "Fica clicando em Baixar", "quando terminar clica em salvar"])
  func leavesTheRestAlone(_ said: String) {
    #expect(parser.chase(in: Heard(said)) == nil)
  }

  @Test(arguments: [
    "Clica em Baixar e clica em Abrir assim que aparecer", "Clica em Baixar, depois clica em Abrir quando aparecer", "quando aparecer Salvar clica e quando aparecer Fechar clica",
    "clica em Baixar abre o Safari assim que aparecer",
  ])
  func severalOrdersAreNotOneButton(_ said: String) {
    #expect(parser.chase(in: Heard(said)) == nil)
    #expect(parser.sequence(in: said).isEmpty)
  }

  @Test(arguments: ["Clica em Salvar e fechar assim que aparecer", "Quando aparecer Salvar e fechar, clica nele"]) func aNameWithAnAndIsStillOneButton(_ said: String) {
    #expect(parser.chase(in: Heard(said))?.target == .named("salvar e fechar"))
  }

  @Test(arguments: [false, true]) func theFirstOrderIsDoneAndTheLastOneWaits(opensAnotherApp: Bool) async {
    let hands = Download(opensAnotherApp: opensAnotherApp), brain = FakeBrain([[.done("x")]])
    let engine = Engine(parser: parser, hands: hands, brain: brain, companion: Reply(yes: true), patience: .milliseconds(300))
    #expect(await engine.run("Clica em Baixar e clica em Abrir assim que aparecer") == .done("Cliquei em “Abrir” assim que apareceu."))
    #expect(await hands.clicked == ["Baixar", "Abrir"])
    #expect(brain.requests.isEmpty)
  }

  @Test func theLastOrderWaitsEvenIfTheFirstWasDoneWhileThePersonSpoke() async {
    let hands = Download(), brain = FakeBrain([[.done("x")]])
    let engine = Engine(parser: parser, hands: hands, brain: brain, companion: Reply(yes: true), patience: .milliseconds(300))
    let start = engine.headStart(on: "Clica em Baixar e clica")
    #expect(engine.anticipate("Clica em Baixar e clica em Abrir assim que aparecer", after: start) == nil)
    #expect(await engine.run("Clica em Baixar e clica em Abrir assim que aparecer", after: start) == .done("Cliquei em “Abrir” assim que apareceu."))
    #expect(await hands.clicked == ["Baixar", "Abrir"])
    #expect(brain.requests.isEmpty)
  }

  @Test func whatWasSaidDuringTheWaitAlsoCountsAfterAFirstOrder() async {
    let hands = Download(), brain = FakeBrain([[.done("Tudo bem.")]]), followUps = FollowUps()
    let engine = Engine(parser: parser, hands: hands, brain: brain, companion: Reply(yes: true), patience: .milliseconds(300))
    let work = Task { await engine.run("Clica em Baixar e clica em Abrir assim que aparecer", followUps: followUps) }
    await waitUntil { await hands.clicked == ["Baixar"] }
    followUps.add("não abre mais")
    #expect(await work.value == .done("Tudo bem."))
    #expect(await hands.clicked == ["Baixar"])
    #expect(brain.requests.first?.later == ["não abre mais"])
  }

  @Test func waitsForTheButtonAndClicksOnce() async {
    let hands = LateButton(shownAt: 4), brain = FakeBrain([[.done("x")]])
    #expect(await Engine(parser: parser, hands: hands, brain: brain, companion: Reply(yes: true)).run("Clica em Baixar assim que aparecer") == .done("Cliquei em “Baixar” assim que apareceu."))
    #expect(await hands.clicks.count == 1)
    #expect(brain.requests.isEmpty)
  }

  @Test func aDangerousButtonStillAsks() async {
    let hands = LateButton(shownAt: 2, label: "Excluir conta")
    #expect(await Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("x")]]), companion: Reply(yes: false)).run("Clica em Excluir conta assim que aparecer") == .declined)
    #expect(await hands.clicks.isEmpty)
  }

  @Test func theButtonIsOnlyClickedInTheAppWhereItWasAsked() async {
    let installer = Snapshot(appID: "local.instalador", appName: "Instalador", elements: [ScreenElement(ref: 1, role: "text", label: "Copiando arquivos")])
    let shop = Snapshot(appID: "com.google.Chrome", appName: "Google Chrome", windowTitle: "Carrinho", elements: [ScreenElement(ref: 2, role: "button", label: "Continuar")])
    let ready = Snapshot(appID: "local.instalador", appName: "Instalador", elements: [ScreenElement(ref: 7, role: "button", label: "Continuar")])
    let hands = FakeHands([installer]), work = Task { await Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("x")]]), companion: Reply(yes: true)).run("Clica em Continuar quando aparecer") }
    try? await Task.sleep(for: .milliseconds(150))
    await hands.bringToFront(shop)
    try? await Task.sleep(for: .milliseconds(400))
    #expect(await hands.performed.isEmpty)
    await hands.bringToFront(ready)
    #expect(await work.value == .done("Cliquei em “Continuar” assim que apareceu."))
    #expect(await hands.performed == [.press(7)])
  }

  @Test func aShapeIsChasedByTheHandsAndWhatIsDangerousIsRefused() async {
    let hands = LateButton(shownAt: 1), brain = FakeBrain([[.done("x")]])
    #expect(await Engine(parser: parser, hands: hands, brain: brain, companion: Reply(yes: true)).run("Fica clicando no quadrado azul") == .done("Cliquei 7 vezes."))
    #expect(await hands.chased.count == 1)
    #expect(brain.requests.isEmpty)
  }

  @Test func withoutSightTheModelAnswers() async {
    let hands = LateButton(shownAt: 1, sees: false), brain = FakeBrain([[.done("Preciso ver a tela.")]])
    _ = await Engine(parser: parser, hands: hands, brain: brain, companion: Reply(yes: true)).run("Fica clicando no quadrado azul")
    #expect(await hands.chased.isEmpty)
    #expect(!brain.requests.isEmpty)
  }

  @Test(arguments: [("Fica clicando no quadrado azul por 999999999999999999 minutos", 300), ("Fica clicando no quadrado azul por 9 minutos", 300), ("Fica clicando no quadrado azul por 2 minutos", 120)])
  func aHugeTimeIsCut(_ said: String, _ seconds: Int) {
    #expect(parser.chase(in: Heard(said))?.limit == .seconds(seconds))
  }

  @Test func waitHoldsTheClickUntilToldToGoOn() async {
    let hands = LateButton(shownAt: 3), followUps = FollowUps()
    followUps.pause()
    let work = Task { await Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("x")]]), companion: Reply(yes: true)).run("Clica em Baixar assim que aparecer", followUps: followUps) }
    try? await Task.sleep(for: .milliseconds(500))
    #expect(await hands.clicks.isEmpty)
    followUps.resume()
    #expect(await work.value == .done("Cliquei em “Baixar” assim que apareceu."))
    #expect(await hands.clicks.count == 1)
  }

  @Test func whatIsSaidMeanwhileGoesToTheModelBeforeAnyClick() async {
    let hands = LateButton(shownAt: 4), brain = FakeBrain([[.done("Tudo bem, não clico.")]]), followUps = FollowUps()
    let work = Task { await Engine(parser: parser, hands: hands, brain: brain, companion: Reply(yes: true)).run("Clica em Baixar assim que aparecer", followUps: followUps) }
    await waitUntil { await hands.looks > 0 }
    followUps.add("não clica mais")
    #expect(await work.value == .done("Tudo bem, não clico."))
    #expect(await hands.clicks.isEmpty)
    #expect(brain.requests.first?.later == ["não clica mais"])
  }

  @Test func theHandsAreToldToHoldAndToStop() async {
    let hands = LateButton(shownAt: 1), followUps = FollowUps()
    followUps.pause()
    _ = await Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("x")]]), companion: Reply(yes: true)).run("Fica clicando no quadrado azul", followUps: followUps)
    followUps.resume()
    #expect(await hands.signals == [.hold])
    followUps.add("agora no vermelho")
    let brain = FakeBrain([[.done("Certo.")]])
    #expect(await Engine(parser: parser, hands: hands, brain: brain, companion: Reply(yes: true)).run("Fica clicando no quadrado azul", followUps: followUps) == .done("Certo."))
    #expect(await hands.signals == [.hold, .stop])
    #expect(brain.requests.first?.history.contains { $0.contains("cliquei 7 vezes") } == true)
  }

  @Test func withNothingSaidTheHandsGoOn() async {
    let hands = LateButton(shownAt: 1)
    _ = await Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("x")]]), companion: Reply(yes: true)).run("Fica clicando no quadrado azul")
    #expect(await hands.signals == [.go])
  }

  @Test func handsThatCannotChaseAShapeLeaveItToTheModel() async {
    let brain = FakeBrain([[.ignore]]), hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja")])
    #expect(await Engine(parser: parser, hands: hands, brain: brain, companion: Reply(yes: true)).run("Fica clicando no quadrado azul") == .ignored)
    #expect(brain.requests.count == 1)
  }

  @Test func aDirectCommandAlreadyCorrectedGoesToTheModel() async {
    let hands = LateButton(shownAt: 1), brain = FakeBrain([[.done("Certo.")]]), followUps = FollowUps()
    followUps.add("não clica")
    #expect(await Engine(parser: parser, hands: hands, brain: brain, companion: Reply(yes: true)).run("Clica em Baixar", followUps: followUps) == .done("Certo."))
    #expect(await hands.clicks.isEmpty)
    #expect(brain.requests.first?.later == ["não clica"])
  }

  @Test func whatTheHandsRefuseEndsTheChase() async {
    func ending(_ problem: any Error) async -> Outcome {
      await Engine(parser: parser, hands: Refusing(problem), brain: FakeBrain([[.done("x")]]), companion: Reply(yes: true)).run("Fica clicando no quadrado azul")
    }
    #expect(await ending(SecureFieldRefused()) == .blocked)
    #expect(await ending(ChaseStopped(name: "Excluir")) == .failed("Parei: ali está “Excluir”, e isso eu só faço com a sua confirmação."))
  }

  @Test func aButtonThatIsAlreadyThereIsClickedAtOnce() async {
    let hands = LateButton(shownAt: 1)
    #expect(await Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("x")]]), companion: Reply(yes: true)).run("Clica em Baixar assim que aparecer") == .done("Cliquei em “Baixar”."))
    #expect(await hands.clicks.count == 1)
  }

  @Test func thereIsNothingToAskTheModelInAdvance() {
    let engine = Engine(parser: parser, hands: LateButton(shownAt: 1), brain: FakeBrain([[.done("x")]]), companion: Reply(yes: true))
    #expect(engine.anticipate("Clica em Baixar assim que aparecer", labels: ["Preparando"]) == nil)
  }

  @Test(arguments: ["não clica em Baixar assim que aparecer", "clica em Baixar assim que aparecer não"])
  func oneEarThatHeardANoIsEnoughToLeaveItToTheModel(other: String) {
    #expect(parser.chase(in: heard("clica em Baixar assim que aparecer", 1, other, 1)) == nil)
  }

  @Test func theScreenIsReadAgainAfterAWait() async {
    let hands = LateButton(shownAt: 1), followUps = FollowUps()
    followUps.pause()
    let work = Task { await Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("x")]]), companion: Reply(yes: true)).run("Clica em Baixar assim que aparecer", followUps: followUps) }
    await waitUntil { await hands.looks > 0 }
    followUps.resume()
    #expect(await work.value == .done("Cliquei em “Baixar”."))
    #expect(await hands.clicks == [.press(201)])
  }

  @Test func stoppingEndsTheWait() async {
    let hands = LateButton(shownAt: .max)
    let work = Task { await Engine(parser: parser, hands: hands, brain: FakeBrain([[.done("x")]]), companion: Reply(yes: true)).run("Clica em Baixar assim que aparecer") }
    try? await Task.sleep(for: .milliseconds(80))
    work.cancel()
    #expect(await work.value == .cancelled)
    #expect(await hands.clicks.isEmpty)
  }
}
