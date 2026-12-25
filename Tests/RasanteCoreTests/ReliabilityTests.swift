import Foundation
import Testing
@testable import RasanteCore

private struct Covered: LocalizedError {
  var errorDescription: String? { "O elemento está coberto por outra janela." }
}

private actor Answers: Companion {
  private(set) var questions: [String] = []
  private(set) var pauses = 0
  func confirm(_ question: String) -> Bool { questions.append(question); return true }
  func paused() { pauses += 1 }
}

private let shop = Snapshot(appID: "local.loja", appName: "Loja", elements: [
  ScreenElement(ref: 1, role: "button", label: "Salvar"), ScreenElement(ref: 2, role: "button", label: "Enviar"),
  ScreenElement(ref: 3, role: "field", label: "Nome"), ScreenElement(ref: 4, role: "button", label: "Filtrar"),
])

private func engine(_ hands: any Hands, _ brain: FakeBrain, _ companion: any Companion = Answers()) -> Engine {
  Engine(parser: ReflexParser(installedApps: ["Notas"]), hands: hands, brain: brain, companion: companion, patience: .milliseconds(5))
}

struct ReliabilityTests {
  @Test func theModelIsToldWhyAStepFailed() async {
    let hands = FakeHands([shop], errors: [Covered()]), brain = FakeBrain([[.step(.clickRef(4))], [.done("")]])
    _ = await engine(hands, brain).run("mostra só os que estão em aberto")
    #expect(brain.requests.last?.history == ["falhou: clicar em “Filtrar”. O elemento está coberto por outra janela."])
  }

  @Test func anUnexpectedErrorIsNotShownToTheModel() async {
    struct Secret: Error { let text = "segredo" }
    let brain = FakeBrain([[.step(.clickRef(4))], [.done("")]])
    _ = await engine(FakeHands([shop], errors: [Secret()]), brain).run("mostra só os que estão em aberto")
    #expect(brain.requests.last?.history == ["falhou: clicar em “Filtrar”."])
  }

