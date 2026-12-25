import CoreGraphics
import Foundation
import Testing
@testable import RasanteCore

func view(_ mark: Int16 = 0, count: Int = 0, isCloseUp: Bool = false, frame: CGRect = CGRect(x: 0, y: 0, width: 2912, height: 1638)) -> ScreenPhoto {
  ScreenPhoto(jpeg: Data([1, 2, 3]), width: 1456, height: 819, frame: frame, grays: (0..<100).map { $0 < count ? mark : 0 }, isCloseUp: isCloseUp)
}

/// Mãos que enxergam e desenham. Cada leitura e cada foto mostram a próxima; a última se repete.
actor DrawingHands: Hands {
  private var screens: [Snapshot]
  private var views: [[ScreenPhoto]]
  private var isOpen: Bool
  private let mouse: Pointer?
  private let drawn: [Sketch]
  private(set) var performed: [HandAction] = []
  private(set) var looks = 0
  private(set) var closeUps: [CGRect] = []

  init(_ screens: [Snapshot], views: [[ScreenPhoto]] = [], isOpen: Bool = true, mouse: Pointer? = nil, drawn: [Sketch] = []) {
    (self.screens, self.views, self.isOpen, self.mouse, self.drawn) = (screens, views, isOpen, mouse, drawn)
  }

  func frontmostAppID() -> String { screens[0].appID }
  func snapshot() -> Snapshot { screens.count > 1 ? screens.removeFirst() : screens[0] }
  func perform(_ action: HandAction) throws {
    if action == .clear, drawn.isEmpty { throw StaleElement() }
    performed.append(action)
  }
  func canSee() -> Bool { isOpen && !views.isEmpty }
  func allowSight() { isOpen = true }
  func pointer() -> Pointer? { mouse }
  func drawings() -> [Sketch] { drawn }
  func look() throws -> [ScreenPhoto] {
    guard !views.isEmpty else { throw SightRefused.failed }
    looks += 1
    return views.count > 1 ? views.removeFirst() : views[0]
  }
  private(set) var around: [CGPoint] = []
  func look(around mouse: CGPoint) async -> ScreenPhoto {
    around.append(mouse)
    return ScreenPhoto(jpeg: Data([9]), width: 640, height: 440, frame: CGRect(x: 0, y: 0, width: 320, height: 220), grays: [], isCloseUp: true, showsMouse: true)
  }
  func look(at area: CGRect) -> ScreenPhoto {
    closeUps.append(area)
    return view(isCloseUp: true, frame: area)
  }
}

private actor Partner: Companion {
  let accepts: Bool
  private(set) var questions: [String] = [], signs = 0, turns = 0, stops = 0
  init(accepts: Bool = true) { self.accepts = accepts }
  func confirm(_ question: String) -> Bool { questions.append(question); return accepts }
  func saw() { signs += 1 }
  func yourTurn() { turns += 1 }
  func stopWatching() { stops += 1 }
}

