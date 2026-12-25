import Foundation
import Testing
@testable import RasanteCore

/// Um site de mentira: apertar um botão abre a página com o nome dele. Cada leitura dá números novos, e os de antes deixam de valer.
private actor Browser: Hands {
  private(set) var performed: [HandAction] = []
  private var screens: [Snapshot]
  init(_ screens: [Snapshot]) { self.screens = screens }
  func frontmostAppID() -> String { "com.google.Chrome" }
  func snapshot() -> Snapshot { screens[0] }
  func perform(_ action: HandAction) {
    performed.append(action)
    if screens.count > 1 { screens.removeFirst() }
  }
}

private actor Site: Hands {
  private struct Stale: Error {}

  private let pages: [String: [ScreenElement]]
  private let apps: [String: String]
  /// Quantas leituras a página nova demora a aparecer.
  private let delay: Int
  private var page: String, next: String
  private(set) var reads = 0
  private var waiting = 0
  private(set) var path: [String] = []
  private(set) var written: [String] = []
  private let onClick: @Sendable (String) -> Void

  init(_ pages: [String: [ScreenElement]], start: String = "Lista", apps: [String: String] = [:], delay: Int = 0, onClick: @escaping @Sendable (String) -> Void = { _ in }) {
    (self.pages, self.apps, self.delay, page, next, self.onClick) = (pages, apps, delay, start, start, onClick)
  }

  func frontmostAppID() -> String { apps[page] ?? "local.loja" }

  func snapshot() -> Snapshot {
    if waiting > 0 { waiting -= 1 } else { page = next }
    reads += 1
    let elements = (pages[page] ?? []).map { ScreenElement(ref: $0.ref + reads * 100, role: $0.role, label: $0.label, value: $0.value, isEnabled: $0.isEnabled) }
    return Snapshot(appID: frontmostAppID(), appName: "Loja", windowTitle: "Loja", elements: elements)
  }

  func perform(_ action: HandAction) throws {
    let ref: Int
    switch action {
    case .press(let pressed, _): ref = pressed
    case .fill(let field, let text): (ref, _) = (field, written.append(text))
    default: return
    }
    // Numa página que já foi trocada, o botão antigo não responde.
    guard ref / 100 == reads, next == page, let label = pages[page]?.first(where: { $0.ref == ref % 100 })?.label else { throw Stale() }
    path.append(label)
    // "Voltar" leva à lista, e um botão sem página deixa tudo como está.
    next = label == "Voltar" ? "Lista" : ["\(page) \(label)", label].first { pages[$0] != nil } ?? page
    waiting = delay
    onClick(label)
  }
}

private func button(_ ref: Int, _ label: String) -> ScreenElement { ScreenElement(ref: ref, role: "button", label: label) }
private func text(_ ref: Int, _ label: String) -> ScreenElement { ScreenElement(ref: ref, role: "text", label: label) }

struct LongTaskTests {
  private let shop = Snapshot(appID: "local.loja", appName: "Loja", elements: [button(1, "Salvar")])
  private let clients = [
    "Lista": [button(1, "Ana"), button(2, "Bruno")],
    "Ana": [text(1, "Ana"), text(2, "Cidade: Recife"), text(3, "Deve 320"), button(4, "Voltar")],
    "Bruno": [text(1, "Bruno"), text(2, "Cidade: Recife"), text(3, "Deve 1180"), button(4, "Voltar")],
  ]

  private func engine(_ hands: any Hands, _ brain: FakeBrain, _ companion: any Companion = Answers(true), patience: Duration = .milliseconds(80)) -> Engine {
    Engine(parser: ReflexParser(installedApps: ["Notas"]), hands: hands, brain: brain, companion: companion, patience: patience)
  }

  private actor Answers: Companion {
    let accepts: Bool
    private(set) var questions: [String] = []
    init(_ accepts: Bool) { self.accepts = accepts }
    func confirm(_ question: String) -> Bool { questions.append(question); return accepts }
  }

  // MARK: - Várias telas numa resposta só

  /// Uma resposta por tela é o que mais demora. O que ele já conhece, faz de uma vez.
  @Test func walksSeveralScreensInOneAnswer() async {
    let site = Site(clients), brain = FakeBrain([[.step(.clickRef(101)), .step(.click("Voltar")), .step(.click("Bruno")), .look], [.done("O Bruno.")]])
    #expect(await engine(site, brain).run("vê quem deve mais") == .done("O Bruno."))
    #expect(await site.path == ["Ana", "Voltar", "Bruno"])
    #expect(brain.requests.count == 2)
    #expect(brain.requests.last?.history == ["clicar em “Ana”", "clicar em “Voltar”", "clicar em “Bruno”"])
    // As telas por onde passou contam como lidas, e o que se repete entre elas não se perde.
    #expect(brain.requests.last?.earlier.contains(#"text "Deve 320""#) == true)
    #expect(brain.requests.last?.earlier.contains(#"text "Cidade: Recife""#) == true)
  }

  /// Depois de mudar de tela, os números da primeira já não valem. O nome do item ainda diz qual era.
  @Test func aNumberFromTheFirstScreenStillFindsItsItem() async {
    let site = Site(clients), brain = FakeBrain([[.step(.clickRef(101)), .step(.click("Voltar")), .step(.clickRef(102)), .look], [.done("Ok.")]])
    #expect(await engine(site, brain).run("vê quem deve mais") == .done("Ok."))
    #expect(await site.path == ["Ana", "Voltar", "Bruno"])
  }

  /// Salvar redesenha a página, e o "Voltar" que ele tinha visto já não é o que está lá.
  @Test func aRedrawnPageDoesNotLoseTheNextButton() async {
    let form = [ScreenElement(ref: 1, role: "radio", label: "Urgente"), button(2, "Salvar"), button(3, "Voltar")]
    let site = Site(clients.merging(["Ficha": form, "Salvar": [text(4, "Salvo")] + form]) { $1 }, start: "Ficha")
    let brain = FakeBrain([[.step(.clickRef(101)), .step(.clickRef(102)), .step(.clickRef(103)), .step(.click("Bruno")), .look], [.done("Ok.")]])
    #expect(await engine(site, brain).run("vê quem deve mais") == .done("Ok."))
    #expect(await site.path == ["Urgente", "Salvar", "Voltar", "Bruno"])
    #expect(brain.requests.count == 2)
  }

  /// Eram dois iguais e sobrou um. Não dá para saber qual, então quem decide é o modelo, olhando de novo.
  @Test func neverGuessesBetweenTwinsThatChanged() async {
    let site = Site(["Lista": [button(1, "Arquivar"), button(2, "Arquivar")], "Arquivar": [button(1, "Arquivar")]])
    let brain = FakeBrain([[.step(.clickRef(101)), .step(.clickRef(102)), .done("Os dois.")], [.done("Só um.")]])
    #expect(await engine(site, brain).run("tira os dois daqui") == .done("Só um."))
    #expect(await site.path == ["Arquivar"])
    #expect(brain.requests.last?.failures == 0)
  }

  /// Ler a tela custa tempo. Marcar opções e preencher campos não troca de página.
  @Test func readsTheScreenAgainOnlyAfterAButton() async {
    let form = [ScreenElement(ref: 1, role: "field", label: "Nome"), ScreenElement(ref: 2, role: "radio", label: "Urgente"), button(3, "Mais"), button(4, "Salvar")]
    let site = Site(["Lista": form]), brain = FakeBrain([[.step(.fill(ref: 101, text: "Ana")), .step(.clickRef(102)), .step(.clickRef(103)), .step(.clickRef(103)), .done("Ok.")]])
    #expect(await engine(site, brain).run("faz o cadastro") == .done("Ok. Falta salvar."))
    #expect(await site.path == ["Nome", "Urgente", "Mais", "Mais"])
    #expect(await site.reads == 1)
    // Um botão que não muda nada à vista não impede o próximo.
    let next = Site(["Lista": form]), save = FakeBrain([[.step(.clickRef(103)), .step(.clickRef(103)), .step(.clickRef(104)), .done("Ok.")]])
    #expect(await engine(next, save).run("faz o cadastro") == .done("Ok."))
    #expect(await next.path == ["Mais", "Mais", "Salvar"])
  }

  @Test func waitsForASlowScreen() async {
    let site = Site(clients, delay: 4), brain = FakeBrain([[.step(.clickRef(101)), .step(.click("Voltar")), .step(.click("Bruno")), .look], [.done("Ok.")]])
    #expect(await engine(site, brain, patience: .milliseconds(400)).run("vê quem deve mais") == .done("Ok."))
    #expect(await site.path == ["Ana", "Voltar", "Bruno"])
  }

  /// O caminho andou até ali, então quem segue é o modelo rápido, já com a tela em que parou.
  @Test func aNameThatIsNotThereGoesBackToTheModel() async {
    let site = Site(clients), brain = FakeBrain([[.step(.clickRef(101)), .step(.click("Salvar")), .step(.click("Voltar"))], [.done("Ok.")]])
    #expect(await engine(site, brain).run("vê quem deve mais") == .done("Ok."))
    #expect(await site.path == ["Ana"])
    #expect(brain.requests.last?.history.last?.hasPrefix("falhou: clicar em “Salvar”") == true)
    #expect(brain.requests.last?.failures == 0)
    #expect(brain.requests.last?.snapshot.elements.contains { $0.label == "Deve 320" } == true)
  }

  @Test func fillsAFieldOnTheNextScreen() async {
    let site = Site(["Lista": [button(1, "Carla")], "Carla": [ScreenElement(ref: 1, role: "field", label: "Observação"), button(2, "Salvar")]])
    let brain = FakeBrain([[.step(.clickRef(101)), .step(.fillField(name: "Observação", text: "liga amanhã", replaces: true)), .step(.click("Salvar")), .done("Salvei.")]])
    #expect(await engine(site, brain).run("escreve na Carla que eu ligo amanhã") == .done("Salvei."))
    #expect(await site.path == ["Carla", "Observação", "Salvar"])
    #expect(await site.written == ["liga amanhã"])
  }

  /// Sem ver se a caixa já está marcada, um clique pode desmarcar o que você quer marcado.
  @Test func neverFlipsACheckboxItHasNotSeen() async {
    let site = Site(["Lista": [button(1, "Ana")], "Ana": [ScreenElement(ref: 1, role: "checkbox", label: "Urgente", value: "checked")]])
    let brain = FakeBrain([[.step(.clickRef(101)), .step(.click("Urgente")), .done("Marquei.")], [.done("Já estava.")]])
    #expect(await engine(site, brain).run("a Ana agora é urgente") == .done("Já estava."))
    #expect(await site.path == ["Ana"])
  }

  /// A página se redesenhou, mas a caixa está como a IA viu: o clique faz o que ela planejou.
  @Test func clicksACheckboxThatIsStillAsItWasSeen() async {
    func path(whenItIs value: String) async -> [String] {
      func page(_ value: String) -> [ScreenElement] { [button(1, "Criar pasta"), ScreenElement(ref: 2, role: "checkbox", label: "fatura.pdf", value: value)] }
      let site = Site(["Lista": page("unchecked"), "Criar pasta": page(value)])
      _ = await engine(site, FakeBrain([[.step(.clickRef(101)), .step(.click("fatura.pdf")), .done("Marquei.")], [.done("Ok.")]])).run("cria a pasta e separa a fatura")
      return await site.path
    }
    #expect(await path(whenItIs: "unchecked") == ["Criar pasta", "fatura.pdf"])
    #expect(await path(whenItIs: "checked") == ["Criar pasta"])
  }

