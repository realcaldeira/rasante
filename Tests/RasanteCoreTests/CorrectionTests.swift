import Testing
@testable import RasanteCore

private func item(_ label: String, _ role: String = "button", isEnabled: Bool = true, isSecure: Bool = false) -> ScreenElement {
  ScreenElement(ref: 1, role: role, label: label, isEnabled: isEnabled, isSecure: isSecure)
}

struct CorrectionTests {
  private let parser = ReflexParser(installedApps: ["Mail", "Finder", "Safari", "Mapas", "Notas", "Notion", "TV"])
  private let both = Snapshot(appID: "shop", appName: "Shop", elements: [item("Continuar"), item("Detalhes")])

  @Test(arguments: [
    ("clica em continua", [item("Continuar")], "Continuar"), ("clica em continua", [item("Continuar", "link")], "Continuar"), ("clica em continua", [item("Continuar", "menu")], "Continuar"),
    ("clica em continua", [item("Continuar", "text")], nil), ("clica em continua", [item("Continuar", "field")], nil), ("clica em continua", [item("Continuar", isEnabled: false)], nil),
    ("clica em continua", [item("Continuar", isSecure: true)], nil), ("clica em continua", [item("Continuar"), item("Continuas")], nil), ("clica em continua", [item("Continuar"), item("Continua")], nil),
    ("clica em continua", [item("Continuarei")], nil), ("clica em salva", [item("Salvar")], nil), ("clica em salvas", [item("Salvar")], "Salvar"), ("clica no botão continua", [item("Continuar")], "Continuar"),
    ("clica em conti nua", [item("Continuar")], nil), ("clica em continua já", [item("Continuar já")], "Continuar já"), ("digita continua", [item("Continuar")], nil),
    ("clica em contimuer", [item("Continuar")], nil), ("clica em enviarr", [item("Enviar")], nil), ("clica em excluirr", [item("Excluir")], nil),
    ("clica em " + String(repeating: "a", count: 35) + "b", [item(String(repeating: "a", count: 36))], String(repeating: "a", count: 36)),
    ("clica em " + String(repeating: "a", count: 36) + "b", [item(String(repeating: "a", count: 37))], nil),
  ] as [(String, [ScreenElement], String?)])
  func onlyOneLetterOffAndOnlyOneSuchControl(said: String, items: [ScreenElement], label: String?) {
    #expect(parser.correctedLabel(Heard(said), in: Snapshot(appID: "shop", appName: "Shop", elements: items), corrections: []) == label)
  }

  @Test func theTwoReadingsMustLeadToTheSameControl() {
    #expect(parser.correctedLabel(heard("clica em continua", 0.9, "clica em continuer", 0.9), in: both, corrections: []) == "Continuar")
    #expect(parser.correctedLabel(heard("clica em continua", 0.9, "clica em detalhe", 0.9), in: both, corrections: []) == nil)
    #expect(parser.correctedLabel(heard("clica em continua", 0.9, "clica em distante", 0.9), in: both, corrections: []) == nil)
    #expect(parser.correctedLabel("", in: both, corrections: []) == nil)
    var answer = Heard("clica em continua")
    answer.pending = PendingQuestion(request: "Abre", question: "Qual?")
    #expect(parser.correctedLabel(answer, in: both, corrections: []) == nil)
  }

  @Test func twoCorrectionsForTheSameNameDecideNothing() {
    func label(_ saved: LabelCorrection...) -> String? { parser.correctedLabel("clica em avançar", in: both, corrections: saved) }
    #expect(label(LabelCorrection(appID: "shop", spoken: "avançar", label: "Continuar"), LabelCorrection(appID: "shop", spoken: "Avancar", label: "Detalhes")) == nil)
    #expect(label(LabelCorrection(appID: "outro", spoken: "avançar", label: "Continuar"), LabelCorrection(appID: "shop", spoken: "Avancar", label: "detalhes")) == "Detalhes")
  }

  @Test func aControlThatNeedsAYesIsNeverRecovered() {
    let items = [item("Enviar"), item("Salvar")], screen = Snapshot(appID: "shop", appName: "Shop", elements: items)
    let send = Heard(sentence: Reading("E em enviar agora"), dictation: Reading("Enviar")), save = Heard(sentence: Reading("E em salvar o Vasco"), dictation: Reading("Salvar"))
    #expect(parser.correctedLabel(send, in: screen, corrections: []) == nil)
    #expect(parser.correctedLabel(save, in: screen, corrections: []) == "Salvar")
    #expect(parser.correctedLabel(save, in: Snapshot(appID: "com.1password.1password", appName: "1Password", elements: items), corrections: []) == nil)
    #expect(parser.recoveredLabel(Heard(sentence: Reading("E em não salvar"), dictation: Reading("Salvar")), among: ["Salvar"]) == nil)
    #expect(parser.recoveredLabel("Salvar", among: ["Salvar"]) == nil)
  }

  @Test(arguments: [
    ("clica no ciclo verde", "Clica no círculo verde"), ("clica no círculo laranja", "Clica no círculo laranja"), ("clica no circo rosa", "clica no circo rosa"),
    ("clica no circo azul claro", "clica no circo azul claro"), ("clica no circuito azul", "clica no circuito azul"), ("não clica no circo azul", "não clica no circo azul"),
  ])
  func onlyACircleWithAColorIsRestored(said: String, meant: String) {
    #expect(parser.visualReading(Heard(said), labels: []) == Heard(meant))
  }

  @Test func differentColorsAreLeftToTheModel() {
    let pair = heard("clica no circo azul", 0.9, "clica no circo verde", 0.9)
    #expect(parser.visualReading(pair, labels: []) == pair)
    var answer = Heard("clica no circo azul")
    answer.pending = PendingQuestion(request: "Clica no círculo", question: "Em qual?")
    #expect(parser.visualReading(answer, labels: []) == answer)
  }
}