struct MarksTests {
  private let shop = Snapshot(appID: "local.loja", appName: "Loja", elements: [
    ScreenElement(ref: 1, role: "button", label: "Salvar"), ScreenElement(ref: 2, role: "button", label: "Continuar"),
  ])
  private let next = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 5, role: "button", label: "Pagar")])

  private func engine(_ hands: any Hands, _ brain: FakeBrain, _ partner: Partner = Partner()) -> Engine {
    Engine(parser: ReflexParser(installedApps: ["Notas"]), hands: hands, brain: brain, companion: partner, patience: .zero)
  }

  // MARK: - O que o modelo escreve

  @Test func readsMarksAndDrawings() throws {
    var parser = PlanParser(photos: [view()])
    let lines = try parser.feed("""
      {"do":"show","name":"Salvar","ref":4,"note":"Clique aqui","shape":"circle","color":"red"}
      {"do":"show","name":"gráfico","at":[0,0,728,409.5],"note":"As vendas"}
      {"do":"draw","shape":"arrow","path":[[728,409.5],[0,0],[364,409.5]],"color":"blue","note":"Daqui para cá"}
      {"do":"draw","shape":"text","path":[[728,409.5]],"note":"Oi"}
      {"do":"clear"}

      """)
    #expect(lines == [
      .step(.pointRef(4, Mark("Clique aqui", shape: .circle, ink: .red))),
      .step(.pointAt(Spot(name: "gráfico", area: CGRect(x: 0, y: 0, width: 1456, height: 819)), Mark("As vendas"))),
      .step(.draw(try #require(Sketch(.arrow, path: [CGPoint(x: 1456, y: 819), .zero, CGPoint(x: 728, y: 819)], ink: .blue, note: "Daqui para cá")))),
      .step(.draw(try #require(Sketch(.text, path: [CGPoint(x: 1456, y: 819)], note: "Oi")))),
      .step(.clear),
    ])
  }

  /// Uma cor que não existe não pode derrubar a resposta.
  @Test func anUnknownColourIsTheUsualOne() throws {
    var parser = PlanParser()
    #expect(try parser.feed(#"{"do":"show","name":"Salvar","ref":4,"color":"rosa","shape":"estrela"}"# + "\n") == [.step(.pointRef(4))])
  }

  @Test(arguments: [
    #"{"do":"draw","shape":"arrow","path":[[10,10]]}"#, #"{"do":"draw","shape":"arrow","path":[[10,10],[9000,10]]}"#, #"{"do":"draw","shape":"text","path":[[10,10]]}"#,
    #"{"do":"draw","path":[[10],[20]]}"#, #"{"do":"zoom","at":[10,10]}"#, #"{"do":"zoom","at":[10,10,10,300]}"#, #"{"do":"watch"}"#, #"{"do":"watch","for":" "}"#,
  ])
  func aDrawingWithoutAPlaceIsNotAPlan(line: String) {
    var parser = PlanParser(photos: [view()])
    #expect(throws: InvalidPlanLine.self) { try parser.feed(line + "\n") }
  }

  @Test func readsHowToLook() throws {
    var parser = PlanParser(photos: [view(), view(frame: CGRect(x: 2912, y: 0, width: 2912, height: 1638))])
    let lines = try parser.feed("""
      {"do":"zoom","at":[0,0,100,50],"screen":2}
      {"do":"film","seconds":4,"screen":2}
      {"do":"film"}
      {"do":"watch","for":"o download terminar","then":"abre o arquivo"}
      {"do":"show","name":"Salvar","ref":4,"note":"Clique aqui","wait":true}

      """)
    #expect(lines == [
      .zoom(CGRect(x: 2912, y: 0, width: 200, height: 100)), .film(Film(seconds: 4, screen: 1)), .film(Film()),
      .watch(Watch("o download terminar", then: "abre o arquivo")), .yourTurn(.pointRef(4, Mark("Clique aqui"))),
    ])
    #expect(Film(seconds: 600).seconds == 10)
  }

  // MARK: - Sem IA

  @Test(arguments: ["limpa a tela", "Apaga os desenhos.", "tira as marcas", "limpa as marcações, por favor"])
  func clearsWithoutTheModel(said: String) async throws {
    let line = try #require(Sketch(.line, path: [.zero, CGPoint(x: 9, y: 9)]))
    let hands = DrawingHands([shop], drawn: [line]), brain = FakeBrain([[.done("")]])
    #expect(await engine(hands, brain).run(Heard(said)) == .done(""))
    #expect(await hands.performed == [.clear])
    #expect(brain.requests.isEmpty)
  }

  /// Sem nada desenhado, "limpa a tela" é um pedido sobre o app da frente.
  @Test func withNothingDrawnClearingIsForTheApp() async {
    let brain = FakeBrain([[.ignore]])
    #expect(await engine(DrawingHands([shop]), brain).run("limpa a tela") == .ignored)
    #expect(!brain.requests.isEmpty)
  }

  @Test(arguments: ["para de olhar", "pode parar de olhar", "Para de vigiar."])
  func stopsWatchingWithoutTheModel(said: String) async {
    let partner = Partner(), brain = FakeBrain([[.done("")]])
    #expect(await engine(DrawingHands([shop]), brain, partner).run(Heard(said)) == .done(""))
    #expect(await partner.stops == 1)
    #expect(brain.requests.isEmpty)
  }

  @Test(arguments: [
    ("desenha uma seta do nome até o preço", true), ("circula o total da nota", true), ("me ensina a criar uma camada", true),
    ("o que está acontecendo no vídeo", true), ("para que lado o quadrado está andando", true), ("o que está escrito na letra miúda", true),
    ("quem está passando na frente do carro", true), ("eu estou andando na praia", false), ("abre o vídeo da reunião", false), ("limpa a tela", false),
  ])
  func drawingAndTeachingNeedThePhoto(said: String, expected: Bool) {
    #expect(ReflexParser(installedApps: []).needsEyes(Heard(said)) == expected)
  }

  @Test(arguments: [("o que é isso aqui", true), ("clica aqui", true), ("traduz esse parágrafo", true), ("ela está em casa", false), ("escreve que isso é meu", false), ("clica em Salvar", false)])
  func knowsWhenTheMousePoints(said: String, expected: Bool) {
    #expect(ReflexParser(installedApps: []).pointsWithMouse(Heard(said)) == expected)
  }

  // MARK: - Enxergar melhor

  @Test func aCloseUpGoesWithTheWholeScreen() async {
    let hands = DrawingHands([shop], views: [[view()]]), area = CGRect(x: 100, y: 100, width: 300, height: 200)
    let brain = FakeBrain([[.see], [.zoom(area)], [.done("Vence dia 12.")]])
    #expect(await engine(hands, brain).run("quando vence a fatura") == .done("Vence dia 12."))
    #expect(brain.requests.map { $0.photos.map(\.isCloseUp) } == [[], [false], [false, true]])
    #expect(await hands.closeUps == [area])
    #expect(brain.requests.map(\.failures) == [0, 0, 0])
  }

  @Test(arguments: [(CGRect(x: 102, y: 98, width: 290, height: 204), 1), (CGRect(x: 180, y: 160, width: 60, height: 20), 0), (CGRect(x: 100, y: 100, width: 100, height: 200), 0), (CGRect(x: 900, y: 100, width: 300, height: 200), 0)])
  func theSameCloseUpIsNotAskedForAgain(_ next: CGRect, _ failures: Int) async {
    let brain = FakeBrain([[.zoom(CGRect(x: 100, y: 100, width: 300, height: 200))], [.zoom(next)], [.done("Vence dia 12.")]])
    #expect(await engine(DrawingHands([shop], views: [[view()]]), brain).run("quando vence a fatura da letra miúda") == .done("Vence dia 12."))
    #expect(brain.requests.map(\.failures) == [0, 0, failures])
    #expect(brain.requests.last?.photos.map(\.isCloseUp) == [false, true])
  }

  /// Ele não pode ficar aproximando para sempre.
  @Test func lookingCloserHasALimit() async {
    let brain = FakeBrain([[.see], [.zoom(CGRect(x: 0, y: 0, width: 50, height: 50))]])
    guard case .asked = await engine(DrawingHands([shop], views: [[view()]]), brain).run("quando vence a fatura") else { return #expect(Bool(false)) }
    #expect(brain.requests.count < 12)
  }

  @Test func theCloseUpIsNotComparedWithTheScreen() async {
    let spot = Spot(name: "azul", area: CGRect(x: 10, y: 10, width: 0, height: 0)), area = CGRect(x: 0, y: 0, width: 50, height: 50)
    let brain = FakeBrain([[.zoom(area)], [.step(.clickAt(spot)), .done("Cliquei.")]])
    let same = await engine(DrawingHands([shop], views: [[view()]]), brain).run("clica no círculo azul")
    guard case .asked = same else { return #expect(Bool(false), "sem mudança na tela, não deu certo: \(same)") }
  }

  @Test func filmsWhatMoves() async throws {
    let hands = DrawingHands([shop], views: [[view()], [view(255, count: 9)]])
    let brain = FakeBrain([[.film(Film(seconds: 1))], [.done("Um gato pulando.")]])
    #expect(await engine(hands, brain).run("o que acontece ali") == .done("Um gato pulando."))
    let request = try #require(brain.requests.last)
    #expect(request.frames.count == 5 && request.photos.count == 1)
    // Sem saber que o filme já veio, a IA pedia outro, e outro.
    #expect(request.history.last?.hasPrefix("já filmei") == true)
    #expect(brain.requests.first?.history.isEmpty == true)
    #expect(zip(request.frames, request.frames.dropFirst()).allSatisfy { $0.age > $1.age })
    #expect(brain.requests.count == 2)
  }

  /// Desligada, a visão não tira foto nenhuma, seja qual for o jeito de olhar.
  @Test(arguments: [PlanLine.zoom(CGRect(x: 0, y: 0, width: 9, height: 9)), .film(Film()), .watch(Watch("o download terminar"))])
  func everyWayOfLookingNeedsLeave(line: PlanLine) async {
    let hands = DrawingHands([shop], views: [[view()]], isOpen: false), partner = Partner(accepts: false)
    #expect(await engine(hands, FakeBrain([[line]]), partner).run("vê isso para mim") == .declined)
    #expect(await hands.looks == 0)
    #expect(await partner.questions.count == 1)
  }

  @Test func theMouseSaysWhatIsMeant() async throws {
    let mouse = Pointer(CGPoint(x: 200, y: 100), ref: 1)
    let brain = FakeBrain([[.done("É o botão de salvar.")]])
    _ = await engine(DrawingHands([shop], mouse: mouse), brain).run("o que é isso aqui")
    #expect(brain.requests.first?.pointer == mouse)
    let other = FakeBrain([[.done("Ok.")]])
    _ = await engine(DrawingHands([shop], mouse: mouse), other).run("grava o rascunho")
    #expect(other.requests.first?.pointer == nil)
    // O que não está escrito em lugar nenhum só se sabe olhando.
    let blind = FakeBrain([[.done("Um gato.")]])
    _ = await engine(DrawingHands([shop], views: [[view()]], mouse: Pointer(CGPoint(x: 200, y: 100))), blind).run("o que é isso aqui")
    #expect(blind.requests.first?.photos.map(\.isCloseUp) == [false, true])
  }

  /// Só o número do ponto não basta para o modelo achar o que está embaixo do mouse: vai também uma foto de perto dali.
  @Test func whatIsUnderTheMouseIsSeenUpClose() async throws {
    let hands = DrawingHands([shop], views: [[view()]], mouse: Pointer(CGPoint(x: 1000, y: 800))), brain = FakeBrain([[.done("Verde.")]])
    _ = await engine(hands, brain).run("que cor é essa aqui")
    #expect(await hands.around == [CGPoint(x: 1000, y: 800)])
    #expect(brain.requests.first?.photos.map(\.isCloseUp) == [false, true])
  }

  /// O reconhecedor devolveu "dizem é uma seta" para "desenha uma seta".
  @Test(arguments: [
    ("Dizem é uma seta do nome até o preço", "Desenha uma seta do nome até o preço"), ("Dizerem é uma seta até ali", "Desenha uma seta até ali"),
    ("Dizem que é uma pena", "Dizem que é uma pena"), ("Dizem é uma loja boa", "Dizem é uma loja boa"), ("dizer um círculo no total", "Desenha um círculo no total"),
  ])
  func hearsDraw(heard: String, meant: String) {
    #expect(Heard(heard).readings.first?.text == meant)
  }

  // MARK: - A aula

  @Test func waitsForThePersonAndGoesOn() async {
    let hands = DrawingHands([shop, shop, shop, next]), partner = Partner()
    let brain = FakeBrain([[.yourTurn(.pointRef(1, Mark("Clique aqui")))], [.done("É isso.")]])
    #expect(await engine(hands, brain, partner).run("me ajuda a pagar") == .done("É isso."))
    #expect(await hands.performed == [.point(1, Mark("Clique aqui"))])
    #expect(await partner.turns == 1)
    #expect(brain.requests.last?.snapshot == next)
    #expect(brain.requests.last?.history.last?.contains("a tela mudou") == true)
    #expect(brain.requests.map(\.failures) == [0, 0])
  }

  /// Com a frase ainda no meio, ninguém começa a aula.
  @Test func aLessonWaitsForTheWholeSentence() async {
    let hands = DrawingHands([shop]), brain = FakeBrain([[.yourTurn(.pointRef(1))]])
    let engine = engine(hands, brain)
    let start = engine.headStart(on: Heard("me guia até a compra, clica em Salvar e rola para baixo"))
    await start?.finished()
    #expect(await hands.performed.isEmpty)
  }

  @Test func whatIsSaidDuringALessonEndsTheWait() async {
    let hands = DrawingHands([shop]), followUps = FollowUps()
    let brain = FakeBrain([[.yourTurn(.pointRef(1))], [.done("Tudo bem.")]])
    let work = Task { await engine(hands, brain).run("me ajuda a pagar", followUps: followUps) }
    await waitUntil { await hands.performed.count == 1 }
    followUps.add("já fiz isso")
    #expect(await work.value == .done("Tudo bem."))
    #expect(brain.requests.last?.later == ["já fiz isso"])
  }

  @Test(arguments: ["não achei esse botão", "qual deles?", "já fiz isso"]) func speakingIsNotDoingTheLesson(_ said: String) async throws {
    let hands = DrawingHands([shop]), followUps = FollowUps()
    let brain = FakeBrain([[.yourTurn(.pointRef(1))], [.done("Tudo bem.")]])
    let work = Task { await engine(hands, brain).run("me ensina a pagar", followUps: followUps) }
    await waitUntil { await hands.performed.count == 1 }
    followUps.add(Heard(said))
    _ = await work.value
    let last = try #require(brain.requests.last)
    #expect(last.snapshot == shop && last.later == [said])
    #expect(last.history.contains { $0.contains("a tela mudou") } == false, "\(last.history)")
  }

  @Test func markingDoesNotMoveTheScreen() async throws {
    let line = try #require(Sketch(.line, path: [.zero, CGPoint(x: 9, y: 9)]))
    let brain = FakeBrain([[.step(.pointRef(1)), .step(.draw(line)), .look], [.done("Mostrei.")]])
    #expect(await engine(DrawingHands([shop]), brain).run("mostra o que o primeiro faz") == .done("Mostrei."))
    let second = try #require(brain.requests.last)
    #expect(brain.requests.count == 2)
    #expect(second.history == ["mostrar “Salvar”", "desenhar"])
    #expect(!second.isInDoubt && second.screens == 0)
  }

  @Test(arguments: [[Step.clickRef(1), .pointRef(2)], [.pointRef(2), .clickRef(1)]])
  func aClickAmongTheMarksStillCounts(_ steps: [Step]) async throws {
    let brain = FakeBrain([steps.map { .step($0) } + [.look], [.done("Mostrei.")]])
    _ = await engine(DrawingHands([shop]), brain).run("mostra o que o primeiro faz")
    let second = try #require(brain.requests.last)
    #expect(brain.requests.count == 2)
    #expect(second.history.last?.hasPrefix("a tela não mudou") == true)
    #expect(second.isInDoubt && second.screens == 1)
  }

  @Test(arguments: [(PlanLine.yourTurn(.pointRef(2)), 3), (.seek(.down, until: ["Pagar"]), 3), (.tour(["Continuar"]), 2)])
  func whatComesAfterTheMarkCounts(_ line: PlanLine, _ looks: Int) async throws {
    let brain = FakeBrain([[.step(.pointRef(1)), line], [.done("É isso.")]])
    _ = await engine(DrawingHands(Array(repeating: shop, count: looks) + [next]), brain).run("me ensina a pagar")
    #expect(try #require(brain.requests.last).screens == 1)
  }

  private static let looks: [PlanLine] = [.see, .zoom(CGRect(x: 0, y: 0, width: 50, height: 50)), .film(Film(seconds: 1)), .ask("Qual deles?")]

  @Test(arguments: looks) func aLookAfterTheMarkDoesNotSpeakOfTheScreen(_ line: PlanLine) async throws {
    let brain = FakeBrain([[.step(.pointRef(1)), line], [.done("Mostrei.")]])
    _ = await engine(DrawingHands([shop], views: [[view()]]), brain).run("mostra o que o primeiro faz")
    #expect(brain.requests.count == 2)
    #expect(try #require(brain.requests.last).history.contains { $0.hasPrefix("a tela não mudou") } == false)
  }

  @Test(arguments: looks) func aLookAfterAClickStillSpeaksOfTheScreen(_ line: PlanLine) async throws {
    let brain = FakeBrain([[.step(.clickRef(1)), .step(.pointRef(2)), line], [.done("Mostrei.")]])
    _ = await engine(DrawingHands([shop], views: [[view()]]), brain).run("clica no primeiro e mostra o que o segundo faz")
    #expect(brain.requests.count == 2)
    #expect(try #require(brain.requests.last).history.contains { $0.hasPrefix("a tela não mudou") })
  }

  @Test(arguments: [
    ("mostra os dois botões e escreve do lado o que cada um faz", "mostra os dois botões e escreve do lado o que cada"),
    ("circula o primeiro e o segundo e depois desenha uma linha", "circula o primeiro e o segundo e depois desenha"),
  ])
  func aMarkWaitsForTheWholeSentence(_ said: String, _ half: String) async throws {
    let brain = FakeBrain([[.step(.pointRef(1, Mark("guarda"))), .step(.pointRef(2, Mark("segue"))), .done("Pronto.")]])
    let hands = DrawingHands([shop]), engine = engine(hands, brain), start = engine.headStart(on: Heard(half))
    await start?.finished()
    #expect(await hands.performed.isEmpty && brain.requests.isEmpty)
    #expect(await engine.run(Heard(said), after: start) == .done("Pronto."))
    #expect(brain.requests.map(\.history) == [[]])
    #expect(await hands.performed == [.point(1, Mark("guarda")), .point(2, Mark("segue"))])
  }

  // MARK: - O que vai para o modelo

  @Test func tellsTheModelWhatItNeedsToSee() throws {
    let arrow = try #require(Sketch(.arrow, path: [CGPoint(x: 20, y: 20), CGPoint(x: 200, y: 100)], ink: .blue, note: "Aqui"))
    let request = BrainRequest(utterance: "o que é isso", snapshot: shop, history: [], photos: [view(), view(isCloseUp: true, frame: CGRect(x: 0, y: 0, width: 50, height: 50))],
                               frames: [Frame(view(), age: 2.4)], pointer: Pointer(CGPoint(x: 200, y: 100), ref: 2), drawn: [arrow])
    let data = try #require(try ClaudeBrain.urlRequest(for: request, credential: .apiKey("chave")).httpBody)
    let body = try #require(try JSONSerialization.jsonObject(with: data) as? [String: Any])
    let content = try #require((body["messages"] as? [[String: Any]])?.first?["content"] as? [[String: Any]])
    let texts = content.compactMap { $0["text"] as? String }
    #expect(content.count { $0["type"] as? String == "image" } == 3)
    #expect(texts.contains("2.4 seconds ago:"))
    #expect(texts.contains { $0.hasPrefix("Screen 2, the close-up you asked for, as sharp as it gets,") })
    let said = try #require(texts.last)
    #expect(said.contains(#"over 2 button "Continuar", at [100,50] of screen 1"#))
    #expect(said.contains(#"arrow blue "Aqui" [[10,10],[100,50]] on screen 1"#))
  }

  @Test func saysWhereTheMouseIsInTheCloseUp() async throws {
    let request = await BrainRequest(utterance: "que cor é essa", snapshot: shop, history: [], photos: [view(), DrawingHands([shop]).look(around: .zero)],
                               pointer: Pointer(CGPoint(x: 200, y: 100)))
    let body = String(decoding: try #require(try ClaudeBrain.urlRequest(for: request, credential: .apiKey("chave")).httpBody), as: UTF8.self)
    #expect(body.contains("at [100,50] of screen 1, inside the magenta ring drawn on screen 2"))
    #expect(body.contains("Screen 2, a close-up of a part of the other,"))
  }

  /// Vigiando, a resposta é um sim ou não, e não uma frase para interpretar.
  @Test func aWatchIsAnsweredWithYesOrNo() throws {
    var parser = PlanParser()
    #expect(try parser.feed(#"{"do":"check","seen":"Preparando…","happened":false,"text":"Ainda não."}"# + "\n") == [.ignore])
    #expect(try parser.feed(#"{"do":"check","seen":"PRONTO","happened":true,"text":"Ficou pronto."}"# + "\n") == [.done("Ficou pronto.")])
    let request = BrainRequest(utterance: "o download terminar", snapshot: Snapshot(appID: "", appName: ""), history: [], photos: [view()], watching: Watch("o download terminar"))
    let body = String(decoding: try #require(try ClaudeBrain.urlRequest(for: request, credential: .apiKey("chave")).httpBody), as: UTF8.self)
    #expect(body.contains("happened") && !body.contains("You operate"))
  }

  /// Juntas em todo pedido, as instruções de mostrar e desenhar faziam "marca como urgente" virar um contorno na tela.
  @Test(arguments: [
    ("marca como urgente todos os clientes de Recife", false), ("copia o telefone do Bruno para a observação da Carla", false), ("coloca Ana Lima no nome", false),
    ("monta um pedido de dois bonés para Ana", false), ("responde as mensagens que pedem orçamento", false),
    ("mostra os três botões e escreve do lado o que cada um faz", true), ("me ensina a salvar", true), ("desenha uma seta até o total", true), ("circula o total", true),
    ("me avisa se chegar mensagem", true), ("quando o download terminar abre o arquivo", true), ("assim que aparecer pronto clica em salvar", true), ("me guia passo a passo", true),
  ])
  func explainsDrawingOnlyWhenAsked(said: String, expected: Bool) throws {
    func explains(_ request: BrainRequest) throws -> Bool {
      String(decoding: try #require(try ClaudeBrain.urlRequest(for: request, credential: .apiKey("chave")).httpBody), as: UTF8.self).contains("draws over the screen")
    }
    #expect(try explains(BrainRequest(utterance: said, snapshot: shop, history: [])) == expected)
    #expect(try explains(BrainRequest(utterance: "clica em salvar", snapshot: shop, history: [], later: [said])) == expected)
    #expect(try explains(BrainRequest(utterance: said, snapshot: shop, history: [], photos: [view()])))
    #expect(try explains(BrainRequest(utterance: said, snapshot: shop, history: [], pointer: Pointer(.zero))))
  }

  @Test func aPlaceBecomesAPixelAndBack() {
    let second = view(frame: CGRect(x: 2912, y: -200, width: 1456, height: 819))
    #expect(second.pixel(of: CGPoint(x: 3000, y: 0)) == CGPoint(x: 88, y: 200))
    #expect(second.pixel(of: .zero) == nil)
  }

  /// Letra miúda só se lê com todos os pontos que a tela tem.
  @Test func theCloseUpHasEveryPointOfTheScreen() {
    #expect(ScreenPhoto.closeUpSize(for: CGSize(width: 400, height: 300), scale: 2) == (800, 600))
    #expect(ScreenPhoto.closeUpSize(for: CGSize(width: 2000, height: 100), scale: 2).width <= 2576)
    let whole = ScreenPhoto.closeUpSize(for: CGSize(width: 2560, height: 1440), scale: 2)
    #expect(((whole.width + 27) / 28) * ((whole.height + 27) / 28) <= 4784)
  }

  // MARK: - Onde escrever

  @Test func theNoteGoesWhereNothingIsWritten() {
    let screen = CGRect(x: 0, y: 0, width: 1000, height: 800), item = CGRect(x: 400, y: 300, width: 100, height: 40), size = CGSize(width: 150, height: 30)
    func place(_ item: CGRect, _ texts: [CGRect] = []) -> CGRect {
      NotePlace.beside(item, size: size, on: screen) { note in texts.reduce(0) { $0 + ($1.intersects(note) ? 1 : 0) } }
    }
    #expect(place(item) == CGRect(x: 510, y: 305, width: 150, height: 30))
    #expect(place(item, [CGRect(x: 520, y: 300, width: 50, height: 40)]) == CGRect(x: 240, y: 305, width: 150, height: 30))
    // Com os quatro lados cobertos, desliza por um deles até achar espaço.
    let around = [CGRect(x: 200, y: 260, width: 190, height: 700), CGRect(x: 505, y: 280, width: 400, height: 60), CGRect(x: 400, y: 200, width: 100, height: 90), CGRect(x: 400, y: 345, width: 100, height: 90)]
    #expect(place(item, around) == CGRect(x: 510, y: 350, width: 150, height: 30))
    // Encostado na borda, vai para o outro lado. Grande demais, fica por dentro.
    #expect(place(CGRect(x: 880, y: 300, width: 100, height: 40)).maxX <= 880)
    #expect(screen.contains(place(screen)))
    for item in [CGRect(x: 0, y: 0, width: 990, height: 20), CGRect(x: 0, y: 780, width: 990, height: 20)] {
      #expect(screen.contains(place(item)) && !place(item).intersects(item))
    }
  }
}
