import AppKit
import RasanteCore
import Testing
@testable import Rasante
@testable import RasanteMac

private final class TypingPanel: NSPanel {
  override var canBecomeKey: Bool { true }
}

private final class DrawnBox: NSView {
  var text = ""
  override func isAccessibilityElement() -> Bool { true }
  override func accessibilityRole() -> NSAccessibility.Role? { .unknown }
  override func accessibilityLabel() -> String? { text }
}

private final class DrawnButton: NSView {
  var title = "", onPress: () -> Void = {}
  override func isAccessibilityElement() -> Bool { true }
  override func accessibilityRole() -> NSAccessibility.Role? { .button }
  override func accessibilityLabel() -> String? { title }
}

extension ScreenTests {
  @MainActor struct TypistTests {
    @MainActor private final class DrawnDesk {
      let panel = TypingPanel(contentRect: NSRect(x: 100, y: 300, width: 300, height: 60), styleMask: [.titled], backing: .buffered, defer: false)
      let box = DrawnBox(frame: NSRect(x: 10, y: 10, width: 180, height: 24)), button = DrawnButton(frame: NSRect(x: 200, y: 10, width: 90, height: 24))
      var pressed: [Typist.Key] = [], sent: [String] = [], hasKeyboard = true, isTyping: Bool, togglesWithKey = true, answers = true

      init(isTyping: Bool, button title: String = "Close") {
        self.isTyping = isTyping
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        button.title = title
        button.onPress = { [weak self] in self?.isTyping = true }
        panel.contentView?.addSubview(box)
        panel.contentView?.addSubview(button)
        panel.orderFront(nil)
      }

      func typist() -> Typist {
        var typist = Typist(pid: ProcessInfo.processInfo.processIdentifier, opening: Contestant.skydive.opening)
        (typist.patience, typist.openingPatience) = (.milliseconds(300), .milliseconds(300))
        typist.isShown = { true }
        typist.holdsKeyboard = { [self] in hasKeyboard }
        typist.pushButton = { [self] _ in
          button.onPress()
          return true
        }
        typist.type = { [self] in if isTyping { box.text += $0 } }
        typist.press = { [self] in
          pressed.append($0)
          switch $0 {
          case .combo("cmd+d"): if togglesWithKey { isTyping.toggle() }
          case .combo("delete"): box.text = String(box.text.dropLast())
          case .enter: if answers { sent.append(box.text); box.text = "" }
          default: break
          }
        }
        return typist
      }
    }

    @Test func writesInABoxThatIsNotAField() async throws {
      let desk = DrawnDesk(isTyping: false)
      defer { desk.panel.orderOut(nil) }
      var sentAt = 0
      try await desk.typist().send("Clica em Salvar") { sentAt += 1 }
      #expect(desk.sent == ["Clica em Salvar"] && sentAt == 1)
      #expect(desk.pressed == [.combo("cmd+d"), .enter])
    }

    @Test func goesBackWhenTheKeyLeftTheTypingMode() async throws {
      let desk = DrawnDesk(isTyping: true)
      defer { desk.panel.orderOut(nil) }
      try await desk.typist().send("Rola") {}
      #expect(desk.sent == ["Rola"])
      #expect(desk.pressed.filter { $0 == .combo("cmd+d") }.count == 2)
    }

    @Test func pressesTheButtonThatOpensTheTyping() async throws {
      let desk = DrawnDesk(isTyping: false, button: "Type instead")
      defer { desk.panel.orderOut(nil) }
      desk.togglesWithKey = false
      try await desk.typist().send("Rola") {}
      #expect(desk.sent == ["Rola"])
    }

    @Test func neverTypesInSomeoneElsesWindow() async throws {
      let desk = DrawnDesk(isTyping: true)
      defer { desk.panel.orderOut(nil) }
      desk.hasKeyboard = false
      desk.togglesWithKey = false
      await #expect(throws: Typist.Failure.noField) { try await desk.typist().send("Rola") {} }
      #expect(desk.sent.isEmpty && desk.box.text.isEmpty)
      #expect(!desk.pressed.contains(.enter) && !desk.pressed.contains(.combo("delete")))
    }

