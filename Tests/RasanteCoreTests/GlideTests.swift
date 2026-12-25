import Foundation
import Testing
@testable import RasanteCore

struct GlideTests {
  @Test func theCurveStartsAndEndsWhereItShould() {
    let start = CGPoint(x: 100, y: 500), end = CGPoint(x: 900, y: 500)
    for (from, to) in [(start, end), (end, start)] {
      let curve = Glide.curve(from: from, to: to)
      #expect(curve.count == 15 && curve.first == from && curve.last == to)
      // Sobe, para qualquer lado, sem ir longe.
      #expect(curve[7].y < 440 && curve.allSatisfy { $0.y >= 429 && $0.y <= 500 })
    }
    #expect(Glide.curve(from: start, to: start) == [start, start])
  }

  @Test func walksThePathByItsLength() {
    let path = [CGPoint(x: 0, y: 0), CGPoint(x: 10, y: 0), CGPoint(x: 10, y: 30)]
    #expect(Glide.place(along: path, at: 0) == path[0])
    #expect(Glide.place(along: path, at: 0.25) == path[1])
    #expect(Glide.place(along: path, at: 0.5) == CGPoint(x: 10, y: 10))
    #expect(Glide.place(along: path, at: 1) == path[2])
    #expect(Glide.place(along: [path[1], path[1]], at: 0.5) == path[1])
  }

  @Test func slowsDownOnArrival() {
    #expect(Glide.pace(0) == 0 && Glide.pace(1) == 1 && Glide.pace(2) == 1)
    #expect(Glide.pace(0.5) > 0.8)
  }
}
