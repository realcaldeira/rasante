import CoreGraphics
import Testing
@testable import RasanteCore

struct CaptionPlaceTests {
  private let screen = CGRect(x: 0, y: 0, width: 1920, height: 1050), size = CGSize(width: 320, height: 60)

  private func map(_ texts: [CGRect]) -> TextMap { TextMap(screen: screen, layers: [TextLayer(frame: screen, texts: texts)]) }

  @Test func staysInTheTopRightCornerWhenNothingIsThere() {
    #expect(map([]).place(size) == CGRect(x: 1588, y: 978, width: 320, height: 60))
  }

  @Test(arguments: [
    ([CGRect(x: 1500, y: 950, width: 400, height: 60)], CGPoint(x: 1588, y: 12)),
    ([CGRect(x: 1500, y: 0, width: 400, height: 80)], CGPoint(x: 1588, y: 978)),
    ([CGRect(x: 1500, y: 950, width: 400, height: 60), CGRect(x: 1500, y: 0, width: 400, height: 80)], CGPoint(x: 12, y: 978)),
  ])
  func movesToAnotherCornerWhenThereIsTextInOne(texts: [CGRect], origin: CGPoint) {
    #expect(map(texts).place(size)?.origin == origin)
  }

  /// Os quatro cantos com texto e um vão no meio.
  @Test func findsAGapAwayFromTheCorners() throws {
    let gap = CGRect(x: 700, y: 400, width: 400, height: 120)
    let texts = [
      CGRect(x: 0, y: 0, width: 1920, height: gap.minY), CGRect(x: 0, y: gap.maxY, width: 1920, height: 1050 - gap.maxY),
      CGRect(x: 0, y: 0, width: gap.minX, height: 1050), CGRect(x: gap.maxX, y: 0, width: 1920 - gap.maxX, height: 1050),
    ]
    let place = try #require(map(texts).place(size))
    #expect(gap.contains(place))
  }

  /// Muitas telas inventadas: ou não há lugar, ou o lugar não encosta em texto nenhum.
  @Test func neverCoversAText() {
    var random = Lottery(state: 7), found = 0
    for _ in 0..<300 {
      let texts = (0..<Int.random(in: 5...160, using: &random)).map { _ in
        CGRect(x: .random(in: -50...1900, using: &random), y: .random(in: -20...1040, using: &random),
               width: .random(in: 10...500, using: &random), height: .random(in: 8...40, using: &random))
      }
      guard let place = map(texts).place(size) else { continue }
      found += 1
      #expect(screen.contains(place) && !texts.contains { $0.intersects(place) })
    }
    #expect(found > 100)
  }

  @Test func hasNoPlaceWhenTheScreenIsFullOfText() {
    let everywhere = map([screen])
    #expect(everywhere.place(size) == nil)
    #expect(screen.contains(everywhere.leastCovered(size)))
  }

  /// Uma pergunta aparece de qualquer jeito, e então cobre o mínimo.
  @Test func aQuestionCoversAsLittleAsPossible() {
    let texts = [CGRect(x: 0, y: 0, width: 1920, height: 1000)]
    #expect(map(texts).leastCovered(CGSize(width: 320, height: 100)).maxY == 1038)
  }

  /// O texto de uma janela de trás, coberto pela da frente, não aparece na tela.
  @Test func ignoresTextHiddenBehindAnotherWindow() {
    let corner = CGRect(x: 1400, y: 800, width: 520, height: 250)
    let behind = TextLayer(frame: screen, texts: [corner.insetBy(dx: 40, dy: 40)]), front = TextLayer(frame: corner, texts: [])
    #expect(TextMap(screen: screen, layers: [front, behind]).place(size)?.origin == CGPoint(x: 1588, y: 978))
    #expect(TextMap(screen: screen, layers: [behind, front]).place(size)?.origin == CGPoint(x: 1588, y: 12))
  }

  /// A legenda não pula de lugar enquanto o dela continua livre.
  @Test func staysWhereItIsWhileThatPlaceIsFree() {
    let now = CGRect(x: 800, y: 500, width: 200, height: 60)
    #expect(map([]).isFree(now))
    #expect(!map([CGRect(x: 900, y: 520, width: 30, height: 10)]).isFree(now))
    #expect(!map([]).isFree(CGRect(x: 1800, y: 500, width: 200, height: 60)))
  }

  @Test func worksOnASecondScreen() {
    let second = CGRect(x: -1440, y: 200, width: 1440, height: 900)
    #expect(TextMap(screen: second, layers: []).place(size).map(second.contains) == true)
  }
}

private struct Lottery: RandomNumberGenerator {
  var state: UInt64
  mutating func next() -> UInt64 {
    state = state &* 6364136223846793005 &+ 1442695040888963407
    return state ^ (state >> 29)
  }
}
