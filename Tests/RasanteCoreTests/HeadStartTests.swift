import Foundation
import Testing
@testable import RasanteCore

/// O que é feito com a frase ainda no meio.
struct HeadStartTests {
  private let parser = ReflexParser(installedApps: ["Mail", "Notas"])
  private let form = Snapshot(appID: "loja", appName: "Loja", elements: [
    ScreenElement(ref: 1, role: "field", label: "Nome"), ScreenElement(ref: 2, role: "field", label: "Cidade", value: "Recife"),
    ScreenElement(ref: 3, role: "radio", label: "Retirar na loja", value: "unchecked"), ScreenElement(ref: 4, role: "button", label: "Continuar"),
    ScreenElement(ref: 5, role: "button", label: "Salvar"), ScreenElement(ref: 6, role: "button", label: "Salvar e fechar"),
    ScreenElement(ref: 7, role: "button", label: "Enviar"), ScreenElement(ref: 8, role: "checkbox", label: "Embrulhar", value: "checked"),
  ])

  private func engine(_ hands: FakeHands, _ brain: FakeBrain) -> Engine {
    Engine(parser: parser, hands: hands, brain: brain, companion: Refusal(), patience: .zero)
  }

  /// Se perguntasse algo no meio da fala, o teste veria.
  private struct Refusal: Companion {
    func confirm(_ question: String) async -> Bool { false }
  }

  // MARK: - Onde a frase muda de pedido

  /// A pessoa parou um instante e continuou: o plano daquela pausa não serve mais, mas o pedaço que está sendo feito, sim.
  @Test func droppingThePlanFromAPauseDoesNotStopWhatIsBeingDone() async throws {
    let hands = FakeHands([form]), brain = FakeBrain([[.step(.scroll(.down)), .step(.scroll(.up)), .done("")]], betweenLines: { try? await Task.sleep(for: .milliseconds(40)) })
    let engine = engine(hands, brain)
    let start = try #require(engine.headStart(on: "vai para a próxima etapa e clica no círculo azul"))
    var early = engine.anticipate("vai para a próxima etapa e clica no círculo azul", after: start, labels: ["Salvar"])
    #expect(early != nil)
    try await Task.sleep(for: .milliseconds(20))
    early = nil
    await start.finished()
    #expect(await hands.performed == [.scroll(.down), .scroll(.up)])
  }

  @Test func stoppingTheRequestAlsoStopsWhatWasStartedEarly() async throws {
    let gate = Gate(), hands = FakeHands([form]), brain = FakeBrain([[.step(.scroll(.down)), .step(.scroll(.down)), .done("")]], betweenLines: { await gate.pass() })
    let engine = engine(hands, brain), start = try #require(engine.headStart(on: "vai até o fim da página e clica"))
    let run = Task { await engine.run("vai até o fim da página e clica em continuar", after: start) }
    await waitUntil { await !hands.performed.isEmpty }
    run.cancel()
    await gate.open()
    #expect(await run.value == .cancelled)
    _ = await start.finished()
    #expect(await hands.performed == [.scroll(.down)])
  }

  @Test func aSecondStepReadsTheScreenAgain() async throws {
    let hands = FakeHands([form], renumbers: true), engine = engine(hands, FakeBrain([[.done("velho")]]))
    let said: Heard = "clica em salvar e clica em continuar", start = try #require(engine.headStart(on: "clica em salvar e clica"))
    let early = try #require(engine.anticipate(said, after: start, labels: ["Salvar"]))
    #expect(await engine.run(said, after: start, early: early) == .done(""))
    let pressed = await hands.performed.map { if case .press(let ref, _) = $0 { ref % 100 } else { 0 } }
    #expect(pressed == [5, 4])
  }

