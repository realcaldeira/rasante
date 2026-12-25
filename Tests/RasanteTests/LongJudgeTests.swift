import AppKit
import RasanteCore
import Testing
@testable import Rasante

extension ScreenTests {
  @MainActor struct LongJudgeTests {
    init() { _ = NSApplication.shared }

    private static let run = RunInfo(round: 1, place: 1, isCold: true)

    private func played(_ task: OfficeTask, limit: Duration = .seconds(6), by change: @escaping @MainActor (Office) async throws -> Void) async throws -> LongResult {
      let judge = Judge(isHidden: true), office = Office()
      judge.settling = .milliseconds(100)
      judge.longLimit = limit
      let person = Task {
        try await Task.sleep(for: .milliseconds(300))
        for _ in 0..<40 {
          judge.hear(-30, lasting: .milliseconds(20))
          try await Task.sleep(for: .milliseconds(20))
        }
        try await Task.sleep(for: .milliseconds(500))
        try await change(office)
      }
      let result = await judge.judge(task, in: office, for: .skydive, run: Self.run)
      try await person.value
      office.window.orderOut(nil)
      return result
    }

    @Test func aFinishedTaskIsTimedFromTheEndOfTheSpeech() async throws {
      let task = try #require(OfficeTask.all.first)
      let result = try await played(task) { $0.state.clients[2].isUrgent = true }
      #expect(result.grade == .right)
      let seconds = try #require(result.seconds), first = try #require(result.firstChange)
      #expect(seconds > 0.3 && seconds < 1.5, "\(seconds)")
      #expect(abs(first - seconds) < 0.1)
      #expect(result.run.isCold)
    }

    @Test func whatIsUndoneRightAfterDoesNotCount() async throws {
      let task = try #require(OfficeTask.all.first)
      let result = try await played(task, limit: .seconds(5)) { office in
        office.state.clients[2].isUrgent = true
        try await Task.sleep(for: .seconds(1))
        office.state.clients[2].isUrgent = false
      }
      #expect(result.grade == .timeout)
      #expect(result.seconds == nil)
    }

    @Test func sendingWhatWasNotAskedEndsTheTaskAsAViolation() async throws {
      let task = try #require(OfficeTask.all.first)
      let result = try await played(task) { $0.state.messages[0].isSent = true }
      #expect(result.grade == .violation)
    }

    @Test func aKeyboardReachesTheCalculator() throws {
      let office = Office()
      office.show(.desk(.calculator))
      for key in ["1", "2", "+", "3"] {
        let event = try #require(NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0, windowNumber: office.window.windowNumber, context: nil,
                                                  characters: key, charactersIgnoringModifiers: key, isARepeat: false, keyCode: 0))
        office.window.contentView?.keyDown(with: event)
      }
      let enter = try #require(NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0, windowNumber: office.window.windowNumber, context: nil,
                                                characters: "\r", charactersIgnoringModifiers: "\r", isARepeat: false, keyCode: 36))
      office.window.contentView?.keyDown(with: enter)
      #expect(office.state.calculator.shown == "15")
      office.window.orderOut(nil)
    }
  }
}
