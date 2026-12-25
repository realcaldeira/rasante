import CoreGraphics
import RasanteCore
import Testing
@testable import RasanteMac

struct ScrollSpotTests {
  private let window = CGRect(x: 100, y: 100, width: 1000, height: 800)
  private let sidebar = ScrollPane(area: CGRect(x: 100, y: 150, width: 200, height: 750), goesOn: [.down])
  private let list = ScrollPane(area: CGRect(x: 300, y: 150, width: 800, height: 750), goesOn: [.down])

  @Test func scrollsWhereTheMouseIs() {
    let spot = ScrollSpot(.down, in: window, panes: [sidebar, list], pointer: CGPoint(x: 150, y: 400))
    #expect(spot.place == nil && spot.distance == 500)
  }

  @Test func aShortListIsNeverSkippedOver() {
    let short = ScrollPane(area: CGRect(x: 300, y: 150, width: 800, height: 200))
    #expect(ScrollSpot(.down, in: window, panes: [sidebar, short], pointer: CGPoint(x: 400, y: 200)).distance == 160)
    #expect(ScrollSpot(.right, in: window, panes: [ScrollPane(area: CGRect(x: 300, y: 150, width: 100, height: 700))], pointer: CGPoint(x: 350, y: 200)).distance == 80)
  }

  @Test func theInnermostPaneWins() {
    let inner = ScrollPane(area: CGRect(x: 400, y: 200, width: 300, height: 100))
    #expect(ScrollSpot(.down, in: window, panes: [list, inner], pointer: CGPoint(x: 500, y: 250)).distance == 80)
  }

  @Test func aRowThatOnlyGoesSidewaysDoesNotShortenTheWayDown() {
    let row = ScrollPane(area: CGRect(x: 300, y: 300, width: 400, height: 150), goesOn: [.right]), pointer = CGPoint(x: 500, y: 350)
    #expect(ScrollSpot(.down, in: window, panes: [list, row], pointer: pointer) == ScrollSpot(.down, in: window, panes: [list], pointer: pointer))
    #expect(ScrollSpot(.right, in: window, panes: [list, row], pointer: pointer).distance == 320)
    let alone = ScrollSpot(.down, in: window, panes: [sidebar, row], pointer: pointer)
    #expect(alone.place == nil && alone.distance == 120)
  }

  @Test func withTheMouseOnTheToolbarTheListThatGoesOnIsScrolled() {
    let done = ScrollPane(area: CGRect(x: 100, y: 150, width: 900, height: 750))
    let spot = ScrollSpot(.down, in: window, panes: [done, sidebar], pointer: CGPoint(x: 500, y: 110))
    #expect(spot.place == CGPoint(x: 200, y: 525))
  }

  @Test func withTheMouseOnAnotherScreenThePointerGoesToTheList() {
    #expect(ScrollSpot(.up, in: window, panes: [sidebar, list], pointer: CGPoint(x: 3000, y: 10)).place == CGPoint(x: 700, y: 525))
    #expect(ScrollSpot(.up, in: window, panes: [], pointer: CGPoint(x: 3000, y: 10)).place == CGPoint(x: 600, y: 500))
  }

  @Test func withoutPanesItIsAsBefore() {
    let spot = ScrollSpot(.down, in: window, panes: [], pointer: CGPoint(x: 500, y: 400))
    #expect(spot.place == nil && spot.distance == 500)
    #expect(ScrollSpot(.down, in: nil, panes: [], pointer: CGPoint(x: 5, y: 4)) == ScrollSpot(.down, in: nil, panes: [], pointer: CGPoint(x: 9, y: 9)))
  }
}
