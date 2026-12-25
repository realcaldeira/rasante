import CoreGraphics
import Foundation
import Synchronization
import Testing
@testable import RasanteCore

private func photo(_ mark: Int16 = 0, count: Int = 0) -> ScreenPhoto {
  ScreenPhoto(jpeg: Data([1, 2, 3]), width: 1456, height: 819, frame: CGRect(x: 0, y: 0, width: 2560, height: 1440), grays: (0..<100).map { $0 < count ? mark : 0 })
}

private actor ClosestHands: Hands {
  private(set) var performed: [HandAction] = []
  private(set) var tries = 0
  private let screen: Snapshot
  private var views: [[ScreenPhoto]], under: String
  private let closeUp: (@Sendable (Int) -> ScreenPhoto)?, found: @Sendable (Spot, Int) throws -> Spot

  init(_ screen: Snapshot, views: [[ScreenPhoto]], under: String = "", closeUp: (@Sendable (Int) -> ScreenPhoto)? = nil, found: @escaping @Sendable (Spot, Int) throws -> Spot = { spot, _ in spot }) {
    (self.screen, self.views, self.under, self.closeUp, self.found) = (screen, views, under, closeUp, found)
  }

  func frontmostAppID() -> String { screen.appID }
  func snapshot() -> Snapshot { screen }
  func canSee() -> Bool { true }
  func perform(_ action: HandAction) { performed.append(action) }
  func name(at point: CGPoint) -> String { under }
  func put(_ name: String) { under = name }
  func look() -> [ScreenPhoto] { views.count > 1 ? views.removeFirst() : views[0] }
  func look(at area: CGRect) throws -> ScreenPhoto { try closeUp?(performed.count) ?? { throw SightRefused.failed }() }
  func inspect(_ spot: Spot) throws -> (Spot, ScreenPhoto?) {
    tries += 1
    return (try found(spot, tries), closeUp?(performed.count))
  }
}

private actor Person: Companion {
  private(set) var questions: [String] = []
  private let accepts: Bool, whenAsked: @Sendable () async -> Void
  init(accepts: Bool = true, whenAsked: @escaping @Sendable () async -> Void = {}) { (self.accepts, self.whenAsked) = (accepts, whenAsked) }
  func confirm(_ question: String) async -> Bool {
    questions.append(question)
    await whenAsked()
    return accepts
  }
}

