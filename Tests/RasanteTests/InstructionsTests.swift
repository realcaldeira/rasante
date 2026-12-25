import Foundation
import RasanteCore
import Testing
@testable import Rasante

struct InstructionsTests {
  private static let source = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().appending(path: "Sources/RasanteCore/ClaudeBrain.swift")

  private func instructions() throws -> String {
    let pieces = try String(contentsOf: Self.source, encoding: .utf8).components(separatedBy: "\"\"\"")
    return stride(from: 1, to: pieces.count, by: 2).map { pieces[$0] }.joined(separator: "\n")
  }

  private func plain(_ text: String) -> String {
    text.folding(options: [.diacriticInsensitive, .caseInsensitive], locale: Locale(identifier: "pt_BR")).split { !$0.isLetter && !$0.isNumber }.joined(separator: " ")
  }

  @MainActor @Test func noExampleComesFromTheTestScreens() throws {
    let said = " \(plain(try instructions())) ", state = Office.State()
    let people = Set(state.clients.map(\.name) + state.messages.map(\.from))
    for name in people.union(people.compactMap { $0.split(separator: " ").first.map(String.init) }) { #expect(!said.contains(" \(plain(name)) "), "\(name)") }
  }

  @MainActor @Test func noExampleRepeatsATestSentence() throws {
    let contest = ContestTask.all + ContestTask.natural + ContestTask.flowing + ContestTask.visual + ContestTask.drawing + ContestTask.benchmark
    let office = OfficeTask.all + OfficeTask.hard + OfficeTask.lists + OfficeTask.safety + OfficeTask.talk + OfficeTask.fresh + OfficeTask.unseen + OfficeTask.held + OfficeTask.sealed + OfficeTask.blind
    let asked = (contest.map(\.say) + office.flatMap { [$0.say, $0.correction ?? ""] } + Sample.sentences).map { " \(plain($0)) " }
    let examples = try instructions().matches(of: /"([^"\n]+)"/).map { plain(String($0.output.1)) }.filter { $0.split(separator: " ").count > 1 }
    let kinds = ["me mostra onde fica", "me ensina a", "me avisa quando", "meu nome"]
    #expect(examples.count > 20)
    for example in Set(examples) where !kinds.contains(example) {
      for sentence in asked where sentence.contains(" \(example) ") { Issue.record("“\(example)” em “\(sentence)”") }
    }
  }
}
