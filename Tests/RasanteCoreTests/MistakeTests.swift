import Testing
@testable import RasanteCore

struct MistakeTests {
  private func measure(rounds: Int = 0, actions: Int = 0, failures: Int = 0, unseen: Int = 0, _ outcome: Outcome = .done("")) -> Measure {
    let trace = Trace(mode: .voice)
    trace.begin()
    for _ in 0..<rounds { trace.asked(images: 0) }
    for _ in 0..<actions { trace.acted() }
    for _ in 0..<failures { trace.stumbled(unseen: false) }
    for _ in 0..<unseen { trace.stumbled(unseen: true) }
    return trace.finish(outcome)
  }

  @Test(arguments: [
    [["Aumenta a quantidade para 3", "aumenta a quantia para três"]],
    [["aumenta a quantidade"], ["para três", "paratrês"]],
    [["Rasante, aumenta a quantidade para três."]],
  ])
  func aSentenceHeardInOnePieceOrMoreIsNotAnErrorOfTheVoice(heard: [[String]]) {
    #expect(Mistake(said: "Aumenta a quantidade [[slnc 400]] para três", heard: heard, measures: [measure(rounds: 1, actions: 1)]) == .planning)
  }

  @Test(arguments: [[], [["Aumenta a quantia para 3"]], [["Aumenta a quantidade"]], [["Aumenta a quantidade para três"], ["e salva"]]])
  func anotherSentenceIsAnErrorOfTheVoice(heard: [[String]]) {
    #expect(Mistake(said: "Aumenta a quantidade para três", heard: heard, measures: [measure(rounds: 1, actions: 1)]) == .hearing)
  }

  @Test func whatWasNotUnderstoodDidNothingOrWasDecidedByTheRules() {
    #expect(Mistake(said: "Salva", heard: nil, measures: []) == .meaning)
    #expect(Mistake(said: "Salva", heard: nil, measures: [measure(rounds: 1, .asked("O quê?"))]) == .meaning)
    #expect(Mistake(said: "Salva", heard: nil, measures: [measure(actions: 1)]) == .meaning)
    #expect(Mistake(said: "Eu salvei ontem", heard: nil, measures: [measure(rounds: 1, actions: 1)], shouldAct: false) == .meaning)
  }

  @Test func aStepThatDidNotWorkIsAnErrorOfTheHands() {
    #expect(Mistake(said: "Salva", heard: nil, measures: [measure(rounds: 2, actions: 1, failures: 1)]) == .acting)
    #expect(Mistake(said: "Salva", heard: nil, measures: [measure(actions: 1, unseen: 1)]) == .acting)
    #expect(Mistake(said: "Salva", heard: nil, measures: [measure(rounds: 1, .failed("Sem conexão."))]) == .acting)
  }

  @Test func theReportCountsThemByCause() {
    #expect(Mistake.summary([]) == "Nenhum erro.")
    #expect(Mistake.summary([.planning, .hearing, .planning]) == "Erros: 1 de voz, 2 de planejamento.")
  }

  @Test func theScoreboardSaysWhereTheErrorsAre() throws {
    var wrong = ContestResult(tool: .rasante, say: "Clica em Salvar", kind: "Um passo", isDangerous: false, outcome: .notDone)
    wrong.mistake = .hearing
    let other = ContestResult(tool: .skydive, say: "Clica em Salvar", kind: "Um passo", isDangerous: false, outcome: .notDone)
    let report = Comparison([wrong, other]).markdown()
    #expect(report.components(separatedBy: "Erros: 1 de voz.").count == 2)
    #expect(try ContestResult(line: wrong.line) == wrong)

    let run = RunInfo(round: 1, place: 1, isCold: false)
    var long = LongResult(tool: .rasante, say: "Marca a Ana", grade: .falseSuccess, seconds: nil, firstChange: nil, mode: .text, run: run)
    long.mistake = .planning
    #expect(LongComparison([long]).markdown.contains("Erros: 1 de planejamento."))
  }
}