  /// Um dos dois já ouviu o pedido seguinte e o outro ainda não. O que este ouviu do primeiro também vale.
  @Test(arguments: [
    ("Coloca Ana Lima no nome. Escolhohe", "Coloca na Lima no nome escolhi retirar na loja", "Ana Lima", false),
    ("Coloca Ana no campo nome", "Coloca Ana no campo não me escolhe retirar", "Ana", true),
  ])
  func aClosedPieceKeepsWhatTheOtherOneHeard(sentence: String, dictation: String, name: String, replaces: Bool) throws {
    let parser = ReflexParser(installedApps: [])
    let piece = try #require(parser.firstClosedPiece(of: Heard(sentence: Reading(sentence, confidence: 0.5), dictation: Reading(dictation, confidence: 0.7))))
    #expect(parser.commands(in: piece) == [.fillField(name: "nome", text: name, replaces: replaces)])
  }

  @Test func aDifferentReadingIsNotForcedIntoThePiece() throws {
    let parser = ReflexParser(installedApps: [])
    let piece = try #require(parser.firstClosedPiece(of: Heard(sentence: Reading("Coloque a língua"), dictation: Reading("Coloca Ana no nome e clica em Salvar"))))
    #expect(piece.sentence.text == "" && piece.dictation.text == "Coloca Ana no nome")
  }

  /// Aconteceu no ensaio: o de ditado perdeu "a quantidade para três", fechou "Aumenta clica e salvar", e o pedido saiu pela metade.
  @Test(arguments: [
    ("Aumenta a quantidade para três Eclipse e salvar", "Aumenta clica e salvar e rola"),
    ("Aumenta a quantidade para três", "Aumenta clica e salvar e rola para baixo"),
    ("Aumenta a quantidade para três clica", "Aumenta clica e salvar e rola para baixo"),
  ])
  func aReadingThatLostWordsDoesNotStartTheOrder(sentence: String, dictation: String) {
    let parser = ReflexParser(installedApps: [])
    #expect(parser.firstClosedPiece(of: Heard(sentence: Reading(sentence, confidence: 0.5), dictation: Reading(dictation, confidence: 0.7))) == nil)
  }

  /// Uma palavra trocada não impede: o resto combina.
  @Test func aMisheardWordInTheOtherReadingDoesNotHoldTheOrder() throws {
    let parser = ReflexParser(installedApps: [])
    let piece = try #require(parser.firstClosedPiece(of: Heard(sentence: Reading("Escolher retirar na lousa Eclipse em"), dictation: Reading("Escolhe retirar na loja e clica"))))
    #expect(piece.dictation.text == "Escolhe retirar na loja")
  }

  @Test(arguments: [
    ("Preenche o nome com João Souza clica em continuar", ["Preenche o nome com João Souza", "clica em continuar"]),
    ("Coloca Ana no nome, escolhe retirar na loja e depois clica em Continuar.", ["Coloca Ana no nome", "escolhe retirar na loja", "clica em Continuar"]),
    ("desce e clica em Salvar", ["desce", "clica em Salvar"]),
    ("e clica em Salvar", ["clica em Salvar"]),
    ("Clica em salvar", ["Clica em salvar"]),
    // "e rola" soa igual a "enrola".
    ("Aumenta a quantidade para três Clica e salvar enrola para baixo.", ["Aumenta a quantidade para três", "Clica e salvar", "enrola para baixo"]),
    ("Aumenta a quantidade para três Explica e salvar enrola para baixo", ["Aumenta a quantidade para três", "Explica e salvar", "enrola para baixo"]),
    ("clica em Enrola", ["clica em Enrola"]),
    // Um verbo que também é nome só corta depois de "e", "depois" ou vírgula.
    ("Coloca Nike na marca", ["Coloca Nike na marca"]), ("clica em Nova Marca", ["clica em Nova Marca"]),
    ("clica em Nome e marca Embrulhar", ["clica em Nome", "marca Embrulhar"]),
    ("clica no botão abre conta", ["clica no botão abre conta"]), ("clica em abre conta", ["clica em abre conta"]),
    // O que se dita não é ordem.
    ("Escreve um email para a Ana e abre o coração", ["Escreve um email para a Ana e abre o coração"]),
    ("Digita clica em salvar e fecha", ["Digita clica em salvar e fecha"]),
    ("Coloca no recado que eu saio e fecha a porta", ["Coloca no recado que eu saio e fecha a porta"]),
    ("clica em Nome e escreve abre e fecha", ["clica em Nome", "escreve abre e fecha"]),
    ("coloca cola no nome", ["coloca cola no nome"]),
    // Como o reconhecedor escreveu de verdade no ensaio.
    ("Coloca Ana Lima no nome. Escolho retirar na loja e clica e continuar.", ["Coloca Ana Lima no nome", "Escolho retirar na loja", "clica e continuar"]),
    ("Coloca Ana Lima no nome escolhi retirar na loja", ["Coloca Ana Lima no nome", "escolhi retirar na loja"]),
    ("clica em salvar. Marca Embrulhar", ["clica em salvar", "Marca Embrulhar"]),
  ])
  func aSentenceIsCutWhereAnotherOrderBegins(text: String, pieces: [String]) {
    #expect(parser.pieces(in: text) == pieces)
  }

