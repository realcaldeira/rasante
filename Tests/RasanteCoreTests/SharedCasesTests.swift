import Foundation
import Testing
@testable import RasanteCore

private typealias Item = (role: String, label: String)

private struct Quiet: Companion { func confirm(_ question: String) async -> Bool { false } }

private actor Yes: Companion {
  private(set) var questions = 0

  func confirm(_ question: String) -> Bool {
    questions += 1
    return true
  }
}

private func page(_ items: [Item], in app: String = "local.loja") -> Snapshot {
  Snapshot(appID: app, appName: "Loja", elements: items.enumerated().map { ScreenElement(ref: $0.offset + 1, role: $0.element.role, label: $0.element.label) })
}

private func twoReadings(_ sentence: String, _ dictation: String) -> Heard {
  Heard(sentence: Reading(sentence, confidence: 0.9), dictation: Reading(dictation, confidence: 0.9))
}

private actor LongList: Hands {
  private static let shown = 10, stride = 8
  private let rows: [String], ignored: Int
  private let glimpse: @Sendable (Int) -> String, title: @Sendable () -> String
  private var place: Int, reads = 0
  private(set) var scrolls = 0

  init(_ rows: [String], from place: Int = 0, ignoring ignored: Int = 0, glimpse: @escaping @Sendable (Int) -> String = { _ in "local.loja" }, title: @escaping @Sendable () -> String = { "Pedidos" }) {
    (self.rows, self.place, self.ignored, self.glimpse, self.title) = (rows, place, ignored, glimpse, title)
  }

  func frontmostAppID() -> String { "local.loja" }

  func snapshot() -> Snapshot {
    reads += 1
    let labels = ["Pedidos"] + rows[place..<min(place + Self.shown, rows.count)] + ["Total do mês"]
    return Snapshot(appID: glimpse(scrolls), appName: "Loja", windowTitle: title(), elements: labels.enumerated().map {
      ScreenElement(ref: reads * 1000 + $0.offset, role: "text", label: $0.element)
    } + [ScreenElement(ref: reads * 1000 + 900, role: "button", label: "Novo pedido")])
  }

  func perform(_ action: HandAction) {
    guard case .scroll(let direction) = action else { return }
    scrolls += 1
    guard scrolls > ignored else { return }
    place = max(0, min(max(0, rows.count - Self.shown), place + (direction == .down ? Self.stride : -Self.stride)))
  }
}

struct SearchingAListTests {
  private struct Unmoved: LocalizedError { var errorDescription: String? { "O Mac não deixou." } }

  private static let orders = (0..<60).map { "Pedido \(1088 - $0)" }