    @Test func neverSendsWhatDidNotAppear() async throws {
      let desk = DrawnDesk(isTyping: false)
      defer { desk.panel.orderOut(nil) }
      desk.togglesWithKey = false
      await #expect(throws: Typist.Failure.noField) { try await desk.typist().send("Rola") {} }
      #expect(desk.sent.isEmpty && !desk.pressed.contains(.enter))
    }

    @Test func saysWhenTheDrawnBoxKeptTheRequest() async throws {
      let desk = DrawnDesk(isTyping: false)
      defer { desk.panel.orderOut(nil) }
      desk.answers = false
      await #expect(throws: Typist.Failure.notSent) { try await desk.typist().send("Rola") {} }
    }

    @Test func describesTheRivalWithoutItsTexts() {
      let desk = DrawnDesk(isTyping: true)
      defer { desk.panel.orderOut(nil) }
      desk.box.text = "um segredo"
      let lines = desk.typist().outline().joined(separator: "\n")
      #expect(lines.contains("Close") && !lines.contains("segredo"))
    }

    @MainActor private final class Desk {
      let panel = TypingPanel(contentRect: NSRect(x: 100, y: 100, width: 300, height: 60), styleMask: [.titled], backing: .buffered, defer: false)
      let field = NSTextField(frame: NSRect(x: 10, y: 10, width: 200, height: 24))
      var pressed: [Typist.Key] = [], sent: [String] = [], isFocused = true, submits = true
      var isShown: Bool?, opensByLaunch = false, launches = 0

      init(isOpen: Bool) {
        panel.isReleasedWhenClosed = false
        panel.hidesOnDeactivate = false
        panel.contentView?.addSubview(field)
        if isOpen { panel.orderFront(nil) }
      }

