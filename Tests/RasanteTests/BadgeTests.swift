import AppKit
import Testing
@testable import Rasante

@MainActor struct BadgeTests {
  init() { _ = NSApplication.shared }

  @Test func saysListeningAtTheTopAndMovesWithTheVoice() throws {
    let off = Badge.off, quiet = Badge.image("Ouvindo", bars: 0), loud = Badge.image("Ouvindo", bars: Badge.mostBars)
    let waiting = Badge.image("Sem microfone", bars: nil)
    #expect(off.isTemplate && !quiet.isTemplate)
    #expect(quiet.size.width > off.size.width * 3 && quiet.size.height <= 22)
    // A etiqueta não pode empurrar os vizinhos a cada palavra.
    #expect(quiet.size == loud.size)
    #expect(quiet.tiffRepresentation != loud.tiffRepresentation)
    let short = Badge.caption(Caption(text: "abre", look: .heard), bars: 0)
    let long = Badge.caption(Caption(text: String(repeating: "procura o telefone da farmácia ", count: 9), look: .heard), bars: 3)
    // Enquanto você fala, a largura não muda.
    #expect(short.size == long.size && long.size.width < 400)
    #expect(Badge.ending(of: "um dois três quatro", in: 60).hasSuffix("quatro"))
    // Um recado comprido passa em partes, sem perder nenhuma palavra.
    let question = "Os campos já foram preenchidos e o botão Continuar já foi clicado, mas a tela não mudou. Quer que eu tente outro caminho, como o botão Salvar?"
    let parts = Badge.parts(of: question)
    #expect(parts.count > 1 && parts.joined(separator: " ") == question)
    #expect(parts.allSatisfy { Badge.caption(Caption(text: $0), bars: 0).size.width < 480 })
    #expect(Badge.parts(of: "Feito.") == ["Feito."])
    guard let folder = ProcessInfo.processInfo.environment["RASANTE_FOTOS"] else { return }
    let sheet = NSImage(size: NSSize(width: 640, height: 60), flipped: false) { _ in
      for (y, color) in [(30.0, NSColor(white: 0.93, alpha: 1)), (0, NSColor(white: 0.13, alpha: 1))] {
        color.setFill()
        NSRect(x: 0, y: y, width: 640, height: 30).fill()
        var x = 10.0
        for image in [quiet, waiting, long] {
          image.draw(at: NSPoint(x: x, y: y + 4), from: .zero, operation: .sourceOver, fraction: 1)
          x += image.size.width + 10
        }
      }
      return true
    }
    let bitmap = try #require(NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: 2560, pixelsHigh: 240, bitsPerSample: 8, samplesPerPixel: 4,
      hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0))
    bitmap.size = sheet.size
    NSGraphicsContext.current = NSGraphicsContext(bitmapImageRep: bitmap)
    sheet.draw(in: NSRect(origin: .zero, size: sheet.size))
    NSGraphicsContext.current = nil
    try bitmap.representation(using: .png, properties: [:])?.write(to: URL(filePath: folder).appending(path: "topo.png"))
  }
}
