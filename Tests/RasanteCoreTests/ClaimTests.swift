import Foundation
import Testing
@testable import RasanteCore

private actor Card: Hands {
  private(set) var performed: [HandAction] = []
  private var isOpen = false
  private let row: String, title: String

  init(row: String = "Davi Rocha", title: String = "text") { (self.row, self.title) = (row, title) }

  func frontmostAppID() -> String { "local.loja" }
  func snapshot() -> Snapshot { screen }
  func peek() -> Snapshot? { screen }

  private var screen: Snapshot {
    let page = isOpen
      ? [
        ScreenElement(ref: 11, role: title, label: "Davi Rocha"), ScreenElement(ref: 12, role: "radio", label: "Urgente", value: "0"), ScreenElement(ref: 13, role: "button", label: "Salvar cliente"),
        ScreenElement(ref: 14, role: "text", label: "Telefone"), ScreenElement(ref: 15, role: "button", label: "Apagar", isEnabled: false), ScreenElement(ref: 16, role: "button", label: "×"),
      ]
      : [ScreenElement(ref: 2, role: "button", label: "Bruno Reis"), ScreenElement(ref: 3, role: "button", label: row)]
    return Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "button", label: "Clientes")] + page)
  }

  func perform(_ action: HandAction) {
    performed.append(action)
    if action == .press(3) { isOpen = true }
  }
}

struct ClaimTests {
  private struct Silent: Companion { func confirm(_ question: String) async -> Bool { true } }
  private let before = ["“Marca o Bruno Reis como urgente” → Marquei o Bruno Reis como urgente."]

  private func run(_ said: Heard, _ hands: any Hands, _ brain: FakeBrain, recent: [String] = []) async -> Outcome {
    await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .milliseconds(20)).run(said, recent: recent)
  }

  private static let rest: [PlanLine] = [.step(.clickRef(12)), .step(.clickRef(13)), .done("Marquei.")]

  @Test func aClaimAboutAButtonJustRevealedIsChecked() async {
    let hands = Card(), brain = FakeBrain([[.step(.clickRef(3)), .done("Marquei o Davi Rocha como urgente.")], Self.rest, [.done("Marquei.")]])
    #expect(await run("deixa o Davi como urgente para mim", hands, brain) == .done("Marquei."))
    #expect(await hands.performed == [.press(3), .press(12), .press(13)])
    #expect(brain.requests.dropFirst().first?.claim == "Marquei o Davi Rocha como urgente.")
  }

  @Test(arguments: [
    "Abri a ficha do Davi Rocha.", "Abri a ficha, com o telefone do Davi.", "Abri a ficha do Davi. O apagar está desligado.", "Abri em Clientes a ficha do Davi.", "Abri a ficha do Davi. Falta salvar.",
  ])
  func openingSomethingIsNotCheckedAgain(_ summary: String) async {
    let brain = FakeBrain([[.step(.clickRef(3)), .done(summary)]])
    #expect(await run("mostra a ficha do Davi para mim", Card(), brain) == .done(summary))
    #expect(brain.requests.count == 1)
  }

  @Test func anOfferIsNotTheEndOfAChange() async {
    let offer = "Sim, o Davi está na lista. Abro a ficha dele?"
    let hands = Card(), brain = FakeBrain([[.step(.clickRef(1)), .look], [.done(offer)], [.step(.clickRef(3)), .look], Self.rest, [.done("Marquei.")]])
    #expect(await run("vê se o Davi está na lista e deixa ele como urgente para mim", hands, brain) == .done("Marquei."))
    #expect(brain.requests.map(\.claim).contains(offer))
    #expect(await hands.performed.contains(.press(13)))
  }

  @Test(arguments: [("o Davi está na lista?", "Está. Quer que eu abra a ficha dele?"), ("me diz se o Davi está na lista", "Está sim. Abro?")])
  func anOfferAfterAnAnswerIsNotCheckedAgain(_ said: String, _ answer: String) async {
    let brain = FakeBrain([[.done(answer)]])
    #expect(await run(Heard(stringLiteral: said), Card(), brain) == .done(answer))
    #expect(brain.requests.count == 1)
  }

  @Test func anOfferAfterTheChangeWasSavedIsNotCheckedAgain() async {
    let offer = "Marquei o Davi. Quer que eu marque mais alguém?"
    let brain = FakeBrain([[.step(.clickRef(3)), .look], [.step(.clickRef(12)), .step(.clickRef(13)), .look], [.done(offer)]])
    #expect(await run("deixa o Davi como urgente para mim", Card(), brain) == .done(offer))
    #expect(brain.requests.count == 3)
  }

  @Test func theTitleOfWhatWasOpenedIsNotNews() async {
    let brain = FakeBrain([[.step(.clickRef(3)), .done("Abri a conversa com o Davi Rocha.")]])
    #expect(await run("mostra a conversa do Davi para mim", Card(row: "Davi Rocha: oi, tudo bem?", title: "button"), brain) == .done("Abri a conversa com o Davi Rocha."))
    #expect(brain.requests.count == 1)
  }

  @Test func whatTheRowOnlyMentionedIsStillNews() async {
    let hands = Card(row: "Davi Rocha: é urgente"), brain = FakeBrain([[.step(.clickRef(3)), .done("Marquei o Davi Rocha como urgente.")], Self.rest, [.done("Marquei.")]])
    #expect(await run("deixa o Davi como urgente para mim", hands, brain) == .done("Marquei."))
    #expect(await hands.performed == [.press(3), .press(12), .press(13)])
  }

  @Test(arguments: ["Agora faz a mesma coisa com o Davi", "Não, eu quis dizer o Davi", "O Davi também"])
  func whatLeansOnTheLastRequestIsNotDoneByWordsAlone(_ said: String) async {
    let brain = FakeBrain([[.done("Certo, marquei o Davi.")], [.step(.clickRef(3)), .look], Self.rest, [.done("Marquei.")]]), hands = Card()
    #expect(await run(Heard(said), hands, brain, recent: before) == .done("Marquei."))
    #expect(await hands.performed == [.press(3), .press(12), .press(13)])
    #expect(brain.requests.dropFirst().first?.failures == 1)
  }

  @Test func whatLeansOnTheLastRequestIsCheckedAfterOneClick() async {
    let brain = FakeBrain([[.step(.clickRef(3)), .done("Pronto.")], [.done("Pronto.")]])
    _ = await run("Agora faz a mesma coisa com o Davi", Card(), brain, recent: before)
    #expect(brain.requests.count == 2)
  }

  @Test func aQuestionIsAnsweredAtOnce() async {
    let brain = FakeBrain([[.done("O Davi não deve nada.")]])
    #expect(await run("quanto o Davi deve?", Card(), brain, recent: before) == .done("O Davi não deve nada."))
    #expect(brain.requests.count == 1)
  }

  @Test func aNoThatIsAnAnswerToNothingEndsWithTheStrongModel() async {
    let brain = FakeBrain([[.done("Tudo bem.")], [.done("Tudo bem.")]])
    #expect(await run("Não, deixa pra lá", Card(), brain, recent: before) == .done("Tudo bem."))
    #expect(brain.requests.count == 2)
  }
}