struct CloseLookTests {
  private let shop = Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "button", label: "Salvar")])
  private let circle = Spot(name: "círculo azul", area: CGRect(x: 100, y: 200, width: 0, height: 0))
  private let beach = Spot(name: "foto azul", area: CGRect(x: 100, y: 200, width: 0, height: 0)), folder = Spot(name: "pasta Viagem", area: CGRect(x: 500, y: 300, width: 0, height: 0))
  private static let changed = photo(255, count: 50)

  private func engine(_ hands: any Hands, _ brain: FakeBrain, _ person: Person = Person(), patience: Duration = .zero) -> Engine {
    Engine(parser: ReflexParser(installedApps: ["Notas"]), hands: hands, brain: brain, companion: person, patience: patience)
  }

  @Test func aSlowMachineStillLooksUpCloseMoreThanOnce() async {
    let looks = Mutex(0), changed = Self.changed
    let hands = ClosestHands(shop, views: [[photo()]], closeUp: { clicks in
      if clicks == 0 { return photo() }
      Thread.sleep(forTimeInterval: 0.25)
      return looks.withLock { $0 += 1; return $0 } < 2 ? photo() : changed
    })
    let brain = FakeBrain([[.step(.clickAt(circle))], [.done("Cliquei.")]])
    _ = await engine(hands, brain, patience: .milliseconds(600)).run("clica no círculo azul")
    #expect(brain.requests.last?.history.last?.contains("deu certo, a tela mudou") == true)
  }

  @Test func aSlowMachineStillSeesAChangeFarFromTheClick() async {
    let hands = ClosestHands(shop, views: [[photo()], [Self.changed]], closeUp: { clicks in
      if clicks > 0 { Thread.sleep(forTimeInterval: 0.25) }
      return photo()
    })
    let brain = FakeBrain([[.step(.clickAt(circle))], [.done("Cliquei.")]])
    _ = await engine(hands, brain, patience: .milliseconds(600)).run("clica no círculo azul")
    #expect(brain.requests.last?.history.last?.contains("deu certo, a tela mudou") == true)
  }

  @Test func aChangeUpCloseIsEnough() async {
    let hands = ClosestHands(shop, views: [[photo()]], closeUp: { $0 == 0 ? photo() : Self.changed }), brain = FakeBrain([[.step(.clickAt(circle))], [.done("Cliquei.")]])
    _ = await engine(hands, brain).run("clica no círculo azul")
    #expect(brain.requests.last?.history.last?.contains("deu certo, a tela mudou") == true)
    #expect(await hands.performed.count == 1)
  }

  @Test func aChangeThatTakesAWhileIsWaitedFor() async {
    let hands = ClosestHands(shop, views: [[photo()], [photo()], [photo()], [Self.changed]]), brain = FakeBrain([[.step(.clickAt(circle))], [.done("Cliquei.")]])
    _ = await engine(hands, brain, patience: .seconds(2)).run("clica no círculo azul")
    #expect(brain.requests.last?.history.last?.contains("deu certo, a tela mudou") == true)
  }

  @Test func aChangeFarFromTheClickCountsToo() async {
    let hands = ClosestHands(shop, views: [[photo()], [Self.changed]], closeUp: { _ in photo() }), brain = FakeBrain([[.step(.clickAt(circle))], [.done("Cliquei.")]])
    let time = await ContinuousClock().measure { _ = await engine(hands, brain, patience: .milliseconds(300)).run("clica no círculo azul") }
    #expect(brain.requests.last?.history.last?.contains("deu certo, a tela mudou") == true)
    #expect(time < .seconds(12))
  }

  @Test func theSecondPhotoClickIsComparedWithTheScreenTheFirstOneLeft() async {
    let hands = ClosestHands(shop, views: [[photo()], [Self.changed]], closeUp: { $0 == 0 ? photo() : Self.changed })
    let second = Spot(name: "bola azul", area: CGRect(x: 300, y: 200, width: 0, height: 0))
    let brain = FakeBrain([[.step(.clickAt(circle)), .step(.clickAt(second))], [.done("Só o primeiro.")]])
    _ = await engine(hands, brain, patience: .milliseconds(200)).run("clica nos círculos azuis")
    #expect(await hands.performed.count == 2)
    let history = brain.requests.dropFirst().first?.history ?? []
    #expect(history.first?.contains("deu certo, a tela mudou") == true)
    #expect(history.last?.contains("nada mudou na tela") == true)
  }

  @Test(arguments: [Step.clickRef(1), .click("Salvar"), .scroll(.down)])
  func aPhotoClickIsNotCreditedWithWhatAnotherStepChanged(before: Step) async {
    let hands = ClosestHands(shop, views: [[photo()], [Self.changed]], closeUp: { _ in photo() })
    let brain = FakeBrain([[.step(before), .step(.clickAt(circle))], [.done("Nada.")]])
    _ = await engine(hands, brain, patience: .milliseconds(200)).run("clica no círculo azul")
    #expect(await hands.performed.count == 2)
    #expect(brain.requests.dropFirst().first?.history.last?.contains("nada mudou na tela") == true)
  }

  @Test func thePlaceFoundUpCloseIsTheOneThatCounts() async {
    func performed(_ step: Step) async -> [HandAction] {
      let hands = ClosestHands(shop, views: [[photo()], [Self.changed]], found: { spot, _ in
        Spot(name: spot.name, area: CGRect(x: spot.area.minX + 5, y: spot.area.minY - 5, width: 10, height: 10), click: spot.click)
      })
      _ = await engine(hands, FakeBrain([[.step(step), .done("Pronto.")]])).run("mexe no círculo azul")
      return await hands.performed
    }
    #expect(await performed(.clickAt(Spot(name: "círculo azul", area: circle.area, click: .right))) == [.clickAt(CGPoint(x: 110, y: 200), .right)])
    #expect(await performed(.drag(beach, to: folder)) == [.drag(from: CGPoint(x: 110, y: 200), to: CGPoint(x: 510, y: 300))])
    #expect(await performed(.pointAt(circle, Mark())) == [.mark(CGRect(x: 86, y: 176, width: 48, height: 48))])
  }

  @Test func whatIsNotThereUpCloseIsLookedForAgain() async {
    let hands = ClosestHands(shop, views: [[photo()], [photo()], [Self.changed]], found: { spot, tries in
      if tries == 1 { throw ElementGone() }
      return spot
    })
    let brain = FakeBrain([[.step(.clickAt(circle)), .done("Cliquei.")], [.step(.clickAt(circle)), .done("Agora sim.")]])
    #expect(await engine(hands, brain).run("clica no círculo azul") == .done("Agora sim."))
    #expect(brain.requests.dropFirst().first?.history.last == "falhou: clicar em “círculo azul”. O elemento saiu da tela.")
    #expect(brain.requests.map(\.failures) == [0, 1])
    #expect(brain.requests.map(\.photos.count) == [1, 1])
    #expect(await hands.performed.count == 1)
  }

  @Test func whatCannotBeSeenUpCloseIsNeverTouched() async {
    func ending(_ step: Step, _ found: @escaping @Sendable (Spot, Int) throws -> Spot) async -> Outcome {
      let hands = ClosestHands(shop, views: [[photo()]], found: found)
      let outcome = await engine(hands, FakeBrain([[.step(step), .done("Cliquei.")]])).run("clica no círculo azul")
      #expect(await hands.performed.isEmpty)
      return outcome
    }
    let same = circle.area
    #expect(await ending(.clickAt(circle)) { _, _ in throw SecureFieldRefused() } == .blocked)
    #expect(await ending(.clickAt(circle)) { _, _ in throw SightRefused.passwords } == .failed("Há um app de senhas à vista, e assim eu não olho a tela. Esconda ele e peça de novo."))
    #expect(await ending(.drag(beach, to: folder)) { spot, _ in Spot(name: spot.name, area: same) } == .failed("Origem e destino coincidem."))
  }

  @Test(arguments: [("Enviar", true), ("Excluir conta", false), ("", false)])
  func aYesIsOnlyForWhatWasUnderThePoint(later: String, isClicked: Bool) async {
    let hands = ClosestHands(shop, views: [[photo()], [Self.changed]], under: "Enviar"), person = Person { await hands.put(later) }
    let outcome = await engine(hands, FakeBrain([[.step(.clickAt(circle)), .done("Enviado.")]]), person).run("clica no círculo azul")
    #expect(outcome == (isClicked ? .done("Enviado.") : .cancelled))
    #expect(await hands.performed.count == (isClicked ? 1 : 0))
    #expect(await person.questions.count == 1)
  }

  @Test(arguments: [("Lixeira", ""), ("cesto", "Lixeira"), ("Trash", ""), ("", "")])
  func droppingInTheBinWaitsForAYes(name: String, under: String) async {
    let hands = ClosestHands(shop, views: [[photo()]], under: under), person = Person(accepts: false)
    #expect(await engine(hands, FakeBrain([[.step(.drag(beach, to: Spot(name: name, area: folder.area))), .done("")]]), person).run("joga a foto azul fora") == .declined)
    #expect(await hands.performed.isEmpty)
    #expect(await person.questions.count == 1)
  }
}
