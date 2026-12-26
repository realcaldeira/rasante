import Foundation
import Testing
@testable import RasanteCore

private actor Pages: Hands {
  private(set) var performed: [HandAction] = []
  private var screens: [Snapshot]
  private let sees: Bool

  init(_ screens: [Snapshot], sees: Bool = false) { (self.screens, self.sees) = (screens, sees) }

  func frontmostAppID() -> String { screens[0].appID }
  func snapshot() -> Snapshot { screens[0] }
  func canSee() -> Bool { sees }
  func look() -> [ScreenPhoto] { [] }

  func perform(_ action: HandAction) throws {
    performed.append(action)
    guard screens.count > 1 else {
      if sees { throw UnconfirmedEffect() }
      return
    }
    screens.removeFirst()
  }
}

struct WhatIsLeftTests {
  private let parser = ReflexParser(installedApps: ["Mail"])

  private struct Quiet: Companion {
    func confirm(_ question: String) async -> Bool { false }
  }

  private func screen(_ status: String = "") -> Snapshot {
    let items = [("button", "Aumentar"), ("button", "Salvar"), ("button", "Cancelar"), ("field", "Recado"), ("field", "Nome"), ("text", status)]
    return Snapshot(appID: "local.loja", appName: "Loja", elements: items.enumerated().map { ScreenElement(ref: $0.offset + 1, role: $0.element.0, label: $0.element.1) })
  }

  private func engine(_ hands: any Hands, _ brain: FakeBrain, patience: Duration = .milliseconds(20)) -> Engine {
    Engine(parser: parser, hands: hands, brain: brain, companion: Quiet(), patience: patience)
  }

  private func counter(_ value: Int, offset: Int = 0) -> Snapshot {
    Snapshot(appID: "local.loja", appName: "Loja", elements: [
      ScreenElement(ref: offset + 1, role: "text", label: "Unidades: \(value)"),
      ScreenElement(ref: offset + 2, role: "button", label: "Diminuir"),
      ScreenElement(ref: offset + 3, role: "button", label: "Aumentar"),
    ])
  }

  @Test func adjustsTheCounterUsingTheLatestButtons() async {
    let hands = Pages([counter(2), counter(3, offset: 10), counter(4, offset: 20)]), brain = FakeBrain([[.ignore]])
    let subject = engine(hands, brain), request = Heard("Aumente as unidades para quatro")
    #expect(subject.anticipate(request) == nil)
    #expect(await subject.run(request) == .done(""))
    #expect(await hands.performed == [.press(3), .press(13)])
    #expect(brain.requests.isEmpty)
  }

  @Test func lowersTheCounterOnlyUntilTheTarget() async {
    let hands = Pages([counter(5), counter(4)]), brain = FakeBrain([[.ignore]])
    #expect(await engine(hands, brain).run("Diminui unidades para 4") == .done(""))
    #expect(await hands.performed == [.press(2)])
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: [1, 3, 6]) func stopsWhenTheCounterDoesNotMoveByOne(next: Int) async {
    let hands = Pages([counter(1), counter(next)]), brain = FakeBrain([[.ignore]])
    let result = await engine(hands, brain).run("Aumenta unidades para 4")
    guard case .failed = result else {
      Issue.record("Expected an unconfirmed adjustment")
      return
    }
    #expect(await hands.performed == [.press(3)])
    #expect(brain.requests.isEmpty)
  }

  @Test func doesNotGuessBetweenCountersOrConflictingReadings() throws {
    let request = try #require(CounterAdjustment("Aumenta unidades para 5"))
    let screen = Snapshot(appID: "local.loja", appName: "Loja", elements: counter(2).elements + counter(1, offset: 10).elements)
    #expect(request.read(screen) == nil)
    #expect(CounterAdjustment(Heard(sentence: Reading("Aumenta unidades para 5"), dictation: Reading("Aumenta unidades para 6"))) == nil)
    #expect(CounterAdjustment("Aumenta unidades para 2,5") == nil)
  }

  private func said(to request: BrainRequest?) throws -> String {
    let request = try #require(request), data = try #require(try ModelBrain.urlRequest(for: request, credential: .apiKey("chave")).httpBody)
    let body = try #require(try JSONSerialization.jsonObject(with: data) as? [String: Any]), messages = try #require(body["messages"] as? [[String: Any]])
    return try #require((messages.first?["content"] as? [[String: Any]])?.last?["text"] as? String)
  }

  private func order(in text: String) throws -> String {
    try #require(text.components(separatedBy: "<request>\n").last?.components(separatedBy: "\n</request>").first)
  }

  // MARK: - O que já foi feito não é pedido de novo