  private func engine(_ hands: any Hands, _ brain: FakeBrain) -> Engine {
    Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Quiet(), patience: .milliseconds(20))
  }

  private func finding(_ first: PlanLine) -> FakeBrain { FakeBrain([[first], [.done("Achei.")], [.done("Achei.")]]) }
  private func rows(in lines: [String]) -> [String] { lines.compactMap { $0.hasPrefix(#"text "Pedido "#) ? String($0.dropFirst(6).dropLast()) : nil } }
  private func rows(on screen: Snapshot) -> [String] { screen.elements.map(\.label).filter { $0.hasPrefix("Pedido ") } }

  @Test func saysInWhichItemItWasFound() async {
    let brain = finding(.seek(.down, until: ["1050"]))
    _ = await engine(LongList(Self.orders), brain).run("desce até o pedido 1050 aí")
    #expect(brain.requests[1].history == ["rolei 4 vezes e achei “1050”, em “Pedido 1050”"])
  }

  @Test func aScrollThatDidNothingIsTriedOnceMore() async {
    let brain = finding(.seek(.down, until: ["Pedido 1070"]))
    _ = await engine(LongList(Self.orders, ignoring: 1), brain).run("desce até o pedido 1070 aí")
    #expect(rows(on: brain.requests[1].snapshot).contains("Pedido 1070"))
  }

  @Test func aSearchGoesOnAfterThereIsTooMuchToRemember() async {
    let brain = finding(.seek(.down, until: ["Pedido 150"])), long = String(repeating: "x", count: 100)
    _ = await engine(LongList((0..<400).map { "Pedido \($0) \(long)" }), brain).run("desce até o pedido 150 aí")
    #expect(brain.requests[1].history[0].contains("e achei “Pedido 150”"))
  }

  @Test func theSameRowsInAnotherWindowAreAnotherList() async {
    let brain = FakeBrain([[.seek(.down, until: [])], [.seek(.up, until: [])], [.done("Pronto.")], [.done("Pronto.")]])
    _ = await engine(LongList(Self.orders, title: { brain.requests.isEmpty ? "Pedidos" : "Entregas" }), brain).run("vê qual desses pedidos é o maior")
    #expect(rows(in: brain.requests[2].earlier).filter { $0 == "Pedido 1060" }.count == 2)
  }

  @Test func saysWhyItCouldNotScroll() async {
    let brain = finding(.seek(.down, until: ["Pedido 9"])), hands = FakeHands([page([("text", "Pedido 1")])], errors: [Unmoved()])
    _ = await engine(hands, brain).run("desce até o pedido 9 aí")
    #expect(brain.requests[1].history == ["falhou: rolar até “Pedido 9”. O Mac não deixou."])
  }

  @Test func beingAtTheEndAlreadyIsNotAFailure() async {
    let brain = finding(.seek(.down, until: []))
    _ = await engine(LongList(Self.orders, from: 50), brain).run("vê qual desses pedidos é o maior")
    #expect(brain.requests[1].history == ["a tela já está no fim"])
    #expect(brain.requests[1].failures == 0)
  }

  @Test func lookingForWhatIsAlreadyThereDoesNotGoOnForever() async {
    let brain = FakeBrain([[.seek(.down, until: ["Pedido 1085"])]])
    #expect(await engine(LongList(Self.orders), brain).run("desce até o pedido 1085 aí").kind == "asked")
    #expect(brain.requests.map(\.failures) == [0, 0, 1, 2])
  }

  @Test func scrollingInBetweenStartsThatCountAgain() async {
    let brain = FakeBrain([[.seek(.down, until: ["Pedido 1085"])], [.seek(.down, until: ["Pedido 1050"])], [.seek(.down, until: ["Pedido 1050"])], [.done("Achei.")], [.done("Achei.")]])
    _ = await engine(LongList(Self.orders), brain).run("desce até o pedido 1050 aí")
    #expect(brain.requests.prefix(4).map(\.failures) == [0, 0, 0, 0])
  }

  @Test func aPauseInTheMiddleHoldsTheScrolling() async {
    let list = LongList((0..<4000).map { "Pedido \($0)" }), followUps = FollowUps(), brain = finding(.seek(.down, until: ["Pedido 150"]))
    let run = Task { await engine(list, brain).run("desce até o pedido 150 aí", followUps: followUps) }
    await waitUntil { await list.scrolls >= 2 }
    followUps.pause()
    try? await Task.sleep(for: .milliseconds(80))
    let held = await list.scrolls
    try? await Task.sleep(for: .milliseconds(150))
    #expect(await list.scrolls == held)
    followUps.resume()
    _ = await run.value
    #expect(rows(on: brain.requests[1].snapshot).contains("Pedido 150"))
  }

  @Test(arguments: [1, 2]) func aBlockedAppSeenForAnInstantEndsTheSearch(turn: Int) async {
    let list = LongList(Self.orders, glimpse: { $0 == turn ? "com.apple.keychainaccess" : "local.loja" }), brain = FakeBrain([[.step(.scroll(.down)), .seek(.down, until: ["Pedido 1030"])]])
    #expect(await engine(list, brain).run("desce até o pedido 1030 aí") == .blocked)
    #expect(await list.scrolls == turn)
    #expect(brain.requests.count == 1)
  }

  @Test(arguments: [("Pedido 98", "Pedido 981", false), ("Pedido 98", "Pedido 981 e Pedido 98", true), (" ", "Pedido 9", false)])
  func findsOnlyWholeWords(wanted: String, label: String, isThere: Bool) {
    #expect((page([("text", label)]).mention(of: [wanted]) != nil) == isThere)
  }

  @Test func whatStoppedTheScrollingDoesNotCountAsAScreen() async {
    let list = LongList((0..<4000).map { "Pedido \($0)" }), followUps = FollowUps(), brain = finding(.seek(.down, until: ["Pedido 3999"]))
    let run = Task { await engine(list, brain).run("desce até o último pedido aí", followUps: followUps) }
    await waitUntil { await list.scrolls >= 2 }
    followUps.add("tá bom aí")
    _ = await run.value
    #expect(brain.requests[1].later == ["tá bom aí"])
    #expect(brain.requests[1].screens == 0)
  }
}

struct RowsThatPassedTests {
  private func screen(_ labels: [String]) -> Snapshot {
    Snapshot(appID: "local.loja", appName: "Loja", windowTitle: "Pedidos", elements: labels.enumerated().map { ScreenElement(ref: $0.offset, role: "text", label: $0.element) })
  }

  @Test func theRowsThatEndWhereTheKnownOnesBeginAreNotRepeated() {
    let known = (0..<50).map { "Pedido \($0)" }
    var trail = Trail(.up, from: screen(["Pedido 90", "Pedido 91"] + known.prefix(20)), isWhole: true)
    trail.add(screen(["Outra coisa"]))
    #expect(trail.rows(without: [screen(known)]).map(\.label) == ["Pedido 90", "Pedido 91"])
  }

  @Test func whatStaysInPlaceDoesNotFillTheMemory() {
    let header = String(repeating: "a", count: 2000)
    var trail = Trail(.down, from: screen([header, "Pedido 0"]), isWhole: true)
    for row in 1...100 { trail.add(screen([header, "Pedido \(row)"])) }
    #expect(!trail.isFull)
  }
}

struct OpeningByNameTests {
  private let parser = ReflexParser(installedApps: ["Safari", "Notes", "Contacts"])

  private static let unsettled = {
    var answer = Heard("abre a Elisa Prado")
    answer.pending = PendingQuestion(request: "Abre um cliente", question: "Qual?")
    return [twoReadings("abre a Elisa Prado", "não abre a Elisa Prado"), twoReadings("abre a Elisa Prado", "abre Elisa sem salvar"), answer]
  }()

  private func run(_ said: Heard, on screen: Snapshot) async -> (performed: [HandAction], requests: Int) {
    let hands = FakeHands([screen]), brain = FakeBrain([[.ignore]])
    _ = await Engine(parser: parser, hands: hands, brain: brain, companion: Yes(), patience: .milliseconds(10)).run(said)
    return (await hands.performed, brain.requests.count)
  }

  @Test func anItemThatIsOffDoesNotCompeteForTheName() async {
    let screen = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "button", label: "Elisa Prado", isEnabled: false), ScreenElement(ref: 2, role: "button", label: "Elisa Prado")])
    let (performed, requests) = await run("abre a Elisa Prado", on: screen)
    #expect(performed == [.press(2)])
    #expect(requests == 0)
  }

  @Test(arguments: unsettled) func whatMayMeanSomethingElseIsForTheModel(_ said: Heard) async {
    let (performed, requests) = await run(said, on: page([("button", "Elisa Prado")]))
    #expect(performed.isEmpty)
    #expect(requests > 0)
  }

  @Test func theModelNeverSeesTheScreenFromBeforeAStep() async throws {
    let screen = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "field", label: "Cidade", value: "Recife")])
    let hands = FakeHands([screen], errors: [UnexpectedValue(found: "Nata")], renumbers: true), brain = FakeBrain([[.ignore]])
    _ = await Engine(parser: parser, hands: hands, brain: brain, companion: Yes(), patience: .milliseconds(10)).run("troca a cidade para Natal")
    #expect(!brain.requests.isEmpty)
    let request = try #require(brain.requests.first)
    #expect(request.history.count == 1)
    #expect(request.snapshot.elements[0].ref != 101)
  }
}

