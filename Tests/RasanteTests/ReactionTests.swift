import AppKit
import CoreVideo
import RasanteCore
import Testing
@testable import Rasante
@testable import RasanteMac

extension ScreenTests {
  @MainActor struct ReactionTests {
    init() { _ = NSApplication.shared }

    private func frame(_ squares: [CGRect], _ color: (UInt8, UInt8, UInt8) = (240, 90, 25), width: Int = 300, height: Int = 200) throws -> ScreenFrame {
      var made: CVPixelBuffer?
      CVPixelBufferCreate(nil, width, height, kCVPixelFormatType_32BGRA, nil, &made)
      let pixels = try #require(made)
      CVPixelBufferLockBaseAddress(pixels, [])
      defer { CVPixelBufferUnlockBaseAddress(pixels, []) }
      let bytes = try #require(CVPixelBufferGetBaseAddress(pixels)).assumingMemoryBound(to: UInt8.self), row = CVPixelBufferGetBytesPerRow(pixels)
      for y in 0..<height {
        for x in 0..<width {
          let isInside = squares.contains { $0.contains(CGPoint(x: Double(x) + 0.5, y: Double(y) + 0.5)) }
          (bytes[y * row + x * 4], bytes[y * row + x * 4 + 1], bytes[y * row + x * 4 + 2], bytes[y * row + x * 4 + 3]) = isInside ? (color.0, color.1, color.2, 255) : (255, 255, 255, 255)
        }
      }
      return ScreenFrame(pixels: pixels, area: CGRect(x: 1000, y: 500, width: 600, height: 400), time: 1)
    }

    @Test func findsEverySquareWhereItIsOnTheScreen() throws {
      let blue = try #require(ColorTarget("quadrados azuis"))
      let found = blue.areas(in: try frame([CGRect(x: 10, y: 20, width: 20, height: 20), CGRect(x: 200, y: 100, width: 30, height: 30)]))
      #expect(found == [CGRect(x: 1020, y: 540, width: 40, height: 40), CGRect(x: 1400, y: 700, width: 60, height: 60)])
    }

    @Test func ignoresOtherColorsAndShapes() throws {
      let blue = try #require(ColorTarget("quadrado azul"))
      #expect(try blue.areas(in: frame([CGRect(x: 10, y: 20, width: 20, height: 20)], (30, 60, 220))).isEmpty)
      #expect(try blue.areas(in: frame([CGRect(x: 10, y: 20, width: 90, height: 20)])).isEmpty)
      #expect(try blue.areas(in: frame([CGRect(x: 0, y: 20, width: 20, height: 20)])).isEmpty)
    }

    @Test func hitsRandomTargetsWithoutAMiss() async throws {
      let result = try await ReactionBoard(cells: 12, seed: 7).playItself(for: .seconds(2))
      #expect(result.misses == 0)
      #expect(result.hits.count > 10)
    }

    @Test func aHeldPursuitClicksNothing() async throws {
      let result = try await ReactionBoard(cells: 8, seed: 5).playItself(for: .seconds(1), signal: { .hold })
      #expect(result.hits.isEmpty && result.misses == 0)
    }

    @Test func roundTargetsToo() async throws {
      let result = try await ReactionBoard(cells: 8, seed: 9, isRound: true).playItself(for: .seconds(2))
      #expect(result.misses == 0)
      #expect(result.hits.count > 5)
    }
  }
}