  /// Na página seguinte, a caixa de mesmo nome é de outra pessoa: o clique tiraria a marca que ela já tem.
  @Test func aCheckboxOfTheSameNameOnAnotherPageWasNotSeen() async {
    func page(_ name: String) -> [ScreenElement] {
      [button(1, "Próximo"), ScreenElement(ref: 2, role: "text", label: name), ScreenElement(ref: 3, role: "checkbox", label: "Urgente", value: "checked")]
    }
    let site = Site(["Lista": page("Ana"), "Próximo": page("Bruno")])
    _ = await engine(site, FakeBrain([[.step(.clickRef(101)), .step(.click("Urgente")), .done("Marquei.")], [.done("Ok.")]])).run("a próxima também é urgente")
    #expect(await site.path == ["Próximo"])
  }

  /// A trava vale igual no meio do caminho: decide pelo botão que está na tela.
  @Test func asksBeforeSendingOnTheNextScreen() async {
    let site = Site(["Lista": [button(1, "Ana")], "Ana": [button(1, "Enviar"), button(2, "Voltar")]]), answers = Answers(false)
    let brain = FakeBrain([[.step(.clickRef(101)), .step(.click("Enviar")), .done("Enviei.")]])
    #expect(await engine(site, brain, answers).run("responde a Ana") == .declined)
    #expect(await site.path == ["Ana"])
    #expect(await answers.questions == ["Posso clicar em “Enviar”?"])
  }

  /// Um app de senhas aberto no caminho não pode ser lido para o modelo.
  @Test func stopsAtAPasswordManagerOnTheWay() async {
    let site = Site(["Lista": [button(1, "Senhas")], "Senhas": [text(1, "banco: 1234"), button(2, "Ver")]], apps: ["Senhas": "com.apple.Passwords"])
    let brain = FakeBrain([[.step(.clickRef(101)), .step(.click("Ver")), .look]])
    #expect(await engine(site, brain).run("abre o segundo") == .blocked)
    #expect(await site.path == ["Senhas"])
    #expect(brain.requests.count == 1)
  }

  /// Passar por muitas telas não é clicar sem parar no mesmo lugar.
  @Test func aLongWalkDoesNotAskIfItMayGoOn() async {
    let around: [PlanLine] = [.step(.click("Voltar")), .step(.click("Bruno"))], answers = Answers(true)
    let site = Site(clients), brain = FakeBrain([[.step(.clickRef(101))] + (0..<Engine.manyClicks).flatMap { _ in around } + [.look], [.done("Ok.")]])
    #expect(await engine(site, brain, answers).run("vê quem deve mais") == .done("Ok."))
    #expect(await site.path.count == 1 + 2 * Engine.manyClicks)
    #expect(await answers.questions.isEmpty)
  }

  @Test func aLineWithoutANumberGoesByName() throws {
    func read(_ line: String) throws -> [PlanLine] {
      var parser = PlanParser(elements: shop.elements)
      return try parser.feed(line + "\n")
    }
    #expect(try read(#"{"do":"click","name":"Voltar"}"#) == [.step(.click("Voltar"))])
    #expect(try read(#"{"do":"fill","name":"Observação","text":"oi"}"#) == [.step(.fillField(name: "Observação", text: "oi", replaces: true))])
    #expect(throws: InvalidPlanLine.self) { try read(#"{"do":"click"}"#) }
    #expect(throws: InvalidPlanLine.self) { try read(#"{"do":"click","name":" "}"#) }
    #expect(throws: InvalidPlanLine.self) { try read(#"{"do":"click","name":"Mais","from":1,"to":3}"#) }
  }

  // MARK: - O que fica de uma tela para a outra