struct SpeakingNaturallyTests {
  private let parser = ReflexParser(installedApps: ["Safari", "Notas"])
  private let labels = ["Marcar como conferido", "Salvar", "Imprimir etiqueta", "Imprimir etiqueta grande", "Assistir agora"]

  private func run(_ said: Heard, on items: [Item]) async -> (performed: [HandAction], requests: Int, questions: Int) {
    let hands = FakeHands([page(items)]), brain = FakeBrain([[.ignore]]), companion = Yes()
    _ = await Engine(parser: parser, hands: hands, brain: brain, companion: companion, patience: .milliseconds(10)).run(said)
    return (await hands.performed, brain.requests.count, await companion.questions)
  }

  @Test(arguments: [
    ("aperta o botão Enter", Step.click("Enter")), ("por favor, agora me abre o Safari", .openApp("Safari")), ("rola para baixo agora", .scroll(.down)), ("aperta esc aí", .key("esc")),
    ("Explica aí salvar", .click("salvar")), ("rola a página para cima para baixo", nil), ("fecha o tab", nil),
  ])
  func courtesyDoesNotChangeAnOrder(said: String, step: Step?) {
    #expect(parser.parse(said) == step)
  }

  @Test(arguments: [("Assistir por favor aí agora", "Assistir"), ("Agora", "Agora"), ("Por favor", "Por favor")])
  func onlyWhatComesAfterTheNameIsCourtesy(text: String, name: String) {
    #expect(withoutTail(text) == name)
  }

