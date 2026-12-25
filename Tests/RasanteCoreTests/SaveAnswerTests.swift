import Foundation
import Testing
@testable import RasanteCore

private actor Clients: Hands {
  private var reply: String
  private let later: String?
  private let onSave: @Sendable () async -> Void
  private var page: String, message = "", note = ""
  private(set) var pressed: [String] = [], times: [ContinuousClock.Instant] = []

  init(reply: String, then later: String? = nil, start: String, onSave: @escaping @Sendable () async -> Void = {}) { (self.reply, self.later, page, self.onSave) = (reply, later, start, onSave) }

  func open(_ name: String) { (page, message) = (name, "") }
  func answer(_ text: String) { message = text }
  func frontmostAppID() -> String { "local.loja" }
  func peek() -> Snapshot? { snapshot() }

  func snapshot() -> Snapshot {
    let list = [ScreenElement(ref: 1, role: "button", label: "Ana"), ScreenElement(ref: 2, role: "button", label: "Bruno")]
    let card = [
      ScreenElement(ref: 10, role: "text", label: page), ScreenElement(ref: 11, role: "field", label: "Recado", value: note), ScreenElement(ref: 12, role: "field", label: "Telefone"),
      ScreenElement(ref: 13, role: "button", label: "Salvar"), ScreenElement(ref: 14, role: "button", label: "Voltar"),
    ]
    let items = page == "Rascunho" ? card.filter { $0.label != "Salvar" } : card
    return Snapshot(appID: "local.loja", appName: "Loja", elements: page == "Lista" ? list : items + (message.isEmpty ? [] : [ScreenElement(ref: 15, role: "text", label: message)]))
  }

  func perform(_ action: HandAction) {
    if case .fill(_, let text) = action {
      note = text
      return pressed.append("Recado")
    }
    let label: String? = switch action {
    case .press(let ref, _): snapshot().elements.first { $0.ref == ref }?.label
    case .key(let keys): keys
    default: nil
    }
    guard let label else { return }
    pressed.append(label)
    times.append(.now)
    switch label {
    case "Salvar", "cmd+s":
      message = reply
      reply = later ?? reply
      Task { await onSave() }
    case "Voltar", "cmd+left": open("Lista")
    default: open(label)
    }
  }
}

private actor Shelf: Hands {
  private(set) var pressed: [String] = []
  private var page = "Lista", isSaved = false

  func frontmostAppID() -> String { "local.loja" }

  func snapshot() -> Snapshot {
    let labels = page == "Lista" ? ["Salvar", "Cadeira", "Mesa", "Imprimir"] : ["Imprimir", "Voltar"], first = page == "Lista" ? 1 : 11
    let items = labels.enumerated().map { ScreenElement(ref: first + $0.offset, role: "button", label: $0.element) }
    return Snapshot(appID: "local.loja", appName: "Loja", elements: items + (isSaved ? [ScreenElement(ref: 9, role: "text", label: "Tudo salvo")] : []))
  }

  func perform(_ action: HandAction) {
    guard case .press(let ref, _) = action, let label = snapshot().elements.first(where: { $0.ref == ref })?.label else { return }
    pressed.append("\(page): \(label)")
    if label == "Salvar" { isSaved = true }
    guard label == "Mesa" else { return }
    Task {
      try? await Task.sleep(for: .milliseconds(80))
      open(label)
    }
  }

  private func open(_ name: String) { page = name }
}

private struct Silent: Companion { func confirm(_ question: String) async -> Bool { true } }

struct SaveAnswerTests {
  private static let refusal = "Não salvei: preencha o telefone"
  private static let note: [PlanLine] = [.step(.fill(ref: 11, text: "Ligar")), .step(.clickRef(13))]