  @Test func itIsTriedAgainOnlyOnce() async {
    let hands = FakeHands([shop], errors: [ElementGone(), ElementGone()]), brain = FakeBrain([[.step(.clickRef(4))], [.done("")]])
    _ = await engine(hands, brain).run("mostra só os que estão em aberto")
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.last?.history.last == "falhou: clicar em “Filtrar”. O elemento saiu da tela.")
  }

  @Test func whatNeedsAYesAsksAgainBeforeTheSecondTry() async {
    let hands = FakeHands([shop], errors: [ElementGone()]), answers = Answers()
    _ = await engine(hands, FakeBrain([[.step(.clickRef(2)), .done("")]]), answers).run("manda isso para ela agora")
    #expect(await hands.performed == [.press(2)])
    #expect(await answers.questions == ["Posso clicar em “Enviar”?", "Posso clicar em “Enviar”?"])
  }

  @Test func aLineBreakThatSendsCounts() {
    #expect(Restrictions(said: ["não envia"]).forbids(.type("oi\n"), enterSends: true) != nil)
    #expect(Restrictions(said: ["não envia"]).forbids(.type("oi\n")) == nil)
    #expect(Restrictions(said: ["não envia"]).forbids(.type("oi"), enterSends: true) == nil)
  }

  @Test func anAnswerCanLiftIt() async {
    let hands = FakeHands([shop])
    var answer = Heard("a Ana Lima, e pode enviar")
    answer.pending = PendingQuestion(request: "responde a Ana mas não envia", question: "Qual Ana?")
    _ = await engine(hands, FakeBrain([[.step(.clickRef(2)), .done("Enviei.")]])).run(answer)
    #expect(await hands.performed == [.press(2)])
  }

  @Test func nothingIsDoneEarlyOrWithoutTheModel() {
    let parser = ReflexParser(installedApps: ["Notas"]), said = Heard("rola para baixo e clica em Filtrar sem salvar")
    #expect(parser.commands(in: said).isEmpty)
    #expect(parser.sequence(in: said).isEmpty)
    #expect(!parser.commands(in: "clica em Filtrar").isEmpty)
    #expect(parser.commands(in: "clica em Filtrar sem salvar").isEmpty)
    #expect(parser.commands(in: Heard(sentence: Reading("para"), dictation: Reading("não envia"))) == [.stop])
    #expect(engine(FakeHands([shop]), FakeBrain([[.done("")]])).headStart(on: said) == nil)
  }

  @Test(arguments: ["Espera", "Pode continuar"]) func aControlIsHeardAtOnceAtAnyPace(said: String) {
    let parser = ReflexParser(installedApps: []), quick = parser.neededPause(after: Heard(said), pace: .quick)
    #expect(quick != nil && parser.neededPause(after: Heard(said), pace: .calm) == quick)
  }

  @Test func theSameFailureThreeTimesInARowEndsTheRequest() async {
    let hands = FakeHands([shop], errors: Array(repeating: Covered(), count: 20)), brain = FakeBrain([[.step(.clickRef(4))]])
    let outcome = await engine(hands, brain).run("mostra só os que estão em aberto")
    #expect(brain.requests.count == 3)
    #expect(outcome == .asked("Tentei três vezes clicar em “Filtrar” e não deu certo. O elemento está coberto por outra janela. Quer que eu tente de outro jeito?"))
  }

  @Test func progressBetweenFailuresKeepsTheRequestAlive() async {
    let hands = FakeHands([shop], errors: [Covered()]), brain = FakeBrain([
      [.step(.clickRef(4))], [.step(.clickRef(1))], [.step(.clickRef(4))], [.done("pronto")], [.done("pronto")],
    ])
    #expect(await engine(hands, brain).run("mostra só os que estão em aberto") == .done("pronto"))
  }

  @Test func aFieldThatKeptSomethingElseIsReportedToTheModel() async {
    let hands = FakeHands([shop], errors: [UnexpectedValue(found: "Ana Pau")])
    let brain = FakeBrain([[.step(.fill(ref: 3, text: "Ana Paula Lima")), .done("Preenchi.")], [.done("O campo só aceita sete letras.")]])
    let outcome = await engine(hands, brain).run("põe o nome completo dela aí")
    #expect(outcome == .done("O campo só aceita sete letras."))
    #expect(brain.requests.last?.history.first == "preencher “Nome” com “Ana Paula Lima”: o campo ficou com “Ana Pau”. Se não era isso, corrija")
  }

  @Test func aDirectFillThatKeptSomethingElseGoesToTheModel() async {
    let hands = FakeHands([shop], errors: [UnexpectedValue(found: "ANA")]), brain = FakeBrain([[.done("Ficou ANA.")]])
    #expect(await engine(hands, brain).run("Coloca Bruno no campo nome") == .done("Ficou ANA."))
    #expect(brain.requests.count == 1)
  }
}

private actor Stepper: Hands {
  private var reads = 0, isRebuilt = false
  private(set) var quantity = 1, isNext = false
  private let vanishes: Bool
  init(vanishes: Bool = false) { self.vanishes = vanishes }

  func frontmostAppID() -> String { "local.loja" }
  func snapshot() -> Snapshot {
    reads += 1
    isRebuilt = false
    let labels = vanishes && quantity > 1 ? ["Continuar"] : ["Diminuir", "Aumentar", "Continuar"]
    return Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: reads * 100, role: "text", label: "Quantidade: \(quantity)")]
      + labels.enumerated().map { ScreenElement(ref: reads * 100 + $0 + 1, role: "button", label: $1) })
  }
  func perform(_ action: HandAction) throws {
    guard case .press(let ref, _) = action, ref / 100 == reads, !isRebuilt else { throw ElementGone() }
    if ref % 100 == 2 { quantity += 1 } else { isNext = true }
    isRebuilt = true
  }
}

struct RebuiltScreenTests {
  @Test func aButtonThatWasRebuiltIsFoundAgainWithoutTheModel() async {
    let hands = Stepper(), brain = FakeBrain([[.step(.clickRef(102)), .step(.clickRef(102)), .step(.clickRef(103)), .done("São três.")]])
    #expect(await engine(hands, brain).run("quero três") == .done("São três."))
    #expect(await hands.quantity == 3)
    #expect(await hands.isNext)
    #expect(brain.requests.count == 1)
  }