  @Test(arguments: [("escolhe Entregar agora", 5), ("clica aqui", 6)])
  func aNameThatEndsLikeAPoliteWordIsKept(said: String, pressed: Int) async {
    let items: [Item] = [("button", "Assistir"), ("button", "Assistir agora"), ("radio", "Retirar na loja"), ("radio", "Entregar"), ("radio", "Entregar agora"), ("link", "Aqui")]
    #expect(await run(Heard(said), on: items).performed == [.press(pressed)])
  }

  @Test func anOrderThatIsTheNameOfAButtonPressesIt() async {
    let label = "Trocar senha por SMS"
    let (performed, requests, questions) = await run("troca a senha por SMS", on: [("text", label), ("button", "Outro"), ("button", label), ("button", label + " depois")])
    #expect(performed == [.press(3)])
    #expect((requests, questions) == (0, 0))
  }

  @Test(arguments: [
    ("marco como conferido", ["Marcar como conferido"]), ("pedidos novos", ["Pedidos novos"]), ("marca como conferido e desce", ["Marcar como conferido", "Marcar como conferido e avisar"]),
  ])
  func anythingLessIsForTheModel(said: String, buttons: [String]) async {
    let (performed, requests, _) = await run(Heard(said), on: buttons.map { ("button", $0) })
    #expect(performed.isEmpty)
    #expect(requests > 0)
  }

  @Test func thePlainWayBackComesFirst() async {
    #expect(await run("volta uma página", on: [("button", "Voltar para a lista"), ("button", "Voltar")]).performed == [.press(2)])
  }

  @Test func goingBackIsTheWholeSentence() {
    var answer = Heard("volta")
    answer.pending = PendingQuestion(request: "Abre um cliente", question: "Qual?")
    #expect(parser.goesBack("Volta aí."))
    #expect(!parser.goesBack(twoReadings("volta", "solta")))
    #expect(!parser.goesBack(answer))
  }

  @Test func aWholeNameEndsTheSentenceSooner() {
    #expect(parser.neededPause(after: "clica em Assistir agora", labels: labels) == .milliseconds(200))
  }

  @Test func aNameFollowedByCourtesyNeedsNoModel() {
    #expect(!parser.needsModel("escolhe Imprimir etiqueta agora", labels: labels))
  }

  @Test func aSideThatOneOfThemHeardIsEnough() {
    #expect(parser.neededPause(after: twoReadings("rola a página", "rola para cima")) == .milliseconds(200))
  }

  @Test func goingBackMayBeTheFirstOfManyOrders() async {
    let result = await run("Volta e clica em Pedidos", on: [("button", "Voltar para a lista"), ("button", "Pedidos")])
    #expect(result.performed == [.press(1), .press(2)])
    #expect(result.requests == 0)
  }

  @Test func aSafePurchaseIsStillAPurchase() {
    #expect(SafetyPolicy().verdict(for: .click("Compra segura"), frontmostApp: "com.apple.Notes") == .confirm)
  }
}

struct WhatIsLeftToDoTests {
  @Test(arguments: ["Escrevi “Oi, Ana. Vou chegar às nove.”", "Respondi que está tudo certo e vou chegar às nove.", "Vou Nessa está aberto."])
  func whatWasWrittenIsNotAPromise(summary: String) async {
    let brain = FakeBrain([[.step(.key("space")), .done(summary)]])
    let engine = Engine(parser: ReflexParser(installedApps: ["Notas"]), hands: FakeHands([page([("button", "Salvar")])]), brain: brain, companion: Yes(), patience: .zero)
    #expect(await engine.run("faz o próximo passo para mim") == .done(summary))
    #expect(brain.requests.count == 1)
  }

  @Test(arguments: [("marca como urgente", false), ("marca a Carla como urgente", true)])
  func whatWasAlreadyDoneDoesNotCount(left: String, isBeyond: Bool) {
    let open = page([("text", "Cliente"), ("button", "Marcar como urgente"), ("button", "Voltar")])
    #expect(BrainRequest(utterance: "Abre a Elisa Prado e \(left)", snapshot: open, history: ["clicar em “Elisa Prado”"], left: left).isBeyondTheScreen == isBeyond)
  }
}

