import CoreGraphics
import Foundation
import Testing
@testable import RasanteCore

private actor PaintingHands: Hands {
  private(set) var performed: [HandAction] = []
  private(set) var looks = 0
  private let screen: Snapshot, sees: Bool, items: [PaintedItem], areas: [CGRect]

  init(_ screen: Snapshot, sees: Bool = true, items: [PaintedItem] = [], areas: [CGRect] = []) {
    (self.screen, self.sees, self.items, self.areas) = (screen, sees, items, areas)
  }

  func frontmostAppID() -> String { screen.appID }
  func snapshot() -> Snapshot { screen }
  func canSee() -> Bool { sees }
  func perform(_ action: HandAction) { performed.append(action) }
  func painted(_ refs: [Int]) -> [PaintedItem] {
    looks += 1
    return items.filter { refs.contains($0.ref) }
  }
  func shapes(_ name: ShapeName) -> [CGRect] {
    looks += 1
    return areas
  }
}

private actor Answers: Companion {
  private(set) var questions: [String] = []
  func confirm(_ question: String) -> Bool {
    questions.append(question)
    return true
  }
}

private func painted(_ ref: Int, _ tones: Tones, x: Double = 100, y: Double = 100) -> PaintedItem {
  PaintedItem(ref: ref, area: CGRect(x: x, y: y, width: 80, height: 28), tones: tones)
}

struct PaintedTests {
  private let shop = Snapshot(appID: "local.loja", appName: "Loja", elements: [
    ScreenElement(ref: 1, role: "button", label: "Continuar"), ScreenElement(ref: 2, role: "button", label: "Detalhes"), ScreenElement(ref: 3, role: "button", label: "Enviar"),
    ScreenElement(ref: 4, role: "text", label: "Total"), ScreenElement(ref: 5, role: "item", label: "Pedido 9"), ScreenElement(ref: 6, role: "button", label: "Sair", isEnabled: false),
  ])

