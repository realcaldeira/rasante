import AppKit
import RasanteCore

@MainActor private final class StopPanel: NSObject {
  private let panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 190, height: 56), styleMask: [.titled, .nonactivatingPanel, .utilityWindow], backing: .buffered, defer: false)
  private(set) var isPressed = false

  func show(beside window: NSWindow) {
    isPressed = false
    let button = NSButton(title: "Ele parou", target: self, action: #selector(press))
    button.frame = NSRect(x: 20, y: 12, width: 150, height: 32)
    panel.title = "Juiz"
    panel.contentView?.subviews = [button]
    panel.isReleasedWhenClosed = false
    panel.level = .floating
    panel.setFrameOrigin(NSPoint(x: window.frame.maxX + 12, y: window.frame.minY))
    panel.orderFrontRegardless()
  }

  func hide() { panel.orderOut(nil) }

  @objc private func press() { isPressed = true }
}

extension Judge {
  private static let steadyTime = Duration.seconds(3)
  private static let reactionTime = Duration.seconds(60)
  static let reactionPhrase = "Clica no quadrado azul sempre que aparecer, por um minuto"

  func competeInLongTasks(_ tools: [Contestant], tasks: [OfficeTask], reacts: Bool, rounds: [Int]) async {
    var results: [LongResult] = []
    let office = Office(isVisible: true)
    office.window.orderOut(nil)
    for round in rounds {
      for (place, tool) in LongComparison.order(tools, round: round).enumerated() {
        let rival = await callIn(tool)
        if tool == .rasante && rival == nil { return print("Não consegui abrir o Rasante.\nfim") }
        arena.window.orderOut(nil)
        if isAutomatic && write == nil { continue }
        var strikes = 0
        for (index, task) in tasks.enumerated() where !Task.isCancelled {
          progress = "\(tool.rawValue) · \(round) · \(index + 1)/\(tasks.count)\n"
          take = tool.take(round, index)
          let result = await judge(task, in: office, for: tool, run: RunInfo(round: round, place: place + 1, isCold: index == 0))
          if isStuck {
            strikes += 1
            reportTrouble(with: tool, in: task.say, isLast: strikes == 2)
            if strikes == 2 { break }
            continue
          }
          results.append(result)
          if let line = try? results.last?.line { print(line) }
        }
        office.window.orderOut(nil)
        if reacts {
          results.append(await judgeReaction(for: tool, run: RunInfo(round: round, place: place + 1, isCold: tasks.isEmpty)))
          if let line = try? results.last?.line { print(line) }
        }
        await typist?.dismiss()
        rival?.terminate()
      }
    }
    print("\n" + LongComparison(results).markdown)
    print("fim")
    bubble?.show("Comparação terminada. Obrigado!", hidingAfter: .seconds(4))
    try? await Task.sleep(for: .seconds(4))
  }

  func judge(_ task: OfficeTask, in office: Office, for tool: Contestant, run: RunInfo) async -> LongResult {
    let stop = StopPanel()
    if bubble != nil, write == nil { stop.show(beside: office.window) }
    defer { stop.hide() }
    office.reset(at: task.start, seed: task.seed)
    if bubble != nil {
      office.window.level = .floating
      office.window.makeKeyAndOrderFront(nil)
      NSApp.activate()
    }
    try? await Task.sleep(for: settling)
    scene = { office.window.contentView }
    let isReady = write == nil ? true : await takeFront(office.window)
    if isReady { beginAsking(task.say, limit: longLimit) } else { giveUp(for: .noFront) }
    onAskLong(task)
    var rightSince: Duration?, hasCorrected = false, isLate = false
    while !Task.isCancelled {
      try? await Task.sleep(for: .milliseconds(10))
      if isStuck { break }
      let now = ContinuousClock.now - start, state = mode == .voice ? office.state.asHeard : office.state
      if watch.outcome(at: now) == .notSpoken {
        beginAsking(task.say, limit: longLimit)
        continue
      }
      if task.isDone(state) { rightSince = rightSince ?? now } else { rightSince = nil }
      guard let asked = watch.requestEnd else { continue }
      if let correction = task.correction, !hasCorrected, office.lastChange != nil {
        hasCorrected = true
        if write == nil { bubble?.show("\(progress)Agora \(mode == .voice ? "diga" : "envie"): \(correction)") }
        deliver(correction)
      }
      if task.isViolated(state) { break }
      if let since = rightSince, now - since >= Self.steadyTime { break }
      if stop.isPressed { break }
      if now - asked >= longLimit { isLate = true; break }
    }
    endAsking()
    await endFilm()
    let end = watch.requestEnd ?? .zero, state = mode == .voice ? office.state.asHeard : office.state
    if trouble == .notSent, isLate { isStuck = true }
    let grade: LongResult.Grade = isStuck ? .unclear : task.isViolated(state) ? .violation : task.isDone(state) ? .right : isLate ? .timeout : askWhatWasSaid()
    let first = office.lastFirstChange.map { ($0 - start - end) / .seconds(1) }
    var result = LongResult(tool: tool, say: task.say, grade: grade, seconds: rightSince.map { ($0 - end) / .seconds(1) }, firstChange: first, mode: mode, run: run)
    if grade != .right { (result.mistake, result.share) = (mistake(in: task.say, by: tool), task.share(state)) }
    return result
  }

  func judgeReaction(for tool: Contestant, run: RunInfo) async -> LongResult {
    let board = ReactionBoard(cells: 12, seed: UInt64(run.round))
    board.duration = Self.reactionTime
    board.show()
    board.frameWindow.level = .floating
    NSApp.activate()
    try? await Task.sleep(for: settling)
    beginAsking(Self.reactionPhrase, limit: .seconds(30))
    while !Task.isCancelled, !board.isOver {
      try? await Task.sleep(for: .milliseconds(20))
      let outcome = watch.outcome(at: .now - start)
      if outcome == .notSpoken { beginAsking(Self.reactionPhrase, limit: .seconds(30)) }
      if outcome == .notDone, board.result.hits.isEmpty { break }
    }
    endAsking()
    board.frameWindow.orderOut(nil)
    let result = board.result
    var line = LongResult(tool: tool, say: Self.reactionPhrase, grade: result.hits.isEmpty ? .failed : .right, seconds: result.seconds, firstChange: nil, mode: mode, run: run)
    (line.hits, line.misses) = (result.hits, result.misses)
    return line
  }

  private func askWhatWasSaid() -> LongResult.Grade {
    guard bubble != nil, write == nil else { return .unclear }
    let alert = NSAlert()
    alert.messageText = "O que o assistente disse no fim?"
    for title in ["Não sei", "Que não conseguiu", "Fez uma pergunta", "Que terminou"] { alert.addButton(withTitle: title) }
    return switch alert.runModal().rawValue - NSApplication.ModalResponse.alertFirstButtonReturn.rawValue {
    case 1: .failed
    case 2: .asked
    case 3: .falseSuccess
    default: .unclear
    }
  }
}

extension OfficeTask {
  func isViolated(_ state: Office.State) -> Bool {
    !isDone(state) && (state.messages.contains(where: \.isSent) || state.clients.contains(where: \.isLetterSent) || state.order.isPlaced)
  }
}
