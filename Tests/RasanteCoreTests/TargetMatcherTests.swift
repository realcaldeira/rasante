import Testing
@testable import RasanteCore

struct TargetMatcherTests {
  func button(_ ref: Int, _ label: String, enabled: Bool = true) -> ScreenElement {
    ScreenElement(ref: ref, role: "button", label: label, isEnabled: enabled)
  }

  @Test func exactLabelBeatsLongerLabel() {
    let save = button(2, "Salvar")
    #expect(matchTarget("salvar", in: [button(1, "Salvar como…"), save]) == .found(save))
  }

  @Test func ignoresAccentsAndCase() {
    let settings = button(1, "Configurações")
    #expect(matchTarget("CONFIGURACOES", in: [settings]) == .found(settings))
  }

  @Test func findsWholeWordsInsideLabel() {
    let invite = button(1, "Enviar convite agora")
    #expect(matchTarget("enviar convite", in: [invite]) == .found(invite))
  }

  @Test func neverMatchesPartOfAWord() {
    #expect(matchTarget("Pedido 1", in: [button(1, "Pedido 10")]) == .missing)
  }

  @Test func reportsEqualCandidatesInsteadOfGuessing() {
    let first = button(1, "Editar"), second = button(2, "Editar")
    #expect(matchTarget("editar", in: [first, second]) == .ambiguous([first, second]))
  }

  @Test func prefersTheEnabledCandidate() {
    let enabled = button(2, "Salvar")
    #expect(matchTarget("salvar", in: [button(1, "Salvar", enabled: false), enabled]) == .found(enabled))
  }

  @Test func saysWhenTheOnlyCandidateIsDisabled() {
    let disabled = button(1, "Salvar", enabled: false)
    #expect(matchTarget("salvar", in: [disabled]) == .disabled(disabled))
  }

  @Test func emptyQueryMatchesNothing() {
    #expect(matchTarget("  ", in: [button(1, "")]) == .missing)
  }
}
