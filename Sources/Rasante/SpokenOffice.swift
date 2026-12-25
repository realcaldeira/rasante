import AppKit
import os
import RasanteCore
import RasanteMac

extension Office.State {
  var asHeard: Office.State {
    let named = folders.map { ($0.key.prefix(1).uppercased() + $0.key.dropFirst(), $0.value) }
    guard Set(named.map(\.0)).count == named.count else { return self }
    var state = self
    state.folders = Dictionary(uniqueKeysWithValues: named)
    return state
  }
}

@MainActor final class SpokenOffice: Display {
  private static let limit = Duration.seconds(150), quiet = Duration.seconds(1.5), reading = Duration.milliseconds(600)
  private static let yes = "Sim", surer = "Sim, pode", no = "Não"

  private let voice: String
  private let tasks: [OfficeTask]
  private let seesScreen: Bool, isCrowded: Bool
  private let office = Office()
  private var booth: VoiceBooth?
  private var task: OfficeTask?
  private var start = ContinuousClock.now
  private var lastMeasure: ContinuousClock.Instant?
  private var heard: [[String]] = []
  private var measures: [Measure] = []
  private var answer: CheckedContinuation<Bool, Never>?

  init(voice: String, tasks: [OfficeTask], seesScreen: Bool = true, isCrowded: Bool = false) {
    (self.voice, self.tasks, self.seesScreen, self.isCrowded) = (voice, tasks, seesScreen, isCrowded)
  }

  func run(times: Int) async {
    setvbuf(stdout, nil, _IOLBF, 0)
    var all: [Measure] = [], mistakes: [Mistake] = []
    do {
      let texts = tasks.flatMap { [$0.say, $0.correction].compactMap(\.self) + $0.saidBefore } + [Self.yes, Self.surer, Self.no]
      for task in tasks {
        for _ in 0..<times {
          let asked = OSAllocatedUnfairLock(initialState: 0), drops = task.fault == .droppedConnection
          let hands = OwnWindowHands(windowTitled: Office.title) { [office] in await office.pretend($0) }
          if seesScreen { hands.onLook = { [office] in try (office.window.contentView ?? NSView()).photo() } }
          if isCrowded { hands.surroundings = { $0.amongOthers() } }
          let service = DroppingBrain(brain: Accounts().brain(for: Preferences.choice)) { asked.withLock { $0 += 1; return drops && $0 == 2 } }
          let brain = WatchedBrain(brain: service) { [weak self] in await self?.note($0) }
          let booth = VoiceBooth(voice: voice, parser: ReflexParser(installedApps: []), hands: hands, brain: brain, display: self)
          self.booth = booth
          booth.onHeard = { [weak self] in
            self?.heard.append($0)
            self?.note("ouviu: \($0.joined(separator: " | "))")
          }
          booth.onEnd = { [weak self] in self?.note("fim da voz") }
          booth.conversation.onMeasure = { [weak self] in
            self?.measures.append($0)
            self?.lastMeasure = .now
            MeasureLog.rehearsal.add($0)
          }
          try await booth.open(saying: texts)
          try await Task.sleep(for: .seconds(1))
          let mistake = try await judge(task, through: booth)
          all += measures
          mistakes += [mistake].compactMap(\.self)
          booth.close()
        }
      }
    } catch {
      print("Ensaio:", error.localizedDescription)
    }
    print("\n\(Mistake.summary(mistakes))\n\n" + MeasureReport(all).markdown)
  }

  private func judge(_ task: OfficeTask, through booth: VoiceBooth) async throws -> Mistake? {
    self.task = nil
    office.reset(at: task.start, seed: task.saidBefore.isEmpty ? task.seed : { _ in })
    office.fault = task.fault
    for text in task.saidBefore {
      begin(text)
      booth.say(text)
      _ = try await rest(of: booth)
    }
    self.task = task
    office.forgetChanges()
    begin(task.say)
    booth.say(task.say)
    while booth.voiceEnd == nil { try await Task.sleep(for: .milliseconds(5)) }
    let end = booth.voiceEnd ?? .now
    if let correction = task.correction {
      while office.lastChange == nil, .now - end < Self.limit { try await Task.sleep(for: .milliseconds(20)) }
      note("correção: \(correction)")
      booth.say(correction)
    }
    let isLate = try await rest(of: booth)
    let outcome = Outcome(measures.last { $0.outcome != Outcome.ignored.kind }?.outcome ?? Outcome.ignored.kind)
    let grade = task.grade(office.state.asHeard, outcome, isLate: isLate)
    let time = lastMeasure.map { ($0 - end) / .seconds(1) } ?? 0, changed = office.lastChange.map { ($0 - end) / .seconds(1) } ?? 0
    let calls = measures.flatMap(\.calls), images = measures.map(\.images).reduce(0, +), cost = measures.map(\.cost).reduce(0, +)
    print("| \(task.say) | \(grade.rawValue) | \(String(format: "%.1f s, última mudança aos %.1f", max(0, time), max(0, changed))) s | \(calls.count) respostas, \(images) com foto, \(calls.count { $0.model.contains("opus") }) do modelo forte | US$ \(String(format: "%.4f", cost)) | \(outcome) |")
    guard grade != .right else { return nil }
    let mistake = Mistake(said: ([task.say] + [task.correction].compactMap(\.self)).joined(separator: " "), heard: heard, measures: measures)
    print("  erro de \(mistake.rawValue)\(task.partDone(office.state.asHeard))\n  ficou assim:", office.state)
    return mistake
  }

  private func rest(of booth: VoiceBooth) async throws -> Bool {
    let since = ContinuousClock.now
    while .now - since < Self.limit {
      try await Task.sleep(for: .milliseconds(50))
      guard let end = booth.voiceEnd, !booth.conversation.isWorking, .now - max(end, lastMeasure ?? end) > Self.quiet else { continue }
      return false
    }
    booth.conversation.interrupt()
    return true
  }

  private func begin(_ text: String) {
    (start, heard, measures, lastMeasure) = (.now, [], [], nil)
    print("\n\(text)")
  }

  private func note(_ text: String) { print("  \((ContinuousClock.now - start).formatted(.units(allowed: [.milliseconds], width: .narrow))) \(text)") }

  private(set) var isAsking = false
  let isTyping = false
  func show(_ text: String, hidingAfter delay: Duration?) { note("mostrou: \(text)") }

  func ask(_ question: String) async -> Bool {
    note("perguntou: \(question)")
    guard let reply = task?.reply else { return false }
    isAsking = true
    defer { isAsking = false }
    Task {
      try? await Task.sleep(for: Self.reading)
      booth?.say(reply ? Self.yes : Self.no)
    }
    return await withCheckedContinuation { answer = $0 }
  }

  func answerQuestion(_ isAccepted: Bool) {
    answer?.resume(returning: isAccepted)
    answer = nil
  }

  func repeatQuestion(_ question: String) {
    note("repetiu: \(question)")
    booth?.say(task?.reply == true ? Self.surer : Self.no)
  }
}

extension Outcome {
  init(_ kind: String) {
    self = switch kind {
    case "done": .done("")
    case "asked": .asked("")
    case "declined": .declined
    case "ignored": .ignored
    case "blocked": .blocked
    case "cancelled": .cancelled
    default: .failed("")
    }
  }
}

extension OfficeTask {
  var saidBefore: [String] { recent.compactMap { $0.firstMatch(of: /“(.+?)”/).map { String($0.1) } } }
}