  @Test func aButtonThatIsReallyGoneGoesBackToTheModel() async {
    let hands = Stepper(vanishes: true), brain = FakeBrain([[.step(.clickRef(102)), .step(.clickRef(102))], [.done("Só deu para dois.")], [.done("Só deu para dois.")]])
    _ = await engine(hands, brain).run("quero três")
    #expect(await hands.quantity == 2)
    #expect(brain.requests[1].history.last == "falhou: clicar em “Aumentar”. O elemento saiu da tela.")
  }
}

struct RestrictionTests {
  @Test(arguments: [
    ("prepara uma cobrança para cada um e não envie nada", "Enviar"),
    ("responde a Ana mas não envia", "Enviar mensagem"),
    ("deixa tudo como rascunho", "Send"),
    ("preenche o nome com Ana sem salvar", "Salvar"),
    ("Espera, não salva ainda.", "Salvar alterações"),
    ("arruma a pasta e não apaga nada", "Mover para o Lixo"),
    ("monta o carrinho mas não finaliza a compra", "Finalizar pedido"),
    ("abre o cadastro e não clica em Continuar", "Continuar"),
    ("Não pica no Bruno Reis", "Bruno Reis"), ("abre o cadastro mas não quica em Continuar", "Continuar"),
    ("não clica em Voltar e me mostra o Bruno", "Voltar"),
    ("não clica em Continuar mas preenche o nome", "Continuar"),
    ("não aperta Filtrar, abre o Bruno", "Filtrar"),
    ("não clica em Filtrar depois abre o Bruno", "Filtrar"),
    ("não clica em Voltar e pode abrir o Bruno", "Voltar"),
    ("não clica em Continuar e sair", "Continuar e sair"),
    ("não clica em Lembrar depois e abre o Bruno", "Lembrar depois"),
    ("não clica em Continuar mas depois abre o Bruno", "Continuar"),
    ("não clica em Continuar porque ainda falta o nome", "Continuar"),
    ("não clica em Continuar até eu mandar", "Continuar"),
    ("não clica em Continuar por favor", "Continuar"),
    ("não clica em Continuar ainda não", "Continuar"),
    ("não clica em Continuar de jeito nenhum", "Continuar"),
    ("não clica em Continuar que eu ainda vou mexer", "Continuar"),
    ("não clica em Continuar quero ver antes", "Continuar"),
    ("não clica em Continuar e espera", "Continuar"),
    ("não clica em Continuar e para", "Continuar"),
    ("não clica em Continuar e vai para a lista", "Continuar"),
    ("não clica em Continuar e depois me diz o total", "Continuar"),
    ("não clica mais em Continuar", "Continuar"),
    ("não clica em Filtrar nem em Voltar", "Filtrar"),
    ("não clica em Filtrar nem em Voltar", "Voltar"),
    ("não clica em Filtrar, nem em Voltar", "Voltar"),
    ("não clica em Filtrar ou Voltar", "Voltar"),
    ("não clica no Filtrar e no Voltar", "Filtrar"),
    ("não clica no Filtrar e no Voltar", "Voltar"),
    ("não clica em Ver mais", "Ver mais"),
    ("não clica em Salvar para depois", "Salvar para depois"),
    ("não clica em Sair sem salvar", "Sair sem salvar"),
    ("não clica em Esqueci a senha", "Esqueci a senha"),
    ("não clica em Entrar no grupo", "Entrar no grupo"),
    ("não clica em A receber", "A receber"),
    ("não clica em Agora não", "Agora não"),
    ("não clica em Ver o recado e abre o Bruno", "Ver o recado"),
    ("não clica em Continuar e não clica em Voltar", "Continuar"),
    ("não clica em Continuar e não clica em Voltar", "Voltar"),
    ("não clica em Continuar não clica em Voltar", "Continuar"),
    ("não clica em Continuar tá bom", "Continuar"),
    ("não clica em Continuar viu", "Continuar"),
    ("abre o Bruno sem clicar em Continuar", "Continuar"),
    ("abre o Bruno, não quero que você clique em Continuar", "Continuar"),
    ("não quero que clique em Continuar", "Continuar"),
    ("nunca clica em Continuar", "Continuar"),
    ("você não pode clicar em Continuar", "Continuar"),
    ("escreve oi, só que não salva", "Salvar"),
    ("escreve oi só que não salva", "Salvar"),
    ("escreve oi, não quero que você salve", "Salvar"),
    ("escreve oi, você não pode salvar", "Salvar"),
    ("escreve oi e nunca salve", "Salvar"),
    ("escreve oi, eu não quero salvar", "Salvar"),
    ("escreve oi, eu não quero que você salve", "Salvar"),
    ("escreve oi, mas eu não quero que você salve", "Salvar"),
    ("escreve oi e você não vai salvar", "Salvar"),
    ("você não pode clicar em Voltar", "Voltar"),
    ("escreve oi, só que não envia", "Enviar"),
    ("escreve oi, não quero que você envie", "Enviar"),
    ("Não, não clica em Voltar", "Voltar"),
    ("Não, salva", "Salvar"),
  ]) func whatWasForbiddenIsNotTouched(said: String, label: String) {
    #expect(Restrictions(said: [said]).forbids(.click(label)) != nil)
  }

