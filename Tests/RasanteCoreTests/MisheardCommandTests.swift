import Testing
@testable import RasanteCore

private struct Reply: Companion { func confirm(_ question: String) async -> Bool { false } }

/// Frases como o reconhecedor de fala do Mac as devolveu, não como foram ditas.
struct MisheardCommandTests {
  @Test func vocabularyIsLocalAndRequiresAnUnambiguousVisibleControl() {
    let screen = Snapshot(appID: "shop", appName: "Shop", elements: [
      ScreenElement(ref: 1, role: "button", label: "Continuar"),
      ScreenElement(ref: 2, role: "button", label: "Excluir"),
    ])
    let saved = [LabelCorrection(appID: "shop", spoken: "avançar", label: "Continuar")]
    #expect(parser.correctedLabel("clica em avançar", in: screen, corrections: saved) == "Continuar")
    #expect(parser.correctedLabel("clica em continua", in: screen, corrections: []) == "Continuar")
    #expect(parser.correctedLabel("clica em avançar", in: screen, corrections: []) == nil)
    #expect(parser.correctedLabel("clica em exclui", in: screen, corrections: []) == nil)
    #expect(parser.correctedLabel("não clica em avançar", in: screen, corrections: saved) == nil)
    #expect(parser.correctedLabel("clica em avançar", in: Snapshot(appID: "other", appName: "", elements: screen.elements), corrections: saved) == nil)
  }

  @Test func visualConfusionsRespectDictationAndActualLabels() {
    let truncated = Heard(sentence: Reading("E em salvar o Vasco."), dictation: Reading("Salvar"))
    #expect(parser.recoveredLabel(truncated, among: ["Salvar"]) == "Salvar")
    #expect(parser.recoveredLabel(truncated, among: ["Salvar como"]) == nil)
    #expect(parser.recoveredLabel(truncated, among: ["Salvar", "Salvar"]) == nil)
    let pair = Heard(sentence: Reading("Clica no circo azul"), dictation: Reading("Clica no ciclo azul"))
    #expect(parser.visualReading(pair, labels: []) == Heard("Clica no círculo azul"))
    #expect(parser.visualReading(pair, labels: ["Circo azul"]) == pair)
    let dictation = Heard("digita circo azul")
    #expect(parser.visualReading(dictation, labels: []) == dictation)
  }
  private let parser = ReflexParser(installedApps: ["Mail", "Finder", "Safari", "Mapas", "Notas", "Notion", "TV"])

  @Test(arguments: [
    ("Abre o Pinder.", "Finder"), ("Abre o Finner.", "Finder"), ("Abre um Fder.", "Finder"), ("Abre o Fider", "Finder"),
    ("Abre o e-mail.", "Mail"), ("Abre e-mail.", "Mail"), ("Abre um safári.", "Safari"),
    ("Abriu o safári.", "Safari"), ("Abriu um Finder.", "Finder"), ("Abriu o Fyder.", "Finder"), ("Abri um safári", "Safari"),
  ])
  func opensTheOnlyAppThatSoundsLikeIt(heard: String, app: String) {
    #expect(parser.parse(heard) == .openApp(app))
  }

  /// Lido como passado, o pedido parecia já feito, e o nome ficava sem preencher.
  @Test(arguments: [
    ("Preenchi o nome com João Souza A cidade com Recife", "Preenche o nome com João Souza A cidade com Recife"), ("preenchi a cidade com Natal", "Preenche a cidade com Natal"),
    ("Preenchi o formulário ontem", "Preenchi o formulário ontem"), ("Eu preenchi o nome com João", "Eu preenchi o nome com João"),
  ])
  func fillingIsAnOrderAndNotThePast(heard: String, meant: String) {
    #expect(Heard(heard).readings.first?.text == meant)
  }

  @Test(arguments: ["Abre o banho.", "Abre o Messenger", "Abre o TB", "Abre o relatório"])
  func leavesADistantNameToTheModel(heard: String) {
    #expect(parser.parse(heard) == nil)
  }

  @Test(arguments: ["abre o site", "abre a mesa"])
  func anOrdinaryWordIsNotAMisheardApp(heard: String) {
    #expect(ReflexParser(installedApps: ["Siri", "Muse", "Finder"]).parse(heard) == nil)
  }

  @Test func neverChoosesBetweenTwoEquallyCloseApps() {
    #expect(ReflexParser(installedApps: ["Notas", "Notes"]).parse("abre o Notis") == nil)
  }

  @Test(arguments: ["Clica e enviar.", "Clica aí enviar."])
  func readsTheBlurredPrepositionOfAClick(heard: String) {
    #expect(parser.parse(heard) == .click("enviar"))
  }

  /// "Três, clica em" soa igual a "três explica em". Só com o lugar do clique logo depois: explicar também é um pedido.
  @Test(arguments: [("Explica e salvar", Step.click("salvar")), ("Explica em Continuar.", .click("Continuar")), ("explica no botão enviar", .click("enviar")),
                    ("Explica esse gráfico", nil), ("Explica o que é isso", nil), ("Explica", nil)])
  func aClickAfterAnSSoundsLikeExplica(heard: String, step: Step?) {
    #expect(parser.parse(heard) == step)
  }

  @Test(arguments: ["me explica em português", "me explica em detalhes", "Me explica no detalhe", "me explique em detalhes", "Por favor, me explica em detalhes", "agora me explica em detalhes"])
  func askingForAnExplanationIsNotAClick(_ said: String) async {
    let page = Snapshot(appID: "local.loja", appName: "Loja", elements: [
      ScreenElement(ref: 1, role: "link", label: "Português"), ScreenElement(ref: 2, role: "button", label: "Ver detalhes"), ScreenElement(ref: 3, role: "button", label: "Detalhe"),
      ScreenElement(ref: 4, role: "button", label: "Detalhes"),
    ])
    let hands = FakeHands([page]), brain = FakeBrain([[.done("Explico.")]])
    #expect(parser.parse(said) == nil)
    #expect(await Engine(parser: parser, hands: hands, brain: brain, companion: Reply(), patience: .zero).run(Heard(said)) == .done("Explico."))
    #expect(await hands.performed.isEmpty)
  }

  @Test(arguments: [
    ("Rola para baixo.", ScrollDirection.down), ("rola pra baixo", .down), ("Vola para baixo", .down), ("role para cima", .up),
    ("Olhe para baixo.", .down), ("Olha pra cima", .up), ("enrola para baixo", .down),
    ("rola para a direita", .right), ("rola para a esquerda", .left),
  ])
  func scrollsInTheSpokenDirection(heard: String, direction: ScrollDirection) {
    #expect(parser.parse(heard) == .scroll(direction))
  }
}