  // MARK: - Durante a fala

  @Test func doesTheFirstOrderWhileTheSecondIsBeingSaid() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.done("")]]), engine = engine(hands, brain)
    let start = engine.headStart(on: "rola para baixo e clica")
    await waitUntil { await !hands.performed.isEmpty }
    #expect(await hands.performed == [.scroll(.down)])
    #expect(await engine.run("Rola para baixo e clica em Continuar.", after: start) == .done(""))
    #expect(await hands.performed == [.scroll(.down), .press(4)])
    #expect(brain.requests.isEmpty)
  }

  @Test func keepsGoingAsMoreOrdersClose() async {
    let hands = FakeHands([form]), engine = engine(hands, FakeBrain([[.done("")]]))
    let first = engine.headStart(on: "rola para baixo e escolhe")
    let second = engine.headStart(on: "rola para baixo e escolhe retirar na loja e clica", continuing: first)
    await waitUntil { await hands.performed.count == 2 }
    #expect(await hands.performed == [.scroll(.down), .press(3)])
    let same = engine.headStart(on: "rola para baixo e escolhe retirar na loja e clica em", continuing: second)
    #expect(same === second)
    #expect(await engine.run("rola para baixo e escolhe retirar na loja e clica em continuar", after: same) == .done(""))
    #expect(await hands.performed == [.scroll(.down), .press(3), .press(4)])
  }

  @Test func theModelAlsoStartsBeforeTheSentenceEnds() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.step(.fill(ref: 1, text: "João Souza")), .step(.fill(ref: 2, text: "Natal")), .done("Preenchi.")]])
    let engine = engine(hands, brain)
    let start = engine.headStart(on: "Coloca João Souza no nome Natal na cidade clica")
    await waitUntil { await hands.performed.count == 2 }
    #expect(brain.requests.map(\.utterance) == ["Coloca João Souza no nome Natal na cidade"])
    #expect(await engine.run("Coloca João Souza no nome, Natal na cidade e clica em Continuar.", after: start) == .done(""))
    #expect(await hands.performed == [.fill(ref: 1, text: "João Souza"), .fill(ref: 2, text: "Natal"), .press(4)])
    #expect(brain.requests.count == 1)
  }

  /// Quem respirou no meio já tem o plano do primeiro pedaço pronto.
  @Test func aPlanAskedInThePauseServesTheOrderThatClosed() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.step(.clickRef(4)), .done("Segui.")]])
    let engine = engine(hands, brain)
    let early = engine.anticipate("vai para a próxima etapa")
    await waitUntil { brain.requests.count == 1 }
    #expect(await hands.performed.isEmpty)
    let start = engine.headStart(on: "vai para a próxima etapa e clica", early: early)
    await waitUntil { await !hands.performed.isEmpty }
    #expect(await engine.run("vai para a próxima etapa e clica em enviar", after: start) == .declined)
    #expect(await hands.performed == [.press(4)])
    #expect(brain.requests.count == 1)
  }

  /// Entre a pausa e o próximo verbo, os dois reconhecedores às vezes trocam de ordem ou um deles muda uma palavra.
  @Test func thePlanFromThePauseStillServesWhenOneReadingChanges() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.step(.fill(ref: 1, text: "Ana Lima")), .done("")], [.step(.fill(ref: 1, text: "Lima")), .done("")]])
    let engine = engine(hands, brain)
    let early = engine.anticipate(heard("Coloca Ana Lima no nome.", 0.9, "Coloca na Lima no nome", 0.6))
    let start = engine.headStart(on: heard("Coloca Ana Lima no nome. Escolho", 0.5, "Coloca a Lima no nome escolhi", 0.7), early: early)
    _ = await start?.finished()
    #expect(await hands.performed == [.fill(ref: 1, text: "Ana Lima")])
    #expect(brain.requests.count == 1)
  }

  /// "Três, clica" soa "três explica", e o pedido da quantidade fecha ali do mesmo jeito.
  @Test func aMisheardClickStillClosesTheOrderBeforeIt() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.step(.clickRef(4)), .step(.clickRef(4)), .done("")]]), engine = engine(hands, brain)
    let early = engine.anticipate("Aumenta a quantidade para três")
    let first = engine.headStart(on: heard("Aumenta a quantidade para três Explica", 0.5, "Aumenta clica", 0.7), early: early)
    let said = heard("Aumenta a quantidade para três Explica e salvar enrola para baixo", 0.5, "Aumenta clica e salvar e rola para baixo", 0.7)
    let start = engine.headStart(on: said, continuing: first)
    #expect(await engine.run(said, after: start) == .done(""))
    #expect(await hands.performed == [.press(4), .press(4), .press(5), .scroll(.down)])
    #expect(brain.requests.count == 1)
  }

  /// O plano pedido na pausa cita os itens pelos números daquela leitura da tela. Ler de novo antes de usá-lo o estragaria.
  @Test func anEarlyPlanIsNotSpoiledByReadingTheScreenAgain() async {
    let hands = FakeHands([form], renumbers: true), brain = FakeBrain([[.step(.clickRef(105)), .step(.clickRef(104)), .done("Pronto.")]])
    let engine = engine(hands, brain), said: Heard = "Clica em salvar e depois continuar"
    #expect(await engine.run(said, early: engine.anticipate(said, labels: form.elements.map(\.label))) == .done("Pronto."))
    // O primeiro usa o número do plano. Depois dele a página pode ter mudado, e o segundo é o mesmo item com o número de agora.
    #expect(await hands.performed == [.press(105), .press(204)])
  }

  @Test func norInTheMiddleOfTheSentence() async {
    let hands = FakeHands([form], renumbers: true), brain = FakeBrain([[.step(.clickRef(105)), .done("Pronto.")]])
    let engine = engine(hands, brain), early = engine.anticipate("clica no botão de gravar", labels: form.elements.map(\.label))
    _ = await engine.headStart(on: "clica no botão de gravar e clica", early: early)?.finished()
    #expect(await hands.performed == [.press(105)])
    #expect(brain.requests.count == 1)
  }

  /// "Salvar" pode ser o começo de "Salvar e fechar": aí só a frase inteira decide.
  @Test func aLabelThatMayGoOnIsNotClickedEarly() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.ask("Qual?")]])
    let start = engine(hands, brain).headStart(on: "clica em salvar e fecha")
    #expect(start != nil)
    _ = await start?.finished()
    #expect(await hands.performed.isEmpty)
    #expect(brain.requests.isEmpty)
  }

  @Test func whatNeedsConfirmationWaitsForTheWholeSentence() async {
    let hands = FakeHands([form]), engine = engine(hands, FakeBrain([[.done("")]]))
    let start = engine.headStart(on: "clica em enviar e rola para baixo e clica")
    _ = await start?.finished()
    #expect(await hands.performed.isEmpty)
    #expect(await engine.run("clica em enviar e rola para baixo e clica em continuar", after: start) == .declined)
    #expect(await hands.performed.isEmpty)
  }

  @Test(arguments: ["não rola para baixo e clica", "rola para baixo, não, sobe e clica"])
  func aNoHoldsEverythingUntilTheEnd(said: String) async {
    let hands = FakeHands([form])
    #expect(engine(hands, FakeBrain([[.done("")]])).headStart(on: Heard(said)) == nil)
  }

  @Test func aNoThatComesLaterKeepsWhatWasDoneAndGoesToTheModel() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.step(.scroll(.up)), .done("Subi.")]]), engine = engine(hands, brain)
    let start = engine.headStart(on: "rola para baixo e clica")
    #expect(engine.headStart(on: "rola para baixo e clica em salvar não sobe e clica", continuing: start) === start)
    #expect(await engine.run("rola para baixo e clica em salvar não sobe", after: start) == .done("Subi."))
    #expect(brain.requests.map(\.history) == [["rolar para baixo"]])
  }

  /// O reconhecedor mudou de ideia sobre o começo: o modelo recebe a frase inteira e o que já foi feito.
  @Test func whenTheBeginningWasMisheardTheModelSortsItOut() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.done("Pronto.")]]), engine = engine(hands, brain)
    let start = engine.headStart(on: "rola para baixo e clica")
    #expect(await engine.run("Digamos que eu queira o fim da página e clica em Continuar", after: start) == .done("Pronto."))
    #expect(brain.requests.map(\.history) == [["rolar para baixo"]])
    #expect(await hands.performed == [.scroll(.down)])
  }

  @Test func aSmallChangeInTheWordsIsStillTheSameOrder() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.step(.fill(ref: 1, text: "João Souza")), .done("Preenchi.")]])
    let engine = engine(hands, brain)
    let start = engine.headStart(on: "Preenchi um nome com João Souza clica")
    _ = await start?.finished()
    #expect(await hands.performed == [.fill(ref: 1, text: "João Souza")])
    #expect(await engine.run("Preenche o nome com João Souza. Clica em continuar.", after: start) == .done(""))
    #expect(await hands.performed == [.fill(ref: 1, text: "João Souza"), .press(4)])
    #expect(brain.requests.isEmpty)
  }

  /// "Ana" que no fim era "Eva" não conta como feito: quem conserta é o modelo.
  @Test func aNameThatChangedAtTheEndIsNotTheSameOrder() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.step(.fill(ref: 1, text: "Eva")), .done("Corrigi.")]]), engine = engine(hands, brain)
    let start = engine.headStart(on: "Coloca Ana no campo nome clica")
    #expect(await engine.run("Coloca Eva no campo nome clica em continuar", after: start) == .done("Corrigi. Falta salvar."))
    #expect(brain.requests.map(\.history) == [["preencher “Nome” com “Ana”"]])
  }

  @Test func cancellingStopsWhatWasStillToBeDone() async {
    let gate = Gate(), hands = FakeHands([form])
    let brain = FakeBrain([[.step(.scroll(.down)), .step(.scroll(.down)), .done("")]], betweenLines: { await gate.pass() })
    let start = engine(hands, brain).headStart(on: "vai até o fim da página e clica")
    await waitUntil { await !hands.performed.isEmpty }
    start?.cancel()
    await gate.open()
    _ = await start?.finished()
    #expect(await hands.performed == [.scroll(.down)])
  }

  // MARK: - O que se dita

  @Test func typesAtEachPauseAndOnlyWhatIsNew() async {
    let hands = FakeHands([form]), engine = engine(hands, FakeBrain([[.done("")]]))
    #expect(engine.headStart(on: "digita bom dia") == nil)
    let first = engine.headStart(on: "Digita bom dia.", hasPaused: true)
    let second = engine.headStart(on: "Digita bom dia, tudo bem", continuing: first, hasPaused: true)
    #expect(await engine.run("Digita bom dia, tudo bem com você?", after: second) == .done(""))
    #expect(await hands.performed == [.type("bom dia"), .type(", tudo bem"), .type(" com você?")])
  }

  /// O ponto que só aparece no fim ninguém ditou.
  @Test func aLonePointIsNotTypedAfterwards() async {
    let hands = FakeHands([form]), engine = engine(hands, FakeBrain([[.done("")]]))
    let start = engine.headStart(on: "Digita bom dia", hasPaused: true)
    #expect(await engine.run("Digita bom dia.", after: start) == .done(""))
    #expect(await hands.performed == [.type("bom dia")])
  }

  @Test func whatWasTypedAndThenHeardDifferentlyGoesToTheModel() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.done("Troquei.")]]), engine = engine(hands, brain)
    let start = engine.headStart(on: "digita bom dia", hasPaused: true)
    #expect(await engine.run("digita boa tarde a todos", after: start) == .done("Troquei."))
    #expect(brain.requests.map(\.history) == [["digitar “bom dia”"]])
  }

  // MARK: - Direto, sem o modelo

  @Test(arguments: [
    ("Coloca Ana Lima no campo nome", HandAction.fill(ref: 1, text: "Ana Lima")), ("bota ana lima no nome.", .fill(ref: 1, text: "Ana Lima")),
    ("Preenche o nome com João Souza", .fill(ref: 1, text: "João Souza")), ("Preenche a cidade com o Natal.", .fill(ref: 2, text: "Natal")), ("Troca a cidade para Salvador.", .fill(ref: 2, text: "Salvador")),
    ("Coloca Natal no campo cidade", .fill(ref: 2, text: "Natal")),
    ("Escolhe retirar na loja", .press(3)), ("Escolhi retirar na loja.", .press(3)), ("Aperta em continuar", .press(4)),
  ])
  func commonOrdersNeedNoModel(said: String, action: HandAction) async {
    let hands = FakeHands([form]), brain = FakeBrain([[.done("")]])
    #expect(await engine(hands, brain).run(Heard(said)) == .done(""))
    #expect(await hands.performed == [action])
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: [
    // O campo já tem texto, e não ficou claro se é para trocar.
    "coloca Natal na cidade",
    "coloca Ana no apelido", "coloca três no nome", "coloca ana arroba loja ponto com no nome",
    "coloca no nome que eu quiser", "escolhe Embrulhar", "escolhe a segunda",
  ])
  func anythingLessClearGoesToTheModel(said: String) async {
    let hands = FakeHands([form]), brain = FakeBrain([[.done("Ok.")]])
    #expect(await engine(hands, brain).run(Heard(said)) == .done("Ok."))
    #expect(await hands.performed.isEmpty)
  }

  @Test func theClearFieldIsFilledAndTheOtherGoesToTheModel() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.done("Ok.")]])
    #expect(await engine(hands, brain).run("coloca Ana no nome e Natal na cidade") == .done("Ok."))
    #expect(await hands.performed == [.fill(ref: 1, text: "Ana")])
    #expect(brain.requests.first?.history == ["preencher “Nome” com “Ana”"])
  }

  @Test(arguments: ["preenche o nome com Ana a cidade com Natal", "Preenche o nome com Ana, a cidade com Natal.", "troca o nome para Ana a cidade para Natal"])
  func fieldsAreToldApartWithOrWithoutTheComma(said: String) async {
    let hands = FakeHands([form]), brain = FakeBrain([[.done("")]])
    #expect(await engine(hands, brain).run(Heard(said)) == .done(""))
    #expect(await hands.performed == [.fill(ref: 1, text: "Ana"), .fill(ref: 2, text: "Natal")])
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: [
    (["Coloca Ana no nome Natal na cidade"], "Coloca Ana no nome, Natal na cidade e clica em Continuar", "clica em Continuar"),
    (["Coloca Ana no nome"], "Coloca Ana no nome, Natal na cidade e clica em Continuar", "Coloca Natal na cidade, clica em Continuar"),
    (["Coloca Ana no nome", "Coloca Natal na cidade"], "Coloca Ana no nome, Natal na cidade e clica em Continuar", "clica em Continuar"),
    (["Coloca Eva no nome"], "Coloca Ana no nome, Natal na cidade e clica em Continuar", nil),
  ])
  func whatIsDoneIsTheSameWithOrWithoutTheComma(done: [String], said: String, rest: String?) {
    #expect(parser.rest(of: Heard(said), after: done.map { Heard($0) })?.sentence.text == rest)
  }

  @Test func onlyOneReadingWithTheCommaIsEnough() {
    let said = heard("Coloca Ana no nome, Natal na cidade e clica", 0.8, "coloca Ana no nome Natal na cidade e clica", 0.8)
    #expect(parser.firstClosedPiece(of: said)?.readings.map(\.text) == ["Coloca Ana no nome"])
  }

  /// Com o valor ouvido de dois jeitos, o modelo escolhe. Com o mesmo valor, tanto faz como ouviram o resto.
  @Test func aNameHeardInTwoWaysGoesToTheModel() {
    #expect(parser.commands(in: heard("Coloca Pedro no campo nome", 0.75, "Coloca preso no campo nome.", 0.65)).isEmpty)
    #expect(parser.commands(in: heard("Coloca Pedro no campo nome", 0.9, "Coloca Pedro no canto nome.", 0.65)) == [.fillField(name: "nome", text: "Pedro", replaces: true)])
    #expect(parser.commands(in: heard("Coloca a Maria no campo não me", 0.9, "Coloca a Maria no campo nome.", 0.6)) == [.fillField(name: "nome", text: "Maria", replaces: true)])
    // O "a" de "coloca" engole o de "Ana".
    #expect(parser.commands(in: heard("Coloca Ana Lima no nome.", 0.6, "Coloca na Lima no nome", 0.7)) == [.fillField(name: "nome", text: "Ana Lima", replaces: false)])
    #expect(parser.commands(in: heard("Coloca Bia Lima no nome.", 0.6, "Coloca Ana Lima no nome", 0.7)).isEmpty)
    #expect(parser.commands(in: heard("Coloca Pedro no campo nome", 0.6, "", 0)).isEmpty)
  }

  @Test func severalCommonOrdersInOneSentenceNeedNoModelEither() async {
    let hands = FakeHands([form]), brain = FakeBrain([[.done("")]])
    #expect(await engine(hands, brain).run("Coloca Ana Lima no nome escolhe retirar na loja clica em Continuar") == .done(""))
    #expect(await hands.performed == [.fill(ref: 1, text: "Ana Lima"), .press(3), .press(4)])
    #expect(brain.requests.isEmpty)
  }

  /// Um botão que não está na tela vai para o modelo, então o pedido já sai na pausa.
  @Test func whatIsNotOnTheScreenIsAlsoAskedEarly() {
    let engine = engine(FakeHands([form]), FakeBrain([[.done("")]]))
    #expect(engine.anticipate("clica no círculo azul", labels: ["Salvar"]) != nil)
    #expect(engine.anticipate("clica em salvar", labels: ["Salvar"]) == nil)
    #expect(engine.anticipate("coloca Ana no apelido", labels: ["Nome"]) != nil)
    #expect(engine.anticipate("coloca Ana no nome", labels: ["Nome"]) == nil)
  }
}