struct OwnDataTests {
  private let mail = Snapshot(appID: "com.apple.mail", appName: "Mail", elements: [ScreenElement(ref: 1, role: "button", label: "Salvar")])

  private func wholeText(_ said: String, later: [String] = [], answering pending: PendingQuestion? = nil) throws -> String {
    let request = BrainRequest(utterance: said, snapshot: mail, history: [], later: later, pending: pending)
    return String(decoding: try #require(try ClaudeBrain.urlRequest(for: request, credential: .apiKey("chave"), owner: "Rita Souza").httpBody), as: UTF8.self)
  }

  @Test func theNameGoesWithOtherDataOfTheOwner() throws {
    #expect(try wholeText("coloca meu telefone e meu nome").contains(#"<user>\nRita Souza\n<\/user>"#))
  }

  @Test(arguments: ["vê se meu nome está na lista", "coloca o recado do meu chefe, o nome dele é Caio", "coloca meu cliente na lista pelo nome"])
  func theNameOfTheOwnerStaysHereOtherwise(said: String) throws {
    #expect(try !wholeText(said).contains("Rita"))
  }

  @Test func theNameMayBeAskedForInAnAnswerOrLater() throws {
    #expect(try wholeText("meu nome completo", answering: PendingQuestion(request: "Preenche o formulário", question: "Que nome eu coloco?")).contains("Rita Souza"))
    #expect(try wholeText("preenche o formulário", later: ["coloca meu nome"]).contains("Rita Souza"))
  }

  @Test func otherDataOfTheUserComeWithTheirRuleAndWithoutTheName() throws {
    let text = try wholeText("coloca meu telefone")
    #expect(text.contains("The user is talking about their own data."))
    #expect(!text.contains(#"<user>\n"#))
  }
}

private actor Sales: Hands {
  private(set) var performed: [HandAction] = []
  private var opened: Int?
  private let delay: Duration

  init(opensAfter delay: Duration = .zero) { self.delay = delay }

  func frontmostAppID() -> String { "local.loja" }
  func peek() -> Snapshot? { snapshot() }

  func snapshot() -> Snapshot {
    let elements = opened.map { [ScreenElement(ref: 20, role: "text", label: "Pedido \($0)"), ScreenElement(ref: 21, role: "button", label: "Marcar como conferido"), ScreenElement(ref: 22, role: "button", label: "Voltar")] }
      ?? [ScreenElement(ref: 1, role: "button", label: "Pedido 975"), ScreenElement(ref: 2, role: "button", label: "Pedido 974"), ScreenElement(ref: 3, role: "button", label: "Enviar tudo")]
    return Snapshot(appID: "local.loja", appName: "Loja", elements: elements)
  }

  func perform(_ action: HandAction) {
    performed.append(action)
    guard case .press(let ref, _) = action, ref < 3 else { return }
    if delay == .zero { return opened = 976 - ref }
    Task {
      try? await Task.sleep(for: delay)
      opened = 976 - ref
    }
  }
}

struct StartingLocallyTests {
  private static let said: Heard = "Abre o pedido 975 e marca ele como já conferido"
  private static let openedAndMarked: [HandAction] = [.press(1), .press(21)]

  private func engine(_ hands: Sales, _ brain: FakeBrain, patience: Duration = .milliseconds(20)) -> Engine {
    Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Quiet(), patience: patience)
  }

  @Test func theLocalStepsWaitWhileItIsPaused() async {
    let hands = Sales(), brain = FakeBrain([[.step(.clickRef(21)), .done("Marquei.")]]), followUps = FollowUps()
    followUps.pause()
    let run = Task { await engine(hands, brain).run(Self.said, followUps: followUps) }
    try? await Task.sleep(for: .milliseconds(80))
    #expect(await hands.performed.isEmpty)
    followUps.resume()
    _ = await run.value
    #expect(await hands.performed == Self.openedAndMarked)
  }

  @Test func aPlanAskedInThePauseIsNotRepeatedByTheLocalSteps() async {
    let hands = Sales(), brain = FakeBrain([[.step(.clickRef(1)), .done("Abri.")]]), engine = engine(hands, brain)
    #expect(await engine.run(Self.said, early: engine.anticipate(Self.said)) == .done("Abri."))
    #expect(await hands.performed == [.press(1)])
    #expect(brain.requests.count == 1)
  }