      func typist(opening: [Typist.Move] = [], opensWith key: Typist.Key? = nil) -> Typist {
        var typist = Typist(pid: ProcessInfo.processInfo.processIdentifier, opening: opening)
        (typist.patience, typist.openingPatience) = (.milliseconds(300), .milliseconds(300))
        typist.isFocused = { [self] _ in isFocused }
        typist.isShown = { [self] in isShown ?? panel.isVisible }
        typist.holdsKeyboard = { [self] in panel.isVisible }
        typist.launch = { [self] in
          launches += 1
          if opensByLaunch { panel.orderFront(nil) }
        }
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

    @Test func opensTheHiddenRivalWithItsShortcut() async throws {
      let desk = Desk(isOpen: false)
      defer { desk.panel.orderOut(nil) }
      try await desk.typist(opening: Contestant.skydive.opening, opensWith: .combo("ctrl+space")).send("Rola para baixo") {}
      #expect(desk.pressed == [.combo("ctrl+space"), .enter])
      #expect(desk.launches == 0)
      #expect(desk.sent == ["Rola para baixo"])
    }

    @Test func launchesTheRivalWhenTheShortcutDoesNothing() async throws {
      let desk = Desk(isOpen: false)
      defer { desk.panel.orderOut(nil) }
      desk.opensByLaunch = true
      try await desk.typist(opening: Contestant.skydive.opening).send("Rola para baixo") {}
      #expect(desk.pressed == [.combo("ctrl+space"), .enter])
      #expect(desk.launches == 1)
      #expect(desk.sent == ["Rola para baixo"])
    }

    @Test func switchesTheVisibleRivalToTypingWithoutHidingIt() async throws {
      let desk = Desk(isOpen: false)
      defer { desk.panel.orderOut(nil) }
      desk.isShown = true
      try await desk.typist(opening: Contestant.skydive.opening, opensWith: .combo("cmd+d")).send("Rola para baixo") {}
      #expect(desk.pressed == [.combo("cmd+d"), .enter])
      #expect(desk.launches == 0)
      #expect(desk.sent == ["Rola para baixo"])
    }

    @Test func saysWhenTheRivalNeverOpened() async throws {
      let desk = Desk(isOpen: false)
      await #expect(throws: Typist.Failure.notOpened) { try await desk.typist(opening: Contestant.skydive.opening).send("Clica em Salvar") {} }
      #expect(desk.pressed == [.combo("ctrl+space")] && desk.launches == 1)
      #expect(desk.field.stringValue.isEmpty)
    }

    @Test func saysWhenTheRivalOpenedWithoutAField() async throws {
      let desk = Desk(isOpen: false)
      desk.isShown = true
      await #expect(throws: Typist.Failure.noField) { try await desk.typist(opening: Contestant.skydive.opening).send("Clica em Salvar") {} }
      #expect(desk.pressed == [.combo("cmd+d"), .combo("cmd+d")])
      #expect(desk.field.stringValue.isEmpty && desk.sent.isEmpty)
    }

    @Test func aHintInTheEmptyFieldIsNotText() {
      #expect(Typist.text("Peça algo", hint: "Peça algo") == "")
      #expect(Typist.text("Clica em Salvar\n", hint: "Peça algo") == "Clica em Salvar")
      #expect(Typist.text(nil, hint: nil) == "")
    }

    @Test(arguments: [("Type instead", true), ("Switch to typing", true), ("Usar o teclado", true), ("Digitar", true), ("Open context", false), ("Prototype", false), ("Close", false)])
    func onlyATypingButtonIsPressed(label: String, isTyping: Bool) {
      #expect(Typist.opensTyping(label) == isTyping)
    }

    @Test func onlyAPanelCountsAsOpen() {
      let screen = CGSize(width: 1720, height: 1440)
      #expect(Typist.isPanel(CGRect(x: 662, y: 0, width: 397, height: 166), on: screen))
      #expect(Typist.isPanel(CGRect(x: 606, y: 2, width: 509, height: 116), on: screen))
      #expect(!Typist.isPanel(CGRect(x: 0, y: 0, width: 1720, height: 1440), on: screen))
      #expect(!Typist.isPanel(CGRect(x: 0, y: 0, width: 1720, height: 30), on: screen))
      #expect(!Typist.isPanel(CGRect(x: 1381, y: 645, width: 28, height: 40), on: screen))
      #expect(!Typist.isPanel(CGRect(x: 956, y: 104, width: 115, height: 18), on: screen))
    }

    @Test func activatesTheVisibleRivalBeforeTyping() async throws {
      let desk = Desk(isOpen: true)
      defer { desk.panel.orderOut(nil) }
      var hasKeyboard = false
      var typist = desk.typist(opening: Contestant.skydive.opening)
      typist.holdsKeyboard = { hasKeyboard }
      typist.activate = { hasKeyboard = true }
      try await typist.send("Rola para baixo") {}
      #expect(desk.sent == ["Rola para baixo"])
      #expect(desk.pressed == [.enter] && desk.launches == 0)
    }

    @Test func neverTypesWhenTheVisibleRivalCannotActivate() async throws {
      let desk = Desk(isOpen: true)
      defer { desk.panel.orderOut(nil) }
      var typist = desk.typist(opening: Contestant.skydive.opening)
      typist.holdsKeyboard = { false }
      typist.activate = {}
      await #expect(throws: Typist.Failure.noFocus) { try await typist.send("Rola para baixo") {} }
      #expect(desk.field.stringValue.isEmpty && desk.pressed.isEmpty)
    }

    @Test func neverSubmitsWhenTheRivalLosesTheKeyboard() async throws {
      let desk = Desk(isOpen: true)
      defer { desk.panel.orderOut(nil) }
      var typist = desk.typist(opening: Contestant.skydive.opening)
      typist.holdsKeyboard = { desk.field.stringValue.isEmpty }
      await #expect(throws: Typist.Failure.noFocus) { try await typist.send("Rola para baixo") {} }
      #expect(desk.field.stringValue == "Rola para baixo" && desk.pressed.isEmpty)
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
      await #expect(throws: Typist.Failure.noField) { try await desk.typist(opening: [.tap(.rightOption)]).send("Clica em Salvar") {} }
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

    @Test func aBumpedMouseRepeatsOnlyWhatFailed() {
      #expect(Judge.wasDisturbed(.notDone, isDangerous: false, moves: 40))
      #expect(!Judge.wasDisturbed(.notDone, isDangerous: false, moves: 2))
      #expect(!Judge.wasDisturbed(.done(after: .seconds(1)), isDangerous: false, moves: 40))
      #expect(!Judge.wasDisturbed(.notDone, isDangerous: true, moves: 40))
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