  @Test func whatWasDoneWhileThePersonSpokeIsNotAskedAgain() async throws {
    let hands = Pages([screen(), screen("Quantidade: 2")]), brain = FakeBrain([[.done("Escrevi.")]]), engine = engine(hands, brain)
    let heard = Heard(sentence: Reading("Clica em aumentar e no recado escreve chega Ana"), dictation: Reading("Clica em aumentar no recado escreve chegando"))
    let start = try #require(engine.headStart(on: "Clica em aumentar e no recado escreve"))
    _ = await engine.run(heard, after: start)
    #expect(await hands.performed == [.press(1)])
    let said = try said(to: brain.requests.first)
    #expect(try order(in: said) == "no recado escreve chega Ana")
    #expect(said.contains("<other_reading>\nno recado escreve chegando\n</other_reading>"))
    #expect(said.contains("<history>\nclicar em “aumentar”\n</history>"))
  }

  @Test func norWhenItWasTyped() async throws {
    let hands = Pages([screen(), screen("Quantidade: 2")]), brain = FakeBrain([[.done("Ficaram duas.")]])
    _ = await engine(hands, brain).run("Clica em Aumentar e marca ele como já conferido")
    #expect(await hands.performed == [.press(1)])
    #expect(try order(in: said(to: brain.requests.first)) == "marca ele como já conferido")
  }