  @Test(arguments: [
    ("responde dizendo que a loja não envia hoje", "Enviar"),
    ("marca os clientes que não pagaram", "Pagar"),
    ("abre quem não paga há dois meses", "Pagar"),
    ("não envie nada", "Salvar"),
    ("não salva ainda", "Enviar"),
    ("salva e envia", "Enviar"),
    ("não clica em Continuar", "Salvar"),
    ("deixa tudo como rascunho", "Salvar rascunho"),
    ("não envie, só salva", "Salvar"),
    ("não clica em Continuar e sair", "Continuar"),
    ("não clica em Voltar e abre o Bruno", "Bruno"),
    ("não clica em Salvar para depois", "Abrir"),
    ("não clica em Continuar se o nome estiver vazio", "Continuar"),
    ("escreve ana no nome, nem clica em Voltar", "Ana"),
    ("Não, clica em Voltar", "Voltar"),
    ("Não. Clica em Voltar.", "Voltar"),
    ("Não, não, clica em Voltar", "Voltar"),
    ("Não, pode clicar em Voltar", "Voltar"),
    ("não clica em Continuar e não clica em Voltar", "Bruno"),
    ("a Ana não salva nada, salva você", "Salvar"),
    ("quero que você salve", "Salvar"),
    ("quem não salvou perde, então salva", "Salvar"),
    ("o que eu não quero é perder, salva", "Salvar"),
    ("você salva para mim?", "Salvar"),
    ("eu quero salvar", "Salvar"),
    ("depois salva", "Salvar"),
    ("não esquece de salvar", "Salvar"),
    ("não deixa de salvar", "Salvar"),
    ("não quero esperar, salva logo", "Salvar"),
    ("não para, salva", "Salvar"),
    ("Avisa a Ana que não é para enviar o contrato", "Enviar"),
    ("Fala para a Ana que não precisa mandar o relatório", "Enviar"),
    ("Manda uma mensagem para a Ana dizendo para não mandar mais nada", "Enviar"),
    ("Avisa a Ana que eu não vou mandar o relatório", "Enviar"),
    ("Fala para a Ana para não mandar o relatório", "Enviar"),
    ("Manda para o Bruno que você não manda em mim", "Enviar"),
    ("Avisa a Ana que nunca envie isso", "Enviar"),
    ("Fala para a Ana que não quero que envie", "Enviar"),
  ]) func theRestStaysAllowed(said: String, label: String) {
    #expect(Restrictions(said: [said]).forbids(.click(label)) == nil)
  }

