import RasanteCore
import Testing
@testable import Rasante

struct CrowdTests {
  private func page(_ title: String, note: String = "") -> Snapshot {
    Snapshot(appID: "local.rasante", appName: "Escritório", windowTitle: "Escritório", elements: [
      ScreenElement(ref: 7, role: "text", label: title), ScreenElement(ref: 8, role: "field", label: "Observação", value: note), ScreenElement(ref: 9, role: "button", label: "Salvar"),
    ])
  }

  @Test func theWindowKeepsItsItemsInTheMiddleOfAFullPage() {
    let small = page("Ana Lima"), full = small.amongOthers()
    #expect(full.elements.count == 200 && Set(full.elements.map(\.ref)).count == 200)
    let place = full.elements.firstIndex { $0.ref == 7 } ?? 0
    #expect((60...140).contains(place) && Array(full.elements[place..<place + 3]) == small.elements)
  }

  @Test func whatIsAroundChangesWithThePageAndNotWithWhatIsWritten() {
    let ana = page("Ana Lima").amongOthers(), written = page("Ana Lima", note: "ligar cedo").amongOthers(), bruno = page("Bruno Reis").amongOthers()
    #expect(ana.elements.map(\.label) == written.elements.map(\.label))
    let shared = zip(ana.elements, bruno.elements).count { $0.label == $1.label }
    #expect((80...170).contains(shared), "\(shared)")
  }
}