  private func run(_ hands: Clients, _ rounds: [[PlanLine]], said: Heard = "anota ligar no recado da Ana e depois me mostra o Bruno", whileSpeaking begun: [String] = [], followUps: FollowUps = FollowUps(), patience: Duration = .milliseconds(60)) async
    -> (outcome: Outcome, pressed: [String], requests: [BrainRequest]) {
    let brain = FakeBrain(rounds), engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: patience)
    var start: Engine.HeadStart?
    for part in begun {
      start = engine.headStart(on: Heard(part), continuing: start)
      await start?.finished()
    }
    let outcome = await engine.run(said, after: start, followUps: followUps)
    return (outcome, await hands.pressed, brain.requests)
  }

  @Test(arguments: [("Clica em Salvar", []), ("Clica em Salvar e clica em Voltar", []), ("Clica em Salvar e clica em Voltar", ["Clica em Salvar e clica"]), ("Clica em Salvar e rola para baixo", [])] as [(String, [String])])
  func whatIsDoneWithoutTheModelHearsTheRefusalToo(_ said: String, _ begun: [String]) async {
    let end = await run(Clients(reply: Self.refusal, start: "Ana"), [[.ask("Qual é o telefone da Ana?")]], said: Heard(said), whileSpeaking: begun)
    #expect(end.outcome == .asked("Qual é o telefone da Ana?"))
    #expect(end.pressed == ["Salvar"])
    #expect(end.requests.first?.history == ["clicar em “Salvar”: a tela respondeu “\(Self.refusal)”"])
    #expect(end.requests.first?.isInDoubt == true)
    #expect(end.requests.first?.left == nil)
  }

  @Test(arguments: [[], ["Salva e clica"]]) func theKeyThatSavesHearsTheRefusalToo(_ begun: [String]) async {
    let end = await run(Clients(reply: Self.refusal, start: "Rascunho"), [[.ask("Qual é o telefone da Ana?")]], said: "Salva e clica em Voltar", whileSpeaking: begun)
    #expect(end.pressed == ["cmd+s"])
    #expect(end.requests.first?.history == ["apertar cmd+s: a tela respondeu “\(Self.refusal)”"])
  }

  @Test func aRefusalIsForTheWholeRequestToSolve() async {
    let end = await run(Clients(reply: Self.refusal, start: "Lista"), [[.ask("Qual é o telefone da Ana?")]], said: "Clica em Ana e clica em Salvar", whileSpeaking: ["Clica em Ana e clica"])
    #expect(end.requests.first?.history == ["clicar em “Ana”", "clicar em “Salvar”: a tela respondeu “\(Self.refusal)”"])
    #expect(end.requests.first?.left == nil)
  }

  @Test(arguments: ["O sistema não salvou: está sem conexão.", "O salvamento falhou.", "Escrevi o recado."]) func aRefusedSaveIsNotTheEndOfTheRequest(_ said: String) async {
    let end = await run(Clients(reply: Self.refusal, start: "Ana"), [[.done(said)], [.step(.clickRef(13)), .done("Salvei.")], [.done("Não salvou.")]], said: "Escreve ligar no recado e salva")
    #expect(end.requests.count > 1)
    #expect(end.requests.dropFirst().first?.claim == said)
    #expect(end.pressed.prefix(3) == ["Recado", "Salvar", "Salvar"])
  }

  @Test(arguments: [("Escrevi o recado.", "Escrevi o recado. Falta salvar."), ("Escrevi o recado", "Escrevi o recado. Falta salvar."), ("Escrevi o recado, sem salvar.", "Escrevi o recado, sem salvar."),
                    ("Escrevi o recado. Falta gravar.", "Escrevi o recado. Falta gravar."), ("", "Falta salvar.")])
  func whatWasWrittenOnThePersonsOwnPageIsToldAsUnsaved(_ said: String, _ told: String) async {
    let end = await run(Clients(reply: "", start: "Ana"), [[.step(.fill(ref: 12, text: "ligar cedo")), .done(said)]], said: "Anota aí para mim que é para ligar cedo")
    #expect(end.outcome == .done(told))
    #expect(end.pressed == ["Recado"])
  }

  @Test func whoAskedNotToSaveIsNotRemindedOfIt() async {
    let end = await run(Clients(reply: "", start: "Ana"), [[.step(.fill(ref: 12, text: "ligar cedo")), .done("Escrevi o recado.")]], said: "Anota aí para mim que é para ligar cedo, mas não salva ainda")
    #expect(end.outcome == .done("Escrevi o recado."))
  }

  @Test func whatWasSavedOrHasNoWayToSaveIsNotToldAsUnsaved() async {
    let saved = await run(Clients(reply: "", start: "Ana"), [[.step(.fill(ref: 12, text: "ligar cedo")), .step(.clickRef(13)), .done("Escrevi o recado.")]], said: "Anota aí para mim que é para ligar cedo e grava isso")
    #expect(saved.outcome == .done("Escrevi o recado."))
    let plain = await run(Clients(reply: "", start: "Rascunho"), [[.step(.fill(ref: 12, text: "ligar cedo")), .done("Escrevi o recado.")]], said: "Anota aí para mim que é para ligar cedo")
    #expect(plain.outcome == .done("Escrevi o recado."))
  }

  @Test func aRefusedSaveIsLookedAtOnlyOnce() async {
    let end = await run(Clients(reply: Self.refusal, start: "Ana"), [[.done("O salvamento falhou.")]], said: "Escreve ligar no recado e salva")
    #expect(end.outcome == .done("O salvamento falhou."))
    #expect(end.requests.count == 2)
  }

  @Test(arguments: [("Ana", true), ("Ana", false), ("Rascunho", true), ("Rascunho", false)]) func whatWasFixedAfterARefusalStillHasToBeSaved(_ page: String, _ isAtOnce: Bool) async {
    let fix = PlanLine.step(.fill(ref: 12, text: "9999-1111")), said = PlanLine.done("Escrevi o telefone."), save = page == "Ana" ? Step.clickRef(13) : .key("cmd+s")
    let rounds: [[PlanLine]] = isAtOnce ? [[fix, said]] : [[fix, .look], [said]]
    let end = await run(Clients(reply: Self.refusal, start: page), rounds + [[.step(save), .done("Salvei.")], [.done("Salvei.")]], said: "Escreve ligar no recado e salva")
    let key = page == "Ana" ? "Salvar" : "cmd+s"
    #expect(end.pressed.prefix(4) == ["Recado", key, "Recado", key])
  }

  @Test func aSaveAcceptedAfterARefusalIsNotLookedAtAgain() async {
    let fix = PlanLine.step(.fill(ref: 12, text: "9999-1111"))
    let end = await run(Clients(reply: Self.refusal, then: "Cliente salvo", start: "Ana"), [[fix, .step(.clickRef(13)), .look], [.done("Escrevi o recado e salvei.")]], said: "Escreve ligar no recado e salva")
    #expect(end.pressed == ["Recado", "Salvar", "Recado", "Salvar"])
    #expect(end.outcome == .done("Escrevi o recado e salvei."))
    #expect(end.requests.count == 2)
  }

  @Test func theAnswerIsWaitedForOnlyOnce() async throws {
    let hands = Clients(reply: "", start: "Ana")
    let end = await run(hands, [[.done("Pronto.")]], said: "Clica em Salvar e clica em Voltar", patience: .milliseconds(3000))
    #expect(end.pressed == ["Salvar", "Voltar"])
    let times = await hands.times, wait = try #require(times.last) - (try #require(times.first))
    #expect(wait < .milliseconds(1900))
  }

  @Test(arguments: [[], ["Clica em Salvar, clica em Voltar e clica"]]) func theStepsAfterTheSaveGoOnInOrder(_ begun: [String]) async {
    let end = await run(Clients(reply: "Cliente salvo", start: "Ana"), [[.done("Pronto.")]], said: "Clica em Salvar, clica em Voltar e clica em Bruno", whileSpeaking: begun)
    #expect(end.pressed == ["Salvar", "Voltar", "Bruno"])
    #expect(end.requests.isEmpty)
  }

  @Test(arguments: [PlanLine.step(.click("Bruno")), .step(.click("Voltar")), .step(.clickRef(14)), .step(.key("cmd+left")), .step(.openApp("Notas")), .tour(["Bruno"]), .done("Anotei.")]) func aLateRefusalIsWaitedForToo(_ next: PlanLine) async {
    let late = OpenedByHand(), hands = Clients(reply: "", start: "Lista") {
      try? await Task.sleep(for: .milliseconds(150))
      await late.list?.answer(Self.refusal)
    }
    await late.hold(hands)
    let end = await run(hands, [[.step(.clickRef(1)), .look], Self.note + [next], [.ask("Qual é o telefone da Ana?")]], patience: .milliseconds(900))
    #expect(end.pressed == ["Ana", "Recado", "Salvar"])
    #expect(end.requests.last?.history.last == "clicar em “Salvar”: a tela respondeu “\(Self.refusal)”")
  }

  @Test func aTourDoesNotLeaveWhatWasWritten() async {
    let end = await run(Clients(reply: "", start: "Lista"), [[.step(.clickRef(1)), .look], [Self.note[0], .tour(["Bruno"])], [.done("Pronto.")]])
    #expect(end.pressed == ["Ana", "Recado"])
    #expect(end.requests.dropFirst(2).first?.history.last?.hasPrefix("falhou: percorrer a lista") == true)
  }

  @Test(arguments: [PlanLine.step(.clickRef(14)), .step(.key("cmd+left"))]) func theSavedPageIsRemembered(_ way: PlanLine) async throws {
    let end = await run(Clients(reply: "Cliente salvo", start: "Lista"), [[.step(.clickRef(1)), .look], Self.note + [way, .look], [.done("Pronto.")]])
    let memory = try #require(end.requests.dropFirst(2).first).earlier
    #expect(memory.contains(#"text "Cliente salvo""#) && memory.contains(#"field "Recado" = "Ligar""#))
  }

  @Test(arguments: ["Cliente salvo", ""])
  func andGoesOnWithoutTheModelWhenThereIsNone(_ reply: String) async {
    let end = await run(Clients(reply: reply, start: "Ana"), [[.done("Pronto.")]], said: "Clica em Salvar e clica em Voltar")
    #expect(end.outcome == .done(""))
    #expect(end.pressed == ["Salvar", "Voltar"])
    #expect(end.requests.isEmpty)
  }

  @Test(arguments: [
    [PlanLine.step(.click("Bruno")), .look], [.step(.click("Voltar")), .step(.click("Bruno")), .look], [.step(.clickRef(14)), .look], [.done("Anotei.")], [.look],
    [.tour(["Bruno"])], [.seek(.down, until: ["Bruno"])], [.step(.key("cmd+left")), .look], [.step(.openApp("Notas")), .look], [.step(.scroll(.down)), .look],
  ])
  func aRefusedSaveKeepsThePageOpen(_ rest: [PlanLine]) async {
    let end = await run(Clients(reply: Self.refusal, start: "Lista"), [[.step(.clickRef(1)), .look], Self.note + rest, [.ask("Qual é o telefone da Ana?")]])
    #expect(end.outcome == .asked("Qual é o telefone da Ana?"))
    #expect(end.pressed == ["Ana", "Recado", "Salvar"])
    let next = end.requests.dropFirst(2).first
    #expect(next?.history.last == "clicar em “Salvar”: a tela respondeu “\(Self.refusal)”")
    #expect(next?.isInDoubt == true)
    #expect(next?.hasPageToFinish == true)
    #expect(next?.claim == nil)
  }

  @Test func onThePageOfThePersonToo() async {
    let end = await run(Clients(reply: Self.refusal, start: "Ana"), [Self.note + [.done("Salvei o recado.")], [.ask("Qual é o telefone da Ana?")]])
    #expect(end.outcome == .asked("Qual é o telefone da Ana?"))
    #expect(end.requests.last?.history.last == "clicar em “Salvar”: a tela respondeu “\(Self.refusal)”")
  }

  @Test func aSecondRefusalWithTheSameWordsIsHeardToo() async {
    let again: [PlanLine] = [.step(.clickRef(13)), .step(.click("Bruno")), .look]
    let end = await run(Clients(reply: Self.refusal, start: "Lista"), [[.step(.clickRef(1)), .look], Self.note + [.look], again, [.ask("Qual é o telefone da Ana?")]])
    #expect(end.pressed == ["Ana", "Recado", "Salvar", "Salvar"])
    #expect(end.requests.dropFirst(3).first?.history.suffix(2) == Array(repeating: "clicar em “Salvar”: a tela respondeu “\(Self.refusal)”", count: 2)[...])
  }

  @Test func sayingItWasSavedAnywayIsChecked() async {
    let end = await run(Clients(reply: Self.refusal, start: "Lista"), [[.step(.clickRef(1)), .look], Self.note + [.look], [.done("Salvei o recado.")], [.ask("Qual é o telefone da Ana?")]])
    #expect(end.outcome == .asked("Qual é o telefone da Ana?"))
    #expect(end.requests.dropFirst(3).first?.claim == "Salvei o recado.")
  }

  @Test func aSaveThatTheScreenConfirmsGoesOn() async {
    let end = await run(Clients(reply: "Cliente salvo", start: "Lista"), [[.step(.clickRef(1)), .look], Self.note + [.step(.click("Bruno")), .look], [.done("Pronto.")]])
    #expect(end.pressed == ["Ana", "Recado", "Salvar", "Voltar", "Bruno"])
    #expect(end.requests[2].history.suffix(3) == ["clicar em “Salvar”", "clicar em “Voltar”", "clicar em “Bruno”"])
  }

  @Test func withNoAnswerItDoesNotGoBackAlone() async {
    let end = await run(Clients(reply: "", start: "Lista"), [[.step(.clickRef(1)), .look], Self.note + [.step(.click("Bruno")), .look], [.done("Pronto.")]])
    #expect(end.pressed == ["Ana", "Recado", "Salvar"])
    #expect(end.requests[2].history.last?.hasPrefix("falhou: clicar em “Bruno”") == true)
  }

  @Test func afterAPauseTheScreenIsReadAgain() async {
    let followUps = FollowUps(), opened = OpenedByHand()
    let hands = Clients(reply: "Cliente salvo", start: "Lista") {
      try? await Task.sleep(for: .milliseconds(20))
      followUps.pause()
      try? await Task.sleep(for: .milliseconds(200))
      await opened.list?.open("Lista")
      followUps.resume()
    }
    await opened.hold(hands)
    let end = await run(hands, [[.step(.clickRef(1)), .look], Self.note + [.step(.click("Bruno")), .look], [.done("Pronto.")]], followUps: followUps)
    #expect(end.pressed == ["Ana", "Recado", "Salvar", "Bruno"])
    #expect(end.requests.allSatisfy { !$0.history.contains { $0.hasPrefix("falhou") } })
  }

  @Test func aStepOfTheModelAfterTheSaveIsWaitedForToo() async {
    let hands = Shelf(), brain = FakeBrain([[.step(.clickRef(3)), .done("Abri.")], [.done("Pronto.")]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .milliseconds(1500))
    var start: Engine.HeadStart?
    for part in ["Clica em Salvar. Abre", "Clica em Salvar. Abre o item mais caro. Clica", "Clica em Salvar. Abre o item mais caro. Clica em Imprimir. E"] {
      start = engine.headStart(on: Heard(part), continuing: start)
      await start?.finished()
    }
    _ = await engine.run("Clica em Salvar. Abre o item mais caro. Clica em Imprimir.", after: start)
    #expect(await hands.pressed == ["Lista: Salvar", "Lista: Mesa", "Mesa: Imprimir"])
  }

  @Test func theSameSaveMayBePressedTwice() async {
    let page = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "field", label: "Recado"), ScreenElement(ref: 2, role: "button", label: "Salvar")])
    let hands = FakeHands([page], renumbers: true), brain = FakeBrain([[.step(.clickRef(202)), .step(.clickRef(202)), .done("Apertei duas vezes.")]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Silent(), patience: .milliseconds(60))
    #expect(await engine.run("aperta o salvar duas vezes") == .done("Apertei duas vezes."))
    #expect(await hands.performed.count == 2)
    #expect(brain.requests.count == 1)
  }

  private actor OpenedByHand {
    private(set) var list: Clients?
    func hold(_ hands: Clients) { list = hands }
  }

  private func answers(_ items: [(role: String, label: String)]) -> SaveAnswer? {
    let before = Snapshot(appID: "a", appName: "A", elements: [ScreenElement(ref: 1, role: "button", label: "Salvar")])
    return SaveAnswer(on: Snapshot(appID: "a", appName: "A", elements: items.enumerated().map { ScreenElement(ref: $0.offset + 10, role: $0.element.role, label: $0.element.label) }), after: before)
  }

  @Test func onlyATextIsAnAnswer() {
    #expect(answers([("text", "Cliente salvo"), ("button", "Ana")]) == .kept)
    #expect(answers([("button", "Itens salvos"), ("link", "Erro na entrega")]) == nil)
  }

  @Test func theSamePageMayAnswerWithManyTexts() {
    let texts = ["Revise o cadastro", "Nome", "Telefone", "Cidade", "O telefone é obrigatório"].map { (role: "text", label: $0) }
    #expect(answers([("button", "Salvar")] + texts) == .refused("O telefone é obrigatório"))
    #expect(answers(texts) == nil)
  }

  @Test func aRefusalCountsMoreThanAConfirmation() { #expect(answers([("text", "Rascunho salvo"), ("text", "Erro ao enviar")]) == .refused("Erro ao enviar")) }

  private func answer(_ text: String) -> SaveAnswer? {
    let before = Snapshot(appID: "a", appName: "A", elements: [ScreenElement(ref: 1, role: "button", label: "Salvar"), ScreenElement(ref: 2, role: "text", label: "Não perturbe")])
    return SaveAnswer(on: Snapshot(appID: "a", appName: "A", elements: before.elements + [ScreenElement(ref: 3, role: "text", label: text)]), after: before)
  }

  @Test(arguments: ["Cliente salvo", "Alterações salvas com sucesso", "Rascunho salvo às 10h", "Saved", "Perfil atualizado", "Tudo gravado.", "Salvo sem erros", "Alteração no cadastro salva", "Mudanças no perfil salvas com sucesso", "Contato no celular atualizado", "Salvo. Informe o número ao cliente."])
  func theseSayItWasKept(_ text: String) { #expect(answer(text) == .kept) }

  @Test(arguments: [
    "Não salvei: preencha o telefone", "Telefone obrigatório", "Não foi possível salvar", "Alterações não salvas", "O cliente não foi salvo", "Erro ao salvar", "E-mail inválido", "Could not save", "This field is required", "Preencha o CPF", "Sem conexão. Tente de novo.", "Couldn't save",
    "Algo deu errado. Tente novamente.", "Ocorreu um problema", "Você não tem permissão", "Something went wrong", "Erro no envio. O rascunho anterior continua salvo.",
  ])
  func theseSayItWasNot(_ text: String) { #expect(answer(text) == .refused(text)) }

  @Test(arguments: ["Salvando…", "Cobrar até dia 10", "Cliente desde 2019", "Não perturbe", "Não lidas: 2", "Nenhum erro", "Entrega no sábado"])
  func theseSayNothingAboutIt(_ text: String) { #expect(answer(text) == nil) }

  @Test func whatWasAlreadyReadOnAnotherScreenIsNotAnAnswer() {
    let list = Snapshot(appID: "a", appName: "A", elements: [ScreenElement(ref: 1, role: "text", label: "Erro na entrega")])
    #expect(SaveAnswer(on: list, after: Snapshot(appID: "a", appName: "A", elements: [ScreenElement(ref: 1, role: "button", label: "Salvar")]), since: [list]) == nil)
  }

  @Test func theTextsOfAnotherPageAreNotAnAnswer() {
    let before = Snapshot(appID: "a", appName: "A", elements: [ScreenElement(ref: 1, role: "button", label: "Salvar")])
    let list = ["Clientes", "Não ligar antes das 9", "Erro na entrega", "Rui", "Davi"].enumerated().map { ScreenElement(ref: $0 + 5, role: "text", label: $1) }
    #expect(SaveAnswer(on: Snapshot(appID: "a", appName: "A", elements: list), after: before) == nil)
  }

  @Test func theSameConfirmationIsHeardAgainOnTheNextPage() {
    func page(_ name: String, _ isSaved: Bool) -> Snapshot {
      Snapshot(appID: "a", appName: "A", elements: [ScreenElement(ref: 1, role: "text", label: name), ScreenElement(ref: 2, role: "button", label: "Salvar")] + (isSaved ? [ScreenElement(ref: 3, role: "text", label: "Cliente salvo")] : []))
    }
    #expect(SaveAnswer(on: page("Rui", true), after: page("Rui", false), since: [page("Davi", true)]) == .kept)
    #expect(SaveAnswer(on: page("Davi", true), after: page("Davi", true), since: [page("Davi", false)]) == nil)
  }
}
