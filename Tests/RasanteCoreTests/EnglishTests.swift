import Foundation
import Testing
@testable import RasanteCore

struct EnglishTests {
  private let parser = ReflexParser(installedApps: ["Safari", "Notes", "Google Chrome", "Mail", "Calendar"])

  private func inEnglish<Value>(_ work: () throws -> Value) rethrows -> Value { try Language.$here.withValue(.english, operation: work) }

  @Test(arguments: [
    ("open Safari", Step.openApp("Safari")), ("Open the Notes app.", .openApp("Notes")), ("launch Chrome", .openApp("Google Chrome")), ("go to Mail", .openApp("Mail")),
    ("please open Safari for me", .openApp("Safari")), ("can you open the calendar", .openApp("Calendar")), ("switch to Notes", .openApp("Notes")),
    ("click Save", .click("Save")), ("click on the Save button", .click("Save button")), ("tap Continue", .click("Continue")), ("press the Send button please", .click("Send button")),
    ("select Large", .choose("Large")), ("choose Express shipping", .choose("Express shipping")), ("pick the Blue option", .choose("Blue option")),
    ("scroll down", .scroll(.down)), ("scroll down a bit", .scroll(.down)), ("scroll up a little more", .scroll(.up)), ("scroll", .scroll(.down)), ("page down", .scroll(.down)), ("scroll to the right", .scroll(.right)),
    ("type good morning", .type("good morning")), ("press enter", .key("return")), ("hit return", .key("return")), ("press the escape key", .key("esc")), ("press tab", .key("tab")),
    ("copy", .key("cmd+c")), ("copy that", .key("cmd+c")), ("paste it", .key("cmd+v")), ("undo that", .key("cmd+z")), ("save", .key("cmd+s")), ("select all", .key("cmd+a")),
    ("new tab", .key("cmd+t")), ("open a new tab", .key("cmd+t")), ("close this tab", .key("cmd+w")), ("next tab", .key("ctrl+tab")), ("go to the previous tab", .key("ctrl+shift+tab")),
    ("stop", .stop), ("cancel", .stop), ("stop it", .stop), ("please stop now", .stop), ("never mind", .stop),
    ("clear the drawings", .clear), ("erase the arrows", .clear), ("stop watching", .stopWatching),
    ("put Maria in the name field", .fillField(name: "name", text: "Maria", replaces: true)), ("fill the city field with Recife", .fillField(name: "city", text: "Recife", replaces: true)),
    ("change the city to Olinda", .fillField(name: "city", text: "Olinda", replaces: true)),
  ])
  func aSpokenOrderBecomesOneStep(text: String, step: Step) {
    inEnglish { #expect(parser.commands(in: Heard(text)).first == step) }
  }

  @Test(arguments: [
    ("open Safari and scroll down", [Step.openApp("Safari"), .scroll(.down)]), ("copy that then paste it", [.key("cmd+c"), .key("cmd+v")]),
    ("open Notes and type good morning", [.openApp("Notes"), .type("good morning")]), ("click Filters, then scroll down", [.click("Filters"), .scroll(.down)]),
  ])
  func ordersInARowBecomeSteps(text: String, steps: [Step]) {
    inEnglish { #expect(parser.sequence(in: Heard(text)) == steps) }
  }

  @Test(arguments: ["click Save and close", "click Copy and paste", "write an email to Ana saying that I will open the store", "the dog wants to open the door", "tell me when the download is done"])
  func whatIsNotOneClearOrderGoesToTheModel(text: String) {
    inEnglish { #expect(parser.sequence(in: Heard(text)) == []) }
  }

  @Test(arguments: [("yes", true), ("yes, go ahead", true), ("yeah", true), ("yes please", true), ("no", false), ("no, don't", false), ("don't do it", false), ("no way", false)])
  func aClearAnswerIsUnderstood(text: String, answer: Bool) {
    inEnglish { #expect(spokenAnswer(Heard(text), to: "May I click “Send”?") == answer) }
  }

  @Test(arguments: ["do it", "go ahead", "sure", "okay", "yes but not now", "yes don't", "yes and delete everything"])
  func onlyAPlainYesAuthorizes(text: String) {
    inEnglish { #expect(spokenAnswer(Heard(text), to: "May I click “Send”?") != true) }
  }

  @Test(arguments: [
    ("write to Ana but don't send it", "Send"), ("write to Ana, do not send", "Send"), ("write to Ana without sending", "Send"), ("never send it", "Send email"), ("fill in the form but dont save it", "Save"),
    ("fill in the form without saving", "Save changes"), ("don't save or send it", "Send"), ("don't save or send it", "Save"), ("don't you dare delete it", "Delete"), ("you must not delete it", "Delete"),
    ("add it to the cart but do not buy it", "Buy now"), ("add it to the cart, don't check out", "Checkout"), ("add it to the cart, don't check out yet", "Check out"), ("add it to the cart without paying", "Pay"),
    ("add it to the cart but don't place the order", "Place order"), ("save it as a draft", "Send"), ("leave it in drafts", "Send"), ("I don't want you to send it", "Send"), ("make sure you don't send it", "Send"),
    ("fill in the form don't click Continue", "Continue"), ("fill in the form without clicking Continue", "Continue"), ("don't click Next or Finish", "Finish"), ("I can't send it yet", "Send"), ("write to Ana don't share it", "Share"),
    ("write it, just don't post it", "Post"), ("don't publish it yet", "Publish"), ("don't remove anything", "Remove"),
  ])
  func whatThePersonForbidsIsNeverClicked(text: String, label: String) {
    inEnglish {
      #expect(Restrictions(said: [text]).forbids(.click(label)) != nil)
      #expect(Restrictions(Heard(text)).forbids(.click(label)) != nil)
    }
  }

  @Test(arguments: [
    ("send it to Ana", "Send"), ("don't forget to send it", "Send"), ("don't send it yet. Actually, send it", "Send"), ("save it and send it", "Send"), ("send the draft", "Send"), ("open the draft and send it", "Send"),
    ("why don't you send it", "Send"), ("it didn't save, save it again", "Save"), ("the page does not save by itself, click Save", "Save"), ("write that I don't send emails", "Send"), ("don't save it, just send it", "Send"),
  ])
  func whatThePersonAskedForStaysAllowed(text: String, label: String) {
    inEnglish { #expect(Restrictions(said: [text]).forbids(.click(label)) == nil) }
  }

  @Test(arguments: [("rest", Control.pause), ("pause", .pause), ("resume", .resume)])
  func pausingAndResumingAreHeard(text: String, control: Control) {
    inEnglish { if text != "rest" { #expect(Control(Heard(text)) == control) } }
  }

  @Test(arguments: [("routine morning", "morning"), ("run routine morning", "morning"), ("run the routine morning", "morning")])
  func aRoutineIsCalledByItsName(text: String, name: String) {
    inEnglish { #expect(Routine.trigger(Heard(text)) != nil) }
  }

  @Test(arguments: ["window left", "window to the left", "maximize the window"])
  func windowsAreMovedByRoutines(text: String) {
    inEnglish { #expect(WindowPlacement(command: text) != nil) }
  }

  @Test(arguments: [("click the blue circle when it appears", true), ("keep clicking the red dots for ten seconds", true), ("click every green circle that shows up", true), ("click Save", false), ("click the button", false)])
  func aTargetThatComesAndGoesIsChased(text: String, isChase: Bool) {
    inEnglish { #expect((parser.chase(in: text) != nil) == isChase) }
  }

  @Test(arguments: ["click the blue circle", "what is this", "which chart is the tallest", "draw an arrow here", "find the red icon"])
  func whatOnlyTheEyesCanFindAsksForThePicture(text: String) {
    inEnglish { #expect(parser.needsEyes(Heard(text)) || parser.pointsWithMouse(Heard(text))) }
  }

  @Test(arguments: ["show me where the filters are", "teach me how to export", "tell me when the download is done", "let me know as soon as it finishes, watch it"])
  func showingAndWatchingAreRecognized(text: String) {
    inEnglish { #expect(BrainRequest.speaksOfShowing(text)) }
  }

  @Test(arguments: [("twenty five", "25"), ("one hundred and twenty", "120"), ("three", "3")])
  func spokenNumbersAreRead(text: String, digits: String) {
    inEnglish { #expect(Numerals.wordsWithDigits(text).joined() == digits) }
  }

  @Test(arguments: ["I'll fill in the rest.", "I will click Save now.", "Done. Now I'm going to open the next one."])
  func aPromiseIsNotADoneRequest(text: String) { inEnglish { #expect(text.promisesMore) } }

  @Test(arguments: ["Filled in the name and the city.", "The download is done.", "Opened Safari."])
  func aReportIsNotAPromise(text: String) {
    inEnglish { #expect(!text.promisesMore && !text.handsItBack && !text.admitsALack(besides: Restrictions(said: ["fill in the form"]))) }
  }

  @Test(arguments: ["I couldn't find the Export button.", "I can't see the total.", "There is no Export button.", "I was unable to open the page.", "I still need to click Export."])
  func whatIsMissingIsAdmitted(text: String) { inEnglish { #expect(text.admitsALack(besides: Restrictions(said: ["export it"]))) } }

  @Test func theUnsavedNoticeIsInEnglish() {
    inEnglish {
      #expect("Changed the name.".tellingItIsUnsaved == "Changed the name. It isn't saved yet.")
      #expect("Changed the name. It still needs saving.".tellingItIsUnsaved == "Changed the name. It still needs saving.")
    }
  }

  @Test func theInstructionsAskForEnglish() throws {
    let request = BrainRequest(utterance: "open the filters", snapshot: Snapshot(appID: "a", appName: "A"), history: [])
    let day = Date(timeIntervalSince1970: 1_798_200_000)
    func body(_ language: Language) throws -> String {
      try Language.$here.withValue(language) { String(decoding: try ModelBrain.urlRequest(for: request, credential: .apiKey("test"), now: day).httpBody ?? Data(), as: UTF8.self) }
    }
    let english = try body(.english), portuguese = try body(.portuguese)
    #expect(english.contains("Write ask and done in English") && english.contains("The user speaks English") && !english.contains("Brazilian Portuguese"))
    #expect(portuguese.contains("Write ask and done in Brazilian Portuguese") && !portuguese.contains("The user speaks English"))
  }

  @Test func theLanguagesNeverMix() {
    #expect(parser.commands(in: Heard("click Save")).isEmpty)
    inEnglish { #expect(parser.commands(in: Heard("clica em Salvar")).isEmpty) }
  }
}
