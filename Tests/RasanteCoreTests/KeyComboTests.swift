import Testing
@testable import RasanteCore

struct KeyComboTests {
  @Test(arguments: ["cmd+shift+d", "shift+cmd+d", "Command + Shift + D", "⌘+⇧+d"])
  func readsTheSameShortcutHoweverItIsWritten(text: String) {
    #expect(KeyCombo(text) == KeyCombo(keyCode: 2, modifiers: [.command, .shift]))
  }

  @Test func enterAndReturnAreTheSameKey() {
    #expect(KeyCombo("enter") == KeyCombo("return"))
    #expect(KeyCombo("esc") == KeyCombo("escape"))
  }

  /// "+" também é o que separa as teclas.
  @Test func readsTheZoomShortcuts() {
    #expect(KeyCombo("cmd+-") == KeyCombo(keyCode: 27, modifiers: [.command]))
    #expect(KeyCombo("cmd+=") == KeyCombo(keyCode: 24, modifiers: [.command]))
    #expect(KeyCombo("cmd++") == KeyCombo(keyCode: 24, modifiers: [.command, .shift]))
  }

  @Test(arguments: ["", "cmd", "cmd+", "cmd+banana", "a+b"])
  func refusesWhatIsNotAShortcut(text: String) {
    #expect(KeyCombo(text) == nil)
  }

  @Test(arguments: [("cmd+v", true), ("cmd+shift+v", true), ("cmd+option+shift+v", true), ("cmd+c", false), ("v", false), ("cmd+x", false)])
  func whichOnesPaste(_ text: String, _ pastes: Bool) { #expect(KeyCombo(text)?.pastes == pastes) }
}