  @Test func aQuestionInTheMiddleDoesNotLiftIt() async {
    let hands = FakeHands([Snapshot(appID: "com.apple.mail", appName: "Mail", elements: [ScreenElement(ref: 1, role: "button", label: "Enviar"), ScreenElement(ref: 2, role: "button", label: "Salvar rascunho")])])
    let brain = FakeBrain([[.step(.clickRef(1)), .done("Enviei.")], [.step(.clickRef(2)), .done("Deixei no rascunho.")]])
    var answer = Heard("a Ana Lima")
    answer.pending = PendingQuestion(request: "responde a Ana mas não envia\nPergunta: Que tom?\nResposta: formal", question: "Qual Ana?")
    #expect(await engine(hands, brain).run(answer) == .done("Deixei no rascunho."))
    #expect(await hands.performed == [.press(2)])
  }

  @Test func shortcutsCount() {
    #expect(Restrictions(said: ["não salva ainda"]).forbids(.key("cmd+s")) != nil)
    #expect(Restrictions(said: ["não envia"]).forbids(.key("cmd+shift+d")) != nil)
    #expect(Restrictions(said: ["não envia"]).forbids(.key("cmd+return")) != nil)
    #expect(Restrictions(said: ["não envia"]).forbids(.key("cmd+s")) == nil)
    #expect(Restrictions(said: ["não envia"]).forbids(.key("return"), enterSends: true) != nil)
    #expect(Restrictions(said: ["não envia"]).forbids(.key("return")) == nil)
  }

  @Test func aCorrectionLiftsItToo() {
    #expect(Restrictions(said: ["não clica em Voltar", "não, clica em Voltar"]).forbids(.click("Voltar")) == nil)
    let changed = Restrictions(said: ["não clica em Continuar", "clica em Continuar e não clica em Voltar"])
    #expect(changed.forbids(.click("Continuar")) == nil)
    #expect(changed.forbids(.click("Voltar")) != nil)
  }

  @Test(arguments: [("Não, clica em Voltar.", "Não clica em Voltar"), ("Não, clica em Voltar.", "Não clique em Voltar"), ("Não clique em Voltar", "Não, clique em Voltar.")])
  func aCommaInEitherReadingIsACorrection(sentence: String, dictation: String) {
    let heard = Heard(sentence: Reading(sentence, confidence: 0.9), dictation: Reading(dictation, confidence: 0.8))
    #expect(Restrictions(heard).forbids(.click("Voltar")) == nil)
  }

  @Test func withoutTheCommaEitherReadingForbids() {
    let heard = Heard(sentence: Reading("Não clica em Voltar.", confidence: 0.9), dictation: Reading("Não que quem voltar", confidence: 0.8))
    #expect(Restrictions(heard).forbids(.click("Voltar")) != nil)
  }

  @Test(arguments: ["pode enviar", "agora envia", "Tá bom, pode mandar", "tá bom pode mandar", "então envia", "ok, manda", "já pode enviar", "sim, envia"]) func aLaterOrderLiftsIt(_ later: String) {
    #expect(Restrictions(said: ["escreve para a Ana e não envia", later]).forbids(.click("Enviar")) == nil)
  }

  @Test func aLaterOrderAboutSomethingElseDoesNotLiftIt() {
    #expect(Restrictions(said: ["escreve para a Ana e não envia", "agora salva"]).forbids(.click("Enviar")) != nil)
  }

  @Test(arguments: ["a loja envia amanhã", "diz que a Ana manda depois", "não, não envia", "nem envia"]) func talkingAboutItDoesNotLiftItEither(_ later: String) {
    #expect(Restrictions(said: ["escreve para a Ana e não envia", later]).forbids(.click("Enviar")) != nil)
  }

  @Test func aLabelIsFreedByALaterOrder() {
    #expect(Restrictions(said: ["abre o cadastro e não clica em Continuar", "agora clica em Continuar"]).forbids(.click("Continuar")) == nil)
    #expect(Restrictions(said: ["não clica em Continuar ainda, preenche o nome e clica em Continuar"]).forbids(.click("Continuar")) == nil)
    #expect(Restrictions(said: ["abre o cadastro e não clica em Continuar", "clica em Salvar"]).forbids(.click("Continuar")) != nil)
  }

