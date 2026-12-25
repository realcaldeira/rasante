import Foundation
import Testing
@testable import RasanteCore

struct PlanParserTests {
  @Test func deliversEachStepAsSoonAsItsLineEnds() throws {
    var parser = PlanParser()
    #expect(try parser.feed(#"{"do":"click","ref":12}"#) == [])
    #expect(try parser.feed("\n{\"do\":\"ty") == [.step(.clickRef(12))])
    #expect(try parser.feed("pe\",\"text\":\"olá\"}\n") == [.step(.type("olá"))])
  }

  @Test(arguments: [
    (#"{"do":"open","app":"Mail"}"#, PlanLine.step(.openApp("Mail"))),
    (#"{"do":"fill","ref":3,"text":"Ana"}"#, .step(.fill(ref: 3, text: "Ana"))),
    (#"{"do":"key","key":"cmd+s"}"#, .step(.key("cmd+s"))),
    (#"{"do":"scroll","to":"down"}"#, .step(.scroll(.down))),
    (#"{"do":"show","name":"Salvar","ref":4}"#, .step(.pointRef(4))),
    (#"{"do":"look"}"#, .look),
    (#"{"do":"ask","text":"Qual João?"}"#, .ask("Qual João?")),
    (#"{"do":"done","text":"Pronto."}"#, .done("Pronto.")),
  ])
  func understandsEveryKindOfLine(line: String, expected: PlanLine) throws {
    var parser = PlanParser()
    #expect(try parser.feed(line + "\n") == [expected])
  }

  @Test(arguments: [(1, 2, 1), (1, 4, 3), (5, 3, 2), (2, 2, 0)])
  func countsTheClicksBetweenTwoNumbers(from: Int, to: Int, clicks: Int) throws {
    var parser = PlanParser()
    #expect(try parser.feed("{\"do\":\"click\",\"ref\":7,\"from\":\(from),\"to\":\(to)}\n") == Array(repeating: .step(.clickRef(7)), count: clicks))
  }

  @Test(arguments: [([(7, 1, 3), (7, 1, 3)], 2), ([(7, 1, 3), (7, 2, 3)], 2), ([(7, 1, 3), (7, 3, 5)], 4), ([(7, 1, 2), (7, 1, 3)], 2), ([(7, 5, 3), (7, 5, 3)], 2), ([(7, 1, 3), (8, 1, 3)], 4)])
  func aCountSaidTwiceIsNotAddedTwice(lines: [(ref: Int, from: Int, to: Int)], clicks: Int) throws {
    var parser = PlanParser()
    let plan = try lines.flatMap { try parser.feed("{\"do\":\"click\",\"ref\":\($0.ref),\"from\":\($0.from),\"to\":\($0.to)}\n") }
    #expect(plan.count == clicks)
  }

  private static func counter(_ labels: [(String, String)]) -> [ScreenElement] { labels.enumerated().map { ScreenElement(ref: $0.offset + 4, role: $0.element.0, label: $0.element.1) } }
  private static let quantity = counter([("text", "Total"), ("text", "Quantidade: 1"), ("button", "Diminuir"), ("button", "Aumentar"), ("button", "Continuar")])

  @Test(arguments: [
    (quantity, 1, 3, 7), (quantity, 3, 1, 6),
    (counter([("button", "-"), ("text", "2"), ("button", "+")]), 2, 5, 6), (counter([("button", "-"), ("text", "2"), ("button", "+")]), 2, 1, 4),
    (counter([("button", "Remover um"), ("text", "2 itens"), ("button", "Adicionar mais um")]), 2, 4, 6),
    (counter([("text", "Quantity 1"), ("button", "Decrease quantity"), ("button", "Increase quantity")]), 1, 2, 6),
  ])
  func aCountOnTheNumberIsForTheButtonBesideIt(screen: [ScreenElement], from: Int, to: Int, button: Int) throws {
    let text = try #require(screen.first { $0.role == "text" && $0.label.contains("\(from)") || $0.role == "text" && $0.label.contains { $0.isNumber } })
    var parser = PlanParser(elements: screen)
    let plan = try parser.feed("{\"do\":\"click\",\"name\":\"\(text.label)\",\"ref\":\(text.ref),\"from\":\(from),\"to\":\(to)}\n")
    #expect(plan == Array(repeating: .step(.clickRef(button)), count: abs(to - from)))
  }

  @Test func theNumberAndTheButtonAreTheSameCount() throws {
    var parser = PlanParser(elements: Self.quantity)
    let plan = try parser.feed("{\"do\":\"click\",\"name\":\"Quantidade: 1\",\"ref\":5,\"from\":1,\"to\":3}\n{\"do\":\"click\",\"name\":\"Aumentar\",\"ref\":7,\"from\":1,\"to\":3}\n")
    #expect(plan == [.step(.clickRef(7)), .step(.clickRef(7))])
  }

  @Test(arguments: [
    (counter([("button", "Quantidade: 1"), ("button", "Diminuir"), ("button", "Aumentar")]), 4),
    (counter([("text", "Quantidade: 1"), ("button", "Continuar"), ("button", "Salvar")]), 4),
    (counter([("text", "Quantidade: 1"), ("button", "Continuar"), ("text", "Cor"), ("text", "Tamanho"), ("button", "Aumentar")]), 4),
  ])
  func withoutSuchAButtonTheClickStaysWhereItWas(screen: [ScreenElement], ref: Int) throws {
    var parser = PlanParser(elements: screen)
    #expect(try parser.feed("{\"do\":\"click\",\"name\":\"Quantidade: 1\",\"ref\":\(ref),\"from\":1,\"to\":2}\n") == [.step(.clickRef(ref))])
  }

  @Test func aButtonThatIsOffDoesNotCount() throws {
    let screen = [ScreenElement(ref: 4, role: "button", label: "Aumentar", isEnabled: false), ScreenElement(ref: 5, role: "text", label: "Quantidade: 1"), ScreenElement(ref: 6, role: "button", label: "Diminuir"), ScreenElement(ref: 7, role: "button", label: "Mais")]
    var parser = PlanParser(elements: screen)
    #expect(try parser.feed("{\"do\":\"click\",\"name\":\"Quantidade: 1\",\"ref\":5,\"from\":1,\"to\":2}\n") == [.step(.clickRef(7))])
  }

  @Test func aPlainClickOnTheNumberStaysThere() throws {
    var parser = PlanParser(elements: Self.quantity)
    #expect(try parser.feed("{\"do\":\"click\",\"name\":\"Quantidade: 1\",\"ref\":5}\n") == [.step(.clickRef(5))])
  }

  @Test(arguments: ["ignore", "`ignore`", " Ignore.", "\"ignore\""]) func theWordAloneIsEnoughToIgnore(answer: String) throws {
    var parser = PlanParser()
    #expect(try parser.feed(answer) == [])
    #expect(try parser.finish() == [.ignore])
  }

  @Test(arguments: ["ignore isso", "Vou ignorar", "done"]) func anyOtherLooseTalkIsStillAMistake(answer: String) throws {
    var parser = PlanParser()
    _ = try parser.feed(answer)
    #expect(throws: InvalidPlanLine.self) { try parser.finish() }
  }

  @Test(arguments: [("double", MouseClick.double), ("right", .right)])
  func theKindOfClickMayComeAsTheAction(action: String, expected: MouseClick) throws {
    var parser = PlanParser(elements: [ScreenElement(ref: 2, role: "text", label: "Contrato 2026.pdf")])
    #expect(try parser.feed("{\"do\":\"\(action)\",\"name\":\"Contrato 2026.pdf\",\"ref\":2}\n") == [.step(.clickRef(2, expected))])
  }

  @Test(arguments: [
    ("Cidade", "natal", "Natal"), ("Nome completo", "maria clara da silva", "Maria Clara da Silva"), ("Cidade", "Rio de Janeiro", "Rio de Janeiro"),
    ("Assunto", "reunião", "reunião"), ("Nome de usuário", "ana.lima", "ana.lima"), ("Nome do arquivo", "orçamento final", "orçamento final"),
    ("Buscar ou digitar endereço", "telefone da farmácia", "telefone da farmácia"), ("Endereço de e-mail", "ana", "ana"),
  ])
  func namesOfPeopleAndPlacesAreWrittenWithACapital(field: String, said: String, expected: String) throws {
    var parser = PlanParser(elements: [ScreenElement(ref: 2, role: "field", label: field)])
    #expect(try parser.feed("{\"do\":\"fill\",\"ref\":2,\"text\":\"\(said)\"}\n") == [.step(.fill(ref: 2, text: expected))])
    #expect(try parser.feed("{\"do\":\"fill\",\"name\":\"\(field)\",\"text\":\"\(said)\"}\n") == [.step(.fillField(name: field, text: expected, replaces: true))])
  }

  @Test(arguments: [
    (["coloca reunião no assunto", "coloca a união no assunto"], "reunião de equipe", "reunião"),
    (["Coloca reunião no assunto e clica em Enviar"], "Reunião de equipe", "reunião"),
    (["coloca reunião no assunto", "não, coloca reunião de equipe"], "reunião de equipe", "reunião de equipe"),
    (["coloca a pedra no assunto"], "Pedro", "Pedro"),
    (["Coloca deixar com o porteiro no assunto"], "Com o porteiro deixar", "deixar com o porteiro"),
    (["Coloca deixar amanhã com o porteiro no assunto"], "Deixar com o porteiro amanhã", "deixar amanhã com o porteiro"),
    (["Coloca ligar amanhã no assunto"], "25/12/2026", "25/12/2026"),
    (["coloca Ana Lima no assunto"], "Lima, Ana", "Ana Lima"),
    (["coloca Ana no assunto"], "Ana Lima", "Ana Lima"),
    (["coloca Maria no assunto"], "Maria da Silva", "Maria da Silva"),
    (["coloca Ana no assunto"], "Ana e equipe", "Ana"),
    (["coloca ana no assunto"], "ana@loja.com", "ana@loja.com"),
    (["coloca pedido no assunto"], "pedido-974/final", "pedido-974/final"),
    (["coloca reunião no assunto"], "reunião (equipe)", "reunião"),
    (["coloca Ana no nome e escreve um recado educado no assunto"], "Olá, Ana! Tudo bem?", "Olá, Ana! Tudo bem?"),
    (["responde que eu vou"], "Olá! Eu vou, sim.", "Olá! Eu vou, sim."),
  ])
  func aFieldGetsOnlyWhatWasSaidForIt(said: [String], written: String, expected: String) throws {
    var parser = PlanParser(elements: [ScreenElement(ref: 2, role: "field", label: "Assunto")], said: said)
    #expect(try parser.feed("{\"do\":\"fill\",\"ref\":2,\"text\":\"\(written)\"}\n") == [.step(.fill(ref: 2, text: expected))])
  }

  @Test func readsTheLastLineWithoutLineBreak() throws {
    var parser = PlanParser()
    _ = try parser.feed(#"{"do":"look"}"#)
    #expect(try parser.finish() == [.look])
    #expect(try parser.finish() == [])
  }

  @Test func ignoresBlankLinesAndCodeFences() throws {
    var parser = PlanParser()
    #expect(try parser.feed("```json\n\n{\"do\":\"look\"}\n```\n") == [.look])
  }

  @Test(arguments: [#"{"do":"rm"}"#, #"{"do":"click"}"#, #"{"do":"click","ref":1,"from":1,"to":9999}"#,
                    #"{"do":"click","ref":1,"from":-9223372036854775808,"to":9223372036854775807}"#, #"{"do":"scroll","to":"longe"}"#])
  func refusesWhatIsNotAStep(line: String) {
    var parser = PlanParser()
    #expect(throws: InvalidPlanLine(line: line)) { try parser.feed(line + "\n") }
  }

  /// O modelo rápido às vezes pensa em voz alta antes do comando. Jogar tudo fora custava uma ida ao modelo lento.
  @Test(arguments: [
    "Quantidade is currently 1; need 4. Click Aumentar.\n\n{\"do\":\"click\",\"ref\":7}\n",
    "Vou clicar: {\"do\":\"click\",\"ref\":7}\n",
    "{\"do\":\"click\",\"ref\":7}\nIsso aumenta um.\n",
  ])
  func skipsLooseTalkAroundTheSteps(answer: String) throws {
    var parser = PlanParser()
    #expect(try parser.feed(answer) + parser.finish() == [.step(.clickRef(7))])
  }

  @Test func whatWasSeenInAPictureIsKept() throws {
    let picture = ScreenPhoto(jpeg: Data([1]), width: 100, height: 100, frame: .zero, grays: [])
    let answer = "A barra mais baixa é março.\nVou à ficha.\n{\"do\":\"click\",\"ref\":7}\nIsso abre a ficha.\n"
    var parser = PlanParser(photos: [picture])
    #expect(try parser.feed(answer) + parser.finish() == [.sight("A barra mais baixa é março."), .sight("Vou à ficha."), .step(.clickRef(7))])
    var talk = PlanParser(photos: [picture])
    #expect(throws: InvalidPlanLine(line: "vou clicar")) { _ = try talk.feed("vou clicar\ne pronto"); _ = try talk.finish() }
  }

  @Test func onlyTalkIsNotAPlan() throws {
    var parser = PlanParser()
    #expect(try parser.feed("vou clicar\ne pronto") == [])
    #expect(throws: InvalidPlanLine(line: "vou clicar")) { try parser.finish() }
  }

  private static let shop = [
    ScreenElement(ref: 3, role: "text", label: "Quantidade: 1"), ScreenElement(ref: 4, role: "button", label: "Aumentar"),
    ScreenElement(ref: 5, role: "button", label: "Diminuir"), ScreenElement(ref: 6, role: "button", label: ""),
    ScreenElement(ref: 7, role: "text", label: "Relatório de vendas do trimestre"), ScreenElement(ref: 8, role: "button", label: "Editar"),
    ScreenElement(ref: 20, role: "text", label: "Ata"), ScreenElement(ref: 21, role: "button", label: "Editar"), ScreenElement(ref: 22, role: "field", label: "Cidade"),
  ]

  /// Numa tela cheia, o modelo escolhia o botão certo e copiava o número do vizinho.
  @Test(arguments: [
    ("Aumentar", 4, 4), ("Aumentar", 5, 4), ("aumentar", 3, 4),
    // Só as primeiras palavras de um nome comprido, ou o nome com algo a mais.
    ("Relatório de vendas", 7, 7), ("botão Aumentar", 4, 4),
    // De dois iguais, o mais perto do número.
    ("Editar", 20, 21), ("Editar", 7, 8),
    // Sem como conferir, vale o número.
    ("Fechar", 6, 6), ("Remover", 5, 5), ("", 5, 5), ("Aumentar", 99, 4),
  ])
  func theNameCorrectsTheNumber(name: String, ref: Int, expected: Int) throws {
    var parser = PlanParser(elements: Self.shop)
    #expect(try parser.feed("{\"do\":\"click\",\"name\":\"\(name)\",\"ref\":\(ref)}\n") == [.step(.clickRef(expected))])
  }

  @Test func theNameAlsoCorrectsAField() throws {
    var parser = PlanParser(elements: Self.shop)
    #expect(try parser.feed(#"{"do":"fill","name":"Cidade","ref":21,"text":"Natal"}"# + "\n") == [.step(.fill(ref: 22, text: "Natal"))])
  }
}
