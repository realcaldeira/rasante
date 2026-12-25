import Foundation
import os
import Testing
@testable import RasanteCore

/// Um app de verdade: demora a reagir, e cada leitura da tela dá números novos aos elementos.
private actor SlowHands: Hands {
  private var screen: Snapshot
  private let reaction: @Sendable (Int) -> Snapshot
  private var hasActed = false
  private var readsSinceAction = 0
  private var reads = 0

  /// reaction diz o que está na tela na enésima leitura depois do primeiro passo.
  init(_ screen: Snapshot, reaction: @escaping @Sendable (Int) -> Snapshot) {
    self.screen = screen
    self.reaction = reaction
  }

  func frontmostAppID() -> String { screen.appID }
  func perform(_ action: HandAction) { hasActed = true }

  func snapshot() -> Snapshot {
    reads += 1
    if hasActed {
      screen = reaction(readsSinceAction)
      readsSinceAction += 1
    }
    let elements = screen.elements.enumerated().map { index, element in
      ScreenElement(ref: reads * 100 + index, role: element.role, label: element.label, value: element.value)
    }
    return Snapshot(appID: screen.appID, appName: screen.appName, windowTitle: screen.windowTitle, elements: elements)
  }
}

private actor Asked {
  private(set) var questions: [String] = []
  func record(_ question: String) { questions.append(question) }
}

private struct Answer: Companion {
  let accepts: Bool
  let asked = Asked()

  func confirm(_ question: String) async -> Bool {
    await asked.record(question)
    return accepts
  }
}

/// Responde fora do formato nas primeiras vezes.
private actor Garbled {
  private var left: Int
  private(set) var failures: [Int] = []
  init(_ times: Int) { left = times }

  func isNext(_ request: BrainRequest) -> Bool {
    failures.append(request.failures)
    left -= 1
    return left >= 0
  }
}

private struct GarblingBrain: Brain {
  let garbled: Garbled

  func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, any Error> {
    AsyncThrowingStream { stream in
      Task {
        if await garbled.isNext(request) { return stream.finish(throwing: InvalidPlanLine(line: "Claro!")) }
        stream.yield(.done("Ok."))
        stream.finish()
      }
    }
  }
}

struct EngineTests {
  private let save = ScreenElement(ref: 1, role: "button", label: "Salvar")
  private let send = ScreenElement(ref: 2, role: "button", label: "Enviar")
  private let password = ScreenElement(ref: 3, role: "field", label: "Senha", isSecure: true)

  private let notes = Snapshot(appID: "com.apple.Notes", appName: "Notas")
  private var mail: Snapshot { Snapshot(appID: "com.apple.mail", appName: "Mail", elements: [save, send, password]) }

  private func engine(_ hands: any Hands, _ brain: FakeBrain, accepts: Bool = true, patience: Duration = .zero) -> Engine {
    let parser = ReflexParser(installedApps: ["Mail", "Notas", "Google Chrome"])
    return Engine(parser: parser, hands: hands, brain: brain, companion: Answer(accepts: accepts), patience: patience)
  }