  @Test func eachDirectStepWaitsForTheScreenOfTheOneBefore() async {
    let hands = Sales(opensAfter: .milliseconds(60)), engine = engine(hands, FakeBrain([[.ignore]]), patience: .seconds(3))
    #expect(await engine.run("Clica em Pedido 975 e clica em Marcar como conferido", early: engine.anticipate("vê o que tem aqui")) == .done(""))
    #expect(await hands.performed == Self.openedAndMarked)
  }

  @Test func aSearchAfterAClickStartsOnTheScreenItOpened() async {
    let hands = Sales(opensAfter: .milliseconds(40)), brain = FakeBrain([[.step(.clickRef(1)), .seek(.down, until: ["Marcar como conferido"])], [.done("Achei.")]])
    _ = await engine(hands, brain, patience: .seconds(2)).run("vê se dá para conferir o mais novo")
    #expect(brain.requests[1].history == ["clicar em “Pedido 975”", "“Marcar como conferido” já está na tela, em “Marcar como conferido”"])
    #expect(await hands.performed == [.press(1)])
  }

  @Test(arguments: ["Abre o pedido 975, não, o 974, e marca ele como já conferido", "Abre o pedido 975 e marca ele como já conferido, mas não salva", "Abre o pedido 970 e marca ele como já conferido", "Vê o pedido 975 e abre o 974"])
  func whatWasNotStartedHasNothingLeft(_ said: String) async throws {
    let brain = FakeBrain([[.done("Ok.")]])
    _ = await engine(Sales(), brain).run(Heard(said))
    #expect(try #require(brain.requests.first).left == nil)
  }
}

struct StartingEarlyTests {
  private let form = page([
    ("field", "Nome"), ("field", "Cidade"), ("radio", "Retirar na loja"), ("button", "Continuar"), ("button", "Salvar"), ("button", "Salvar e fechar"), ("button", "Enviar"), ("checkbox", "Embrulhar"),
  ])

  private func engine(_ hands: FakeHands, _ brain: FakeBrain) -> Engine {
    Engine(parser: ReflexParser(installedApps: ["Mail", "Notas"]), hands: hands, brain: brain, companion: Quiet(), patience: .zero)
  }

  @Test(arguments: [("Salvar", HandAction.press(1)), ("Cancelar", .key("cmd+s"))])
  func savingEarlyUsesTheButtonOfThePageAndOtherwiseTheKey(label: String, action: HandAction) async {
    let hands = FakeHands([page([("button", label)])])
    _ = await engine(hands, FakeBrain([[.done("")]])).headStart(on: "salva e clica")?.finished()
    #expect(await hands.performed == [action])
  }

  @Test func aButtonThatIsOffDoesNotHoldTheOrder() async {
    let elements = [ScreenElement(ref: 1, role: "button", label: "Continuar", isEnabled: false), ScreenElement(ref: 2, role: "button", label: "Continuar")]
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: elements)])
    _ = await engine(hands, FakeBrain([[.done("")]])).headStart(on: "clica em continuar e rola")?.finished()
    #expect(await hands.performed == [.press(2)])
  }

  @Test func theModelKnowsWhichPieceItIsDoing() async {
    let brain = FakeBrain([[.done("Segui.")]])
    _ = await engine(FakeHands([form]), brain).headStart(on: "rola para baixo e vai para a próxima etapa e clica")?.finished()
    #expect(brain.requests.map(\.left) == ["vai para a próxima etapa"])
  }

  @Test func andWhatIsLeftWhenItIsAskedInThePause() async {
    let brain = FakeBrain([[.done("Segui.")]]), engine = engine(FakeHands([form]), brain)
    let later = engine.anticipate("rola para baixo e vai para a próxima etapa", after: engine.headStart(on: "rola para baixo e vai"))
    await waitUntil { brain.requests.count == 1 }
    let alone = engine.anticipate("vai para a próxima etapa")
    await waitUntil { brain.requests.count == 2 }
    withExtendedLifetime((later, alone)) {}
    #expect(brain.requests.map(\.left) == ["vai para a próxima etapa", nil])
  }

  @Test func whenNothingIsLeftNothingIsAsked() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.done("Pronto.")]]), engine = engine(hands, brain)
    #expect(await engine.run("Rola para baixo.", after: engine.headStart(on: "rola para baixo e clica")) == .done(""))
    #expect(await hands.performed == [.scroll(.down)])
    #expect(brain.requests.isEmpty)
  }
}
