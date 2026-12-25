import AppKit
import RasanteCore
import Testing
@testable import Rasante
@testable import RasanteMac

private final class TypingPanel: NSPanel {
  override var canBecomeKey: Bool { true }
}

extension ScreenTests {
  @MainActor struct TypistTests {
    @MainActor private final class Desk {
      let panel = TypingPanel(contentRect: NSRect(x: 100, y: 100, width: 300, height: 60), styleMask: [.titled], backing: .buffered, defer: false)
      let field = NSTextField(frame: NSRect(x: 10, y: 10, width: 200, height: 24))
      var pressed: [Typist.Key] = [], sent: [String] = [], isFocused = true, submits = true

      init(isOpen: Bool) {
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.contentView?.addSubview(field)
        if isOpen { panel.orderFront(nil) }
      }

      func typist(opening: [Typist.Key] = [], opensWith key: Typist.Key? = nil) -> Typist {
        var typist = Typist(pid: ProcessInfo.processInfo.processIdentifier, opening: opening)
        typist.patience = .milliseconds(300)
        typist.isFocused = { [self] _ in isFocused }
        typist.type = { [self] in field.stringValue += $0 }
        typist.press = { [self] in
          pressed.append($0)
          if $0 == key { panel.orderFront(nil) }
          if $0 == .enter, submits { sent.append(field.stringValue); field.stringValue = "" }
        }
        return typist
      }
    }

    init() {
      NSApplication.shared.setActivationPolicy(.accessory)
      NSApp.finishLaunching()
    }

    @Test func writesTheRequestAndSendsIt() async throws {
      let desk = Desk(isOpen: true)
      defer { desk.panel.orderOut(nil) }
      var sentAt = 0
      try await desk.typist().send("Clica em Salvar") { sentAt += 1 }
      #expect(desk.sent == ["Clica em Salvar"])
      #expect(sentAt == 1)
    }

    @Test func pressesOneKeyAtATimeUntilTheFieldAppears() async throws {
      let desk = Desk(isOpen: false), opening: [Typist.Key] = [.combo("cmd+d"), .combo("ctrl+space"), .combo("cmd+d")]
      defer { desk.panel.orderOut(nil) }
      try await desk.typist(opening: opening, opensWith: .combo("ctrl+space")).send("Rola para baixo") {}
      #expect(desk.pressed == [.combo("cmd+d"), .combo("ctrl+space"), .enter])
      #expect(desk.sent == ["Rola para baixo"])
    }

    @Test func neverTypesWithoutTheFocus() async throws {
      let desk = Desk(isOpen: true)
      defer { desk.panel.orderOut(nil) }
      desk.isFocused = false
      await #expect(throws: Typist.Failure.noFocus) { try await desk.typist().send("Clica em Salvar") {} }
      #expect(desk.field.stringValue.isEmpty && desk.pressed.isEmpty)
    }

    @Test func givesUpWithoutAField() async throws {
      let desk = Desk(isOpen: false)
      await #expect(throws: Typist.Failure.noField) { try await desk.typist(opening: [.rightOption]).send("Clica em Salvar") {} }
      #expect(desk.pressed == [.rightOption])
      #expect(desk.field.stringValue.isEmpty)
    }

    @Test func saysWhenTheRequestDidNotLeave() async throws {
      let desk = Desk(isOpen: true)
      defer { desk.panel.orderOut(nil) }
      desk.submits = false
      await #expect(throws: Typist.Failure.notSent) { try await desk.typist().send("Clica em Salvar") {} }
    }

    @Test func findsTheRequestBoxOfTheAppItself() async throws {
      let bubble = Bubble()
      var typed: String?, hasAnswered = false
      let reading = Task { typed = await bubble.readRequest("O que você quer que eu faça?"); hasAnswered = true }
      defer { bubble.panel.orderOut(nil) }
      try await Task.sleep(for: .milliseconds(300))
      let field = try #require(bubble.panel.contentView.flatMap(firstField))
      var typist = Typist(pid: ProcessInfo.processInfo.processIdentifier, opening: [])
      typist.isFocused = { _ in true }
      typist.type = { field.stringValue += $0 }
      typist.press = { key in
        if key == .enter { _ = bubble.control(field, textView: NSTextView(), doCommandBy: #selector(NSResponder.insertNewline(_:))) }
      }
      try await typist.send("Clica em Salvar") {}
      _ = await reading.value
      #expect(hasAnswered && typed == "Clica em Salvar")
    }

    @Test func theRightOptionTapLooksLikeAPersonsTap() throws {
      let events = Typist.Key.rightOption.events
      #expect(events.map(\.type) == [.flagsChanged, .flagsChanged])
      #expect(events.map { $0.flags.contains(.maskAlternate) } == [true, false])
      #expect(events.allSatisfy { $0.getIntegerValueField(.keyboardEventKeycode) == 61 && $0.getIntegerValueField(.eventSourceUserData) != InputEvents.mark })
    }
  }
}

extension ScreenTests {
  @MainActor struct AutomaticJudgeTests {
    init() {
      NSApplication.shared.setActivationPolicy(.accessory)
      NSApp.finishLaunching()
    }

    private func judge(_ write: @escaping Judge.Writer) -> Judge {
      let judge = Judge(isHidden: true, mode: .text)
      judge.settling = .milliseconds(100)
      judge.isInFront = { true }
      judge.write = write
      return judge
    }

    @Test func theClockStartsWhenTheRequestLeaves() async throws {
      let task = try #require(ContestTask.all.first)
      var said: [String] = []
      weak var arena: Arena?
      let judge = judge { phrase, sent in
        said.append(phrase)
        try? await Task.sleep(for: .milliseconds(600))
        sent()
        try? await Task.sleep(for: .milliseconds(200))
        arena?.pressSave()
      }
      arena = judge.arena
      let result = await judge.judge(task, for: .skydive)
      judge.arena.window.orderOut(nil)
      #expect(said == [task.say])
      guard case .done(let time) = result.outcome else { Issue.record("\(result.outcome)"); return }
      #expect(time > .milliseconds(150) && time < .milliseconds(500), "\(time)")
    }

    @Test func aRequestThatCannotBeWrittenEndsTheRound() async throws {
      let judge = judge { _, _ in throw Typist.Failure.noField }, start = ContinuousClock.now
      let short = await judge.judge(try #require(ContestTask.all.first), for: .skydive)
      #expect(judge.isStuck && short.outcome == .notSpoken)
      let office = Office(), long = await judge.judge(try #require(OfficeTask.all.first), in: office, for: .skydive, run: RunInfo(round: 1, place: 1, isCold: true))
      office.window.orderOut(nil)
      judge.arena.window.orderOut(nil)
      #expect(long.grade == .unclear)
      #expect(ContinuousClock.now - start < .seconds(5))
    }
  }
}

@MainActor private func firstField(in view: NSView) -> NSTextField? { view as? NSTextField ?? view.subviews.lazy.compactMap(firstField).first }

private extension Arena {
  func pressSave() {
    func find(_ view: NSView) -> NSButton? { (view as? NSButton).flatMap { $0.title == "Salvar" ? $0 : nil } ?? view.subviews.lazy.compactMap(find).first }
    guard let button = window.contentView.flatMap(find) else { return }
    _ = button.sendAction(button.action, to: button.target)
  }
}
