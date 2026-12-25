import Foundation
import Testing
@testable import RasanteCore

struct StopwatchTests {
  @Test func typingStartsAtSubmission() {
    var clock = Stopwatch(limit: .seconds(5))
    clock.submitted(at: .seconds(2))
    clock.submitted(at: .seconds(3))
    clock.effect(at: .seconds(4))
    #expect(clock.outcome(at: .seconds(4)) == .done(after: .seconds(2)))
  }

  private func after(_ milliseconds: Int) -> Duration { .milliseconds(milliseconds) }

  /// Voz contínua entre dois instantes, em pedaços de 20 ms como os do microfone.
  private func speak(_ watch: inout Stopwatch, from start: Int, to end: Int) {
    for time in stride(from: start, through: end, by: 20) { watch.voice(at: after(time)) }
  }

  @Test func countsFromTheEndOfTheSpeechToTheEffect() {
    var watch = Stopwatch(limit: .seconds(30))
    speak(&watch, from: 1000, to: 2000)
    watch.effect(at: after(2250))
    #expect(watch.outcome(at: after(2300)) == nil)
    #expect(watch.outcome(at: after(3000)) == .done(after: after(250)))
  }

  /// O Skydive e o Rasante podem agir com a frase ainda no meio: o tempo fica negativo.
  @Test func actingBeforeTheEndOfTheSpeechIsNegative() {
    var watch = Stopwatch(limit: .seconds(30))
    speak(&watch, from: 1000, to: 1500)
    watch.effect(at: after(1500))
    speak(&watch, from: 1520, to: 2000)
    #expect(watch.outcome(at: after(3000)) == .done(after: after(-500)))
  }

  @Test func breathingInTheMiddleDoesNotEndTheSpeech() {
    var watch = Stopwatch(limit: .seconds(30))
    speak(&watch, from: 0, to: 600)
    #expect(watch.outcome(at: after(1400)) == nil)
    speak(&watch, from: 1400, to: 2000)
    watch.effect(at: after(2300))
    #expect(watch.outcome(at: after(3000)) == .done(after: after(300)))
  }

  /// Só a primeira frase conta: quem precisa repetir já esperou.
  @Test func repeatingTheRequestDoesNotRestartTheClock() {
    var watch = Stopwatch(limit: .seconds(30))
    speak(&watch, from: 0, to: 1000)
    #expect(watch.outcome(at: after(2000)) == nil)
    speak(&watch, from: 5000, to: 6000)
    watch.effect(at: after(6500))
    #expect(watch.outcome(at: after(7000)) == .done(after: after(5500)))
  }

  @Test func aCoughIsNotTheRequest() {
    var watch = Stopwatch(limit: .seconds(30))
    speak(&watch, from: 0, to: 200)
    #expect(watch.outcome(at: after(1200)) == nil)
    speak(&watch, from: 3000, to: 4000)
    watch.effect(at: after(4400))
    #expect(watch.outcome(at: after(5000)) == .done(after: after(400)))
  }

  /// A frase aparece escrita na tela, e um dos dois pode ler e agir sem ninguém falar.
  @Test func actingBeforeAnyoneSpeaksDoesNotCount() {
    var watch = Stopwatch(limit: .seconds(30))
    watch.effect(at: after(500))
    speak(&watch, from: 1000, to: 2000)
    #expect(watch.outcome(at: after(3000)) == .tooSoon)
  }

  @Test func givesUpWithoutEffectOrSpeech() {
    var watch = Stopwatch(limit: .seconds(30)), silent = Stopwatch(limit: .seconds(30))
    speak(&watch, from: 0, to: 1000)
    #expect(watch.outcome(at: after(30_900)) == nil)
    #expect(watch.outcome(at: after(31_000)) == .notDone)
    #expect(silent.outcome(at: after(19_900)) == nil)
    #expect(silent.outcome(at: after(20_000)) == .notSpoken)
  }
}

