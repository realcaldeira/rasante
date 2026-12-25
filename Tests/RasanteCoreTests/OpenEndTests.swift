import Foundation
import Testing
@testable import RasanteCore

private actor Shop: Hands {
  private let pages: [String: [ScreenElement]]
  private var page: String, marked: Set<String> = []
  private(set) var pressed: [String] = []

  init(_ pages: [String: [ScreenElement]], start: String) { (self.pages, page) = (pages, start) }

  private var screen: Snapshot {
    Snapshot(appID: "local.loja", appName: "Loja", elements: (pages[page] ?? []).map {
      $0.role == "radio" ? ScreenElement(ref: $0.ref, role: $0.role, label: $0.label, value: marked.contains(page + $0.label) ? "checked" : "unchecked") : $0
    })
  }

  func frontmostAppID() -> String { "local.loja" }
  func snapshot() -> Snapshot { screen }
  func peek() -> Snapshot? { screen }

  func perform(_ action: HandAction) {
    let ref = switch action { case .press(let ref, _): ref; case .fill(let ref, _): ref; default: 0 }
    guard let item = pages[page]?.first(where: { $0.ref == ref }) else { return pressed.append("\(action)") }
    pressed.append(item.label)
    if item.role == "radio" { marked.insert(page + item.label) }
    page = switch item.label {
    case "Voltar": "Lista"
    case "Continuar": page == "Pedido" ? "Entrega" : page == "Entrega" ? "Revisão" : page
    default: pages[item.label] == nil ? page : item.label
    }
  }
}

private struct Silent: Companion { func confirm(_ question: String) async -> Bool { true } }

struct OpenEndTests {
  private static func client(_ name: String, _ first: Int) -> [ScreenElement] {
    [
      ScreenElement(ref: first, role: "text", label: name), ScreenElement(ref: first + 1, role: "radio", label: "Urgente"), ScreenElement(ref: first + 2, role: "field", label: "Recado"),
      ScreenElement(ref: first + 3, role: "button", label: "Salvar"), ScreenElement(ref: first + 4, role: "button", label: "Voltar"),
    ]
  }
  private static let pages = [
    "Lista": [ScreenElement(ref: 1, role: "button", label: "Davi"), ScreenElement(ref: 2, role: "button", label: "Rui"), ScreenElement(ref: 3, role: "button", label: "Pedido")],
    "Davi": client("Davi Rocha", 10), "Rui": client("Rui Melo", 20),
    "Pedido": [ScreenElement(ref: 30, role: "field", label: "Cliente"), ScreenElement(ref: 31, role: "button", label: "Continuar")],
    "Entrega": [ScreenElement(ref: 40, role: "radio", label: "Entregar em casa"), ScreenElement(ref: 41, role: "button", label: "Continuar")],
    "Revisão": [ScreenElement(ref: 50, role: "text", label: "Revisão do pedido"), ScreenElement(ref: 51, role: "button", label: "Finalizar pedido")],
  ]