  @Test func directCommandNeverCallsTheModel() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("")]])
    _ = await engine(hands, brain).run("clica em Salvar")
    #expect(await hands.performed == [.press(1)])
    #expect(brain.requests.isEmpty)
  }

  @Test func anUnconfirmedActionIsNeverReplayed() async {
    let hands = FakeHands([mail], errors: [UnconfirmedEffect()])
    let brain = FakeBrain([[.step(.clickRef(1))]])
    let outcome = await engine(hands, brain).run("clica em Salvar")
    guard case .failed = outcome else { Issue.record("Expected an uncertain result"); return }
    #expect(brain.requests.isEmpty)
    #expect(await hands.performed.isEmpty)
  }

  @Test func clicksWhicheverReadingIsOnTheScreen() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("")]])
    _ = await engine(hands, brain).run(heard("Clica em celular.", 0.93, "Clica em salvar", 0.54))
    #expect(await hands.performed == [.press(1)])
    #expect(brain.requests.isEmpty)
  }

  @Test func givesTheModelBothReadingsWhenTheyDisagree() async {
    let brain = FakeBrain([[.ignore]])
    let engine = engine(FakeHands([mail]), brain)
    _ = await engine.run(heard("Escvem em maio paralela", 0.65, "Escreve um e-mail para Ana", 0.67))
    _ = await engine.run("Escreve um e-mail para Ana")
    #expect(brain.requests.map(\.utterance) == ["Escreve um e-mail para Ana", "Escreve um e-mail para Ana"])
    #expect(brain.requests.map(\.otherReading) == ["Escvem em maio paralela", nil])
  }

  @Test func modelTakesOverWhenTheTargetIsNotOnScreen() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("Não achei.")]])
    #expect(await engine(hands, brain).run("clica em Arquivar") == .done("Não achei."))
    #expect(brain.requests.map(\.utterance) == ["clica em Arquivar", "clica em Arquivar"])
    #expect(brain.requests.map(\.failures) == [0, 1])
  }

  @Test func firstStepRunsWhileThePlanIsStillArriving() async {
    let hands = FakeHands([mail])
    let seen = Seen()
    let brain = FakeBrain([[.step(.clickRef(1)), .done("")]], betweenLines: {
      let deadline = Date.now.addingTimeInterval(2)
      while await hands.performed.isEmpty, Date.now < deadline { try? await Task.sleep(for: .milliseconds(2)) }
      await seen.record(hands.performed.count)
    })
    _ = await engine(hands, brain).run("grava esse rascunho")
    #expect(await seen.counts.first == 1)
  }

  @Test func irreversibleClickWaitsForAYes() async {
    let declinedHands = FakeHands([mail]), acceptedHands = FakeHands([mail])
    let plan: [[PlanLine]] = [[.step(.clickRef(2)), .done("Enviado.")]]
    #expect(await engine(declinedHands, FakeBrain(plan), accepts: false).run("manda esse email") == .declined)
    #expect(await declinedHands.performed == [])
    #expect(await engine(acceptedHands, FakeBrain(plan)).run("manda esse email") == .done("Enviado."))
    #expect(await acceptedHands.performed == [.press(2)])
  }

  /// "Excluir" pode ser só uma parte do que está escrito no botão.
  @Test(arguments: [Heard("clica em excluir"), "tira isso daqui"])
  func theQuestionNamesTheWholeButton(request: Heard) async {
    let button = ScreenElement(ref: 1, role: "button", label: "Excluir conta e todos os dados")
    let hands = FakeHands([Snapshot(appID: "com.google.Chrome", appName: "Google Chrome", elements: [button])])
    let companion = Answer(accepts: false), brain = FakeBrain([[.step(.clickRef(1))]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: companion, patience: .zero)
    #expect(await engine.run(request) == .declined)
    #expect(await companion.asked.questions == ["Posso clicar em “Excluir conta e todos os dados”?"])
  }

  @Test(arguments: [true, false]) func theQuestionShowsWhichOfTheEqualButtons(isAccepted: Bool) async {
    let rows = ["Pedido 104", "Excluir", "Pedido 105", "Excluir", "Esvaziar"].enumerated().map { ScreenElement(ref: $0.offset + 1, role: "button", label: $0.element) }
    func ask(for ref: Int) async -> (performed: [HandAction], questions: [String]) {
      let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: rows)]), companion = Answer(accepts: isAccepted), brain = FakeBrain([[.step(.clickRef(ref)), .done("Pronto.")], [.done("Pronto.")]])
      _ = await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: companion, patience: .zero).run("tira esse pedido daqui")
      return (await hands.performed, await companion.asked.questions)
    }
    let repeated = await ask(for: 4), only = await ask(for: 5)
    #expect(repeated.questions == ["Posso clicar em “Excluir”? É o que marquei na tela."])
    #expect(repeated.performed == [.flag(4), .unflag] + (isAccepted ? [.press(4)] : []))
    #expect(only.questions == ["Posso clicar em “Esvaziar”?"])
    #expect(only.performed == (isAccepted ? [.press(5)] : []))
  }

  @Test func nothingIsFlaggedWhileThePersonStillSpeaks() async {
    let rows = ["Pedido 104", "Excluir", "Pedido 105", "Excluir"].enumerated().map { ScreenElement(ref: $0.offset + 1, role: "button", label: $0.element) }
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: rows)]), companion = Answer(accepts: false), brain = FakeBrain([[.step(.clickRef(4)), .done("Pronto.")]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: companion, patience: .milliseconds(20))
    let start = engine.headStart(on: "Tira o pedido 105 da lista e clica")
    await start?.finished()
    #expect(brain.requests.count == 1)
    #expect(await hands.performed.isEmpty)
    #expect(await engine.run("Tira o pedido 105 da lista e clica em Filtrar", after: start) == .declined)
    #expect(await hands.performed == [.flag(4), .unflag])
    #expect(await companion.asked.questions == ["Posso clicar em “Excluir”? É o que marquei na tela."])
  }

  private func warning(_ extra: [ScreenElement] = []) -> Snapshot {
    Snapshot(appID: "com.apple.Notes", appName: "Notas", elements: extra + [
      ScreenElement(ref: 1, role: "text", label: "Excluir 3 itens?"), ScreenElement(ref: 2, role: "button", label: "Cancelar"), ScreenElement(ref: 3, role: "button", label: "OK"),
    ])
  }

  @Test(arguments: [Step.clickRef(3), .key("return")])
  func thePlainAnswerToAWarningIsYours(step: Step) async {
    let hands = FakeHands([warning()]), companion = Answer(accepts: false), brain = FakeBrain([[.step(step), .done("")]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: companion, patience: .zero)
    #expect(await engine.run("vai em frente com isso") == .declined)
    #expect(await hands.performed == [])
    #expect(await companion.asked.questions.first?.hasSuffix("? A tela diz: “Excluir 3 itens?”") == true)
  }

  /// O aviso só vale para o botão perto dele, senão toda página que fala em excluir travaria.
  @Test func aFarAwayWarningDoesNotCount() async {
    let far = [ScreenElement(ref: 90, role: "text", label: "Excluir 3 itens?")] + (10...40).map { ScreenElement(ref: $0, role: "text", label: "linha \($0)") }
    let screen = Snapshot(appID: "com.apple.Notes", appName: "Notas", elements: far + [ScreenElement(ref: 3, role: "button", label: "OK")])
    let hands = FakeHands([screen])
    #expect(await engine(hands, FakeBrain([[.step(.clickRef(3)), .done("Ok.")]]), accepts: false).run("vai em frente com isso") == .done("Ok."))
    #expect(await hands.performed == [.press(3)])
  }

  /// Apontar não muda nada, nem num botão perigoso.
  @Test func pointsWithoutAskingOrClicking() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.step(.pointRef(2)), .done("É este.")]])
    #expect(await engine(hands, brain, accepts: false).run("onde fica o botão de enviar") == .done("É este."))
    #expect(await hands.performed == [.point(2)])
  }

  @Test func asksBeforeReplacingAWholeNote() async {
    let text = ScreenElement(ref: 1, role: "field", label: "Texto da nota", value: "Senha do portão: perguntar ao síndico.\nLigar para o eletricista.")
    let hands = FakeHands([Snapshot(appID: "com.apple.Notes", appName: "Notas", elements: [text])])
    let companion = Answer(accepts: false)
    let brain = FakeBrain([[.step(.fill(ref: 1, text: "comprar leite")), .done("")]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: companion, patience: .zero)
    #expect(await engine.run("escreve comprar leite") == .declined)
    #expect(await hands.performed == [])
    #expect(await companion.asked.questions == ["Posso preencher “Texto da nota” com “comprar leite”, no lugar do texto que já está lá?"])
  }

  @Test func asksBeforeSendingInAChatOpenInTheBrowser() async {
    let hands = FakeHands([Snapshot(appID: "com.google.Chrome", appName: "Google Chrome", windowTitle: "WhatsApp - Google Chrome")])
    let brain = FakeBrain([[.step(.type("chego às nove")), .step(.key("return")), .done("")]])
    #expect(await engine(hands, brain, accepts: false).run("responde que eu chego às nove") == .declined)
    #expect(await hands.performed == [.type("chego às nove")])
  }

  /// A leitura foi feita noutro app: o título dela não diz nada sobre a janela em que o Enter cai.
  @Test func asksBeforeSendingInAChatThePlanItselfOpened() async {
    let chat = Snapshot(appID: "com.google.Chrome", appName: "Google Chrome", windowTitle: "WhatsApp - Google Chrome")
    let hands = FakeHands([mail, chat]), brain = FakeBrain([[.step(.openApp("Google Chrome")), .step(.type("oi")), .step(.key("return")), .done("")]])
    #expect(await engine(hands, brain, accepts: false).run("manda oi lá no navegador") == .declined)
    #expect(await hands.performed == [.openApp("Google Chrome"), .type("oi")])
  }

  /// Uma resposta só chegou a clicar 150 vezes seguidas. Numa loja, seria uma compra.
  @Test func asksBeforeClickingTooManyTimesInARow() async {
    let hands = FakeHands([mail])
    let clicks = Array(repeating: PlanLine.step(.clickRef(1)), count: 60)
    let outcome = await engine(hands, FakeBrain([clicks]), accepts: false).run("aumenta bastante")
    #expect(outcome == .declined)
    #expect(await hands.performed.count == Engine.manyClicks)
  }

  @Test func asksBeforeClickingTooManyDifferentButtonsToo() async {
    let cart = Snapshot(appID: "local.loja", appName: "Loja", elements: (1...60).map { ScreenElement(ref: $0, role: "button", label: "Adicionar item \($0)") })
    let hands = FakeHands([cart])
    let outcome = await engine(hands, FakeBrain([(1...60).map { .step(.clickRef($0)) }]), accepts: false).run("enche o carrinho com tudo daqui")
    #expect(outcome == .declined)
    #expect(await hands.performed.count == Engine.manyClicks)
  }

  @Test func looksAgainWithTheNewScreenAndWhatWasDone() async {
    let hands = FakeHands([mail, notes])
    let brain = FakeBrain([[.step(.openApp("Notas")), .look], [.done("Pronto.")]])
    #expect(await engine(hands, brain).run("anota uma ideia") == .done("Pronto."))
    #expect(brain.requests.map(\.snapshot.appName) == ["Mail", "Notas"])
    #expect(brain.requests.last?.history.count == 1)
  }

  @Test func waitsForTheAppToReactBeforeLookingAgain() async {
    let before = mail, loading = Snapshot(appID: "com.apple.mail", appName: "Mail", windowTitle: "Carregando")
    let loaded = Snapshot(appID: "com.apple.mail", appName: "Mail", windowTitle: "Enviadas", elements: [save])
    let hands = SlowHands(before) { [before, before, loading, loaded, loaded][min($0, 4)] }
    let brain = FakeBrain([[.step(.key("cmd+2")), .look], [.done("Pronto.")]])
    #expect(await engine(hands, brain, patience: .seconds(2)).run("mostra as enviadas") == .done("Pronto."))
    #expect(brain.requests.map(\.snapshot.windowTitle) == ["", "Enviadas"])
  }

  @Test func theFirstLookAfterOpeningAnAppWaitsForItToFinish() async {
    let empty = notes, full = Snapshot(appID: "com.apple.Notes", appName: "Notas", elements: [save])
    let hands = SlowHands(mail) { $0 == 0 ? empty : full }, brain = FakeBrain([[.step(.type("leite")), .done("Ok.")]])
    let engine = engine(hands, brain, patience: .seconds(2))
    _ = await engine.run("abre as notas e escreve leite", after: engine.headStart(on: "abre as notas e escreve"))
    #expect(brain.requests.map(\.snapshot.elements.count) == [1])
  }

  @Test func aScreenThatNeverStopsChangingDoesNotHoldTheRequest() async {
    let hands = SlowHands(mail) { Snapshot(appID: "com.apple.mail", appName: "Mail", windowTitle: "\($0) s") }
    let brain = FakeBrain([[.step(.key("space")), .look], [.done("Pronto.")]])
    let start = ContinuousClock.now
    #expect(await engine(hands, brain, patience: .milliseconds(80)).run("toca o vídeo") == .done("Pronto."))
    #expect(.now - start < .seconds(15))
  }

  @Test func failedStepLeadsToAnotherLookInsteadOfGuessing() async {
    let hands = FakeHands([mail], errors: [StaleElement()])
    let brain = FakeBrain([[.step(.clickRef(1)), .step(.type("não digitar"))], [.done("Ok.")]])
    #expect(await engine(hands, brain).run("grava e escreve") == .done("Ok."))
    #expect(await hands.performed == [])
    #expect(brain.requests.map(\.failures) == [0, 1])
  }

  @Test(arguments: [1, 2]) func anAnswerOutOfFormatIsAskedOnlyOnceMore(times: Int) async {
    let garbled = Garbled(times)
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: FakeHands([mail]), brain: GarblingBrain(garbled: garbled),
                        companion: Answer(accepts: true), patience: .zero)
    let outcome = await engine.run("grava isso")
    #expect(outcome == (times == 1 ? .done("Ok.") : .failed(InvalidPlanLine(line: "").errorDescription!)))
    #expect(await garbled.failures == [0, 1])
  }

  /// Pedir licença para uma tecla que não existe só faria você dizer "sim" para nada.
  @Test func anUnknownShortcutGoesBackToTheModelWithoutAsking() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.step(.key("cmd+banana"))], [.done("Ok.")]])
    #expect(await engine(hands, brain, accepts: false).run("faz aquilo") == .done("Ok."))
    #expect(brain.requests.last?.history == ["falhou: apertar cmd+banana."])
  }

  @Test func unknownElementLeadsToAnotherLook() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.step(.clickRef(99))], [.done("Ok.")]])
    #expect(await engine(hands, brain).run("grava isso") == .done("Ok."))
    #expect(await hands.performed == [])
  }

  @Test func doesNothingWhenTheSpeechWasNotForTheComputer() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.ignore, .step(.clickRef(1))]])
    #expect(await engine(hands, brain).run("amanhã eu passo aí") == .ignored)
    #expect(await hands.performed == [])
  }

  /// No uso real, o modelo pediu para olhar de novo cinco vezes seguidas: ninguém contava a ele que já tinha olhado.
  @Test func anIdleLookIsToldToTheModelAndTheSecondCallsTheStrongerOne() async {
    let brain = FakeBrain([[.look], [.look], [.done("Ok.")]])
    #expect(await engine(FakeHands([mail]), brain).run("abre o terceiro resultado") == .done("Ok."))
    #expect(brain.requests.map(\.history.count) == [0, 1, 2])
    #expect(brain.requests.last?.history.allSatisfy { $0.hasPrefix("falhou") } == true)
    #expect(brain.requests.map(\.failures) == [0, 0, 1])
  }

  /// Com duas Anas na tela, o modelo rápido abria a primeira sem perguntar.
  @Test func doesNotChooseAloneBetweenTwoPeopleWithTheSameName() async {
    let people = Snapshot(appID: "local.conversas", appName: "Conversas", elements: [
      ScreenElement(ref: 1, role: "row", label: "Ana Lima"), ScreenElement(ref: 2, role: "row", label: "Ana Souza"),
    ])
    let hands = FakeHands([people]), brain = FakeBrain([[.step(.clickRef(1)), .done("Abri.")], [.ask("Qual Ana?")]])
    #expect(await engine(hands, brain).run("abre a conversa com a Ana") == .asked("Qual Ana?"))
    #expect(await hands.performed == [])
    #expect(brain.requests.map(\.failures) == [0, 1])
    #expect(brain.requests.last?.history == [])
    // O forte pode saber qual é, pelo que foi dito antes, e aí não há pergunta.
    let known = FakeHands([people]), sure = FakeBrain([[.step(.clickRef(1)), .done("Abri.")]])
    #expect(await engine(known, sure).run("abre a conversa com a Ana") == .done("Abri."))
    #expect(await known.performed == [.press(1)])
    #expect(sure.requests.count == 2)
  }

  @Test func asksInsteadOfLookingForever() async {
    let brain = FakeBrain([[.look]])
    guard case .asked = await engine(FakeHands([mail]), brain).run("abre o terceiro resultado") else {
      Issue.record("deveria perguntar")
      return
    }
    #expect(brain.requests.count == Engine.maxIdleLooks)
  }

  /// No uso real, um clique que não pegou foi repetido por 20 segundos: o macOS dizia que deu certo, e o modelo acreditava.
  @Test func theModelIsToldWhenAStepChangedNothingOnScreen() async {
    let still = FakeBrain([[.step(.clickRef(1)), .look], [.done("Ok.")]])
    _ = await engine(FakeHands([mail]), still).run("abre o rascunho")
    #expect(still.requests.last?.history.count == 2)
    #expect(still.requests.last?.history.last?.contains("não mudou") == true)
    #expect(still.requests.map(\.failures) == [0, 0])

    let moved = FakeBrain([[.step(.openApp("Notas")), .look], [.done("Ok.")]])
    _ = await engine(FakeHands([mail, notes]), moved).run("abre as notas para anotar")
    #expect(moved.requests.last?.history.contains { $0.contains("não mudou") } == false)
  }

  @Test func aLookAfterAStepIsNotIdle() async {
    let brain = FakeBrain([[.look], [.step(.key("space")), .look], [.look], [.done("Ok.")]])
    #expect(await engine(FakeHands([mail]), brain).run("toca o vídeo") == .done("Ok."))
    #expect(brain.requests.map(\.failures) == [0, 0, 0, 0])
  }

  @Test func givesUpAfterTooManyRounds() async {
    let brain = FakeBrain((0..<Engine.maxRounds).map { [.step(.type("\($0)")), .look] })
    guard case .failed = await engine(FakeHands([mail]), brain).run("faz algo impossível") else {
      Issue.record("deveria desistir")
      return
    }
    #expect(brain.requests.count == Engine.maxRounds)
  }

  @Test func neverFillsAPasswordField() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.step(.fill(ref: 3, text: "123")), .done("")]])
    #expect(await engine(hands, brain).run("põe a senha 123") == .blocked)
    #expect(await hands.performed == [])
  }

  @Test func neverTypesWhileAPasswordFieldHasFocus() async {
    let hands = FakeHands([mail], errors: [SecureFieldRefused()]), brain = FakeBrain([[.done("")]])
    #expect(await engine(hands, brain).run("digita 123") == .blocked)
    #expect(brain.requests.isEmpty)
  }

  @Test func judgesEachStepByTheAppInFrontAtThatMoment() async {
    let chat = Snapshot(appID: "net.whatsapp.WhatsApp", appName: "WhatsApp")
    let hands = FakeHands([mail, chat])
    let brain = FakeBrain([[.step(.openApp("WhatsApp")), .step(.key("return")), .done("")]])
    #expect(await engine(hands, brain, accepts: false).run("manda o que está escrito") == .declined)
    #expect(await hands.performed == [.openApp("WhatsApp")])
  }

  @Test func forgetsReferencesOfTheAppThatLeftTheFront() async {
    let hands = FakeHands([mail, notes])
    let brain = FakeBrain([[.step(.openApp("Notas")), .step(.clickRef(1))], [.done("Ok.")]])
    #expect(await engine(hands, brain).run("vai nas notas e grava") == .done("Ok."))
    #expect(await hands.performed == [.openApp("Notas")])
  }

  /// Você dita uma nota e abre a conversa do trabalho enquanto o modelo ainda responde.
  @Test(arguments: [Step.type("ligar para o Pedro"), .key("cmd+v"), .scroll(.down)])
  func neverActsOnAnAppThatCameToTheFrontMeanwhile(step: Step) async {
    let hands = FakeHands([notes]), chat = Snapshot(appID: "com.tinyspeck.slackmacgap", appName: "Slack")
    let brain = FakeBrain([[.step(.key("cmd+n")), .step(step)], [.done("Ok.")]], betweenLines: {
      while await hands.performed.isEmpty, !Task.isCancelled { try? await Task.sleep(for: .milliseconds(2)) }
      await hands.bringToFront(chat)
    })
    #expect(await engine(hands, brain).run("anota ligar para o Pedro") == .done("Ok."))
    #expect(await hands.performed == [.key("cmd+n")])
    #expect(brain.requests.last?.history.last?.hasSuffix("O app da frente deixou de ser Notas.") == true)
  }

  @Test func goesOnInTheAppThePlanItselfOpened() async {
    let hands = FakeHands([mail, notes]), brain = FakeBrain([[.step(.openApp("Notas")), .step(.type("leite")), .done("Anotei.")]])
    #expect(await engine(hands, brain).run("anota leite") == .done("Anotei."))
    #expect(await hands.performed == [.openApp("Notas"), .type("leite")])
  }

  @Test func neverSendsABlockedAppToTheModel() async {
    let vault = Snapshot(appID: "com.apple.Passwords", appName: "Senhas", windowTitle: "Banco", elements: [save])
    let brain = FakeBrain([[.done("")]])
    #expect(await engine(FakeHands([vault]), brain).run("qual é a minha senha do banco") == .blocked)
    #expect(brain.requests.isEmpty)
  }

  // MARK: - Pedido adiantado

  @Test func aPlanAskedEarlyRunsNothingUntilTheSentenceEnds() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.step(.clickRef(1)), .done("Gravei.")]])
    let engine = engine(hands, brain)
    let early = engine.anticipate("grava esse rascunho")
    await waitUntil { brain.requests.count == 1 }
    try? await Task.sleep(for: .milliseconds(30))
    #expect(brain.requests.count == 1)
    #expect(await hands.performed == [])
    #expect(await engine.run("Grava esse rascunho.", early: early) == .done("Gravei."))
    #expect(await hands.performed == [.press(1)])
    #expect(brain.requests.count == 1)
  }

  @Test func aSentenceThatWentOnIsPlannedAgain() async {
    let hands = FakeHands([mail])
    let brain = FakeBrain([[.step(.clickRef(1)), .done("errado")], [.ignore]])
    let engine = engine(hands, brain)
    let early = engine.anticipate("grava esse rascunho")
    await waitUntil { brain.requests.count == 1 }
    #expect(await engine.run("grava esse rascunho amanhã", early: early) == .ignored)
    #expect(await hands.performed == [])
    #expect(brain.requests.map(\.utterance) == ["grava esse rascunho", "grava esse rascunho amanhã"])
  }

  @Test func aDirectCommandIsNeverAskedEarly() {
    #expect(engine(FakeHands([mail]), FakeBrain([[.done("")]])).anticipate("clica em Salvar") == nil)
  }

  @Test func aBlockedAppIsNotSentEarlyEither() async {
    let vault = Snapshot(appID: "com.apple.Passwords", appName: "Senhas", elements: [save])
    let brain = FakeBrain([[.done("")]])
    let engine = engine(FakeHands([vault]), brain)
    let early = engine.anticipate("qual é a minha senha do banco")
    #expect(await engine.run("qual é a minha senha do banco", early: early) == .blocked)
    #expect(brain.requests.isEmpty)
  }

  @Test func droppingAnEarlyRequestStopsIt() async {
    let stopped = Seen()
    let brain = FakeBrain([[.look, .look]], betweenLines: {
      try? await Task.sleep(for: .seconds(5))
      await stopped.record(Task.isCancelled ? 1 : 0)
    })
    var early = engine(FakeHands([mail]), brain).anticipate("grava esse rascunho")
    #expect(early != nil)
    await waitUntil { brain.requests.count == 1 }
    early = nil
    await waitUntil { await stopped.counts.first != nil }
    #expect(await stopped.counts.first == 1)
  }

  // MARK: - Largada

  @Test func opensNothingWhenOneReadingHeardANo() async {
    let said = heard("Abre as notas e escreve", 0.7, "Não abre as notas e escreve", 0.6)
    #expect(engine(FakeHands([mail]), FakeBrain([[.done("")]])).headStart(on: said) == nil)
  }

  @Test func opensTheFirstAppWhileTheRestIsStillBeingSaid() async {
    let hands = FakeHands([mail, notes]), brain = FakeBrain([[.step(.type("leite")), .done("Anotei.")]])
    let engine = engine(hands, brain)
    let start = engine.headStart(on: "abre as notas e escreve")
    await waitUntil { await !hands.performed.isEmpty }
    #expect(await hands.performed == [.openApp("Notas")])
    #expect(brain.requests.isEmpty)
    #expect(await engine.run("Abre as notas e escreve leite.", after: start) == .done("Anotei."))
    #expect(await hands.performed == [.openApp("Notas"), .type("leite")])
    #expect(brain.requests.map(\.snapshot.appName) == ["Notas"])
    #expect(brain.requests.map(\.history) == [["abrir Notas"]])
  }

  @Test func theEarlyRequestWaitsForTheAppThatIsOpening() async {
    let hands = FakeHands([mail, notes]), brain = FakeBrain([[.step(.type("leite")), .done("Ok.")]])
    let engine = engine(hands, brain)
    let start = engine.headStart(on: "abre as notas e escreve")
    let early = engine.anticipate("abre as notas e escreve leite", after: start)
    #expect(await engine.run("abre as notas e escreve leite", after: start, early: early) == .done("Ok."))
    #expect(brain.requests.map(\.snapshot.appName) == ["Notas"])
    #expect(brain.requests.map(\.history) == [["abrir Notas"]])
  }

  @Test func anAppThatFailsToOpenIsNotToldAsDone() async {
    let hands = FakeHands([mail], errors: [StaleElement()]), brain = FakeBrain([[.ignore]])
    let engine = engine(hands, brain)
    _ = await engine.run("abre as notas e escreve leite", after: engine.headStart(on: "abre as notas e escreve"))
    #expect(brain.requests.map(\.history) == [[]])
  }

  @Test func theModelMayAlsoNameOnlyPartOfTheApp() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.step(.openApp("Chrome")), .done("")]])
    _ = await engine(hands, brain).run("quero navegar na internet")
    #expect(await hands.performed == [.openApp("Google Chrome")])
  }

  @Test func stoppingLeavesTheRestOfThePlanUndone() async {
    let hands = FakeHands([mail])
    let brain = FakeBrain([[.step(.clickRef(1)), .step(.type("não digitar")), .done("")]], betweenLines: {
      try? await Task.sleep(for: .milliseconds(200))
    })
    let engine = engine(hands, brain)
    let run = Task { await engine.run("grava e escreve") }
    while await hands.performed.isEmpty { try? await Task.sleep(for: .milliseconds(2)) }
    run.cancel()
    #expect(await run.value == .cancelled)
    #expect(await hands.performed == [.press(1)])
  }

  @Test func runsSeveralCommandsWithoutTheModel() async {
    let hands = FakeHands([notes, mail]), brain = FakeBrain([[.done("")]])
    #expect(await engine(hands, brain).run("abre o Mail e clica em salvar e desce") == .done(""))
    #expect(await hands.performed == [.openApp("Mail"), .press(1), .scroll(.down)])
    #expect(brain.requests.isEmpty)
  }

  @Test func theModelGoesOnFromWhereTheSequenceStopped() async {
    let hands = FakeHands([notes, mail]), brain = FakeBrain([[.step(.scroll(.down)), .done("Ok.")]])
    #expect(await engine(hands, brain).run("abre o Mail e clica em arquivar") == .done("Ok."))
    #expect(brain.requests.map(\.history) == [["abrir Mail"]])
  }

  @Test func aCorrectionInTheSameSentenceGoesApart() async {
    let brain = FakeBrain([[.ignore]])
    _ = await engine(FakeHands([mail]), brain).run("bota quatro na quantidade não bota dois")
    #expect(brain.requests.map(\.utterance) == ["bota quatro na quantidade"])
    #expect(brain.requests.map(\.later) == [["não, bota dois"]])
  }

  /// "Grava isso… não, espera, desce": o que vem depois muda o que falta fazer.
  @Test func whatIsSaidMeanwhileChangesTheRestOfThePlan() async {
    let hands = FakeHands([mail]), followUps = FollowUps(), isFirst = OSAllocatedUnfairLock(initialState: true)
    let brain = FakeBrain([[.step(.clickRef(1)), .step(.type("errado")), .done("")], [.step(.scroll(.down)), .done("Ok.")]]) {
      await waitUntil { await !hands.performed.isEmpty }
      if isFirst.withLock({ isFirst in defer { isFirst = false }; return isFirst }) { followUps.add("não, só desce") }
    }
    #expect(await engine(hands, brain).run("grava e escreve", recent: ["“abre o Mail” → feito"], followUps: followUps) == .done("Ok."))
    #expect(await hands.performed == [.press(1), .scroll(.down)])
    #expect(brain.requests.map(\.later) == [[], ["não, só desce"]])
    #expect(brain.requests.map(\.recent) == [["“abre o Mail” → feito"], ["“abre o Mail” → feito"]])
    #expect(brain.requests.last?.history == ["clicar em “Salvar”"])
  }
}

private actor Seen {
  private(set) var counts: [Int] = []
  func record(_ count: Int) { counts.append(count) }
}