  private func run(_ said: Heard, on screen: Snapshot? = nil, sees: Bool = true, items: [PaintedItem] = [], areas: [CGRect] = []) async -> (performed: [HandAction], isAsked: Bool, questions: [String], looks: Int) {
    let hands = PaintingHands(screen ?? shop, sees: sees, items: items, areas: areas), brain = FakeBrain([[.done("Ok.")]]), answers = Answers()
    _ = await Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: answers, patience: .zero).run(said)
    return (await hands.performed, !brain.requests.isEmpty, await answers.questions, await hands.looks)
  }

  @Test(arguments: ["clica no botão azul", "clica no azul", "clica naquele botão azul", "aperta o botão azul"]) func theOnlyOneOfThatColorIsClicked(said: String) async {
    let result = await run(Heard(said), items: [painted(1, .blue), painted(2, .gray), painted(3, .gray)])
    #expect(result.performed == [.press(1)])
    #expect(!result.isAsked)
  }

  @Test(arguments: ["clica no link azul", "clica na aba azul", "clica na opção azul", "clica no menu azul", "clica no link azul da direita", "clica naquele link azul"]) func anotherKindOfItemIsNotAButton(said: String) async {
    let result = await run(Heard(said), items: [painted(1, .blue), painted(2, .gray)])
    #expect(result.performed.isEmpty)
    #expect(result.isAsked)
  }

  @Test func theSecondPartMayNameAnotherKindOfItem() async {
    let result = await run("clica em Detalhes e clica no link azul", items: [painted(1, .blue)])
    #expect(result.performed == [.press(2)])
    #expect(result.isAsked)
  }

  @Test func twoOfThatColorAreLeftToTheModel() async {
    let result = await run("clica no botão azul", items: [painted(1, .blue), painted(2, .blue, x: 300)])
    #expect(result.performed.isEmpty)
    #expect(result.isAsked)
  }

  @Test func anotherThatCouldAlsoBeCalledSoIsADoubt() async {
    let result = await run("clica no botão azul", items: [painted(1, .blue), painted(2, [.blue, .purple], x: 300)])
    #expect(result.performed.isEmpty)
    #expect(result.isAsked)
  }

  @Test func aColorBetweenTwoNamesIsNotEnough() async {
    let result = await run("clica no botão azul", items: [painted(1, [.green, .blue])])
    #expect(result.performed.isEmpty)
    #expect(result.isAsked)
  }

  @Test(arguments: [
    ("clica no botão azul da direita", 2), ("clica no botão azul da esquerda", 1), ("clica naquele botão azul ali embaixo", 2), ("clica no botão azul lá em cima", 1),
  ]) func theSideDecidesBetweenThem(said: String, ref: Int) async {
    let result = await run(Heard(said), items: [painted(1, .blue), painted(2, .blue, x: 300, y: 400), painted(3, .gray, x: 200, y: 250)])
    #expect(result.performed == [.press(ref)])
    #expect(!result.isAsked)
  }

  @Test func theSideMustBeClear() async {
    let result = await run("clica no botão azul da direita", items: [painted(1, .blue, x: 300), painted(2, .blue, x: 304, y: 400)])
    #expect(result.performed.isEmpty)
    #expect(result.isAsked)
  }

  @Test func theOnlyOneOnTheOtherSideIsNotIt() async {
    let result = await run("clica naquele botão azul ali embaixo", items: [painted(1, .blue), painted(2, .gray, y: 700)])
    #expect(result.performed.isEmpty)
    #expect(result.isAsked)
  }

  @Test func whatIsWrittenComesFirst() async {
    let screen = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "button", label: "Continuar"), ScreenElement(ref: 2, role: "button", label: "Azul")])
    let result = await run("clica no azul", on: screen, items: [painted(1, .blue), painted(2, .gray)])
    #expect(result.performed == [.press(2)])
    #expect(result.looks == 0)
  }

  @Test func theRealNameIsWhatNeedsAYes() async {
    let result = await run("clica no botão azul", items: [painted(1, .gray), painted(3, .blue)])
    #expect(result.questions == ["Posso clicar em “Enviar”?"])
    #expect(result.performed == [.press(3)])
  }

  @Test func onlyWhatCanBeClickedCounts() async {
    let result = await run("clica no azul", items: [painted(1, .blue), painted(4, .blue), painted(5, .blue), painted(6, .blue)])
    #expect(result.performed == [.press(1)])
  }

  @Test func withoutSightItIsForTheModel() async {
    let result = await run("clica no botão azul", sees: false, items: [painted(1, .blue)])
    #expect(result.looks == 0)
    #expect(result.isAsked)
  }

  @Test func aScreenThatWasNotReadWholeIsForTheModel() async {
    let result = await run("clica no botão azul", on: Snapshot(appID: "local.loja", appName: "Loja", elements: shop.elements, isCut: true), items: [painted(1, .blue)])
    #expect(result.performed.isEmpty)
    #expect(result.isAsked)
  }

  @Test func twoReadingsWithDifferentColorsAreADoubt() async {
    let result = await run(heard("clica no botão azul", 0.9, "clica no botão verde", 0.9), items: [painted(1, .blue)])
    #expect(result.performed.isEmpty)
    #expect(result.isAsked)
  }

  @Test func theOtherReadingMayBeWrittenOnTheScreen() async {
    let result = await run(heard("clica no azul", 0.9, "clica em detalhes", 0.9), items: [painted(1, .blue)])
    #expect(result.performed == [.press(2)])
  }

  @Test func aShapeIsFoundInThePicture() async {
    let area = CGRect(x: 40, y: 60, width: 30, height: 30)
    let result = await run("clica no círculo azul", items: [painted(1, .blue)], areas: [area])
    #expect(result.performed == [.clickAt(CGPoint(x: 55, y: 75), .single)])
    #expect(!result.isAsked)
  }

  @Test func twoShapesNeedASide() async {
    let areas = [CGRect(x: 40, y: 60, width: 30, height: 30), CGRect(x: 240, y: 60, width: 30, height: 30)]
    #expect(await run("clica no círculo azul", areas: areas).performed.isEmpty)
    #expect(await run("clica no círculo azul da direita", areas: areas).performed == [.clickAt(CGPoint(x: 255, y: 75), .single)])
  }

  @Test func thePartOfASentenceIsAlsoFoundByItsColor() async {
    let result = await run("clica no botão azul e clica em Detalhes", items: [painted(1, .blue)])
    #expect(result.performed == [.press(1), .press(2)])
    #expect(!result.isAsked)
  }

  @Test(arguments: [
    "azul claro", "azul do João", "nesse azul", "azul e verde", "azul daqui", "azul de cima à direita", "círculo rosa", "Continuar", "botão", "", "azul grande",
  ]) func anythingElseIsNotAColor(name: String) {
    #expect(PaintedName(name) == nil)
  }

  @Test(arguments: [
    ([13, 110, 253], .blue), ([0, 122, 255], .blue), ([79, 70, 229], [.blue, .purple]), ([20, 184, 166], [.green, .blue]), ([40, 167, 69], .green), ([52, 199, 89], .green),
    ([220, 53, 69], .red), ([255, 59, 48], .red), ([249, 115, 22], .orange), ([245, 158, 11], [.orange, .yellow]), ([255, 193, 7], .yellow), ([168, 85, 247], .purple),
    ([0, 0, 0], .black), ([17, 24, 39], .black), ([255, 255, 255], .white), ([128, 128, 128], .gray), ([219, 234, 254], []), ([236, 72, 153], .pink),
  ] as [([UInt8], Tones)]) func eachColorHasTheNamesPeopleGiveIt(color: [UInt8], tones: Tones) {
    #expect(Tones(red: color[0], green: color[1], blue: color[2]) == tones)
  }
}