  @Test func theReadingThatHeardTheWholeStoryWins() {
    let whole = Reading("não salva ainda, muda o título e salva", confidence: 0.9)
    #expect(Restrictions(Heard(sentence: whole, dictation: Reading("não salva ainda muda o título em salva", confidence: 0.6))).forbids(.click("Salvar")) == nil)
    #expect(Restrictions(Heard(sentence: Reading("não salva e envia"), dictation: Reading("não salva e não envia"))).forbids(.click("Enviar")) != nil)
  }

  @Test func whatWasForbiddenAndThenAskedStillGoesToTheModel() {
    let parser = ReflexParser(installedApps: [])
    #expect(parser.commands(in: "não clica em Salvar, clica em Salvar").isEmpty)
    #expect(parser.sequence(in: "vai em rascunhos e salva").isEmpty)
  }

  @Test(arguments: [
    ("fecha sem salvar", "Não Salvar"), ("sai sem salvar", "Sair sem salvar"), ("pode fechar sem salvar", "Don’t Save"), ("não apaga nada", "Não apagar"),
    ("não manda para a Ana, manda para o Bruno", "Enviar"), ("não salva ainda, muda o título e salva", "Salvar"), ("vai em rascunhos e envia o primeiro", "Enviar"),
    ("não compra esse, compra o outro", "Comprar"),
  ]) func whatWasAskedForIsNotForbidden(said: String, label: String) {
    #expect(Restrictions(said: [said]).forbids(.click(label)) == nil)
  }

  @Test(arguments: [
    ("monta o carrinho, não finaliza, a compra fica para depois", "Finalizar compra"), ("não paga, a conta já está paga", "Pagar"), ("não compra nada, já comprei, tá paga", "Comprar"),
    ("não salva nem envia", "Enviar"), ("não envia, não envia", "Enviar"), ("não salva não compra o outro", "Comprar"), ("salva e não envia", "Enviar"), ("não apaga, só envia", "Excluir"),
  ]) func aWordThatIsNotAnOrderDoesNotLiftIt(said: String, label: String) {
    #expect(Restrictions(said: [said]).forbids(.click(label)) != nil)
  }

  @Test func theNoThatOnlyOneReadingHeardCounts() async {
    let said = Heard(sentence: Reading("Coloca Ana no nome e não salva", confidence: 0.9), dictation: Reading("coloca Ana no nome e salva", confidence: 0.6))
    let hands = FakeHands([shop]), brain = FakeBrain([[.step(.fill(ref: 3, text: "Ana")), .step(.clickRef(1)), .done("Salvei.")], [.done("Deixei sem salvar.")]])
    _ = await engine(hands, brain).run(said)
    #expect(await hands.performed == [.fill(ref: 3, text: "Ana")])
  }

  @Test func theNoOfOneReadingSaidMeanwhileReachesTheModel() async {
    let hands = FakeHands([shop]), followUps = FollowUps(), brain = FakeBrain([[.step(.clickRef(1)), .done("Salvei.")], [.done("Deixei sem salvar.")]])
    followUps.add(Heard(sentence: Reading("Não salva", confidence: 0.7), dictation: Reading("salva", confidence: 0.8)))
    _ = await engine(hands, brain).run("arruma o cadastro da loja", followUps: followUps)
    #expect(brain.requests.first?.later == ["Não salva"])
    #expect(await hands.performed.isEmpty)
  }

  @Test(arguments: ["sim", "pode", "Pode compartilhar.", "sim, pode"]) func sayingYesToTheQuestionLiftsIt(_ answer: String) {
    var heard = Heard(answer)
    heard.pending = PendingQuestion(request: "arruma o texto da mensagem e não compartilha", question: "Está pronto. Quer que eu compartilhe agora?")
    #expect(Restrictions(heard).forbids(.click("Compartilhar")) == nil)
  }

  @Test(arguments: ["não", "agora não", "o segundo", "a Ana", "ainda não"]) func anyOtherAnswerKeepsIt(_ answer: String) {
    var heard = Heard(answer)
    heard.pending = PendingQuestion(request: "arruma o texto da mensagem e não compartilha", question: "Está pronto. Quer que eu compartilhe agora?")
    #expect(Restrictions(heard).forbids(.click("Compartilhar")) != nil)
  }