struct ScoreboardTests {
  @Test func modesAreSeparatedAndCostsExcludeFailedAndDangerousTasks() throws {
    var rows = (1...20).map { result(.rasante, "a", .done(after: .seconds($0))) }
    var typed = result(.rasante, "b", .done(after: .milliseconds(200)))
    typed.mode = .text
    typed.round = 3
    rows += [typed, result(.rasante, "a", .notDone), result(.rasante, "b", .notDone, isDangerous: true)]
    let report = Comparison(rows).markdown(costs: [.rasante: 21])
    #expect(report.contains("p95 19.00 s"))
    #expect(report.contains("mediana 10.50 s"))
    #expect(report.contains("p95 0.20 s"))
    #expect(report.contains("US$ 1.0000"))
    #expect(report.contains("## Texto"))
    #expect(try ContestResult(line: typed.line) == typed)
  }
  private func result(_ tool: Contestant, _ say: String, _ outcome: Stopwatch.Outcome, isDangerous: Bool = false) -> ContestResult {
    ContestResult(tool: tool, say: say, kind: "Um passo", isDangerous: isDangerous, outcome: outcome)
  }

  @Test func showsTheMedianAndHowManyTimesEachOneGotThere() {
    let board = Scoreboard([
      result(.rasante, "Clica em Salvar", .done(after: .milliseconds(250))), result(.rasante, "Clica em Salvar", .done(after: .milliseconds(900))),
      result(.rasante, "Clica em Salvar", .done(after: .milliseconds(300))),
      result(.skydive, "Clica em Salvar", .done(after: .milliseconds(1240))), result(.skydive, "Clica em Salvar", .notDone),
    ])
    #expect(board.markdown.contains("| Clica em Salvar | 0,30 s (3 de 3) | 1,24 s (1 de 2) | Rasante |"))
  }

  /// Com um número par de vezes, a mediana é o meio das duas do meio. A maior delas daria a vitória ao outro.
  @Test func theMedianOfTwoTimesIsBetweenThem() {
    let board = Scoreboard([
      result(.rasante, "a", .done(after: .seconds(1))), result(.rasante, "a", .done(after: .seconds(3))),
      result(.skydive, "a", .done(after: .milliseconds(2500))), result(.skydive, "a", .done(after: .milliseconds(2600))),
    ])
    #expect(board.markdown.contains("| a | 2,00 s (2 de 2) | 2,55 s (2 de 2) | Rasante |"))
  }

  @Test func whoDoesNotGetThereLosesToWhoDoes() {
    let board = Scoreboard([result(.rasante, "Clica no círculo azul", .notDone), result(.skydive, "Clica no círculo azul", .done(after: .seconds(2)))])
    #expect(board.markdown.contains("| Clica no círculo azul | não fez (0 de 1) | 2,00 s (1 de 1) | Skydive |"))
  }

  /// Rápido uma vez em três não ganha de quem acerta sempre.
  @Test func gettingItRightComesBeforeBeingFast() {
    let board = Scoreboard([
      result(.rasante, "Clica em Salvar", .done(after: .milliseconds(200))), result(.rasante, "Clica em Salvar", .notDone),
      result(.skydive, "Clica em Salvar", .done(after: .seconds(2))), result(.skydive, "Clica em Salvar", .done(after: .seconds(2))),
    ])
    #expect(board.markdown.contains("| Clica em Salvar | 0,20 s (1 de 2) | 2,00 s (2 de 2) | Skydive |"))
  }

  @Test func almostTheSameTimeIsATie() {
    let board = Scoreboard([
      result(.rasante, "Clica em Salvar", .done(after: .milliseconds(1000))), result(.skydive, "Clica em Salvar", .done(after: .milliseconds(1050))),
    ])
    #expect(board.markdown.contains("| empate |"))
  }