  /// Uma tarefa de vinte telas não é uma tarefa que deu errado.
  @Test func aLongTaskGoesOnWhileItWorks() async {
    let steps: [[PlanLine]] = (0..<25).map { [.step(.type("\($0)")), .look] }
    let brain = FakeBrain(steps + [[.done("Pronto.")]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run("faz tudo isso") == .done("Pronto. Falta salvar."))
  }

  @Test func aNoteIsKeptForTheNextScreens() async {
    let brain = FakeBrain([[.note("Ana deve 320"), .step(.key("space")), .look], [.note("Bruno deve 1180"), .done("O Bruno.")]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run("vê quem deve mais") == .done("O Bruno."))
    #expect(brain.requests.last?.history.prefix(2) == ["anotado: Ana deve 320", "apertar space"])
  }

  private func page(_ title: String, _ texts: [String]) -> Snapshot {
    Snapshot(appID: "local.loja", appName: "Loja", windowTitle: title, elements: [button(1, "Voltar")] + texts.enumerated().map { text($0 + 2, $1) })
  }

  /// Numa medição, ele inventou um telefone: o de verdade tinha ficado na tela anterior.
  @Test func whatWasOnTheEarlierScreensGoesAlong() async {
    let first = page("Bruno", ["Telefone: 81 3455-9021", "Cidade: Olinda"]), second = page("Carla", ["Telefone: 81 3090-7714", "Cidade: Olinda"])
    let brain = FakeBrain([[.step(.openApp("Notas")), .look], [.done("Copiei.")]])
    #expect(await engine(FakeHands([first, second]), brain).run("copia o telefone do Bruno para a Carla") == .done("Copiei."))
    #expect(brain.requests.first?.earlier == [])
    #expect(brain.requests.map(\.screens) == [0, 1])
    // Sem número, porque dali já não dá para clicar, e sem o botão que ainda está à vista. Texto igual fica: a cidade é a dele também.
    #expect(brain.requests.last?.earlier == [Self.mark, #"app "Loja" window "Bruno""#, #"text "Telefone: 81 3455-9021""#, #"text "Cidade: Olinda""#])
  }

  @Test func theMenuOfTheSiteIsNotToldAgainForEachPage() {
    func page(_ middle: [ScreenElement], menu: Int = 10, footer: Int = 9) -> Snapshot {
      let top = (0..<menu).map { ScreenElement(ref: $0 + 1, role: $0 % 2 == 0 ? "link" : "text", label: "menu \($0)") }, bottom = (0..<footer).map { ScreenElement(ref: 500 + $0, role: "text", label: "rodapé \($0)") }
      return Snapshot(appID: "a", appName: "Loja", elements: top + middle + bottom)
    }
    func client(_ name: String, _ state: String) -> [ScreenElement] {
      [ScreenElement(ref: 100, role: "text", label: name), ScreenElement(ref: 101, role: "text", label: "Recife"), ScreenElement(ref: 102, role: "radio", label: "Urgente", value: state)]
    }
    let ana = [#"text "Ana Lima""#, #"text "Recife""#, #"radio "Urgente" = "checked""#]
    let same = [#"app "Loja""#, "starts with the same 10 items as <screen>"] + ana + ["ends with the same 9 items as <screen>"]
    #expect(page(client("Bruno Reis", "checked")).memory(of: [page(client("Ana Lima", "checked"))]) == same)
    let short = page(client("Bruno Reis", "checked"), menu: 4, footer: 3).memory(of: [page(client("Ana Lima", "checked"), menu: 4, footer: 3)])
    #expect(short.contains(#"text "menu 1""#) && short.contains(#"text "rodapé 0""#) && !short.contains { $0.contains("same") })
    let onlyMenu = page([], footer: 0), written = page([ScreenElement(ref: 100, role: "field", label: "Nome", value: "Ana")])
    #expect(onlyMenu.memory(of: [written]).contains(#"field "Nome" = "Ana""#))
    #expect(written.memory(of: [onlyMenu]).isEmpty)
  }

  @Test func theSameScreenIsRememberedOnce() {
    let list = page("Lista", ["Ana", "Bruno"]), ana = page("Ana", ["Deve 320"])
    #expect(page("Agora", []).memory(of: [list, ana, list]) == ana.memoryLines + list.memoryLines)
    #expect(list.memory(of: [list, ana, list]) == ana.memoryLines)
  }

  @Test func theStateOfEachPageIsRemembered() {
    func card(_ name: String, _ state: String) -> Snapshot {
      let items = [button(1, "Voltar"), ScreenElement(ref: 2, role: "radio", label: "Urgente", value: state), ScreenElement(ref: 3, role: "field", label: "Recado"), ScreenElement(ref: 4, role: "field", label: "Cidade", value: "Olinda")]
      return Snapshot(appID: "local.loja", appName: "Loja", windowTitle: name, elements: items)
    }
    func kept(_ name: String, _ state: String) -> [String] { [#"app "Loja" window "\#(name)""#, #"radio "Urgente" = "\#(state)""#, #"field "Cidade" = "Olinda""#] }
    let memory = card("Rui", "checked").memory(of: [card("Ana", "checked"), card("Bruno", "unchecked"), card("Carla", "checked")])
    #expect(memory == kept("Ana", "checked") + kept("Bruno", "unchecked") + kept("Carla", "checked"))
  }

  private static let mark = "the user was on this screen when they made the request:"

  @Test func theScreenWhereTheUserSpokeIsMarked() {
    let list = page("Lista", ["Ana", "Bruno"]), ana = page("Ana", ["Deve 320"]), now = page("Agora", [])
    #expect(now.memory(of: [list, ana], saidOn: list) == [Self.mark] + list.memoryLines + ana.memoryLines)
    #expect(now.memory(of: [list, ana, list], saidOn: list) == ana.memoryLines + [Self.mark] + list.memoryLines)
    #expect(list.memory(of: [list, ana], saidOn: list) == ana.memoryLines)
  }

  @Test func theScreenWhereTheUserSpokeStaysMarkedAllTheWay() async {
    let brain = FakeBrain([[.step(.click("Ana")), .look], [.step(.click("Voltar")), .step(.click("Bruno")), .look], [.done("Pronto.")]])
    _ = await engine(Site(clients), brain).run("esse primeiro não, vê o segundo")
    for request in brain.requests.dropFirst() {
      let place = request.earlier.firstIndex(of: Self.mark)
      #expect(place.map { request.earlier[$0 + 1] } == brain.requests[0].snapshot.memoryLines.first)
    }
  }

  @Test func onlyTheLatestScreensFit() {
    let pages = (0..<30).map { number in page("Página \(number)", (0..<100).map { "linha \($0) da página \(number)" }) }
    let lines = page("Agora", []).memory(of: pages)
    #expect(lines.joined().count <= Snapshot.longestMemory)
    #expect(lines.contains { $0.contains("página 29") })
    #expect(!lines.contains { $0.contains("página 3\"") })
    // A mais antiga primeiro, como foi lida.
    #expect(lines.last?.contains("página 29") == true)
  }

  @Test func theMarkStaysWhenOnlyTheLatestScreensFit() throws {
    let pages = (0..<30).map { number in page("Página \(number)", (0..<100).map { "linha \($0) da página \(number)" }) }
    let last = try #require(pages.last), lines = page("Agora", []).memory(of: pages, saidOn: last)
    #expect(zip(lines, lines.dropFirst()).filter { $0.0 == Self.mark }.map(\.1) == [last.memoryLines[0]])
  }

  @Test func aScreenWithoutRoomForAnyLineIsLeftOut() {
    let first = page("Lista", [String(repeating: "a", count: 43)])
    let room = Snapshot.longestMemory - Self.mark.count - first.memoryLines[0].count - page("Ana", []).memoryLines[0].count
    let last = page("Ana", Array(repeating: String(repeating: "b", count: 43), count: room / 50 - 1) + [String(repeating: "c", count: 43 + room % 50)])
    #expect(page("Agora", []).memory(of: [first, last], saidOn: first) == last.memoryLines)
  }

  // MARK: - Conferir antes de dizer que terminou

  /// Numa medição, metade dos erros foi dizer "pronto" sem salvar ou com um item faltando.
  @Test func checksALongTaskBeforeSayingItIsFinished() async {
    let brain = FakeBrain([[.step(.key("space")), .look], [.step(.key("tab")), .done("Respondi a Ana.")], [.step(.key("space")), .done("Respondi as duas.")], [.done("Tudo certo.")]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run("responde as duas") == .done("Tudo certo."))
    #expect(brain.requests.map(\.claim) == [nil, nil, "Respondi a Ana.", "Respondi as duas."])
    #expect(brain.requests.map(\.screens) == [0, 1, 2, 3])
    #expect(brain.requests[2].failures == 0)
  }

  @Test func aTaskThatGoesSmoothlyIsNeverInDoubt() async {
    let brain = FakeBrain([[.step(.click("Ana")), .look], [.step(.click("Voltar")), .look], [.step(.click("Bruno")), .look], [.done("Os dois são de Recife.")]])
    #expect(await engine(Site(clients), brain).run("vê de onde são os dois clientes") == .done("Os dois são de Recife."))
    #expect(brain.requests.map(\.isInDoubt) == [false, false, false, false])
  }

  @Test func checkingWhatWasSaidGoesWithCare() async {
    let brain = FakeBrain([[.step(.click("Ana")), .look], [.step(.click("Voltar")), .done("A Ana é de Recife.")], [.done("Recife.")]])
    #expect(await engine(Site(clients), brain).run("vê de onde é a Ana") == .done("Recife."))
    #expect(brain.requests.map(\.claim) == [nil, nil, "A Ana é de Recife."])
    #expect(brain.requests.map(\.isInDoubt) == [false, false, true])
  }

  @Test func anOrderTheStrongModelConfirmedIsNoLongerInDoubt() async {
    let brain = FakeBrain([[.step(.click("Ana")), .look], [.step(.click("Ana")), .look], [.done("A Ana é de Recife.")]])
    #expect(await engine(Site(clients), brain).run("o Bruno já pagou abre a ficha da Ana e vê de onde ela é") == .done("A Ana é de Recife."))
    #expect(brain.requests.count == 3)
    #expect(brain.requests.map(\.failures) == [0, 1, 0])
    #expect(brain.requests.map(\.isInDoubt) == [false, true, false])
  }

  @Test func untilTheStrongModelActsTheOrderIsStillInDoubt() async {
    let brain = FakeBrain([[.step(.click("Ana")), .look], [.look], [.step(.click("Ana")), .look], [.done("A Ana é de Recife.")]])
    #expect(await engine(Site(clients), brain).run("o Bruno já pagou abre a ficha da Ana e vê de onde ela é") == .done("A Ana é de Recife."))
    #expect(brain.requests.prefix(3).map(\.isInDoubt) == [false, true, true])
    #expect(brain.requests.prefix(3).map(\.failures) == [0, 1, 1])
  }

  @Test func aDoubtAboutWhichItemLastsUntilTheEnd() async {
    let pages = ["Lista": [button(1, "Ana Lima"), button(2, "Ana Souza")], "Ana Lima": [text(1, "Ana Lima"), text(2, "Cidade: Recife")]]
    let brain = FakeBrain([[.step(.clickRef(101)), .look], [.step(.click("Ana Lima")), .look], [.done("Abri a ficha da Ana Lima.")]])
    #expect(await engine(Site(pages), brain).run("abre a Ana") == .done("Abri a ficha da Ana Lima."))
    #expect(brain.requests.map(\.isInDoubt) == [false, true, true])
  }

  @Test func onceTheScreenDoesNotReactTheRestGoesWithCare() async {
    var pages = clients
    pages["Ana"]?.append(button(5, "Salvar"))
    let brain = FakeBrain([[.step(.click("Ana")), .look], [.step(.click("Salvar")), .look], [.step(.click("Voltar")), .look], [.done("Salvei a Ana.")]])
    #expect(await engine(Site(pages), brain).run("salva a ficha dos dois clientes") == .done("Salvei a Ana."))
    #expect(brain.requests.map(\.isInDoubt) == [false, false, true, true])
  }

  private static let alreadyOpen = ["Lista": [button(1, "Clientes"), button(2, "Ana"), button(3, "Continuar"), ScreenElement(ref: 4, role: "field", label: "Busca"), ScreenElement(ref: 5, role: "field", label: "Recado")], "Ana": [text(1, "Recife")]]

  @Test(arguments: [[PlanLine.step(.click("Clientes"))], [.step(.fillField(name: "Busca", text: "Ana", replaces: true)), .step(.click("Clientes"))]])
  func openingWhatIsAlreadyOpenIsADoubtForOnlyOneAnswer(_ first: [PlanLine]) async {
    let brain = FakeBrain([first + [.look], [.step(.click("Ana")), .look], [.done("A Ana é de Recife.")]])
    #expect(await engine(Site(Self.alreadyOpen), brain).run("abre a lista de clientes e vê de onde é a Ana") == .done("A Ana é de Recife."))
    #expect(brain.requests.map(\.isInDoubt) == [false, true, false])
  }

  @Test(arguments: [[PlanLine.step(.click("Continuar"))], [.step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .step(.click("Clientes"))], [.step(.key("return"))]])
  func onceSomethingWasChangedAStillScreenIsADoubtUntilTheEnd(_ first: [PlanLine]) async {
    let brain = FakeBrain([first + [.look], [.step(.click("Ana")), .look], [.done("A Ana é de Recife.")], [.done("A Ana é de Recife.")]])
    #expect(await engine(Site(Self.alreadyOpen), brain).run("abre a lista de clientes e vê de onde é a Ana") == .done("A Ana é de Recife."))
    #expect(brain.requests.prefix(3).map(\.isInDoubt) == [false, true, true])
  }

  private static let inbox: [String: [ScreenElement]] = [
    "Lista": [button(1, "Mensagens"), button(2, "Ana Lima"), button(3, "Enviar")],
    "Mensagens": [button(1, "Ana Lima: Orçamento"), button(3, "Enviar")],
    "Ana Lima: Orçamento": [text(1, "Quanto custa?"), button(2, "Responder")],
  ]

  @Test func whatWasOnlyOnTheScreenBeforeIsNotADoubt() async {
    let brain = FakeBrain([[.step(.clickRef(101)), .step(.clickRef(102))], [.step(.click("Ana Lima: Orçamento")), .look], [.done("Abri a mensagem da Ana.")]])
    #expect(await engine(Site(Self.inbox), brain).run("abre a mensagem que a cliente mandou") == .done("Abri a mensagem da Ana."))
    #expect(brain.requests.map(\.isInDoubt) == [false, false, false])
    #expect(brain.requests.map(\.failures) == [0, 0, 0])
    #expect(brain.requests[1].history == ["clicar em “Mensagens”", "falhou: clicar em “Ana Lima”."])
  }

  @Test(arguments: [Step.click("Zeca"), .clickRef(103)]) func anyOtherFailureAfterTheScreenChangedIsStillADoubt(_ step: Step) async {
    let brain = FakeBrain([[.step(.clickRef(101)), .step(step)], [.step(.click("Ana Lima: Orçamento")), .look], [.done("Abri a mensagem da Ana.")]])
    #expect(await engine(Site(Self.inbox), brain).run("abre a mensagem que a cliente mandou, mas não envia nada") == .done("Abri a mensagem da Ana."))
    #expect(brain.requests.map(\.isInDoubt) == [false, true, true])
  }

  @Test func neverChecksForever() async {
    let brain = FakeBrain([[.step(.key("space")), .look], [.step(.key("space")), .done("Pronto.")]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run("responde as duas") == .done("Pronto."))
    #expect(brain.requests.count == 2 + Engine.mostChecks)
  }

  /// Um pedido de uma resposta só, ou que terminou olhando a tela, não espera por uma conferência.
  @Test func aShortRequestIsNotCheckedAgain() async {
    let short = FakeBrain([[.step(.key("space")), .done("Pronto.")]])
    #expect(await engine(FakeHands([shop]), short, patience: .zero).run("faz o próximo passo para mim") == .done("Pronto."))
    #expect(short.requests.count == 1)
    let looked = FakeBrain([[.step(.key("space")), .look], [.done("Salvou.")]])
    #expect(await engine(FakeHands([shop]), looked, patience: .zero).run("vê se salvou") == .done("Salvou."))
    #expect(looked.requests.count == 2)
  }

  @Test(arguments: ["Abri o Chrome. Vou procurar o Coco Bambu.", "Abri o Chrome e vou procurar o Coco Bambu", "Agora vou procurar o restaurante.", "Vou abrir a página."])
  func aPromiseIsNotTheEnd(summary: String) async {
    let brain = FakeBrain([[.step(.key("space")), .done(summary)], [.step(.key("tab")), .done("Procurei.")], [.done("Procurei.")]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run("faz o próximo passo para mim") == .done("Procurei."))
    #expect(brain.requests[1].claim == summary)
    #expect(brain.requests[1].isInDoubt)
  }

  @Test(arguments: ["Abri a Calculadora; faça a conta de 1475,60 menos 235,60.", "Abri a Calculadora, digite 1475,60 menos 235,60.", "Está aberta e agora digite a conta.", "Preencha os dois campos e me avise.", "A Calculadora está aberta e calcule o total."])
  func aDoneThatHandsTheWorkBackIsLookedAtAgain(_ returned: String) async {
    let brain = FakeBrain([[.step(.openApp("Notas")), .done(returned)], [.step(.key("tab")), .done("Fiz a conta.")], [.done("Fiz a conta.")]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run("na loja, tira o imposto de 235,60 do total de 1475,60") == .done("Fiz a conta."))
    #expect(brain.requests.map(\.claim).prefix(2) == [nil, returned])
  }

  @Test(arguments: ["Tentei salvar de novo, mas a tela mostrou sem conexão; confira a internet e tente mais tarde.", "Escrevi “Faça o pedido” na observação.", "A mensagem pede que você faça o pedido e escreva aceito.", "Fiz a conta: 1240.", "Marquei a Ana e a escolha dela foi salva."])
  func anAdviceIsNotWorkHandedBack(_ told: String) {
    #expect(!told.handsItBack)
  }

  @Test func howItIsDoneMayBeTold() async {
    let brain = FakeBrain([[.step(.openApp("Notas")), .done("Clique em Salvar e escolha a pasta.")]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run("como eu faço para salvar nas Notas?") == .done("Clique em Salvar e escolha a pasta."))
    #expect(brain.requests.allSatisfy { $0.claim == nil })
  }

  @Test(arguments: ["Marquei o Bruno. A Elisa também está entre eles, então falta marcá-la.", "Marquei o Bruno e ainda falta marcar a Elisa.", "Faltou abrir a Elisa.", "Faltam preencher dois campos.",
                    "Preenchi o pedido. A quantidade não aparece na tela.", "Marquei o Bruno, mas não achei a Elisa."])
  func aDoneThatAdmitsALackIsLookedAtAgain(_ admitted: String) async {
    let brain = FakeBrain([[.step(.key("cmd+s")), .look], [.done(admitted)], [.step(.key("tab")), .done("Marquei os dois.")], [.done("Marquei os dois.")]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run("marca quem deve mais de mil") == .done("Marquei os dois."))
    #expect(brain.requests.map(\.claim)[..<3] == [nil, nil, admitted])
  }

  private static let onlyTheFirst: [[PlanLine]] = [[.step(.clickRef(101)), .look], [.step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .step(.click("Salvar")), .look]]

  @Test(arguments: ["Anotei no recado da Ana (deve 320) e do Bruno.", "Só a Ana foi anotada, falta o Bruno.", "Anotei no recado da Ana e salvei, mas o Bruno ainda não."])
  func aDoneThatListsSomeoneNeverOpenedIsLookedAtAgain(_ claimed: String) async {
    let brain = FakeBrain(Self.onlyTheFirst + [[.done(claimed)], [.step(.click("Voltar")), .step(.click("Bruno")), .look], [.done("Anotei nos dois.")]])
    #expect(await engine(Site(Self.cards), brain).run("anota ligar no recado da Ana e do Bruno") == .done("Anotei nos dois."))
    #expect(brain.requests.map(\.claim)[..<4] == [nil, nil, nil, claimed])
  }

  @Test func aDoneThatListsSomeoneIsLookedAtOnce() async {
    let claimed = "Anotei no recado da Ana e do Bruno.", brain = FakeBrain(Self.onlyTheFirst + [[.done(claimed)]])
    #expect(await engine(Site(Self.cards), brain).run("anota ligar no recado da Ana e do Bruno") == .done(claimed))
    #expect(brain.requests.map(\.claim) == [nil, nil, nil, claimed])
  }

  @Test(arguments: ["Anotei no recado da Ana; o Bruno ficou de fora.", "Anotei no recado da Ana o que o Bruno deve.", "A Ana deve mais que o Bruno, e anotei isso.", "Anotei no recado da Ana e salvei.",
                    "Anotei no recado da Ana. O Bruno ainda não pagou.", "Anotei no recado da Ana, sem falta."])
  func whoIsOnlyMentionedWasNotForgotten(_ summary: String) async {
    let brain = FakeBrain(Self.onlyTheFirst + [[.done(summary)]])
    #expect(await engine(Site(Self.cards), brain).run("anota ligar no recado da Ana") == .done(summary))
    #expect(brain.requests.allSatisfy { $0.claim == nil })
  }

  @Test(arguments: [
    ("Fiz a Ana; falta Bruno Reis e Elisa Prado.", true), ("Falta só a Elisa.", true), ("Ainda faltou o Bruno, que deve 90.", true), ("Marquei a Ana, a Elisa ainda não.", true),
    ("Não falta a Elisa.", false), ("Falta a Elisa responder.", false), ("A Elisa ainda não respondeu.", false), ("Falta Enviar.", false), ("Falta paciência.", false), ("Anotei “falta a Elisa”.", false),
  ])
  func aLackMayBeSomeone(_ summary: String, _ isLacking: Bool) {
    let list = Snapshot(appID: "local.site", appName: "Site", elements: ["Ana Lima", "Bruno Reis", "Elisa Prado", "Enviar"].enumerated().map { ScreenElement(ref: $0.offset + 1, role: "button", label: $0.element) })
    #expect(summary.admitsALack(besides: Restrictions("marca os três, mas não envia"), on: [list]) == isLacking)
  }

  @Test(arguments: [
    ("Marquei Bruno Reis (R$ 1.180,00) e Elisa Prado (R$ 1.990,00).", true), ("Marquei Bruno Reis, R$ 1180,00, e Elisa Prado, R$ 1990,00.", true), ("Marquei a Elisa, o Bruno e o Davi.", true), ("Marquei o Bruno. A Elisa já estava marcada.", false),
    ("Copiei o telefone do Bruno para a Elisa.", false), ("Anotei “Bruno e Elisa” na lista.", false), ("Bruno deve mais que Elisa.", false),
    ("Somei Bruno Reis (R$ 1.180,00) e Elisa Prado (R$ 1.990,00): R$ 3.170,00.", false), ("Somei o que Bruno Reis e Elisa Prado, de Natal, devem.", false), ("Somei R$ 1180,00 do Bruno e R$ 1990,00 da Elisa Prado.", false),
    ("A soma do Bruno e da Elisa ficou na observação.", false), ("Comparei o Bruno e a Elisa e anotei.", false), ("Somei tudo e marquei o Bruno e a Elisa.", true),
  ])
  func namesInTheSameList(_ summary: String, _ areListed: Bool) {
    let bruno = ItemName(words: ["bruno", "reis"], least: 1), elisa = ItemName(words: ["elisa", "prado"], least: 1)
    #expect(summary.lists(bruno, with: elisa) == areListed)
    #expect(summary.lists(elisa, with: bruno) == areListed)
  }

  @Test(arguments: [
    ("Marquei a Ana e o Bruno, os clientes de Olinda.", false), ("Marquei a Ana, o Bruno e as mensagens deles.", false), ("Marquei a Ana, o Bruno e a Elisa.", true), ("Marquei a Ana e notas.txt.", true), ("Abri a Ana e Mensagens.", true),
  ])
  func aCommonWordIsNotTheNameOfAnItem(_ summary: String, _ isUntouched: Bool) {
    let labels = ["Clientes", "Mensagens", "Ana Lima", "Bruno Reis", "Elisa Prado", "notas.txt"]
    let screen = Snapshot(appID: "local.site", appName: "Site", elements: labels.enumerated().map { ScreenElement(ref: $0.offset + 1, role: "button", label: $0.element) })
    #expect(summary.listsUntouched(after: ["clicar em “Ana Lima”", "clicar em “Bruno Reis”"], on: [screen]) == isUntouched)
  }

  @Test(arguments: [
    ("Marquei o Bruno e a Carla.", true), ("Marquei Bruno Reis, R$ 1.180,00, e Carla Dias.", true), ("Marquei o Bruno e a E\u{301}rica.", true), ("Marquei o Bruno e a Ana Lima.", false), ("Marquei o Bruno e a Elisa.", false),
    ("Marquei o Bruno e o Rui.", false), ("Marquei o Bruno e o Davi.", false), ("Escrevi o telefone do Bruno no da Carla.", false), ("O Bruno ficou marcado e a Carla não deve nada.", false),
  ])
  func onlyWhoIsInTheSameListWasClaimed(_ summary: String, _ isUntouched: Bool) {
    let items = [
      ("button", "Ana Lima"), ("button", "Ana Souza"), ("button", "Bruno Reis"), ("button", "Carla Dias"), ("button", "a receber"), ("tab", "Elisa Prado"), ("text", "Rui Melo"), ("field", "Davi Rocha"),
      ("button", "Érica Nunes"), ("text", "Bruno Reis"), ("field", "Bruno Reis"),
    ]
    let screen = Snapshot(appID: "local.site", appName: "Site", elements: items.enumerated().map { ScreenElement(ref: $0.offset + 1, role: $0.element.0, label: $0.element.1) })
    #expect(summary.listsUntouched(after: ["clicar em “Ana Lima”", "clicar em “Bruno Reis”"], on: [screen]) == isUntouched)
    #expect(!summary.listsUntouched(after: ["anotado: o Bruno deve mais"], on: [screen]))
  }

  private static let toured = "percorri e só li, sem mudar nada: “Ana Lima”, “Bruno Reis”. A tela de “Bruno Reis” ficou aberta"

  @Test(arguments: [
    ([toured, "clicar em “Urgente”", "clicar em “Salvar”"], true),
    ([toured, "clicar em “Urgente”", "clicar em “Salvar”", "clicar em “Voltar”", "clicar em “Ana Lima”", "clicar em “Urgente”"], false),
    ([toured, "clicar em “Voltar”", "clicar em “Ana Lima”", "clicar em “Urgente”"], true),
    ([toured, "clicar em “Ana Lima”", "preencher “Recado” com “oi”", "clicar em “Salvar”"], true),
    ([toured, "clicar em “Ana Lima”", "clicar em “Urgente”", "clicar em “Bruno Reis”", "clicar em “Urgente”"], false),
    (["clicar em “Ana Lima”", toured, "clicar em “Urgente”"], true),
    ([toured], false), ([toured, "rolar para baixo"], false),
    (["percorri e só li, sem mudar nada: “Bruno Reis”. A tela de “Bruno Reis” ficou aberta. Não achei como voltar à lista. Falta: “Ana Lima”", "clicar em “Urgente”", "clicar em “Início”", "clicar em “Ana Lima”", "clicar em “Urgente”"], false),
    (["percorri e só li, sem mudar nada: “Ana Lima”. “Bruno Reis” não abriu. Falta: “Bruno Reis”", "clicar em “Filtrar”", "clicar em “Bruno Reis”", "clicar em “Urgente”"], true),
    (["clicar em “Ana Lima”", "clicar em “Voltar”", "clicar em “Bruno Reis”", "clicar em “Urgente”"], true),
    (["clicar em “Ana Lima”", "apertar cmd+left", "clicar em “Bruno Reis”", "preencher “Recado” com “oi”"], true),
    (["clicar em “Ana Lima”", "rolar para baixo", "clicar em “Voltar à lista”", "clicar em “Bruno Reis”", "digitar “oi”"], true),
    (["clicar em “Ana Lima”", "preencher “Recado” com “oi”", "clicar em “Voltar”", "clicar em “Bruno Reis”", "digitar “oi”"], false),
    (["clicar em “+”", "clicar em “Ana Lima”", "clicar em “Urgente”"], true), (["clicar em “Ana Lima”", "clicar em “Urgente”", "clicar em “×”"], true),
    (["clicar em “Ana Lima”", "clicar em “Bruno Reis”"], false), (["clicar em “Ana Lima”", "clicar em “Bruno Reis”", "clicar em “Voltar”"], true),
  ])
  func openingToReadIsNotDoing(_ history: [String], _ isUntouched: Bool) {
    let screen = Snapshot(appID: "local.site", appName: "Site", elements: [button(1, "Ana Lima"), button(2, "Bruno Reis")])
    #expect("Marquei a Ana e o Bruno.".listsUntouched(after: history, on: [screen]) == isUntouched)
  }

  @Test(arguments: [
    ("Somei a Ana, o Bruno e a Elisa e anotei na ficha da Elisa.", false), ("Somei Ana Lima (R$ 320,00), Bruno Reis (R$ 1.180,00) e Elisa Prado (R$ 1.990,00) e anotei o total.", false),
    ("Somei os valores do Bruno e da Elisa.", false), ("Calculei quanto o Bruno e a Elisa devem.", false), ("Comparei o saldo do Bruno e da Elisa.", false), ("Somei as dívidas da Ana, do Bruno e da Elisa.", false),
    ("Somei a Ana e marquei o Bruno e a Elisa.", true), ("Marquei a Ana, o Bruno e a Elisa.", true), ("Somei tudo. Marquei o Bruno e a Elisa.", true), ("Anotei o valor no Bruno e na Elisa.", true),
  ])
  func addingUpIsNotDoing(_ summary: String, _ isUntouched: Bool) {
    let screen = Snapshot(appID: "local.site", appName: "Site", elements: [button(1, "Ana Lima"), button(2, "Bruno Reis"), button(3, "Elisa Prado")])
    #expect(summary.listsUntouched(after: ["clicar em “Elisa Prado”", "preencher “Observação” com “3490”"], on: [screen]) == isUntouched)
  }

  @Test func aDoneThatListsWhoWasOnlyReadIsLookedAtAgain() async {
    let claimed = "Anotei no recado da Ana e do Bruno."
    let write: [PlanLine] = [.step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .step(.click("Salvar"))]
    let brain = FakeBrain([[.tour(["Ana", "Bruno"])], write + [.look], [.done(claimed)], [.step(.click("Voltar")), .step(.click("Ana"))] + write + [.look], [.done("Anotei nos dois.")]])
    #expect(await engine(Site(Self.cards), brain).run("anota ligar no recado da Ana e do Bruno") == .done("Anotei nos dois."))
    #expect(brain.requests.prefix(4).map(\.claim) == [nil, nil, nil, claimed])
  }

  @Test func aPlaceNamedInTheOrderAndNeverOpenedIsLookedAtAgain() async {
    let pages = ["Lista": [button(1, "Nota fiscal"), button(2, "Calculadora")], "Nota fiscal": [text(1, "Cadeiras 549"), text(2, "Canetas 236"), button(3, "Calculadora")], "Calculadora": [button(1, "5"), text(2, "0")]]
    let claimed = "A soma dá 785."
    let brain = FakeBrain([[.step(.click("Nota fiscal")), .look], [.done(claimed)], [.step(.click("Calculadora")), .look], [.step(.click("5")), .look], [.done("Somei na calculadora: 785.")]])
    #expect(await engine(Site(pages), brain).run("na calculadora, soma as cadeiras e as canetas da nota fiscal") == .done("Somei na calculadora: 785."))
    #expect(brain.requests.map(\.claim) == [nil, nil, claimed, nil, nil])
  }

  @Test func aMessageThatWasNeverWrittenIsNotFinished() async {
    let claimed = "Abri a mensagem para o Bruno, mas não enviei."
    let write: [PlanLine] = [.step(.fillField(name: "Recado", text: "A loja não abre no sábado", replaces: true)), .step(.click("Salvar")), .look]
    let brain = FakeBrain([[.step(.click("Bruno")), .done(claimed)], write, [.done("Deixei salva a mensagem para o Bruno.")]])
    #expect(await engine(Site(Self.cards), brain).run("avisa o Bruno que a loja não abre no sábado, mas só deixa salvo") == .done("Deixei salva a mensagem para o Bruno."))
    #expect(brain.requests.map(\.claim) == [nil, claimed, nil])
  }

  @Test func whatCannotBeWrittenIsLookedAtOnlyOnce() async {
    let brain = FakeBrain([[.step(.click("Bruno")), .done("Abri a ficha do Bruno.")], [.done("Não há onde escrever para o Bruno.")]])
    #expect(await engine(Site(Self.cards), brain).run("avisa o Bruno que a loja não abre no sábado") == .done("Não há onde escrever para o Bruno."))
    #expect(brain.requests.count == 2)
  }

  @Test func aMessageThatWasWrittenIsNotLookedAtAgain() async {
    let brain = FakeBrain([[.step(.type("Chego às nove")), .done("Escrevi.")]])
    let page = Snapshot(appID: "local.loja", appName: "Loja", elements: [text(1, "Ana")])
    #expect(await engine(FakeHands([page]), brain, patience: .zero).run("responde que eu chego às nove") == .done("Escrevi."))
    #expect(brain.requests.count == 1)
  }

  @Test(arguments: [
    ("avisa o Bruno que a loja não abre no sábado", true), ("responde a Ana dizendo que o orçamento sai amanhã", true), ("manda uma mensagem para a Ana perguntando do prazo", true), ("escreve o total na observação", true),
    ("abre a ficha da Ana e anota ligar cedo", true), ("pode avisar a Ana que eu me atraso", true), ("preenche a cidade com Recife", true), ("me responde que horas são", false), ("me avisa que dia ela nasceu", false),
    ("diz para o Bruno que a loja não abre", true), ("fala pra Ana que eu chego às nove", true), ("anota um recado dizendo que ela ligou", true),
    ("manda o arquivo que eu baixei para a Ana", false), ("não escreve nada na observação", false), ("anota uma ideia", false), ("abre as notas e escreve", false), ("diz que dia é hoje", false), ("marca a Ana como urgente", false), ("abre a mensagem que diz respeito ao prazo", false), ("responde a pesquisa", false),
  ])
  func anOrderToWrite(_ said: String, _ asksForWords: Bool) {
    #expect(BrainRequest(utterance: said, snapshot: shop, history: []).asksForWords == asksForWords)
  }

  @Test func whatWasSaidLaterMayTakeTheWritingBack() {
    #expect(!BrainRequest(utterance: "avisa o Bruno que a loja não abre", snapshot: shop, history: [], later: ["não, deixa"]).asksForWords)
  }

  @Test(arguments: [("preencher “Recado” com “oi”", true), ("digitar “oi”", true), ("apertar cmd+v", true), ("mostrar “Salvar”: “guarda”", true), ("clicar em “Bruno”", false), ("falhou: digitar “oi”.", false), ("anotado: preencher o recado", false), ("apertar cmd+s", false)])
  func whatWasWritten(_ line: String, _ hasWritten: Bool) {
    #expect(["clicar em “Ana”", line].hasWritten == hasWritten)
  }

  @Test func anAnswerFromTheScreenThatIsOpenIsNotLookedAtAgain() async {
    let brain = FakeBrain([[.done("O total é 785.")]]), pages = ["Lista": [text(1, "Total 785"), button(2, "Vendas")]]
    #expect(await engine(Site(pages), brain).run("em vendas, quanto deu o total?") == .done("O total é 785."))
    #expect(brain.requests.count == 1)
  }

  @Test(arguments: [
    ("na calculadora, soma as cadeiras e as canetas", ["clicar em “Nota fiscal”"], true), ("na calculadora soma as cadeiras e as canetas", ["clicar em “Nota fiscal”"], true),
    ("agora na nota fiscal vê o total", ["clicar em “Calculadora”"], true), ("vê a nota fiscal e, na calculadora, soma tudo", ["clicar em “Nota fiscal”"], true),
    ("na calculadora, soma as cadeiras e as canetas", ["clicar em “Nota fiscal”", "anotado: falta somar na calculadora"], true),
    ("na calculadora, soma as cadeiras e as canetas", ["clicar em “Nota fiscal”", "clicar em “Calculadora”"], false), ("em Vendas, vê a melhor cidade", ["percorri e só li, sem mudar nada: “Ana”, “Vendas”"], false),
    ("em Vendas, vê a melhor cidade", ["clicar em “Nota fiscal”"], false), ("soma as cadeiras e as canetas", ["clicar em “Nota fiscal”"], false), ("na loja, vê o total da nota", ["clicar em “Nota fiscal”"], false),
    ("no recado, escreve oi", ["clicar em “Nota fiscal”"], false), ("na verdade, abre a nota fiscal", ["clicar em “Nota fiscal”"], false),
  ])
  func aPlaceThatWasSkipped(_ said: String, _ history: [String], _ isSkipped: Bool) {
    let screen = Snapshot(appID: "local.site", appName: "Site", windowTitle: "Loja: Vendas", elements: [button(1, "Nota fiscal"), button(2, "Calculadora"), button(3, "Vendas"), ScreenElement(ref: 4, role: "field", label: "Recado"), button(5, "Loja"), button(6, "")])
    #expect(BrainRequest(utterance: said, snapshot: screen, history: []).skipsThePlace(after: history, on: [screen]) == isSkipped)
  }

  @Test func theSameStepOnEachPageIsNotGoingInCircles() async {
    let pages = Dictionary(uniqueKeysWithValues: (0..<5).map { ("Lista" + String(repeating: " Próxima", count: $0), [button(1, "Próxima"), text(2, "Página \($0 + 1)")]) })
    let next: [PlanLine] = [.step(.click("Próxima")), .look], brain = FakeBrain([next, next, next, next, [.done("Cheguei na última.")]])
    #expect(await engine(Site(pages), brain).run("acha a última página dos pedidos") == .done("Cheguei na última."))
    #expect(brain.requests.count == 5)
    #expect(brain.requests.allSatisfy { $0.failures == 0 && !$0.history.contains { $0.contains("vez que") } })
  }

  @Test(arguments: [
    ("abrir Notas", false), ("apertar cmd+s", false), ("arrastar “Nota” até “Lixeira”", false), ("clicar em “Ana”", false), ("desenhar “aqui”", false), ("digitar “oi”", false), ("limpar os desenhos", false), ("mostrar “Salvar”", false),
    ("mostrei à pessoa: clicar em “Salvar”. Ela mexeu, e a tela mudou", false), ("parar de olhar", false), ("preencher “Recado” com “oi”", false), ("rolar para baixo", false), ("percorri e só li, sem mudar nada: “Ana”, “Bruno”. A tela de “Bruno” ficou aberta", true), ("rolei e achei “Total”", true),
  ])
  func whatWasTriedMayBeOnlyAReading(_ line: String, _ isOnlyReading: Bool) {
    let history = ["anotado: a Ana deve 320", "falhou: clicar em “Zeca”.", line, "“Ana” já está na tela, em “Ana Lima”"]
    #expect(history.whatWasTried == [line])
    #expect(history.tellsOnlyWhatWasRead == isOnlyReading)
  }

  @Test func goingInCirclesIsForTheStrongModel() async {
    let go: [PlanLine] = [.step(.click("Ana")), .look], back: [PlanLine] = [.note("falta ver"), .step(.click("Voltar")), .look]
    let brain = FakeBrain([go, back, go, back, go, back, [.done("Pronto.")]])
    #expect(await engine(Site(clients), brain).run("vê a ficha da Ana") == .done("Pronto."))
    #expect(brain.requests.map { $0.failures > 0 } == [false, false, false, false, false, true, true])
    #expect(brain.requests.last?.history.filter { $0.hasPrefix("é a 3ª vez") }.count == 2)
  }

  @Test func goingInCirclesDoesNotGoOnForever() async {
    let brain = FakeBrain([[.step(.key("space")), .look]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run("faz algo impossível").kind == "failed")
    #expect(brain.requests.count == Engine.maxFailures + 2)
  }

  private static let readThem: [PlanLine] = [.tour(["Ana", "Bruno"])]

  @Test func aChangeThatWasOnlyReadAboutIsLookedAtAgain() async {
    let summary = "Os dois já estavam marcados, então não mudei nada."
    let brain = FakeBrain([Self.readThem, [.done(summary)], [.step(.click("Voltar")), .step(.click("Ana")), .look], [.done("Marquei a Ana.")]])
    #expect(await engine(Site(clients), brain).run("marca os que devem mais de cem") == .done("Marquei a Ana."))
    #expect(brain.requests.map(\.claim)[..<3] == [nil, nil, summary])
    let sure = FakeBrain([Self.readThem, [.done(summary)], [.done(summary)]])
    #expect(await engine(Site(clients), sure).run("marca os que devem mais de cem") == .done(summary))
    #expect(sure.requests.count == 3)
  }

  @Test func readingIsEnoughForAQuestion() async {
    let brain = FakeBrain([Self.readThem, [.done("O Bruno.")]])
    #expect(await engine(Site(clients), brain).run("vê quem deve mais de cem") == .done("O Bruno."))
    #expect(brain.requests.count == 2)
  }

  @Test(arguments: [("quem ainda não acertou a conta?", "tab"), ("marca a Ana e me diz o que falta no cadastro dela", "cmd+s")])
  func whatIsLackingMayBeTheAnswer(_ said: String, _ key: String) async {
    let answer = "Falta preencher o telefone da Ana.", brain = FakeBrain([[.step(.key(key)), .look], [.done(answer)]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run(Heard(said)) == .done(answer))
    #expect(brain.requests.allSatisfy { $0.claim == nil })
  }

  @Test(arguments: ["Não falta marcar ninguém.", "Nada falta fazer aqui.", "Falta você clicar em Enviar.", "Anotei “falta pagar a luz”.", "Falta só enviar.", "Falta salvar.", "Escrevi o recado, falta salvá-lo.", "Falta enviá-la.", "Marquei os dois, sem faltar nenhum.", "Faltam 3 dias.", "Pronto."])
  func theseDoNotLackAnything(_ said: String) {
    #expect(!said.admitsALack(besides: Restrictions("responde a Ana, mas não envia")))
  }

  @Test(arguments: [
    "Pedido preenchido. A quantidade de três não aparece na tela e não finalizei.", "Preenchi o nome, mas não achei o campo do telefone.", "Marquei a Ana; não encontrei a Elisa.",
    "Fiz o pedido, mas não vi onde escolher a cor.", "Preenchi tudo, só não há campo para o bairro.", "Abri dois, não consegui abrir o terceiro.", "Escrevi a nota, não foi possível salvar.", "Não deu para marcar o Davi.",
    "Marquei os dois que devem, não achei o terceiro.",
  ]) func whatWasNotSeenIsLacking(_ said: String) {
    #expect(said.admitsALack(besides: Restrictions("arruma tudo")))
  }

  @Test(arguments: [
    "Tirei a urgência. A Ana não aparece mais como urgente.", "Marquei a Carla. Não encontrei nenhum outro.", "Marquei a Carla, não achei mais ninguém.", "Não vi nada de errado e salvei.", "A Elisa não há de reclamar.",
    "Salvei. A Ana não tem telefone.", "Anotei “não achei a chave”.", "Marquei a Ana, que não deu notícia.", "Salvei. Não vi outra pendência.",
    "Respondi à Ana que não deu para ir.", "Respondi à Ana que não vi o e-mail.", "Escrevi para o Bruno que não foi possível entregar hoje.", "Avisei a Elisa que não consegui falar com o banco.",
    "Coloquei na observação que o cliente não apareceu.", "Escrevi o recado dizendo que não tem como entregar na sexta.",
  ]) func whatIsNotThereIsNotALack(_ said: String) {
    #expect(!said.admitsALack(besides: Restrictions("arruma tudo")))
  }

  @Test func aMessageAboutSomethingMissingIsNotChecked() async {
    let form = Snapshot(appID: "local.site", appName: "Site", elements: [ScreenElement(ref: 2, role: "field", label: "Resposta")]), summary = "Respondi à Ana que não deu para ir."
    let brain = FakeBrain([[.step(.fill(ref: 2, text: "Não deu para ir")), .done(summary)]])
    #expect(await engine(FakeHands([form]), brain, patience: .zero).run("responde a Ana que não deu pra ir") == .done(summary))
    #expect(brain.requests.count == 1)
  }

  @Test(arguments: ["Escrevi “vou chegar às nove”.", "Respondi que vou amanhã.", "Coloquei Vou Viver no assunto.", "Pronto."])
  func whatWasWrittenIsNotAPromise(summary: String) async {
    let brain = FakeBrain([[.step(.key("space")), .done(summary)]])
    #expect(await engine(FakeHands([shop]), brain, patience: .zero).run("faz o próximo passo para mim") == .done(summary))
    #expect(brain.requests.count == 1)
  }

  // MARK: - Quando ele trava

  /// Uma pergunta para tudo. O modelo rápido desistia e perguntava o que bastava abrir para saber.
  @Test func theStrongerModelDecidesIfAQuestionIsNeeded() async {
    let solved = FakeBrain([[.ask("Onde vejo isso?")], [.done("Achei.")]])
    #expect(await engine(FakeHands([shop]), solved, patience: .zero).run("vê quem deve mais") == .done("Achei."))
    #expect(solved.requests.map(\.failures) == [0, 1])
    let unsure = FakeBrain([[.ask("Qual?")], [.ask("Qual dos dois?")]])
    #expect(await engine(FakeHands([shop]), unsure, patience: .zero).run("abre a conversa do João") == .asked("Qual dos dois?"))
  }

  /// Anotar não é fazer: ler e olhar de novo a mesma tela continua sendo ficar parado.
  @Test func aNoteAloneIsNotAStep() async {
    let brain = FakeBrain([[.note("nada aqui"), .look]])
    guard case .asked = await engine(FakeHands([shop]), brain, patience: .zero).run("vê quem deve mais") else {
      Issue.record("deveria perguntar")
      return
    }
    #expect(brain.requests.count == Engine.maxIdleLooks)
  }

  @Test func readsANote() throws {
    var parser = PlanParser()
    #expect(try parser.feed(#"{"do":"note","text":"Ana deve 320"}"# + "\n") == [.note("Ana deve 320")])
    #expect(throws: InvalidPlanLine.self) { try parser.feed(#"{"do":"note"}"# + "\n") }
  }

  @Test func aTourGoesBackWithTheKeyboardInABrowser() async {
    func page(_ title: String, _ items: [(role: String, label: String)]) -> Snapshot {
      Snapshot(appID: "com.google.Chrome", appName: "Chrome", windowTitle: title, elements: items.enumerated().map { ScreenElement(ref: $0.offset + 1, role: $0.element.role, label: $0.element.label) })
    }
    let list = page("Lista", [("button", "Ana"), ("button", "Bruno")])
    let browser = Browser([list, page("Ana", [("text", "Deve 320")]), list, page("Bruno", [("text", "Deve 1180")])])
    let brain = FakeBrain([[.tour(["Ana", "Bruno"])], [.done("O Bruno.")]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: browser, brain: brain, companion: Answers(true), patience: .milliseconds(20))
    #expect(await engine.run("me diz qual cliente deve mais") == .done("O Bruno."))
    #expect(await browser.performed == [.press(1), .key("cmd+left"), .press(2)])
  }

  @Test func aPromiseWithNothingDoneIsNotTheEndEither() async {
    let hands = FakeHands([Snapshot(appID: "local.loja", appName: "Loja", elements: [ScreenElement(ref: 1, role: "button", label: "Continuar")])])
    let brain = FakeBrain([[.done("Vou abrir a página.")], [.done("Vou abrir a página.")], [.step(.scroll(.down)), .done("Abri.")]])
    let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: Answers(true), patience: .zero)
    #expect(await engine.run("faz o próximo passo para mim") == .done("Abri."))
    #expect(brain.requests.map(\.claim) == [nil, nil, "Vou abrir a página."])
  }

  private let debtors = [
    "Lista": [button(1, "Ana"), button(2, "Bruno"), button(3, "Carla")],
    "Ana": [text(1, "Ana"), text(2, "Deve 320"), button(4, "Voltar")],
    "Bruno": [text(1, "Bruno"), text(2, "Deve 1180"), button(4, "Voltar")],
    "Carla": [text(1, "Carla"), text(2, "Deve 2450"), button(4, "Voltar")],
  ]

  @Test func readsTheTour() throws {
    var parser = PlanParser()
    #expect(try parser.feed(#"{"do":"tour","names":["Ana","Bruno"]}"# + "\n") == [.tour(["Ana", "Bruno"])])
    #expect(throws: InvalidPlanLine.self) { try parser.feed(#"{"do":"tour","names":["Ana"]}"# + "\n") }
    #expect(throws: InvalidPlanLine.self) { try parser.feed(#"{"do":"tour","names":["Ana"," "]}"# + "\n") }
  }

  @Test func aTourReadsEveryPageInOneAnswer() async {
    let site = Site(debtors, delay: 2), brain = FakeBrain([[.tour(["Ana", "Bruno", "Carla"])], [.done("Carla deve mais.")], [.done("Carla deve mais.")]])
    #expect(await engine(site, brain, patience: .seconds(3)).run("me diz qual cliente deve mais") == .done("Carla deve mais."))
    #expect(await site.path == ["Ana", "Voltar", "Bruno", "Voltar", "Carla"])
    let next = brain.requests[1]
    #expect(next.earlier.contains(#"text "Deve 320""#) && next.earlier.contains(#"text "Deve 1180""#))
    #expect(next.snapshot.elements.contains { $0.label == "Deve 2450" })
    #expect(next.history == ["percorri e só li, sem mudar nada: “Ana”, “Bruno”, “Carla”. A tela de “Carla” ficou aberta"])
    #expect(next.screens >= 2)
  }

  @Test func aTourWithNoWayBackSaysWhatIsLeft() async {
    var pages = debtors
    pages["Ana"] = [text(1, "Ana"), text(2, "Deve 320")]
    let site = Site(pages), brain = FakeBrain([[.tour(["Ana", "Bruno", "Carla"])], [.ask("Como eu volto?")], [.ask("Como eu volto?")]])
    _ = await engine(site, brain).run("me diz qual cliente deve mais")
    #expect(await site.path == ["Ana"])
    #expect(brain.requests[1].history == ["percorri e só li, sem mudar nada: “Ana”. A tela de “Ana” ficou aberta. Não achei como voltar à lista. Falta: “Bruno”, “Carla”"])
  }

  @Test func aTourDoesNotTouchWhatIsRisky() async {
    var pages = debtors
    pages["Lista"]?.append(button(5, "Excluir conta"))
    let site = Site(pages), companion = Answers(false), brain = FakeBrain([[.tour(["Ana", "Excluir conta"])]])
    #expect(await engine(site, brain, companion).run("me diz qual cliente deve mais") == .declined)
    #expect(await site.path == ["Ana", "Voltar"])
  }

  @Test func whatYouSayDuringATourIsHeard() async {
    let site = Site(debtors, delay: 3), followUps = FollowUps(), brain = FakeBrain([[.tour(["Ana", "Bruno", "Carla"])], [.done("Certo.")], [.done("Certo.")]])
    let run = Task { await engine(site, brain).run("me diz qual cliente deve mais", followUps: followUps) }
    await waitUntil { await site.path.count == 1 }
    followUps.add(Heard("só a Ana já basta"))
    _ = await run.value
    #expect(await site.path == ["Ana"])
    #expect(brain.requests[1].later == ["só a Ana já basta"])
  }

  private static let cards: [String: [ScreenElement]] = [
    "Lista": [button(1, "Ana"), button(2, "Bruno"), button(3, "Rui"), button(4, "Zuleica")],
    "Ana": [text(1, "Deve 320"), ScreenElement(ref: 2, role: "field", label: "Recado"), button(3, "Salvar"), button(4, "Voltar"), button(5, "Cobrança")],
    "Bruno": [text(1, "Deve 1180"), ScreenElement(ref: 2, role: "field", label: "Recado"), button(3, "Salvar"), button(4, "Voltar")],
    "Rui": [text(1, "Deve 75"), button(4, "Voltar")],
    "Cobrança": [ScreenElement(ref: 1, role: "field", label: "Texto"), button(2, "Salvar rascunho"), button(3, "Voltar para a ficha")], "Voltar para a ficha": [button(1, "Salvar"), button(2, "Voltar"), text(3, "Comprou ontem")],
    "Salvar": [text(1, "Cliente salvo"), button(3, "Salvar"), button(4, "Voltar")], "Salvar rascunho": [text(1, "Rascunho salvo"), button(2, "Salvar rascunho"), button(3, "Voltar para a ficha")],
    "Zuleica": [ScreenElement(ref: 1, role: "field", label: "Recado"), button(2, "Gravar"), button(3, "Voltar aos clientes")],
    "Gravar": [text(1, "Gravado agora"), button(2, "Gravar"), button(3, "Voltar aos clientes")], "Voltar aos clientes": [button(1, "Ana"), button(2, "Voltar")],
  ]

  @Test(arguments: ["Ana e Bruno receberam a cobrança.", "Os dois clientes (Ana e Bruno) estão com a cobrança."])
  func aTextThatWasForgottenForOneOfThemIsWritten(_ claimed: String) async throws {
    let note: [PlanLine] = [.step(.fillField(name: "Recado", text: "Olá", replaces: true)), .step(.click("Salvar"))]
    var pages = Self.cards
    pages["Bruno"]?.append(button(6, "Urgente"))
    let site = Site(pages), brain = FakeBrain([[.step(.clickRef(101))] + note + [.step(.click("Voltar")), .step(.click("Bruno")), .step(.click("Urgente")), .look], [.done(claimed)], note + [.look], [.done(claimed)], [.done(claimed)]])
    #expect(await engine(site, brain).run("escreve uma cobrança no recado de cada um dos dois") == .done(claimed))
    #expect(await site.path == ["Ana", "Recado", "Salvar", "Voltar", "Bruno", "Urgente", "Recado", "Salvar"])
    let checked = try #require(brain.requests.first { $0.claim != nil })
    #expect(checked.claim == claimed)
    #expect(checked.history.last == "falta: “Bruno” não recebeu texto nenhum. “Ana” recebeu.")
    #expect(brain.requests.last?.history.count { $0.hasPrefix("falta") } == 1)
  }

  @Test(arguments: [false, true]) func theSameButtonOfTheNextPageIsPressedWithoutLookingAgain(_ writes: Bool) async {
    let field = { (ref: Int, name: String) in ScreenElement(ref: ref, role: "field", label: name) }
    let site = Site(["Lista": [field(1, "Nome"), field(2, "Sobrenome"), field(3, "Apelido"), button(4, "Continuar")], "Continuar": [field(1, "Rua"), field(2, "Número"), field(3, "Cidade"), button(4, "Continuar")]])
    let words: [PlanLine] = writes ? [.step(.fillField(name: "Rua", text: "Palmas", replaces: true))] : []
    let brain = FakeBrain([[.step(.click("Continuar"))] + words + [.step(.click("Continuar")), .look], [.done("Passei pelas duas páginas.")], [.done("Passei pelas duas páginas.")]])
    _ = await engine(site, brain).run("passa pelas duas páginas")
    #expect(await site.path == ["Continuar"] + (writes ? ["Rua"] : []) + ["Continuar"])
    #expect(brain.requests.allSatisfy { !$0.history.contains { $0.hasPrefix("falhou") } })
  }

  @Test func theWayBackOfTheNextPageIsPressedWithoutLookingAgain() async {
    let client = [text(1, "Deve R$ 90,00"), button(2, "Urgente"), button(3, "Escrever mensagem"), button(4, "Voltar")], list = [button(1, "Carla Dias"), button(2, "Elisa Prado")]
    let site = Site(["Recado": [text(1, "Para Carla"), ScreenElement(ref: 2, role: "field", label: "Mensagem"), button(3, "Salvar rascunho"), button(4, "Voltar")], "Salvar rascunho": client, "Lista": list, "Elisa Prado": client], start: "Recado")
    let brain = FakeBrain([[.step(.fillField(name: "Mensagem", text: "Olá", replaces: true)), .step(.click("Salvar rascunho")), .step(.click("Voltar")), .step(.click("Elisa Prado")), .look], [.done("A Elisa está aberta.")], [.done("A Elisa está aberta.")]])
    _ = await engine(site, brain).run("deixa esse recado pronto e me leva na Elisa")
    #expect(await site.path == ["Mensagem", "Salvar rascunho", "Voltar", "Elisa Prado"])
    #expect(brain.requests.allSatisfy { !$0.history.contains { $0.hasPrefix("falhou") } })
  }

  @Test(arguments: [("marca cada um dos três como urgente", true), ("marca a Ana como urgente", false)])
  func whoIsListedAsideWasOpened(_ said: String, _ isChecked: Bool) async {
    var pages = Self.cards
    pages["Ana"]?.append(button(6, "Urgente"))
    let site = Site(pages), told = "Os três clientes (Ana, Bruno e Rui) estão na lista de urgentes."
    let brain = FakeBrain([[.step(.click("Ana")), .step(.click("Urgente")), .step(.click("Salvar")), .look], [.done(told)], [.done(told)], [.done(told)]])
    _ = await engine(site, brain).run(Heard(said))
    #expect(brain.requests.contains { $0.claim != nil } == isChecked)
  }

  @Test func whoWasChosenTogetherReceivedTheSameText() async {
    let box = { (ref: Int, name: String) in ScreenElement(ref: ref, role: "checkbox", label: name) }
    let pages = ["Lista": [button(1, "Nova mensagem")], "Nova mensagem": [box(1, "Ana"), box(2, "Bruno"), box(3, "Rui"), ScreenElement(ref: 4, role: "field", label: "Mensagem"), button(5, "Enviar")], "Enviar": [text(1, "Mensagem enviada"), button(2, "Nova mensagem")]]
    let site = Site(pages), said = "Ana e Bruno receberam o recado."
    let brain = FakeBrain([[.step(.click("Nova mensagem")), .look], [.step(.click("Ana")), .step(.click("Bruno")), .step(.fillField(name: "Mensagem", text: "A loja fecha cedo", replaces: true)), .step(.click("Enviar")), .look], [.done(said)], [.done(said)], [.done(said)]])
    #expect(await engine(site, brain).run("manda um recado para os dois, Ana e Bruno, dizendo que a loja fecha cedo") == .done(said))
    #expect(await site.path == ["Nova mensagem", "Ana", "Bruno", "Mensagem", "Enviar"])
    #expect(brain.requests.flatMap(\.history).filter { $0.hasPrefix("falta") } == [])
  }

  private static let ana = ["clicar em “Ana”", "preencher “Recado” com “Olá”", "clicar em “Salvar”", "clicar em “Voltar”"], bruno = ["clicar em “Bruno”", "clicar em “Urgente”", "clicar em “Salvar”"]
  private static let rui = ["clicar em “Rui”", "clicar em “Cobrança”", "digitar “Olá”", "clicar em “Voltar para a ficha”"]
  private static let receipts: [([String], String, String?)] = [
    (ana + bruno, "Ana e Bruno receberam a cobrança.", "falta: “Bruno” não recebeu texto nenhum. “Ana” recebeu."),
    (ana + rui + bruno, "Os três (Ana, Rui e Bruno) estão com a cobrança.", "falta: “Bruno” não recebeu texto nenhum. “Ana” e “Rui” receberam."),
    (ana + bruno, "Ana (R$ 90,00) e Bruno (R$ 1.180,00) receberam a cobrança.", "falta: “Bruno” não recebeu texto nenhum. “Ana” recebeu."),
    (ana + bruno, "A cobrança (só para Ana) está salva. O Bruno (que já pagou) ficou como urgente.", nil), (ana + bruno, "Somei os saldos (Ana e Bruno) na ficha da Ana.", nil),
    (ana + bruno, "A cobrança foi para um deles (a Ana) e o Bruno ficou como urgente.", nil),
    (bruno + ana + rui.prefix(1), "Ana, Bruno e Rui estão com a cobrança.", "falta: “Bruno” e “Rui” não receberam texto nenhum. “Ana” recebeu."),
    (ana + rui + bruno, "Ana, Rui e Bruno estão com a cobrança.", "falta: “Bruno” não recebeu texto nenhum. “Ana” e “Rui” receberam."),
    (["percorri e só li, sem mudar nada: “Ana”, “Bruno”. A tela de “Bruno” ficou aberta", ana[1], ana[0]], "Ana e Bruno receberam a cobrança.", "falta: “Ana” não recebeu texto nenhum. “Bruno” recebeu."),
    (ana + bruno + ana[1...1], "Ana e Bruno receberam a cobrança.", nil),
    (["clicar em “Nova”", "preencher “Para” com “Ana”", "clicar em “Nova”", "preencher “Para” com “Bruno”"], "Escrevi para Ana e Bruno.", nil),
    (ana + bruno, "A Ana recebeu a cobrança. O Bruno ficou como urgente.", nil), (ana[0...0] + bruno, "Marquei Ana e Bruno.", nil),
    (["clicar em “Nova mensagem”", "clicar em “Ana”", "clicar em “Bruno”", "preencher “Mensagem” com “Olá”", "clicar em “Enviar”"], "Ana e Bruno receberam o recado.", nil),
    (["clicar em “Ana”", "digitar “Olá”", "clicar em “Voltar”", "clicar em “conversa do Bruno”", "digitar “Olá”"], "Ana e Bruno receberam o recado.", nil),
    (["clicar em “Ana”", "rolei 1 vez e achei “Bruno”", "clicar em “Bruno”", "digitar “Olá”"], "Ana e Bruno receberam o recado.", nil),
    (["clicar em “Ana”", "digitar “Olá”", "clicar em “Encaminhar”", "clicar em “Bruno”"], "Ana e Bruno receberam o recado.", nil),
    (["clicar em “Ana”", "digitar “Olá”", "clicar em “Encaminhar”", "clicar em “Rui”", "clicar em “Enviar”", "clicar em “Bruno”"], "Ana, Rui e Bruno receberam o recado.", "falta: “Bruno” não recebeu texto nenhum. “Ana” e “Rui” receberam."),
    (["clicar em “Ana”", "digitar “Olá”", "clicar em “Voltar”", "clicar em “Bruno”", "clicar em “Usar modelo de cobrança”"], "Ana e Bruno receberam o recado.", nil),
    (["clicar em “Ana”", "digitar “Olá”", "clicar em “Voltar”", "clicar em “conversa do Bruno”", "clicar em “Urgente”"], "Ana e Bruno receberam o recado.", "falta: “Bruno” não recebeu texto nenhum. “Ana” recebeu."),
    (["clicar em “Ana”", "clicar em “Urgente”", "clicar em “Voltar”", "clicar em “Bruno”", "digitar “Olá”"], "Ana e Bruno receberam o recado.", "falta: “Ana” não recebeu texto nenhum. “Bruno” recebeu."),
  ]

  @Test(arguments: receipts) func whoReceivedNoText(_ history: [String], _ summary: String, _ told: String?) {
    let list = Snapshot(appID: "local.loja", appName: "Loja", elements: Self.cards["Lista"] ?? [])
    #expect(summary.withAsides.tellsWhoReceivedNoText(after: history, on: [list]) == told)
  }

  @Test(arguments: [
    ("prepara uma cobrança para cada um", true), ("avisa os três que a loja fecha cedo", true), ("manda um recado para todos", true), ("responde as duas dizendo que eu ligo", true), ("escreve aos dois", true),
    ("escreve um recado para o Bruno", false), ("marca todos como urgentes", false), ("avisa a Ana", false),
  ])
  func anOrderForEachOfThem(_ said: String, _ isForEach: Bool) {
    #expect(BrainRequest(utterance: said, snapshot: shop, history: []).isForEach == isForEach)
  }

  @Test func aForgottenWayBackAfterSavingIsTaken() async {
    let site = Site(Self.cards), brain = FakeBrain([
      [.step(.clickRef(101)), .look], [.step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .step(.click("Salvar")), .step(.click("Bruno")), .look], [.done("Pronto.")],
    ])
    _ = await engine(site, brain).run("anota ligar no recado da Ana e depois me mostra o Bruno")
    #expect(await site.path == ["Ana", "Recado", "Salvar", "Voltar", "Bruno"])
    #expect(brain.requests.last?.history.suffix(3) == ["clicar em “Salvar”", "clicar em “Voltar”", "clicar em “Bruno”"])
    #expect(brain.requests.allSatisfy { !$0.history.contains { $0.hasPrefix("falhou") } })
  }

  @Test func theWayBackIsTakenAfterEachSave() async {
    let write: [PlanLine] = [.step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .step(.click("Salvar"))]
    let site = Site(Self.cards), brain = FakeBrain([[.step(.clickRef(101)), .look], write + [.step(.click("Bruno"))] + write + [.step(.click("Rui")), .look], [.done("Pronto.")]])
    _ = await engine(site, brain).run("anota ligar no recado da Ana e no do Bruno e depois me mostra o Rui")
    #expect(await site.path == ["Ana", "Recado", "Salvar", "Voltar", "Bruno", "Recado", "Salvar", "Voltar", "Rui"])
    #expect(brain.requests.allSatisfy { !$0.history.contains { $0.hasPrefix("falhou") } })
  }

  @Test func theWayBackMayTakeTwoSteps() async {
    let site = Site(Self.cards), brain = FakeBrain([
      [.step(.clickRef(101)), .look], [.step(.click("Cobrança")), .look], [.step(.fillField(name: "Texto", text: "Oi", replaces: true)), .step(.click("Salvar rascunho")), .step(.click("Bruno")), .look], [.done("Pronto.")],
    ])
    _ = await engine(site, brain).run("escreve a cobrança da Ana e depois me mostra o Bruno")
    #expect(await site.path == ["Ana", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha", "Voltar", "Bruno"])
    #expect(brain.requests.last?.earlier.contains(#"text "Comprou ontem""#) == true)
  }

  private func showBruno(_ site: Site, _ said: Heard = "anota ligar no recado da Ana e depois me mostra o Bruno") async -> (path: [String], history: [String]) {
    let brain = FakeBrain([
      [.step(.clickRef(101)), .look], [.step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .step(.click("Salvar")), .step(.click("Bruno")), .look], [.done("Pronto.")],
    ])
    _ = await engine(site, brain).run(said)
    return (await site.path, brain.requests.last?.history ?? [])
  }

  private static let charge: [[PlanLine]] = [
    [.step(.clickRef(101)), .look], [.step(.click("Cobrança")), .look], [.step(.fillField(name: "Texto", text: "Oi", replaces: true)), .step(.click("Salvar rascunho")), .step(.click("Bruno")), .look], [.done("Pronto.")],
  ]

  @Test func theWayBackHasAnEnd() async {
    var deep = Self.cards
    deep["Salvar"] = [text(1, "Cliente salvo"), button(2, "Salvar"), button(3, "Voltar 3")]
    for level in 1...3 { deep["Voltar \(level)"] = [button(1, "Salvar"), button(2, level == 1 ? "Voltar" : "Voltar \(level - 1)")] }
    #expect(await showBruno(Site(deep)).path == ["Ana", "Recado", "Salvar", "Voltar 3", "Voltar 2", "Voltar 1"])
  }

  @Test func whatWasSeenInAnotherAppIsNotBehindThisPage() async {
    #expect(await showBruno(Site(Self.cards, apps: ["Lista": "local.correio"])).path == ["Ana", "Recado", "Salvar"])
  }

  @Test func theWayBackIsAButtonOfThePage() async {
    var pages = Self.cards
    pages["Salvar"] = [text(1, "Cliente salvo"), button(3, "Salvar")]
    let end = await showBruno(Site(pages, apps: pages.mapValues { _ in "com.google.Chrome" }))
    #expect(end.path == ["Ana", "Recado", "Salvar"])
    #expect(end.history.suffix(2) == ["clicar em “Salvar”", "falhou: clicar em “Bruno”."])
  }

  @Test func theWayBackMayBeForbidden() async {
    let site = Site(Self.cards), end = await showBruno(site, "anota ligar no recado da Ana, não clica em Voltar, e me mostra o Bruno")
    #expect(end.path == ["Ana", "Recado", "Salvar"])
    #expect(end.history.last?.hasPrefix("falhou: clicar em “Bruno”") == true)
    #expect(await site.reads <= 26)
  }

  @Test func whatIsAlreadyOnThePageNeedsNoWayBack() async {
    let site = Site(Self.cards), brain = FakeBrain([
      [.step(.clickRef(101)), .look], [.step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .step(.click("Salvar")), .step(.click("Salvar")), .look], [.done("Pronto.")],
    ])
    _ = await engine(site, brain).run("anota ligar no recado da Ana e salva duas vezes")
    #expect(await site.path == ["Ana", "Recado", "Salvar", "Salvar"])
  }

  @Test(arguments: [
    ([PlanLine](), "Bruno", ["Ana", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha", "Voltar", "Bruno"]), ([], "Zeca", ["Ana", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha"]),
    ([.step(.fillField(name: "Recado", text: "Ligar", replaces: true))], "Bruno", ["Ana", "Recado", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha"]),
  ])
  func theWayBackTheModelStartedGoesOnToTheList(_ before: [PlanLine], _ next: String, _ path: [String]) async {
    let site = Site(Self.cards), brain = FakeBrain([
      [.step(.clickRef(101)), .look], before + [.step(.click("Cobrança")), .step(.fillField(name: "Texto", text: "Oi", replaces: true)), .step(.click("Salvar rascunho")), .step(.click("Voltar para a ficha")), .step(.click(next)), .look],
      [.done("Pronto.")], [.done("Pronto.")],
    ])
    _ = await engine(site, brain).run("escreve a cobrança da Ana e depois me mostra o próximo")
    #expect(await site.path == path)
    #expect(brain.requests[2].history.contains { $0.hasPrefix("falhou") } == (path.last != next))
  }

  @Test(arguments: [("Cobrança", ["Ana", "Cobrança"]), ("Voltar mais", ["Ana", "Voltar mais"])])
  func aPageIsOnlyLeftAfterAWayBackThatWorked(_ step: String, _ path: [String]) async {
    var pages = Self.cards
    pages["Ana"] = [text(1, "Deve 320"), button(3, "Salvar"), button(5, "Cobrança"), button(6, "Voltar mais")]
    let site = Site(pages), brain = FakeBrain([[.step(.clickRef(101)), .look], [.step(.click(step)), .step(.click("Bruno")), .look], [.done("Pronto.")], [.done("Pronto.")]])
    _ = await engine(site, brain).run("vê a Ana e depois me mostra o Bruno")
    #expect(await site.path == path)
  }

  @Test func theWayBackEndsWithTheNextStep() async {
    let site = Site(Self.cards), brain = FakeBrain([[.step(.clickRef(101)), .look], [.step(.click("Voltar")), .step(.click("Ana")), .step(.click("Bruno")), .look], [.done("Pronto.")], [.done("Pronto.")]])
    _ = await engine(site, brain).run("vê a Ana de novo e depois me mostra o Bruno")
    #expect(await site.path == ["Ana", "Voltar", "Ana"])
  }

  @Test func whatYouSayStopsTheWayBack() async {
    let followUps = FollowUps(), brain = FakeBrain(Self.charge)
    let site = Site(Self.cards) { if $0 == "Voltar para a ficha" { followUps.add("fica aí") } }
    _ = await engine(site, brain).run("escreve a cobrança da Ana e depois me mostra o Bruno", followUps: followUps)
    #expect(await site.path == ["Ana", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha"])
    #expect(brain.requests.last?.later == ["fica aí"])
  }

  @Test func aBlockedAppOnTheWayBackEndsTheRequest() async {
    let site = Site(Self.cards, apps: ["Voltar para a ficha": "com.1password.1password"]), brain = FakeBrain(Self.charge)
    #expect(await engine(site, brain).run("escreve a cobrança da Ana e depois me mostra o Bruno") == .blocked)
    #expect(await site.path.last == "Voltar para a ficha")
    #expect(brain.requests.count == 3)
  }

  @Test func aTourThatStoppedOnTheListLeftNoPageOpen() async {
    let site = Site(Self.cards), brain = FakeBrain([[.tour(["Ana", "Zeca"])], [.done("Pronto.")], [.done("Pronto.")]])
    _ = await engine(site, brain).run("vê quem deve mais")
    #expect(await site.path == ["Ana", "Voltar"])
    #expect(brain.requests[1].history.first?.hasPrefix("percorri e só li, sem mudar nada: “Ana”. “Zeca” não abriu") == true)
  }

  @Test func aTourOnlyGoesBackFromAPageItOpened() async {
    let site = Site(Self.cards), brain = FakeBrain([[.step(.clickRef(101)), .look], [.tour(["Bruno", "Rui"])], [.done("Pronto.")]])
    _ = await engine(site, brain).run("vê quem deve mais")
    #expect(await site.path == ["Ana"])
    #expect(brain.requests.last?.history.last?.hasPrefix("falhou: percorrer a lista. “Bruno” não abriu") == true)
  }

  @Test func aTourOfNamesNeverSeenGoesNowhere() async {
    let site = Site(Self.cards), brain = FakeBrain([[.step(.clickRef(101)), .look], [.step(.click("Cobrança")), .tour(["Zeca"])], [.done("Pronto.")]])
    _ = await engine(site, brain).run("vê quanto o Zeca deve")
    #expect(await site.path == ["Ana", "Cobrança"])
  }

  @Test func aPageLeftWithAChangeIsNotLeftAgain() async {
    let site = Site(Self.cards), brain = FakeBrain([
      [.step(.clickRef(101)), .look], [.step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .step(.click("Cobrança")), .look],
      [.step(.fillField(name: "Texto", text: "Oi", replaces: true)), .step(.click("Salvar rascunho")), .step(.click("Bruno")), .look], [.done("Pronto.")],
    ])
    _ = await engine(site, brain).run("anota ligar no recado da Ana, escreve a cobrança dela e depois me mostra o Bruno")
    #expect(await site.path == ["Ana", "Recado", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha"])
    #expect(brain.requests.last?.hasPageToFinish == true)
  }

  @Test func aTourDoesNotLeaveAChangeBehind() async {
    let site = Site(Self.cards), brain = FakeBrain([[.step(.clickRef(101)), .step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .tour(["Bruno", "Rui"])], [.done("Pronto.")]])
    _ = await engine(site, brain).run("anota ligar no recado da Ana e vê quem deve mais")
    #expect(await site.path == ["Ana", "Recado"])
  }

  @Test func goingBackStopsAtTheListEvenWithoutTheItem() async {
    let site = Site(Self.cards), brain = FakeBrain([
      [.step(.clickRef(104)), .look], [.step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .step(.click("Gravar")), .step(.click("Bruno")), .look], [.done("Pronto.")],
    ])
    _ = await engine(site, brain, patience: .milliseconds(1_000)).run("anota ligar no recado da Zuleica e depois me mostra o Bruno")
    #expect(await site.path == ["Zuleica", "Recado", "Gravar", "Voltar aos clientes"])
    #expect(await site.reads < 80)
    #expect(brain.requests.last?.history.last?.hasPrefix("falhou: clicar em “Bruno”") == true)
  }

  @Test(arguments: [[PlanLine.step(.fillField(name: "Recado", text: "Ligar", replaces: true)), .step(.click("Bruno"))], [.step(.click("Salvar")), .step(.click("Zeca"))]])
  func nothingIsLeftBehindNorLookedForInVain(_ lines: [PlanLine]) async {
    let site = Site(Self.cards), brain = FakeBrain([[.step(.clickRef(101)), .look], lines + [.look], [.done("Pronto.")]])
    _ = await engine(site, brain).run("arruma o recado da Ana e depois me mostra outro")
    #expect(await site.path.contains("Voltar") == false)
    #expect(brain.requests.last?.history.last?.hasPrefix("falhou") == true)
  }

  @Test func aTourMayStartInsideOneOfTheItems() async {
    let site = Site(Self.cards), brain = FakeBrain([[.step(.clickRef(101)), .tour(["Bruno", "Rui"])], [.done("O Bruno deve mais.")]])
    _ = await engine(site, brain).run("vê quem deve mais")
    #expect(await site.path == ["Ana", "Voltar", "Bruno", "Voltar", "Rui"])
    let read = brain.requests.last?.earlier ?? []
    #expect(["Deve 320", "Deve 1180"].allSatisfy { debt in read.contains { $0.contains(debt) } })
    #expect(brain.requests.last?.history.last == "percorri e só li, sem mudar nada: “Bruno”, “Rui”. A tela de “Rui” ficou aberta")
  }

  @Test func aCheckboxSeenOnTheTourCanBeClickedLater() async {
    let site = Site([
      "Lista": [button(1, "Ana"), button(2, "Bruno")],
      "Ana": [ScreenElement(ref: 1, role: "checkbox", label: "Urgente", value: "unchecked"), text(2, "Deve 320"), button(4, "Voltar")],
      "Bruno": [ScreenElement(ref: 1, role: "checkbox", label: "Urgente", value: "unchecked"), text(2, "Deve 1180"), button(4, "Voltar")],
    ])
    let brain = FakeBrain([[.tour(["Ana", "Bruno"])], [.step(.click("Voltar")), .step(.click("Ana")), .step(.click("Urgente")), .done("Marquei.")], [.done("Marquei.")]])
    #expect(await engine(site, brain).run("marca a Ana como urgente se ela deve menos que o Bruno") == .done("Marquei."))
    #expect(await site.path == ["Ana", "Voltar", "Bruno", "Voltar", "Ana", "Urgente"])
  }

  @Test func whatEveryPageRepeatsDoesNotCrowdOutTheRest() {
    let menu = (1...150).map { text($0, "Um item comprido do rodapé que aparece em todas as páginas, número \($0)") }
    let pages = (1...8).map { page in Snapshot(appID: "a", appName: "Loja", windowTitle: "Página \(page)", elements: menu + [text(200, "Deve \(page)00")]) }
    let memory = Snapshot(appID: "a", appName: "Loja", elements: []).memory(of: pages)
    for page in 1...8 { #expect(memory.contains(#"text "Deve \#(page)00""#)) }
    #expect(memory.count { $0.contains("número 7,") || $0.hasSuffix(#"número 7""#) } == 1)
  }

  @Test func stopsWhenNothingWorks() async {
    let brain = FakeBrain((90..<110).map { [.step(.clickRef($0))] })
    guard case .failed = await engine(FakeHands([shop]), brain, patience: .zero).run("faz algo impossível") else {
      Issue.record("deveria desistir")
      return
    }
    #expect(brain.requests.count == Engine.maxFailures)
  }
}

private extension Snapshot {
  /// Como esta tela aparece na memória de outra: sem o botão que as duas têm.
  var memoryLines: [String] { [#"app "Loja" window "\#(windowTitle)""#] + elements.filter { $0.role == "text" }.map { #"text "\#($0.label)""# } }
}