  @Test func yesToAnotherQuestionKeepsIt() {
    var heard = Heard("sim")
    heard.pending = PendingQuestion(request: "arruma o texto da mensagem e não compartilha", question: "É a mensagem da Ana?")
    #expect(Restrictions(heard).forbids(.click("Compartilhar")) != nil)
  }

  @Test func theEngineRefusesWithoutAskingAndTellsTheModel() async {
    let hands = FakeHands([shop]), companion = Answers()
    let brain = FakeBrain([[.step(.clickRef(4)), .step(.clickRef(2)), .done("Enviei.")], [.done("Deixei como rascunho.")]])
    let outcome = await engine(hands, brain, companion).run("prepara a cobrança e não envie nada")
    #expect(outcome == .done("Deixei como rascunho."))
    #expect(await hands.performed == [.press(4)])
    #expect(await companion.questions.isEmpty)
    #expect(brain.requests.last?.history.last == "falhou: clicar em “Enviar”. A pessoa pediu para não enviar. Siga sem isso")
  }

  @Test func aRestrictionSaidDuringTheTaskCounts() async {
    let hands = FakeHands([shop]), followUps = FollowUps()
    followUps.add(Heard("não salva ainda"))
    let brain = FakeBrain([[.step(.clickRef(1))], [.done("")]])
    _ = await engine(hands, brain).run("arruma o cadastro da loja", followUps: followUps)
    #expect(await hands.performed.isEmpty)
  }
}

struct PauseTests {
  private actor InterruptedHands: Hands {
    private(set) var performed: [HandAction] = []
    private let followUps: FollowUps
    init(_ followUps: FollowUps) { self.followUps = followUps }
    func frontmostAppID() -> String { shop.appID }
    func snapshot() -> Snapshot { shop }
    func perform(_ action: HandAction) {
      performed.append(action)
      followUps.pause()
    }
  }

  @Test func nothingHappensWhilePausedAndTheScreenIsReadAgain() async throws {
    let followUps = FollowUps(), hands = InterruptedHands(followUps), companion = Answers()
    let brain = FakeBrain([[.step(.clickRef(4)), .step(.clickRef(1))], [.done("pronto")]])
    let run = Task { await engine(hands, brain, companion).run("arruma o cadastro da loja", followUps: followUps) }
    defer { run.cancel() }
    await waitUntil { await companion.pauses > 0 }
    try #require(await companion.pauses > 0)
    try? await Task.sleep(for: .milliseconds(40))
    #expect(await hands.performed == [.press(4)])
    #expect(brain.requests.count == 1)
    followUps.resume()
    #expect(await run.value == .done("pronto"))
    #expect(await hands.performed == [.press(4)])
    #expect(brain.requests.count == 2)
  }

  @Test func stoppingWhilePausedEndsIt() async {
    let followUps = FollowUps(), companion = Answers()
    followUps.pause()
    let run = Task { await engine(FakeHands([shop]), FakeBrain([[.step(.clickRef(4))]]), companion).run("arruma o cadastro da loja", followUps: followUps) }
    await waitUntil { await companion.pauses > 0 }
    run.cancel()
    #expect(await run.value == .cancelled)
  }

  @Test(arguments: ["Espera", "espera aí", "Peraí", "pera", "Calma", "Um momento", "pausa", "Espera um pouco."]) func waitingWords(_ said: String) {
    #expect(Control(Heard(said)) == .pause)
  }

  @Test(arguments: ["Pode continuar", "continua", "Segue", "retoma", "Pode seguir.", "vai, continua"]) func goingOnWords(_ said: String) {
    #expect(Control(Heard(said)) == .resume)
  }

  @Test(arguments: ["Espera, não salva ainda", "continua no botão Salvar", "clica em Continuar", "espera carregar e clica em Salvar"]) func ordersAreNotControls(_ said: String) {
    #expect(Control(Heard(said)) == nil)
  }

  @Test(arguments: ["Para tudo", "pare tudo", "Cancela tudo", "para com isso"]) func everythingStops(_ said: String) {
    #expect(ReflexParser(installedApps: []).parse(said) == .stop)
  }
}
