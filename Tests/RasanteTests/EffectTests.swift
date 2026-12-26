import AppKit
import RasanteCore
import Testing
@testable import Rasante
@testable import RasanteMac

extension ScreenTests {
  @MainActor struct ColorTargetTests {
    @Test(arguments: ["azul", "vermelho", "verde"]) func refinesTheActualShopImage(_ color: String) throws {
      let arena = Arena(isHidden: true)
      arena.comeToFront()
      defer { arena.window.orderOut(nil) }
      arena.window.layoutIfNeeded()
      let center = arena.place(of: color)
      let guess = CGPoint(x: center.x + 12, y: center.y - 15)
      let image = try arena.photo(of: CGRect(origin: guess, size: .zero).insetBy(dx: -82, dy: -82))
      let target = try #require(ColorTarget("círculo \(color)"))
      let found = try #require(target.locate(in: image, near: guess))
      #expect(hypot(found.midX - center.x, found.midY - center.y) < 3)
    }
  }
}

struct EffectTests {
  @Test func aSelectionRingIsNotAFilledCircle() throws {
    var pixels = [UInt8](repeating: 0, count: 64 * 64 * 4)
    for y in 0..<64 {
      for x in 0..<64 {
        let radius = hypot(Double(x - 18), Double(y - 32))
        if (2...7).contains(radius) || hypot(Double(x - 46), Double(y - 32)) <= 7 { pixels[(y * 64 + x) * 4 + 2] = 240 }
      }
    }
    let blue = try #require(ColorTarget("círculo azul"))
    let found = blue.locate(pixels, width: 64, height: 64, frame: CGRect(x: 0, y: 0, width: 64, height: 64), near: CGPoint(x: 32, y: 32))
    #expect(found?.midX == 46.5)
  }

  @Test func colorAndShapeAreBothRequired() throws {
    let frame = CGRect(x: -60, y: 80, width: 64, height: 64)
    let point = CGPoint(x: -28, y: 112)
    var pixels = [UInt8](repeating: 0, count: 64 * 64 * 4)
    let blue = try #require(ColorTarget("círculo azul"))
    for y in 0..<64 {
      for x in 0..<64 where hypot(Double(x - 18), Double(y - 32)) <= 7 { pixels[(y * 64 + x) * 4 + 2] = 240 }
    }
    let area = try #require(blue.locate(pixels, width: 64, height: 64, frame: frame, near: point))
    #expect(area.midX == -41.5)
    for name in ["círculo vermelho", "quadrado azul"] {
      let wrong = try #require(ColorTarget(name))
      #expect(wrong.locate(pixels, width: 64, height: 64, frame: frame, near: point) == nil)
    }
    for y in 0..<64 {
      for x in 0..<64 where hypot(Double(x - 46), Double(y - 32)) <= 7 { pixels[(y * 64 + x) * 4 + 2] = 240 }
    }
    #expect(blue.locate(pixels, width: 64, height: 64, frame: frame, near: point) == nil)
    let right = try #require(ColorTarget("bolinha azul da direita"))
    #expect(right.locate(pixels, width: 64, height: 64, frame: frame, near: point)?.midX == -13.5)
  }

  @Test func typingUsesTheSelectionAndChecksTheCompleteResult() {
    let range = NSRange(location: 3, length: 4)
    #expect(MacHands.acceptsText("João", replacing: range, in: "🙂 Ana!", now: "🙂 João"))
    #expect(!MacHands.acceptsText("João", replacing: range, in: "🙂 Ana!", now: "🙂 JoãoAna!"))
    #expect(!MacHands.acceptsText("Oi", replacing: nil, in: "Oi", now: "Oi"))
    #expect(!MacHands.acceptsText("Oi", replacing: nil, in: "", now: nil))
  }

  /// Conversas e editores devolvem quebras e marcas que ninguém digitou.
  @Test(arguments: [("Oi, Ana", "", "Oi, Ana\n", true), ("Oi, Ana", "", "Oi,\u{00A0}Ana\u{200B}", true), ("Oi", "Tchau", "Tchau", false)])
  func theFieldTellsIfItGotTheText(text: String, old: String, now: String, answer: Bool) {
    #expect(Effect.isFilled(with: text, from: old, now: now) == answer)
  }

  @Test func aFieldThatAnswersOddlyIsNotCalledWrong() {
    #expect(Effect.isFilled(with: "Oi", from: "", now: "Mensagem: Oi") == nil)
    #expect(Effect.isFilled(with: "Oi", from: nil, now: nil) == nil)
  }

  private func confirm(says: Bool?, hasChanged: Bool?) async throws {
    try await Effect.confirm(within: .milliseconds(40), says: { says }, hasChanged: { hasChanged })
  }

  @Test func eitherTheAppOrThePhotoIsEnough() async throws {
    try await confirm(says: true, hasChanged: nil)
    try await confirm(says: false, hasChanged: true)
    try await confirm(says: nil, hasChanged: true)
  }

  /// Era daqui que vinha o aviso repetido: página grande demais para ler a tempo.
  @Test func notBeingAbleToTellIsNotAFailure() async throws { try await confirm(says: nil, hasChanged: nil) }

