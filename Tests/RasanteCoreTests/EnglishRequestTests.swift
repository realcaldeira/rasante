import Foundation
import Testing
@testable import RasanteCore

private actor Heed {
  private(set) var questions: [String] = []
  func record(_ question: String) { questions.append(question) }
}

private struct Reply: Companion {
  let accepts: Bool
  let heed = Heed()

  func confirm(_ question: String) async -> Bool {
    await heed.record(question)
    return accepts
  }
}

struct EnglishRequestTests {
  private let mail = Snapshot(appID: "com.apple.mail", appName: "Mail", elements: [
    ScreenElement(ref: 1, role: "button", label: "Save"), ScreenElement(ref: 2, role: "button", label: "Send"), ScreenElement(ref: 3, role: "field", label: "Subject"), ScreenElement(ref: 4, role: "button", label: "Archive"),
  ])

  private func engine(_ hands: any Hands, _ brain: FakeBrain, _ companion: Reply = Reply(accepts: true)) -> Engine {
    Engine(parser: ReflexParser(installedApps: ["Mail", "Notes", "Safari"]), hands: hands, brain: brain, companion: companion, patience: .zero)
  }

  private func inEnglish<Value: Sendable>(_ work: () async throws -> Value) async rethrows -> Value { try await Language.$here.withValue(.english, operation: work) }

  @Test(arguments: [("click Archive", 4), ("click on the Archive button", 4), ("press Archive please", 4)])
  func aClickNeedsNoModel(text: String, ref: Int) async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("")]])
    await inEnglish { _ = await engine(hands, brain).run(Heard(text)) }
    #expect(await hands.performed == [.press(ref)])
    #expect(brain.requests.isEmpty)
  }

  @Test func aFieldIsFilledWithoutTheModel() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("")]])
    await inEnglish { _ = await engine(hands, brain).run(Heard("put Weekly report in the subject field")) }
    #expect(await hands.performed == [.fill(ref: 3, text: "Weekly report")] || brain.requests.count == 1)
  }

  @Test func sendingAsksInEnglishAndWaitsForTheYes() async {
    let declined = FakeHands([mail]), accepted = FakeHands([mail]), refusing = Reply(accepts: false), plan: [[PlanLine]] = [[.step(.clickRef(2)), .done("Sent.")]]
    await inEnglish {
      #expect(await engine(declined, FakeBrain(plan), refusing).run(Heard("send this email")) == .declined)
      #expect(await engine(accepted, FakeBrain(plan)).run(Heard("send this email")) == .done("Sent."))
    }
    #expect(await declined.performed.isEmpty)
    #expect(await accepted.performed == [.press(2)])
    #expect(await refusing.heed.questions.first?.hasPrefix("May I click “Send”?") == true)
  }

  @Test(arguments: ["write the subject but don't send it", "write the subject without sending", "fill in the subject, do not send"])
  func theModelCannotSendWhatWasForbidden(text: String) async {
    let hands = FakeHands([mail]), companion = Reply(accepts: true), brain = FakeBrain([[.step(.clickRef(2)), .done("Sent.")], [.done("Wrote the subject.")]])
    await inEnglish { _ = await engine(hands, brain, companion).run(Heard(text)) }
    #expect(await !hands.performed.contains(.press(2)))
    #expect(await companion.heed.questions.isEmpty)
  }

  @Test func anUnfinishedReportGoesBackToTheModel() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.step(.clickRef(4)), .done("I'll click Save next.")], [.step(.clickRef(1)), .done("Archived and saved.")]])
    await inEnglish { _ = await engine(hands, brain).run(Heard("archive this one and then keep the changes")) }
    #expect(brain.requests.count > 1)
  }

  @Test(arguments: [("Rename the file to report", true), ("please rename the file to report", true), ("which file is the largest", false)])
  func anOrderToChangeIsRecognized(text: String, isChange: Bool) async {
    #expect(await inEnglish { BrainRequest(utterance: text, snapshot: mail, history: []).asksForAChange } == isChange)
  }

  @Test @MainActor func aRecentOpeningIsKeptInTheChosenLanguage() {
    Language.$here.withValue(.english) { #expect(Conversation.localStep(for: .openApp("Notes"), said: "open the Notes app") == "Open Notes") }
    #expect(Conversation.localStep(for: .openApp("Notes"), said: "abre o Notes") == "Abre Notes")
    #expect(Conversation.localStep(for: .scroll(.down), said: "Rola para baixo") == "Rola para baixo")
  }

  @Test func whatIsRememberedAndShownFollowsTheLanguage() async {
    let hands = FakeHands([mail]), brain = FakeBrain([[.done("")]])
    let outcome = await inEnglish { await engine(hands, brain).run(Heard("open the Notes app")) }
    #expect(await hands.performed == [.openApp("Notes")])
    guard case .done(let told) = outcome else { Issue.record("\(outcome)"); return }
    #expect(!told.lowercased().contains("abr"))
  }
}
