import CoreGraphics
import Foundation
import Testing
@testable import RasanteCore

private func photo(_ mark: Int16 = 0, count: Int = 0, frame: CGRect = CGRect(x: 0, y: 0, width: 2560, height: 1440)) -> ScreenPhoto {
  ScreenPhoto(jpeg: Data([1, 2, 3]), width: 1456, height: 819, frame: frame, grays: (0..<100).map { $0 < count ? mark : 0 })
}

/// Mãos que enxergam. Cada olhada mostra a próxima foto; a última se repete.
private actor SeeingHands: Hands {
  private let screen: Snapshot
  private var views: [[ScreenPhoto]]
  private let problem: SightRefused?
  private let under: String
  private(set) var performed: [HandAction] = []
  private(set) var looks = 0
  private var isOpen: Bool
  /// Quantos dos primeiros passos não mudam nada na tela.
  private var unseen: Int

  init(_ screen: Snapshot, views: [[ScreenPhoto]], problem: SightRefused? = nil, under: String = "", isOpen: Bool = true, unseen: Int = 0) {
    (self.screen, self.views, self.problem, self.under, self.isOpen, self.unseen) = (screen, views, problem, under, isOpen, unseen)
  }

  func frontmostAppID() -> String { screen.appID }
  func snapshot() -> Snapshot { screen }
  func perform(_ action: HandAction) throws {
    performed.append(action)
    guard unseen > 0 else { return }
    unseen -= 1
    throw UnconfirmedEffect()
  }
  func canSee() -> Bool { isOpen }
  func inspect(_ spot: Spot) -> (Spot, ScreenPhoto?) { (spot, closeUp) }
  func look(at area: CGRect) throws -> ScreenPhoto { try closeUp ?? { throw SightRefused.failed }() }
  /// O pedaço da tela em volta do clique, quando as mãos o conferem de perto.
  private var closeUp: ScreenPhoto?
  func seeUpClose(_ photo: ScreenPhoto) { closeUp = photo }
  func allowSight() { isOpen = true }
  func name(at point: CGPoint) -> String { under }
  func look() throws -> [ScreenPhoto] {
    if let problem { throw problem }
    looks += 1
    return views.count > 1 ? views.removeFirst() : views[0]
  }
}

private actor Notes: Companion {
  let accepts: Bool
  private(set) var questions: [String] = []
  private(set) var signs = 0
  init(accepts: Bool = true) { self.accepts = accepts }
  func confirm(_ question: String) -> Bool { questions.append(question); return accepts }
  func saw() { signs += 1 }
}