  private func run(_ said: Heard, from start: String, _ rounds: [[PlanLine]]) async -> (outcome: Outcome, pressed: [String], brain: FakeBrain) {
    let hands = Shop(Self.pages, start: start), brain = FakeBrain(rounds)
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .milliseconds(20))
    let outcome = await engine.run(said)
    return (outcome, await hands.pressed, brain)
  }

  @Test(arguments: [PlanLine.step(.clickRef(11)), .step(.fill(ref: 12, text: "Ligar"))])
  func aChangeThatWasNotSavedIsNotDone(_ change: PlanLine) async {
    let end = await run("deixa o Davi como urgente para mim", from: "Lista", [
      [.step(.clickRef(1)), .look], [change, .look], [.done("O Davi está como urgente.")], [.step(.clickRef(13)), .look], [.done("Salvei.")],
    ])
    #expect(end.outcome == .done("Salvei."))
    #expect(end.pressed.last == "Salvar")
    #expect(end.brain.requests.map(\.claim) == [nil, nil, nil, "O Davi está como urgente.", nil])
    #expect(end.brain.requests.map(\.hasPageToFinish) == [false, true, true, true, false])
  }

  @Test(arguments: [("Buscar cliente", "Achei a Ana."), ("Pesquisar", "Achei a Ana."), ("Recado", "Achei a Ana. Falta salvar.")]) func whatIsTypedInASearchIsNotLeftUnsaved(_ field: String, _ told: String) async {
    let page = [ScreenElement(ref: 60, role: "field", label: field), ScreenElement(ref: 61, role: "button", label: "Salvar")]
    let brain = FakeBrain([[.step(.fill(ref: 60, text: "Ana")), .done("Achei a Ana.")]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: Shop(["Página": page], start: "Página"), brain: brain, companion: Silent(), patience: .milliseconds(20))
    #expect(await engine.run("vê se tem alguma Ana por aí para mim") == .done(told))
  }

  @Test func whatWasSentWithReturnIsNotLeftUnsaved() async {
    let page = [ScreenElement(ref: 60, role: "field", label: "Item"), ScreenElement(ref: 61, role: "button", label: "Salvar")]
    let brain = FakeBrain([[.step(.fill(ref: 60, text: "Tinta")), .step(.key("return")), .done("Coloquei a tinta.")]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: Shop(["Página": page], start: "Página"), brain: brain, companion: Silent(), patience: .milliseconds(20))
    #expect(await engine.run("bota aí uma tinta para mim") == .done("Coloquei a tinta."))
  }

  @Test func whatWasSavedIsNotCheckedAgain() async {
    let end = await run("deixa o Davi como urgente para mim", from: "Lista", [
      [.step(.clickRef(1)), .look], [.step(.clickRef(11)), .step(.clickRef(13)), .look], [.done("Pronto.")],
    ])
    #expect(end.outcome == .done("Pronto."))
    #expect(end.brain.requests.count == 3)
  }

  @Test func onThePageThatWasAlreadyOpenTheSavingIsTheirs() async {
    let end = await run("deixa como urgente para mim e olha se ficou bom", from: "Davi", [[.step(.clickRef(11)), .look], [.done("Ficou.")]])
    #expect(end.outcome == .done("Ficou. Falta salvar."))
    #expect(end.brain.requests.map(\.hasPageToFinish) == [false, false])
  }

  @Test func anotherPageOfTheSameKindIsNotTheOneThatWasOpen() async {
    let end = await run("deixa o Rui como urgente para mim", from: "Davi", [
      [.step(.clickRef(14)), .look], [.step(.clickRef(2)), .look], [.step(.clickRef(21)), .look], [.done("Marquei.")], [.step(.clickRef(23)), .look], [.done("Salvei.")],
    ])
    #expect(end.outcome == .done("Salvei."))
    #expect(end.pressed == ["Voltar", "Rui", "Urgente", "Salvar"])
    #expect(end.brain.requests.map(\.hasPageToFinish) == [false, false, true, true, true, false])
  }

  @Test func whoAskedNotToSaveIsNotAskedAgain() async {
    let end = await run("deixa o Davi como urgente, mas não salva ainda", from: "Lista", [[.step(.clickRef(1)), .look], [.step(.clickRef(11)), .look], [.done("Marquei, sem salvar.")]])
    #expect(end.outcome == .done("Marquei, sem salvar."))
    #expect(end.brain.requests.map(\.hasPageToFinish) == [false, false, false])
  }

  @Test func openingAPageIsNotAChange() async {
    let end = await run("mostra o Davi e me diz se tem recado", from: "Lista", [[.step(.clickRef(1)), .look], [.done("Não tem.")]])
    #expect(end.outcome == .done("Não tem."))
    #expect(end.brain.requests.count == 2)
  }

  @Test func aSequenceOfPagesThatStillGoesOnIsNotDone() async {
    let end = await run("monta um pedido para o Davi, com entrega em casa, e para na revisão", from: "Lista", [
      [.step(.clickRef(3)), .look], [.step(.fill(ref: 30, text: "Davi")), .step(.clickRef(31)), .look], [.done("Parei na revisão.")], [.step(.clickRef(41)), .look], [.done("Parei na revisão.")],
    ])
    #expect(end.outcome == .done("Parei na revisão."))
    #expect(end.pressed == ["Pedido", "Cliente", "Continuar", "Continuar"])
    #expect(end.brain.requests.map(\.claim) == [nil, nil, nil, "Parei na revisão.", nil])
    #expect(end.brain.requests.map(\.hasPageToFinish) == [false, true, true, true, false])
  }

  @Test func norIsItCheckedOnTheSequenceTheUserWasIn() async {
    let end = await run("preenche o cliente com o Davi, continua e me diz como fica a entrega", from: "Pedido", [
      [.step(.fill(ref: 30, text: "Davi")), .step(.clickRef(31)), .look], [.done("A entrega é em casa.")],
    ])
    #expect(end.outcome == .done("A entrega é em casa."))
    #expect(end.brain.requests.map(\.hasPageToFinish) == [false, false])
  }

  @Test func thePageAfterASavedOneIsToFinishToo() async {
    let end = await run("deixa o Davi e o Rui como urgentes para mim", from: "Lista", [
      [.step(.clickRef(1)), .look], [.step(.clickRef(11)), .step(.clickRef(13)), .look], [.step(.clickRef(14)), .step(.click("Rui")), .look],
      [.step(.clickRef(21)), .step(.clickRef(23)), .look], [.done("Marquei os dois.")],
    ])
    #expect(end.outcome == .done("Marquei os dois."))
    #expect(end.brain.requests.map(\.hasPageToFinish) == [false, true, false, true, false])
  }

  @Test func thePageThatALocalStepOpenedIsToFinishToo() async {
    let end = await run("Clica em Davi e clica na mais rápida", from: "Lista", [[.step(.clickRef(11)), .step(.clickRef(13)), .look], [.done("Marquei.")]])
    #expect(end.pressed == ["Davi", "Urgente", "Salvar"])
    #expect(end.brain.requests.map(\.hasPageToFinish) == [true, false])
  }

  private func speak(_ said: String, _ rounds: [[PlanLine]]) async -> (early: [String], all: [String], brain: FakeBrain, atPause: BrainRequest?) {
    let hands = Shop(Self.pages, start: "Lista"), brain = FakeBrain(rounds), words = said.split(separator: " ")
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .milliseconds(20))
    var start: Engine.HeadStart?
    for count in 1...words.count {
      start = engine.headStart(on: Heard(words.prefix(count).joined(separator: " ")), continuing: start)
      await start?.finished()
    }
    let early = await hands.pressed, asked = brain.requests.count, plan = engine.anticipate(Heard(said), after: start)
    _ = await waitUntil { brain.requests.count > asked }
    let atPause = brain.requests.last
    _ = await engine.run(Heard(said), after: start, early: plan)
    return (early, await hands.pressed, brain, atPause)
  }

  @Test func nothingIsSavedWhileThePersonIsStillTalking() async {
    let end = await speak("Clica em Davi, clica na mais rápida e escreve no recado que eu ligo amanhã, mas não salva ainda", [[.step(.clickRef(11)), .step(.clickRef(13)), .done("Marquei.")], [.done("Pronto.")]])
    #expect(end.early == ["Davi", "Urgente"])
    #expect(!end.all.contains("Salvar"))
    #expect(end.brain.requests.allSatisfy { !$0.hasPageToFinish })
  }

  @Test func theRequestMadeInThePauseKnowsWhatWasForbidden() async {
    let end = await speak("Clica em Davi, clica na mais rápida, mas não salva ainda", [[.step(.clickRef(11)), .look], [.done("Marquei, sem salvar.")]])
    #expect(end.atPause?.hasPageToFinish == false)
  }

  @Test(arguments: [PlanLine.step(.clickRef(13)), .step(.click("Salvar")), .step(.key("cmd+s"))])
  func aSaveThatTheModelAddsWaitsForTheEndOfTheSentence(_ save: PlanLine) async {
    let hands = Shop(Self.pages, start: "Davi"), brain = FakeBrain([[.step(.clickRef(11)), save, .done("Marquei.")], [.step(.clickRef(14)), .done("Marquei.")]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .milliseconds(20))
    let plan = engine.anticipate("clica na mais rápida", labels: ["Urgente"])
    await waitUntil { brain.requests.count == 1 }
    let start = engine.headStart(on: "clica na mais rápida e clica", early: plan)
    await start?.finished()
    #expect(await hands.pressed == ["Urgente"])
    _ = await engine.run("clica na mais rápida e clica na seta que volta, sem salvar", after: start)
    #expect(await hands.pressed.starts(with: ["Urgente", "Voltar"]))
    #expect(brain.requests.dropFirst().first?.history == ["clicar em “Urgente”"])
  }

  @Test func whatWasSavedByVoiceIsNotLeftToSave() async {
    let end = await run("Clica em Davi, clica em Salvar e clica na mais rápida", from: "Lista", [[.done("Pronto.")]])
    #expect(end.pressed == ["Davi", "Salvar"])
    #expect(end.brain.requests.allSatisfy { !$0.hasPageToFinish })
  }

  @Test func whoNamesEachClickAlsoSavesByVoice() async {
    let end = await run("Clica em Davi, clica em Urgente e clica na mais rápida", from: "Lista", [[.done("Já está.")]])
    #expect(end.pressed == ["Davi", "Urgente"])
    #expect(end.brain.requests.allSatisfy { $0.claim == nil })
  }

  @Test func onlyOneCheck() async {
    let end = await run("deixa o Davi como urgente para mim", from: "Lista", [[.step(.clickRef(1)), .look], [.step(.clickRef(11)), .look], [.done("Marquei.")], [.done("Marquei mesmo.")]])
    #expect(end.outcome == .done("Marquei mesmo. Falta salvar."))
    #expect(end.brain.requests.count == 4)
  }
}
