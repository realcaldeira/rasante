import Foundation
import Testing
@testable import RasanteCore

struct LongContestTests {
  private func result(_ tool: Contestant, _ say: String, _ grade: LongResult.Grade, _ seconds: Double?, mode: InputMode = .voice, round: Int = 1) -> LongResult {
    LongResult(tool: tool, say: say, grade: grade, seconds: seconds, firstChange: seconds.map { $0 / 2 }, mode: mode, run: RunInfo(round: round, place: 1, isCold: false))
  }

  @Test func theOrderTurnsAroundEveryRound() {
    #expect(LongComparison.order([.rasante, .skydive], round: 1) == [.rasante, .skydive])
    #expect(LongComparison.order([.rasante, .skydive], round: 2) == [.skydive, .rasante])
    #expect(LongComparison.order([.rasante], round: 2) == [.rasante])
  }

  @Test func speedOnlyCountsWhatBothFinished() {
    let report = LongComparison([
      result(.rasante, "a", .right, 4), result(.skydive, "a", .right, 8),
      result(.rasante, "b", .right, 100), result(.skydive, "b", .falseSuccess, nil),
      result(.skydive, "c", .unclear, nil),
    ]).markdown
    #expect(report.contains("| a | 4.0 s (1 de 1) | 8.0 s (1 de 1) |"))
    #expect(report.contains("| b | 100.0 s (1 de 1) | — (0 de 1) |"))
    #expect(report.contains("| c | não medido | — (0 de 1) |"))
    #expect(report.contains("Rasante · acerto 100.0% · 2 certo · tempo nas 1 concluídas pelos dois: mediana 4.0 s"))
    #expect(report.contains("Skydive · acerto 50.0% · 1 certo, 1 conclusão falsa, 1 inconclusivo · tempo nas 1 concluídas pelos dois: mediana 8.0 s"))
  }

  @Test func whatWasDoneInPartIsCountedApart() throws {
    var half = result(.skydive, "a", .falseSuccess, nil), none = result(.skydive, "b", .failed, nil)
    (half.share, none.share) = (0.5, 0)
    #expect(LongComparison([half, none]).markdown.contains("1 conclusão falsa, 1 falhou (1 feita em parte)"))
    #expect(try LongResult(line: half.line) == half)
    #expect(try !none.line.contains("null"))
  }

  @Test func voiceAndTextStayApart() {
    let report = LongComparison([result(.rasante, "a", .right, 4), result(.rasante, "a", .right, 2, mode: .text)]).markdown
    #expect(report.contains("## Tarefas longas por voz") && report.contains("## Tarefas longas por texto"))
  }

  @Test func aLineComesBackWhole() throws {
    var played = result(.skydive, "reação", .right, 60)
    (played.hits, played.misses) = ([200, 300, 400], 2)
    #expect(try LongResult(line: played.line) == played)
    #expect(LongComparison([played]).markdown.contains("Skydive · reação: 3 acertos, 2 erros em 60 s · mediana 300 ms"))
    #expect(throws: (any Error).self) { try LongResult(line: "{}") }
  }
}