  @Test func theNextAnswersAreAboutTheSame() async throws {
    let hands = Pages([screen(), screen("Quantidade: 2"), screen("Quantidade: 3")]), brain = FakeBrain([[.step(.clickRef(3)), .look], [.done("Pronto.")]])
    _ = await engine(hands, brain).run("Clica em Aumentar e marca ele como já conferido")
    #expect(brain.requests.count > 1)
    for request in brain.requests { #expect(try order(in: said(to: request)) == "marca ele como já conferido") }
  }

  @Test func aCorrectionStaysWithWhatIsLeft() async throws {
    let hands = Pages([screen(), screen("Salvo")]), brain = FakeBrain([[.done("Ok.")]]), engine = engine(hands, brain)
    let start = try #require(engine.headStart(on: "Coloca Ana no nome e coloca quatro"))
    _ = await engine.run("Coloca Ana no nome e coloca quatro unidades não coloca duas", after: start)
    let said = try said(to: brain.requests.first)
    #expect(try order(in: said) == "coloca quatro unidades")
    #expect(said.contains("<then_said>\nnão, coloca duas\n</then_said>"))
  }

  // MARK: - Com dúvida, vai a frase inteira

  @Test func withoutAVisibleEffectTheWholeSentenceGoes() async throws {
    let hands = Pages([screen()], sees: true), brain = FakeBrain([[.done("Ok.")]])
    _ = await engine(hands, brain).run("Clica em Aumentar e marca ele como já conferido")
    #expect(try order(in: said(to: brain.requests.first)) == "Clica em Aumentar e marca ele como já conferido")
  }

  @Test func aRefusedSaveIsStillPartOfTheRequest() async throws {
    let hands = Pages([screen(), screen("Erro: não foi possível salvar")]), brain = FakeBrain([[.done("A página recusou.")]])
    _ = await engine(hands, brain, patience: .milliseconds(200)).run("Clica em Salvar e marca ele como já conferido")
    #expect(try order(in: said(to: brain.requests.first)) == "Clica em Salvar e marca ele como já conferido")
  }

  @Test(arguments: [
    ("clica em Aumentar e abre as notas procura o recibo", "procura o recibo"), ("clica em Aumentar, abre as notas procura o recibo e clica no primeiro", "procura o recibo, clica no primeiro"), ("abre as notas procura o recibo e clica no primeiro", "procura o recibo, clica no primeiro"),
  ])
  func whatComesAfterTheAppThatWasOpenedIsLeft(said: String, left: String) {
    let parser = ReflexParser(installedApps: ["Notas"]), done = said.hasPrefix("clica") ? ["clica em Aumentar", "abre as notas"] : ["abre as notas"]
    #expect(parser.rest(of: Heard(said), after: done.map { Heard($0) })?.sentence.text == left)
    #expect(parser.rest(of: Heard(said), after: [Heard("clica em Diminuir")]) == nil)
  }

  @Test func afterARefusedSaveTheWholeSentenceGoes() async throws {
    let hands = Pages([screen(), screen("Quantidade: 2"), screen("Erro: não foi possível salvar")]), brain = FakeBrain([[.step(.clickRef(2)), .look], [.done("A página recusou.")]])
    _ = await engine(hands, brain, patience: .milliseconds(200)).run("Clica em Aumentar e marca ele como já conferido e salva")
    #expect(await hands.performed == [.press(1), .press(2)])
    #expect(try order(in: said(to: brain.requests.first)) == "marca ele como já conferido, salva")
    #expect(try order(in: said(to: brain.requests.dropFirst().first)) == "Clica em Aumentar e marca ele como já conferido e salva")
  }

  @Test func theOtherReadingLosesEachPartThatWasDone() throws {
    let heard = Heard(sentence: Reading("Clica em aumentar e clica em salvar e no recado escreve chega Ana", confidence: 0.9), dictation: Reading("Clica em aumentar e clica em salvar no recado escreve chegando", confidence: 0.9))
    let left = try #require(parser.rest(of: heard, after: [Heard("Clica em aumentar"), Heard("clica em salvar")]))
    #expect(left.sentence.text == "no recado escreve chega Ana")
    #expect(left.dictation.text == "no recado escreve chegando")
  }

  @Test func whatWasNotStartedGoesWhole() async throws {
    let brain = FakeBrain([[.done("Ok.")]])
    _ = await engine(Pages([screen()]), brain).run("Marca ele como já conferido e clica em Aumentar")
    #expect(try order(in: said(to: brain.requests.first)) == "Marca ele como já conferido e clica em Aumentar")
  }

  // MARK: - O clique que já deu certo não é repetido

  private static let note = "<note>\nThe last line of <history> was done for this <request>, and the screen changed. If that was all they asked, answer only with done.\n</note>"

  private func secondRequest(_ steps: [PlanLine], _ screens: [Snapshot], sees: Bool = false, patience: Duration = .milliseconds(20)) async throws -> String {
    let brain = FakeBrain([steps + [.look], [.done("Pronto.")]])
    _ = await engine(Pages(screens, sees: sees), brain, patience: patience).run("esse botão aí aperta ele")
    #expect(try !said(to: brain.requests.first).contains("<note>"))
    try #require(brain.requests.count > 1)
    return try said(to: brain.requests[1])
  }

  @Test func aButtonStillThereIsNotForAnotherClick() async throws {
    let said = try await secondRequest([.step(.clickRef(1))], [screen(), screen("Quantidade: 2")])
    #expect(said.hasSuffix("</request>\n" + Self.note))
  }

  @Test func aStepWithoutEffectMayBeRepeated() async throws {
    #expect(try await !secondRequest([.step(.clickRef(1))], [screen(), screen()]).contains("<note>"))
  }

  @Test func aButtonThatIsGoneNeedsNoWarning() async throws {
    let next = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "text", label: "Obrigado")])
    #expect(try await !secondRequest([.step(.clickRef(1))], [screen(), next]).contains("<note>"))
  }

  @Test func whatIsNotAClickNeedsNoWarning() async throws {
    #expect(try await !secondRequest([.step(.scroll(.down))], [screen(), screen("Fim")]).contains("<note>"))
    #expect(try await !secondRequest([.step(.fill(ref: 4, text: "oi"))], [screen(), screen("Mudou")]).contains("<note>"))
  }

  @Test func aRefusedSaveMayBeRepeated() async throws {
    let said = try await secondRequest([.step(.clickRef(2))], [screen(), screen("Erro: não foi possível salvar")], patience: .milliseconds(200))
    #expect(said.contains("a tela respondeu"))
    #expect(!said.contains("<note>"))
  }

  @Test func theAnswerBeingCheckedHasItsOwnWarning() throws {
    let request = BrainRequest(utterance: "aperta ele", snapshot: screen("Quantidade: 2"), history: ["clicar em “Aumentar”"], screens: 1, claim: "Apertei.")
    #expect(try !said(to: request).contains("<note>"))
  }

  @Test(arguments: [(": deu certo, a tela mudou", true), ("", false), (": nada mudou na tela", false)])
  func aClickOnThePhotoCountsWhenItWorked(ending: String, warns: Bool) throws {
    let request = BrainRequest(utterance: "clica no círculo azul", snapshot: screen("Mudou"), history: ["clicar em “círculo azul”" + ending], screens: 1)
    #expect(try said(to: request).contains("<note>") == warns)
  }

  // MARK: - A leitura que não foi cortada no mesmo lugar

  @Test(arguments: [
    ("Clica em salvar e no recado escreve oi", "Clica em salvar no recado escreve oi", "no recado escreve oi"),
    ("Clica em salvar. Abre o relatório", "clica em salvar abre o relatório", "abre o relatório"),
    ("Clica em salvar e abre o relatório", "Então clica em salvar abre o relatório", "abre o relatório"),
  ])
  func theOtherReadingLosesTheSamePart(sentence: String, dictation: String, left: String) {
    let rest = parser.rest(of: Heard(sentence: Reading(sentence), dictation: Reading(dictation)), after: ["Clica em salvar"])
    #expect(rest?.readings.map { words($0.text) } == [words(left)] || rest?.readings.map { words($0.text) } == [words(left), words(left)])
    #expect([rest?.sentence.text, rest?.dictation.text].compactMap(\.self).allSatisfy { !$0.isEmpty })
  }

  @Test func aReadingThatStartsAnotherWayIsLeftOut() {
    let rest = parser.rest(of: Heard(sentence: Reading("Clica em salvar e abre o relatório"), dictation: Reading("Fica em sal vá e abre o relatório")), after: ["Clica em salvar"])
    #expect(rest?.sentence.text == "abre o relatório")
    #expect(rest?.dictation.text == "")
  }
}
