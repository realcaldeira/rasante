import AppKit
import RasanteCore
import RasanteMac
import Testing
@testable import Rasante

/// Um item de mentira, que anda, some e se esconde quando se manda.
@MainActor private final class Moving {
  var place: Anchor.Place?
  init(_ area: CGRect) { place = Anchor.Place(area) }
  var anchor: Anchor { Anchor { [self] in await place } }
}

extension ScreenTests {
  @MainActor struct BoardTests {
    private let button = CGRect(x: 300, y: 200, width: 120, height: 30)

    init() { _ = NSApplication.shared }

    /// O mouse fica longe, para o botão de limpar não aparecer sozinho.
    private func board() -> Board {
      let board = Board()
      board.mouse = { CGPoint(x: -5000, y: -5000) }
      return board
    }

    private func wait(_ isDone: () -> Bool) async {
      let start = ContinuousClock.now
      while !isDone(), .now - start < .seconds(3) { try? await Task.sleep(for: .milliseconds(5)) }
    }

    @Test func marksManyItemsAtOnceWithTheirNotes() async {
      let board = board(), other = CGRect(x: 300, y: 240, width: 120, height: 30)
      await board.mark(button, as: Mark("1. Clique aqui"), on: nil)
      await board.mark(other, as: Mark("2. Depois aqui", shape: .circle, ink: .blue), on: nil)
      await wait { board.items.allSatisfy { $0.note != nil } }
      #expect(board.items.count == 2)
      let notes = board.items.compactMap(\.note)
      #expect(notes.count == 2 && !notes[0].intersects(notes[1]))
      for note in notes { #expect(!note.intersects(button) && !note.intersects(other)) }
      #expect(board.panels.allSatisfy { $0.isVisible && $0.ignoresMouseEvents })
      #expect(board.clear())
      #expect(board.items.isEmpty && board.panels.isEmpty)
      #expect(!board.clear())
    }

    /// Um desenho que chega depois não pode riscar o que já está escrito.
    @Test func aNoteMovesAwayFromANewDrawing() async throws {
      let board = board()
      await board.mark(button, as: Mark("Clique aqui"), on: nil)
      await wait { board.items[0].note != nil }
      let note = try #require(board.items[0].note)
      let circle = try #require(Sketch(.circle, path: [CGPoint(x: note.midX, y: note.minY - 20), CGPoint(x: note.maxX + 100, y: note.maxY + 20)]))
      await board.draw(circle, on: nil)
      await wait { !(board.items[0].note?.intersects(circle.area) ?? true) }
      #expect(try !#require(board.items[0].note).intersects(circle.area))
      _ = board.clear()
    }

    @Test func theNoteAvoidsWhatIsWritten() async throws {
      let board = board(), text = CGRect(x: 425, y: 190, width: 300, height: 60)
      board.readTexts = { [TextLayer(frame: CGRect(x: 0, y: 0, width: 1000, height: 800), texts: [text])] }
      await board.mark(button, as: Mark("Clique aqui"), on: nil)
      await wait { board.items[0].note != nil }
      #expect(try !#require(board.items[0].note).intersects(text))
      _ = board.clear()
    }

    /// A página rola e a marca vai junto, colada no item.
    @Test func followsTheItem() async throws {
      let board = board(), item = Moving(button)
      let arrow = try #require(Sketch(.arrow, path: [CGPoint(x: 100, y: 100), CGPoint(x: 290, y: 210)], note: "Aqui"))
      await board.mark(button, as: Mark("Clique aqui"), on: item.anchor)
      await board.draw(arrow, on: item.anchor)
      await wait { board.items.allSatisfy { $0.note != nil } }
      let note = try #require(board.items[0].note)
      item.place = Anchor.Place(button.offsetBy(dx: 0, dy: -80))
      let start = ContinuousClock.now
      await wait { board.items.allSatisfy { $0.area.minY == ($0.mark == nil ? 20 : 120) } }
      #expect(ContinuousClock.now - start < .milliseconds(300))
      #expect(board.items[0].note == note.offsetBy(dx: 0, dy: -80))
      #expect(board.drawings().first?.path == [CGPoint(x: 100, y: 20), CGPoint(x: 290, y: 130)])
      item.place = Anchor.Place(button.offsetBy(dx: 0, dy: -400), isVisible: false)
      await wait { board.items.allSatisfy(\.isHidden) }
      #expect(board.occupied.isEmpty && board.drawings().isEmpty)
      item.place = Anchor.Place(button)
      await wait { board.items.allSatisfy { !$0.isHidden } }
      #expect(board.items[0].area == button && board.occupied.count == 2)
      _ = board.clear()
    }

    /// Fechada a janela, a marca não fica apontando para o nada. O desenho é seu e fica.
    @Test func aMarkLeavesWithItsItem() async throws {
      let board = board(), item = Moving(button)
      await board.mark(button, as: Mark(), on: item.anchor)
      await board.draw(try #require(Sketch(.line, path: [.zero, CGPoint(x: 50, y: 50)])), on: item.anchor)
      item.place = nil
      await wait { board.items.count == 1 }
      #expect(board.items.map { $0.mark == nil } == [true])
      _ = board.clear()
    }

    @Test func theNextRequestReplacesTheMarksAndKeepsTheDrawings() async throws {
      let board = board()
      await board.mark(button, as: Mark(), on: nil)
      await board.draw(try #require(Sketch(.circle, path: [.zero, CGPoint(x: 50, y: 50)])), on: nil)
      board.turnPage()
      // Uma pergunta que não marca nada não apaga o que se está vendo.
      #expect(board.items.count == 2)
      await board.mark(button.offsetBy(dx: 0, dy: 100), as: Mark(), on: nil)
      #expect(board.items.map { $0.mark == nil } == [true, false])
      board.clicked(at: CGPoint(x: 10, y: 10))
      #expect(board.items.count == 2)
      board.clicked(at: CGPoint(x: 350, y: 310))
      #expect(board.items.map { $0.mark == nil } == [true])
      await board.mark(button, as: Mark(), on: nil)
      board.clearMarks()
      #expect(board.items.count == 1)
      _ = board.clear()
    }

    /// Passar por cima a caminho do item não chama o botão. Parar, sim.
    @Test func offersToClearWhenTheMouseRests() async throws {
      let board = board(), top = try #require(NSScreen.screens.first).frame.maxY
      await board.draw(try #require(Sketch(.box, path: [CGPoint(x: 100, y: 100), CGPoint(x: 400, y: 300)])), on: nil)
      board.mouse = { CGPoint(x: 250, y: top - 200) }
      try await Task.sleep(for: .milliseconds(600))
      #expect(!board.clearButton.isVisible, "no meio da caixa há o que clicar")
      board.mouse = { CGPoint(x: 100, y: top - 200) }
      try await Task.sleep(for: .milliseconds(150))
      #expect(!board.clearButton.isVisible)
      await wait { board.clearButton.isVisible }
      #expect(board.clearButton.isVisible && !board.clearButton.ignoresMouseEvents)
      try #require(board.clearButton.contentView as? NSButton).performClick(nil)
      #expect(board.items.isEmpty && !board.clearButton.isVisible)
    }

    @Test func theCaptionAvoidsTheDrawings() async throws {
      let board = board(), bubble = Bubble(), screen = try #require(NSScreen.main).visibleFrame, top = try #require(NSScreen.screens.first).frame.maxY
      bubble.readTexts = { [] }
      bubble.drawn = { [board] in board.occupied }
      board.onChange = { bubble.drawingsChanged() }
      // No canto em que a legenda aparece.
      let corner = CGPoint(x: screen.maxX - 200, y: top - screen.maxY + 20)
      await board.draw(try #require(Sketch(.box, path: [corner, CGPoint(x: corner.x + 150, y: corner.y + 80)])), on: nil)
      bubble.show("Um recado", hidingAfter: nil)
      await wait { bubble.isCardVisible }
      let card = CGRect(x: bubble.cardFrame.minX, y: top - bubble.cardFrame.maxY, width: bubble.cardFrame.width, height: bubble.cardFrame.height)
      #expect(bubble.isCardVisible && board.occupied.allSatisfy { !$0.intersects(card) })
      bubble.panel.orderOut(nil)
      _ = board.clear()
    }

    @Test func everyInkCanBeRead() {
      func light(_ color: NSColor) -> Double {
        let color = color.usingColorSpace(.sRGB)!
        func part(_ value: Double) -> Double { value <= 0.04045 ? value / 12.92 : pow((value + 0.055) / 1.055, 2.4) }
        return 0.2126 * part(color.redComponent) + 0.7152 * part(color.greenComponent) + 0.0722 * part(color.blueComponent)
      }
      for ink in Ink.allCases {
        let both = [light(ink.color), light(ink.text)].sorted()
        #expect((both[1] + 0.05) / (both[0] + 0.05) >= 4.5, "\(ink)")
      }
    }

    /// Para ver com os olhos: uma página de mentira com tudo desenhado por cima.
    @Test func photographsEveryShape() async throws {
      guard let folder = ProcessInfo.processInfo.environment["RASANTE_FOTOS"] else { return }
      let board = board(), size = CGSize(width: 900, height: 560)
      let lines = (0..<9).map { CGRect(x: 40, y: 60 + Double($0) * 26, width: 330, height: 14) }, save = CGRect(x: 60, y: 400, width: 110, height: 32)
      board.readTexts = { [TextLayer(frame: CGRect(origin: .zero, size: size), texts: lines + [save])] }
      await board.mark(save, as: Mark("1. Clique aqui para salvar"), on: nil)
      await board.mark(CGRect(x: 60, y: 470, width: 110, height: 32), as: Mark("2. Depois, aqui", shape: .circle, ink: .red), on: nil)
      await board.mark(lines[3], as: Mark("O valor que mudou desde a última fatura, com os juros do mês", ink: .purple), on: nil)
      func add(_ shape: Sketch.Shape, _ path: [(Double, Double)], _ ink: Ink, _ note: String = "") async throws {
        await board.draw(try #require(Sketch(shape, path: path.map { CGPoint(x: $0.0, y: $0.1) }, ink: ink, note: note)), on: nil)
      }
      try await add(.arrow, [(560, 420), (700, 440), (760, 520)], .blue, "Daqui para cá")
      try await add(.circle, [(600, 60), (840, 180)], .green, "Esta parte")
      try await add(.box, [(620, 330), (860, 390)], .yellow)
      let wave: [(Double, Double)] = (0...60).map { step in
        let x = Double(step)
        return (430 + x * 2, 300 + sin(x / 5) * 14)
      }
      try await add(.line, wave, .black)
      try await add(.text, [(420, 520)], .white, "Rascunho")
      await wait { board.items.allSatisfy { $0.note != nil || $0.text.isEmpty } }
      try await Task.sleep(for: .milliseconds(500))
      let bitmap = try #require(NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: 1800, pixelsHigh: 1120, bitsPerSample: 8, samplesPerPixel: 4,
        hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0))
      let context = try #require(NSGraphicsContext(bitmapImageRep: bitmap)), screen = try #require(NSScreen.screens.first).frame
      NSGraphicsContext.current = context
      context.cgContext.scaleBy(x: 2, y: 2)
      for (index, half) in [CGRect(x: 0, y: 0, width: 520, height: 560), CGRect(x: 520, y: 0, width: 380, height: 560)].enumerated() {
        (index == 0 ? NSColor(white: 0.97, alpha: 1) : NSColor(white: 0.16, alpha: 1)).setFill()
        half.fill()
      }
      NSColor(white: 0.72, alpha: 1).setFill()
      for line in lines + [save, CGRect(x: 60, y: 470, width: 110, height: 32)] { NSBezierPath(roundedRect: NSRect(x: line.minX, y: 560 - line.maxY, width: line.width, height: line.height), xRadius: 4, yRadius: 4).fill() }
      context.cgContext.translateBy(x: 0, y: 560 - screen.height)
      board.panels[0].contentView?.layer?.render(in: context.cgContext)
      NSGraphicsContext.current = nil
      try bitmap.representation(using: .png, properties: [:])?.write(to: URL(filePath: folder).appending(path: "desenhos.png"))
      _ = board.clear()
    }
  }
}
