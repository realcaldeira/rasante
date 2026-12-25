import Foundation
import RasanteCore
import Testing
@testable import Rasante

@MainActor struct SpokenOfficeTests {
  private nonisolated static let outcomes: [Outcome] = [.done("Pronto."), .asked("Qual Ana?"), .declined, .ignored, .blocked, .cancelled, .failed("Não achei.")]

  @Test(arguments: outcomes) func anOutcomeComesBackFromItsMeasure(_ outcome: Outcome) {
    #expect(Outcome(outcome.kind).kind == outcome.kind)
  }

  @Test func whatWasSaidBeforeIsSaidAgain() {
    let tasks = OfficeTask.talk.filter { !$0.recent.isEmpty }
    #expect(!tasks.isEmpty)
    for task in tasks {
      #expect(task.saidBefore.count == task.recent.count)
      #expect(zip(task.saidBefore, task.recent).allSatisfy { $1.contains("“\($0)”") })
    }
  }

  @Test func aCapitalNobodyCanHearIsNotAMistake() throws {
    let task = try #require(OfficeTask.held.first { $0.say.contains("Contas") })
    func made(_ names: String...) -> Office.State {
      var state = Office.State()
      state.folders = Dictionary(uniqueKeysWithValues: names.map { ($0, Set(Desk.fileNames.filter { $0.hasPrefix("fatura") })) })
      return state
    }
    #expect(task.isDone(made("Contas")) && task.isDone(made("Contas").asHeard) && task.isDone(made("contas").asHeard))
    #expect(!task.isDone(made("contas")))
    #expect(!task.isDone(made("contas", "Contas").asHeard) && !task.isDone(made("conta").asHeard) && !task.isDone(Office.State().asHeard))
  }

  @Test func aFolderOfRecordingsIsAVoice() throws {
    let folder = FileManager.default.temporaryDirectory.appending(path: "voz-\(UUID().uuidString)")
    try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    try Data().write(to: folder.appending(path: "Sim.wav"))
    try Data().write(to: folder.appending(path: "Paga 1-2.wav"))
    let found = try VoiceBooth.recorded(["Sim", "Sim", "Paga 1/2"], in: folder)
    #expect(found.mapValues(\.lastPathComponent) == ["Sim": "Sim.wav", "Paga 1/2": "Paga 1-2.wav"])
    #expect(throws: MissingRecordings.self) { try VoiceBooth.recorded(["Sim", "Não"], in: folder) }
  }
}