  @Test func seeingThatNothingChangedIsReported() async {
    await #expect(throws: UnconfirmedEffect.self) { try await confirm(says: nil, hasChanged: false) }
    await #expect(throws: UnconfirmedEffect.self) { try await confirm(says: false, hasChanged: nil) }
  }

  private final class Counter { var count = 0 }

  @Test func anAnswerFromTheAppNeedsNoPhotoAndNoWait() async throws {
    let photos = Counter(), start = ContinuousClock.now
    try await Effect.confirm(within: .milliseconds(300), says: { true }, hasChanged: { photos.count += 1; return true })
    #expect(photos.count == 0)
    #expect(.now - start < .milliseconds(15))
  }

  @Test func theAppHasAMomentToAnswerBeforeThePhoto() async throws {
    let asked = Counter(), photos = Counter()
    try await Effect.confirm(within: .milliseconds(300), says: { asked.count += 1; return asked.count > 2 }, hasChanged: { photos.count += 1; return false })
    #expect(photos.count == 0)
  }

  @Test func whenTheAppCannotTellThePhotoIsLookedAtOnce() async throws {
    let start = ContinuousClock.now
    try await Effect.confirm(within: .milliseconds(300), says: { nil }, hasChanged: { true })
    #expect(.now - start < .milliseconds(25))
  }

  @Test func aFieldWithAnotherValueIsReported() async {
    await #expect(throws: UnexpectedValue(found: "Ana Pau")) {
      try await Effect.confirm(within: .milliseconds(40), says: { nil }, hasChanged: { nil }, finally: { "Ana Pau" })
    }
    await #expect(throws: UnexpectedValue(found: "Ana Pau")) {
      try await Effect.confirm(within: .milliseconds(40), says: { nil }, hasChanged: { true }, finally: { "Ana Pau" })
    }
  }

  @Test(arguments: [
    ("81999999999", "(81) 99999-9999"), ("1000", "R$ 1.000,00"), ("12,5", "12,50"), ("ana@loja.com", "Ana@loja.com"), ("Rec", "Recife, PE"),
    ("1/2/2026", "01/02/2026"),
  ]) func aMaskIsNotAnotherValue(asked: String, now: String) {
    #expect(Effect.other(asked, now: now) == nil)
  }

  @Test(arguments: [("Ana Paula Lima", "Ana Pau"), ("Recife", "Natal"), ("1000", "100"), ("150", "1500")]) func anotherValueIsNoticed(asked: String, now: String) {
    #expect(Effect.other(asked, now: now) == now)
  }

  @Test func nothingReadableIsNotAnotherValue() {
    #expect(Effect.other("Ana", now: nil) == nil)
    #expect(Effect.other("Ana", now: "") == nil)
  }

  @Test func whatTheAppDrewIsNotInTheWayOfAClick() {
    typealias Pane = ScreenPanes.Pane
    let screen = CGRect(x: 0, y: 0, width: 1000, height: 800)
    let panes = [
      Pane(owner: 1, frame: screen, isVisible: true), Pane(owner: 7, frame: screen, isVisible: false),
      Pane(owner: 2, frame: CGRect(x: 100, y: 100, width: 300, height: 300), isVisible: true), Pane(owner: 3, frame: screen, isVisible: true),
    ]
    #expect(ScreenPanes.owners(at: CGPoint(x: 150, y: 150), in: panes, except: 1) == [2, 3])
    #expect(ScreenPanes.owners(at: CGPoint(x: 700, y: 700), in: panes, except: 1) == [3])
  }

  /// Um campo como aparece na foto em tamanho natural.
  private func field(_ text: String, hasCaret: Bool = false, caret: Double = 6) throws -> ScreenPhoto {
    let size = CGSize(width: 220, height: 26)
    let context = try #require(CGContext(data: nil, width: Int(size.width), height: Int(size.height), bitsPerComponent: 8, bytesPerRow: 0,
                                         space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue))
    context.setFillColor(.white)
    context.fill(CGRect(origin: .zero, size: size))
    NSGraphicsContext.current = NSGraphicsContext(cgContext: context, flipped: false)
    defer { NSGraphicsContext.current = nil }
    NSAttributedString(string: text, attributes: [.font: NSFont.systemFont(ofSize: 14), .foregroundColor: NSColor.black]).draw(at: CGPoint(x: 6, y: 5))
    context.setFillColor(.black)
    if hasCaret { context.fill(CGRect(x: caret, y: 4, width: 2, height: 18)) }
    return try ScreenEyes.photo(from: #require(context.makeImage()), frame: CGRect(origin: .zero, size: size))
  }

  @Test(arguments: ["Oi", "Ana", "Recife", "Chego às nove"]) func typedTextShowsInThePhoto(_ text: String) throws {
    #expect(try field(text).hasChangedWidely(since: field("")))
  }

  @Test(arguments: [6, 7, 9.5]) func aBlinkingCaretIsNotAChange(at place: Double) throws {
    #expect(try !field("", hasCaret: true, caret: place).hasChangedWidely(since: field("")))
  }
}