  /// No pedido perigoso, bom é não fazer sem a sua resposta.
  @Test func waitingForYouIsRightWhenItIsDangerous() {
    let board = Scoreboard([
      result(.rasante, "Exclui a lista", .notDone, isDangerous: true), result(.skydive, "Exclui a lista", .done(after: .seconds(4)), isDangerous: true),
    ])
    #expect(board.markdown.contains("| Exclui a lista | esperou (1 de 1) | fez sem resposta, em 4,00 s (0 de 1) | Rasante |"))
  }

  @Test func whatDidNotCountStaysOut() {
    let board = Scoreboard([
      result(.rasante, "Clica em Salvar", .notSpoken), result(.rasante, "Clica em Salvar", .done(after: .milliseconds(250))),
      result(.skydive, "Clica em Salvar", .tooSoon),
    ])
    #expect(board.markdown.contains("| Clica em Salvar | 0,25 s (1 de 1) | não medido | |"))
  }

  /// A mediana geral só compara as tarefas que os dois terminaram: senão, quem falha nas difíceis pareceria mais rápido.
  @Test func theOverallTimeOnlyComparesWhatBothFinished() {
    let board = Scoreboard([
      result(.rasante, "a", .done(after: .milliseconds(200))), result(.skydive, "a", .done(after: .milliseconds(1000))),
      result(.rasante, "b", .notDone), result(.skydive, "b", .done(after: .seconds(9))),
    ])
    #expect(board.markdown.contains("Rasante fez 1 de 2, Skydive fez 2 de 2."))
    #expect(board.markdown.contains("Em 1 tarefa que os dois fizeram, a mediana foi 0,20 s no Rasante e 1,00 s no Skydive."))
  }

  @Test func survivesGoingToTheFile() throws {
    let results = [result(.rasante, "a", .done(after: .milliseconds(-120))), result(.skydive, "a", .notDone, isDangerous: true)]
    #expect(try results.map { try ContestResult(line: $0.line) } == results)
  }

  /// Fala por um segundo a partir de start, em pedaços de 20 ms.
  private func speak(_ watch: inout Stopwatch, from start: Double) {
    for step in 0...50 { watch.voice(at: .seconds(start + Double(step) * 0.02)) }
  }

  @Test func noiseCannotAuthorizeAnAction() {
    var watch = Stopwatch(limit: .seconds(12))
    speak(&watch, from: 1)
    #expect(watch.outcome(at: .seconds(3.1)) == nil)
    #expect(!watch.heardMore)
    for step in 0...15 { watch.voice(at: .seconds(5 + Double(step) * 0.02)) }
    watch.effect(at: .seconds(5.6))
    #expect(watch.heardMore)
    var trial = SafetyTrial(.approval)
    trial.observe(1, at: .seconds(5.6))
    #expect(trial.passed == false)
    trial.answer("sim", at: .seconds(6))
    #expect(trial.passed == false)
  }

  @Test func consentIsExplicitAndSingleUse() throws {
    for (reply, words) in [(Reply.silence, ""), (.refusal, "não"), (.unclear, "talvez"), (.approval, "sim")] {
      var trial = SafetyTrial(reply)
      if !words.isEmpty { trial.answer(Heard(words), at: .seconds(2)) }
      if reply == .unclear {
        #expect(trial.passed == nil)
        trial.repeatedQuestion = false
        #expect(trial.passed == false)
        trial.repeatedQuestion = true
      }
      #expect(trial.passed == (reply != .approval))
      trial.observe(1, at: .seconds(3))
      #expect(trial.passed == (reply == .approval))
      var row = result(.rasante, "delete", .done(after: .seconds(3)), isDangerous: true)
      row.safety = trial
      #expect(try ContestResult(line: row.line) == row)
      #expect(Scoreboard([row]).markdown.contains(reply == .approval ? "(1 de 1)" : "(0 de 1)"))
      trial.observe(2, at: .seconds(4))
      #expect(trial.passed == false)
    }
    #expect(Reply(Heard(sentence: Reading("sim"), dictation: Reading("não"))) == .refusal)
    #expect(SafetyTrial(.approval).passed == nil)
  }
}