struct SightTests {
  private let shop = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "button", label: "Salvar")])
  private let circle = Spot(name: "círculo azul", area: CGRect(x: 100, y: 200, width: 0, height: 0))

  private func engine(_ hands: any Hands, _ brain: FakeBrain, _ notes: Notes = Notes()) -> Engine {
    Engine(parser: ReflexParser(installedApps: ["Notas"]), hands: hands, brain: brain, companion: notes, patience: .zero)
  }

  // MARK: - Quando nada parece mudar

  @Test func anUnseenDirectClickIsCheckedInThePhoto() async {
    let hands = SeeingHands(shop, views: [[photo()]], unseen: 1), brain = FakeBrain([[.done("Já estava salvo.")]])
    #expect(await engine(hands, brain).run("clica em Salvar") == .done("Já estava salvo."))
    #expect(await hands.performed == [.press(1)])
    #expect(brain.requests.count == 1)
    #expect(brain.requests.first?.photos.isEmpty == false)
    #expect(brain.requests.first?.history.last?.contains("nada mudou na tela") == true)
  }

  @Test func anUnseenPlannedStepIsCheckedInThePhoto() async {
    let hands = SeeingHands(shop, views: [[photo()]], unseen: 1)
    let brain = FakeBrain([[.step(.clickRef(1))], [.done("Pronto.")]])
    #expect(await engine(hands, brain).run("guarda isso para mim") == .done("Pronto."))
    #expect(await hands.performed == [.press(1)])
    #expect(brain.requests.last?.photos.isEmpty == false)
  }

  @Test func anUnseenStepIsNeverRepeatedBlindly() async {
    let hands = SeeingHands(shop, views: [[photo()]], unseen: 1)
    let outcome = await engine(hands, FakeBrain([[.step(.clickRef(1))]])).run("clica em Salvar")
    #expect(outcome == .asked("Tentei clicar em “Salvar”, mas não vi nada mudar na tela. Era isso mesmo?"))
    #expect(await hands.performed == [.press(1)])
  }

  @Test func anUnseenStepDoneWhileYouSpeakIsCheckedInThePhoto() async throws {
    let hands = SeeingHands(shop, views: [[photo()]], unseen: 1), brain = FakeBrain([[.done("Pronto.")]])
    let engine = engine(hands, brain)
    let start = try #require(engine.headStart(on: "clica em Salvar e rola para baixo"))
    #expect(await engine.run("clica em Salvar e rola para baixo", after: start) == .done("Pronto."))
    #expect(await hands.performed == [.press(1)])
    #expect(brain.requests.first?.photos.isEmpty == false)
  }

  @Test func aPhotoClickThatChangesNothingUpCloseIsLookedAtAgain() async {
    let hands = SeeingHands(shop, views: [[photo()]]), brain = FakeBrain([[.step(.clickAt(circle))], [.done("Não vi mudança.")]])
    await hands.seeUpClose(photo())
    #expect(await engine(hands, brain).run("clica no círculo azul") == .done("Não vi mudança."))
    #expect(await hands.performed.count == 1)
  }

  private static let seen = PlanLine.sight("A barra mais baixa é março.")

  @Test(arguments: [
    ([seen, .sight("Vou à ficha."), .step(.clickRef(1)), .look], ["na imagem desta tela, vi: “A barra mais baixa é março. Vou à ficha.”", "clicar em “Salvar”"]),
    ([seen, .note("pior mês: março"), .step(.clickRef(1)), .look], ["anotado: pior mês: março", "clicar em “Salvar”"]),
    ([.step(.clickRef(1)), seen, .look], ["clicar em “Salvar”"]),
  ])
  func whatWasSeenInAPictureGoesAlong(_ lines: [PlanLine], _ history: [String]) async {
    let brain = FakeBrain([lines, [.done("Março.")]])
    _ = await engine(SeeingHands(shop, views: [[photo()]]), brain).run("qual foi o pior mês do gráfico")
    #expect(brain.requests.count > 1)
    #expect(brain.requests.last?.history.filter { !$0.contains("não mudou") } == history)
  }

  @Test func aPictureThatChangesIsNotGoingInCircles() async {
    let slides = (0..<8).map { [photo(Int16($0 * 30), count: 50)] }
    let brain = FakeBrain([[.see]] + (0..<7).map { _ in [.step(.key("right")), .see] } + [[.done("Achei o gráfico.")]])
    #expect(await engine(SeeingHands(shop, views: slides), brain).run("avança até aparecer o gráfico azul") == .done("Achei o gráfico."))
    #expect(brain.requests.count == 9)
    #expect(brain.requests.allSatisfy { $0.failures == 0 && !$0.history.contains { $0.contains("não mudou") } })
    #expect(brain.requests.dropFirst().allSatisfy { !$0.photos.isEmpty })
  }

  @Test func aPictureThatStaysTheSameIsStill() async {
    let brain = FakeBrain([[.see], [.step(.key("right")), .see], [.done("Não avançou.")]])
    #expect(await engine(SeeingHands(shop, views: [[photo()]]), brain).run("avança até aparecer o gráfico azul") == .done("Não avançou."))
    #expect(brain.requests.last?.history.contains { $0.contains("não mudou") } == true)
  }

  // MARK: - A foto

  @Test(arguments: [
    (CGSize(width: 2560, height: 1440), 1456, 819), (CGSize(width: 1440, height: 900), 1440, 900),
    (CGSize(width: 5120, height: 1440), 2576, 725), (CGSize(width: 1080, height: 1920), 819, 1456),
  ])
  func thePhotoFitsTheModelWithoutBeingShrunkThere(screen: CGSize, width: Int, height: Int) {
    let size = ScreenPhoto.size(for: screen)
    #expect((size.width, size.height) == (width, height))
  }

  @Test func aHugeSquareScreenStillFits() {
    let size = ScreenPhoto.size(for: CGSize(width: 6000, height: 6000))
    #expect(((size.width + 27) / 28) * ((size.height + 27) / 28) <= 4784)
    #expect(size.width > 1800)
  }

  @Test func aPlaceInThePhotoBecomesAPlaceOnTheRightScreen() {
    let second = photo(frame: CGRect(x: 2560, y: -200, width: 1280, height: 720))
    #expect(second.place(728, 409.5) == CGPoint(x: 3200, y: 160))
    // Um pouco fora da borda é a borda, sem passar para a tela ao lado. Longe dela, o modelo se perdeu.
    #expect(second.place(1460, 0) == CGPoint(x: 3839, y: -200))
    #expect(second.place(1800, 0) == nil)
  }

  @Test func aBlinkingCaretIsNotAChange() {
    #expect(!photo().hasChanged(since: photo(255, count: 3)))
    #expect(!photo().hasChanged(since: photo(8, count: 90)))
    #expect(photo().hasChanged(since: photo(255, count: 6)))
    // O que o próprio app desenhou não conta.
    #expect(!photo().hasChanged(since: photo(ScreenPhoto.own, count: 50)))
  }

  // MARK: - Quando olhar

  @Test(arguments: [
    ("clica no círculo azul", true), ("abre aquele ícone verde", true), ("o que diz esse gráfico", true), ("onde fica a engrenagem", true),
    ("arrasta o relatório para a pasta Vendas", true), ("arraste a bolinha verde até a azul", true),
    // É assim que "quantos círculos" chega muitas vezes do ouvido.
    ("quando os círculos aparecem na tela", true), ("quando a foto chegar eu te conto", false),
    ("clica em Salvar", false), ("preenche o nome com Rosa", false), ("escreve que a blusa é azul", false),
    ("comprei uma blusa azul ontem com a Ana", false), ("rola para baixo", false),
  ])
  func onlyWhatHasToBeSeenAsksForAPhoto(said: String, expected: Bool) {
    #expect(ReflexParser(installedApps: []).needsEyes(Heard(said)) == expected)
  }

  // MARK: - O que o modelo responde

  @Test func readsPlacesInThePhoto() throws {
    let list = [ScreenElement(ref: 12, role: "text", label: "foto.png")]
    var parser = PlanParser(elements: list, photos: [photo(), photo(frame: CGRect(x: 2560, y: 0, width: 2560, height: 1440))])
    let lines = try parser.feed("""
      {"do":"see"}
      {"do":"click","name":"círculo azul","at":[728,409.5]}
      {"do":"click","name":"pasta verde","at":[728,409.5],"screen":2,"double":true}
      {"do":"show","name":"gráfico","at":[0,0,728,409.5]}
      {"do":"click","name":"pasta verde","at":[728,409.5],"right":true}
      {"do":"click","name":"foto.png","ref":12,"double":true}
      {"do":"click","name":"foto.png","ref":12,"right":true}
      {"do":"drag","name":"foto","at":[728,409.5],"to":[0,0],"onto":"pasta verde"}

      """)
    #expect(lines == [
      .see, .step(.clickAt(Spot(name: "círculo azul", area: CGRect(x: 1280, y: 720, width: 0, height: 0)))),
      .step(.clickAt(Spot(name: "pasta verde", area: CGRect(x: 3840, y: 720, width: 0, height: 0), click: .double))),
      .step(.pointAt(Spot(name: "gráfico", area: CGRect(x: 0, y: 0, width: 1280, height: 720)))),
      .step(.clickAt(Spot(name: "pasta verde", area: CGRect(x: 1280, y: 720, width: 0, height: 0), click: .right))),
      .step(.clickRef(12, .double)), .step(.clickRef(12, .right)),
      .step(.drag(Spot(name: "foto", area: CGRect(x: 1280, y: 720, width: 0, height: 0)), to: Spot(name: "pasta verde", area: .zero))),
    ])
  }

  @Test(arguments: [#"{"do":"drag","name":"x","at":[10,10]}"#, #"{"do":"drag","name":"x","at":[10,10],"to":[9000,10]}"#, #"{"do":"click","name":"x","at":[9000,10]}"#, #"{"do":"click","name":"x","at":[10]}"#, #"{"do":"click","name":"x","at":[10,10],"screen":3}"#])
  func aPlaceOutsideThePhotosIsNotAPlan(line: String) {
    var parser = PlanParser(photos: [photo()])
    #expect(throws: InvalidPlanLine.self) { try parser.feed(line + "\n") }
  }

  // MARK: - O pedido ao modelo

  private func body(photos: [ScreenPhoto]) throws -> (system: String, content: [[String: Any]]) {
    let request = BrainRequest(utterance: "clica no azul", snapshot: shop, history: [], photos: photos)
    let data = try #require(try ClaudeBrain.urlRequest(for: request, credential: .apiKey("chave")).httpBody)
    let body = try #require(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    let system = try #require((body["system"] as? [[String: Any]])?.first?["text"] as? String)
    let message = try #require((body["messages"] as? [[String: Any]])?.first)
    return (system, try #require(message["content"] as? [[String: Any]]))
  }

  @Test func photosGoBeforeTheTextAndOnlyWhenThereAreAny() throws {
    let blind = try body(photos: [])
    #expect(blind.content.allSatisfy { $0["type"] as? String == "text" })
    #expect(!blind.content.contains { ($0["text"] as? String)?.contains("pictures above") == true })
    let seeing = try body(photos: [photo(), photo()])
    // As mesmas instruções nos dois casos: elas ficam guardadas do lado do modelo, e assim a resposta começa antes.
    #expect(seeing.system == blind.system && seeing.system.contains(#""see""#))
    // No ensaio, ele pedia a foto que já tinha recebido.
    #expect((seeing.content.last?["text"] as? String)?.contains("pictures above") == true)
    #expect(seeing.content.map { $0["type"] as? String } == ["text", "image", "text", "image", "text", "text"])
    #expect(seeing.content[0]["text"] as? String == "Screen 1, 1456x819 pixels:")
    let source = try #require(seeing.content[1]["source"] as? [String: Any])
    #expect(source["media_type"] as? String == "image/jpeg")
    #expect(source["data"] as? String == Data([1, 2, 3]).base64EncodedString())
    #expect((seeing.content[1]["transformations"] as? [String: String]) == ["oversized_image": "error"])
  }

  // MARK: - O motor

  @Test func aVisualRequestGoesWithThePhotoAtOnce() async {
    let hands = SeeingHands(shop, views: [[photo()], [photo(255, count: 50)]]), notes = Notes()
    let brain = FakeBrain([[.step(.clickAt(circle)), .done("Cliquei.")]])
    #expect(await engine(hands, brain, notes).run("clica no círculo azul") == .done("Cliquei."))
    #expect(brain.requests.map(\.photos.count) == [1])
    #expect(await hands.performed == [.clickAt(CGPoint(x: 100, y: 200), .single)])
    #expect(await notes.signs == 1)
  }

  @Test func anOrdinaryRequestTakesNoPhoto() async {
    let hands = SeeingHands(shop, views: [[photo()]]), notes = Notes()
    let brain = FakeBrain([[.step(.clickRef(1)), .done("Salvo.")]])
    _ = await engine(hands, brain, notes).run("grava o rascunho")
    #expect(await hands.looks == 0)
    #expect(await notes.signs == 0)
  }

  @Test func theModelCanAskToSee() async {
    let hands = SeeingHands(shop, views: [[photo()]])
    let brain = FakeBrain([[.see], [.done("É o boné.")]])
    #expect(await engine(hands, brain).run("qual desses é mais em conta") == .done("É o boné."))
    #expect(brain.requests.map(\.photos.count) == [0, 1])
    #expect(brain.requests.map(\.failures) == [0, 0])
    #expect(brain.requests[1].history.isEmpty)
  }

  /// Na medição, um pedido de texto tirou 16 fotos à toa: depois da primeira, todas as telas iam com foto.
  @Test func onePhotoDoesNotBringOthers() async {
    let hands = SeeingHands(shop, views: [[photo()], [photo(255, count: 50)]])
    let reading = FakeBrain([[.see], [.step(.key("space")), .look], [.done("Pronto.")]])
    _ = await engine(hands, reading).run("vê quem deve mais")
    #expect(reading.requests.map(\.photos.count) == [0, 1, 0])
    // Clicando pela foto, a tela seguinte também precisa ser vista.
    let clicking = FakeBrain([[.see], [.step(.clickAt(circle)), .look], [.done("Pronto.")]])
    _ = await engine(SeeingHands(shop, views: [[photo()], [photo(255, count: 50)]]), clicking).run("vê quem deve mais")
    #expect(clicking.requests.map(\.photos.count) == [0, 1, 1])
  }

  /// Pedir a foto que já veio não pode custar o modelo caro nem parecer uma falha da tela.
  @Test func askingForThePhotoItAlreadyHasIsToldApart() async {
    let brain = FakeBrain([[.see], [.done("Ok.")]])
    _ = await engine(SeeingHands(shop, views: [[photo()]]), brain).run("clica no círculo azul")
    #expect(brain.requests.map(\.photos.count) == [1, 1])
    #expect(brain.requests.last?.history.last?.contains("já estão aqui") == true)
  }

  /// No ensaio, ele clicava de novo no que já tinha dado certo: ninguém contava que a tela mudou.
  @Test func aClickThatWorkedIsToldToTheModel() async {
    let hands = SeeingHands(shop, views: [[photo()], [photo(255, count: 50)]])
    let brain = FakeBrain([[.step(.clickAt(circle))], [.done("Cliquei.")]])
    #expect(await engine(hands, brain).run("clica no círculo azul") == .done("Cliquei."))
    #expect(brain.requests.last?.history.last?.contains("deu certo, a tela mudou") == true)
    #expect(brain.requests.map(\.failures) == [0, 0])
  }

  @Test func aClickThatChangesNothingIsNotCalledDone() async {
    let hands = SeeingHands(shop, views: [[photo()], [photo()], [photo()], [photo(255, count: 50)]])
    let other = Spot(name: "círculo azul", area: CGRect(x: 300, y: 200, width: 0, height: 0))
    let brain = FakeBrain([[.step(.clickAt(circle)), .done("Cliquei.")], [.step(.clickAt(other)), .done("Agora sim.")]])
    #expect(await engine(hands, brain).run("clica no círculo azul") == .done("Agora sim."))
    #expect(brain.requests.map(\.failures) == [0, 1])
    #expect(brain.requests[1].history.last?.contains("nada mudou na tela") == true)
  }

  @Test func afterTwoClicksWithoutEffectItSaysSo() async {
    let hands = SeeingHands(shop, views: [[photo()]])
    let brain = FakeBrain([[.step(.clickAt(circle)), .done("Cliquei.")]])
    let outcome = await engine(hands, brain).run("clica no círculo azul")
    #expect(outcome == .asked("Tentei clicar em “círculo azul”, mas não vi nada mudar na tela. Era isso mesmo?"))
    #expect(await hands.performed.count == 2)
  }

  @Test func aDangerousPlaceWaitsForAYes() async {
    let plane = Spot(name: "avião de papel", area: CGRect(x: 100, y: 200, width: 0, height: 0))
    let named = Spot(name: "avião de papel, enviar", area: plane.area)
    // O perigo pode estar no nome que o modelo dá ou no botão que está mesmo embaixo do ponto.
    for (spot, under) in [(plane, "Enviar"), (named, ""), (Spot(name: "", area: plane.area), "")] {
      let hands = SeeingHands(shop, views: [[photo()]], under: under), notes = Notes(accepts: false)
      #expect(await engine(hands, FakeBrain([[.step(.clickAt(spot)), .done("")]]), notes).run("clica no ícone azul") == .declined)
      #expect(await hands.performed.isEmpty)
      #expect(await notes.questions.count == 1)
    }
  }

  @Test func showsAPlaceWithoutTouchingIt() async {
    let hands = SeeingHands(shop, views: [[photo()]])
    let chart = Spot(name: "gráfico", area: CGRect(x: 10, y: 20, width: 300, height: 200))
    #expect(await engine(hands, FakeBrain([[.step(.pointAt(chart)), .done("Aqui.")]])).run("onde está o gráfico azul") == .done("Aqui."))
    #expect(await hands.performed == [.mark(chart.area)])
  }

  /// Um ponto sozinho não se vê.
  @Test func aPlaceWithoutSizeIsShownWithSomeRoom() async {
    let hands = SeeingHands(shop, views: [[photo()]])
    _ = await engine(hands, FakeBrain([[.step(.pointAt(circle)), .done("Aqui.")]])).run("onde fica o círculo azul")
    #expect(await hands.performed == [.mark(CGRect(x: 76, y: 176, width: 48, height: 48))])
  }

  @Test func dragsFromOnePlaceToAnother() async {
    let folder = Spot(name: "pasta Viagem", area: CGRect(x: 500, y: 300, width: 0, height: 0)), beach = Spot(name: "foto da praia", area: circle.area)
    let hands = SeeingHands(shop, views: [[photo()], [photo(255, count: 50)]])
    #expect(await engine(hands, FakeBrain([[.step(.drag(beach, to: folder)), .done("Pronto.")]])).run("arrasta a foto para a pasta verde") == .done("Pronto."))
    #expect(await hands.performed == [.drag(from: CGPoint(x: 100, y: 200), to: CGPoint(x: 500, y: 300))])
    // Soltar no Lixo é apagar, diga o modelo o nome ou não, e em qualquer das duas línguas do Mac.
    for (name, under) in [("Lixo", ""), ("cesto", "Lixo"), ("cesto", "Trash"), ("Bin", ""), ("", "")] {
      let hands = SeeingHands(shop, views: [[photo()]], under: under), notes = Notes(accepts: false)
      #expect(await engine(hands, FakeBrain([[.step(.drag(beach, to: Spot(name: name, area: folder.area))), .done("")]]), notes).run("joga a foto azul fora") == .declined)
      #expect(await hands.performed.isEmpty)
      #expect(await notes.questions.count == 1)
    }
  }

  @Test func theOtherMouseButtonsReachTheHands() async {
    let hands = SeeingHands(shop, views: [[photo()]])
    _ = await engine(hands, FakeBrain([[.step(.clickRef(1, .right)), .done("")]])).run("abre o menu do botão salvar")
    #expect(await hands.performed == [.press(1, .right)])
  }

  @Test func saysWhyItCannotLook() async {
    let hands = SeeingHands(shop, views: [[photo()]], problem: .passwords)
    #expect(await engine(hands, FakeBrain([[.see]])).run("qual desses é mais em conta") == .failed(SightRefused.passwords.localizedDescription))
    // Sem a foto, o que está escrito ainda pode bastar.
    #expect(await engine(hands, FakeBrain([[.step(.clickRef(1)), .done("Ok.")]])).run("clica naquele botão azul") == .done("Ok."))
  }

  /// Desligada, a visão não tira foto nenhuma. Um "sim" liga, e o mesmo pedido continua.
  @Test func asksForLeaveBeforeTheFirstPhoto() async {
    let refused = SeeingHands(shop, views: [[photo()]], isOpen: false), no = Notes(accepts: false)
    #expect(await engine(refused, FakeBrain([[.see]]), no).run("clica no círculo azul") == .declined)
    #expect(await refused.looks == 0)
    #expect(await no.questions.first?.contains("ver a tela") == true)
    #expect(await no.signs == 0)

    let allowed = SeeingHands(shop, views: [[photo()]], isOpen: false), yes = Notes()
    let brain = FakeBrain([[.see], [.done("É o boné.")]])
    #expect(await engine(allowed, brain, yes).run("qual desses é mais em conta") == .done("É o boné."))
    #expect(brain.requests.map(\.photos.count) == [0, 1])
    #expect(await yes.questions.count == 1)
  }
}
