import AppKit
import SwiftUI

/// O que aparece no topo da tela, na barra de menus.
@MainActor enum Badge {
  static let mostBars = 12
  private static let height = 22.0, font = NSFont.systemFont(ofSize: 12, weight: .semibold)
  private static let ink = NSColor(red: 0.12, green: 0.07, blue: 0, alpha: 1)

  /// Desligado: só o microfone riscado, na cor da barra.
  static let off: NSImage = {
    let image = NSImage(systemSymbolName: "mic.slash", accessibilityDescription: nil) ?? NSImage()
    image.isTemplate = true
    return image
  }()

  /// Um olho ao lado, enquanto algo está sendo vigiado.
  static func watching(_ badge: NSImage) -> NSImage {
    guard let eye = NSImage(systemSymbolName: "eye.fill", accessibilityDescription: nil)?.withSymbolConfiguration(.init(pointSize: 12, weight: .semibold)) else { return badge }
    let space = 5.0, size = NSSize(width: badge.size.width + space + eye.size.width, height: max(badge.size.height, eye.size.height))
    let image = NSImage(size: size, flipped: false) { area in
      badge.draw(in: NSRect(x: 0, y: (area.height - badge.size.height) / 2, width: badge.size.width, height: badge.size.height))
      let place = NSRect(x: badge.size.width + space, y: (area.height - eye.size.height) / 2, width: eye.size.width, height: eye.size.height)
      eye.draw(in: place)
      if !badge.isTemplate {
        NSColor.systemOrange.set()
        place.fill(using: .sourceAtop)
      }
      return true
    }
    image.isTemplate = badge.isTemplate
    return image
  }

  /// Laranja com barrinhas que seguem a voz quando está ouvindo; cinza, sem barrinhas, quando falta algo.
  static func image(_ text: String, bars: Int?) -> NSImage { image(text, bars: bars, width: nil) }

  /// Quanto tempo cada parte de um recado comprido fica no topo.
  static let partTime = Duration.milliseconds(2200)

  /// A legenda, quando a tela está cheia de texto. Enquanto você fala a largura não muda, para não empurrar os vizinhos a cada
  /// palavra, e o que não cabe some do começo. Um recado comprido passa em partes.
  static func caption(_ caption: Caption, bars: Int?, after time: Duration = .zero) -> NSImage {
    if caption.look == .heard { return image(ending(of: caption.line, in: 320), bars: bars ?? 0, width: 320) }
    let parts = parts(of: caption.line)
    return image(parts[Int(time / partTime) % parts.count], bars: bars ?? 0, width: nil)
  }

  static func parts(of text: String) -> [String] {
    var parts = [""]
    for word in text.split(separator: " ") {
      let longer = parts.last!.isEmpty ? String(word) : parts.last! + " " + word
      if fits(longer, in: 420) || parts.last!.isEmpty { parts[parts.count - 1] = longer } else { parts.append(String(word)) }
    }
    return parts
  }

  static func ending(of text: String, in width: Double) -> String {
    if fits(text, in: width) { return text }
    var words = text.split(separator: " ")
    while words.count > 1, !fits("… " + words.joined(separator: " "), in: width) { words.removeFirst() }
    return "… " + words.joined(separator: " ")
  }

  private static func fits(_ text: String, in width: Double) -> Bool { NSAttributedString(string: text, attributes: [.font: font]).size().width <= width }

  private static func image(_ text: String, bars: Int?, width fixed: Double?) -> NSImage {
    let isListening = bars != nil, color = isListening ? ink : .white
    let words = NSAttributedString(string: text, attributes: [.font: font, .foregroundColor: color])
    let symbol = NSImage(systemSymbolName: isListening ? "mic.fill" : "exclamationmark.triangle.fill", accessibilityDescription: nil)?
      .withSymbolConfiguration(.init(pointSize: 11, weight: .semibold).applying(.init(paletteColors: isListening ? [ink] : [NSColor(white: 0.3, alpha: 1), .white])))
    let textSize = words.size(), symbolSize = symbol?.size ?? .zero, textStart = 8 + symbolSize.width + 5
    let barsStart = textStart + max(ceil(textSize.width), fixed ?? 0) + 6
    let width = isListening ? barsStart + 13 + 8 : textStart + ceil(textSize.width) + 9
    return NSImage(size: NSSize(width: width, height: height), flipped: false) { area in
      let pill = NSBezierPath(roundedRect: area.insetBy(dx: 0, dy: 1), xRadius: 10, yRadius: 10), gray = NSColor(white: 0.42, alpha: 1)
      NSGradient(starting: isListening ? NSColor(Sea.sun) : gray, ending: isListening ? NSColor(Sea.ember) : gray)?.draw(in: pill, angle: -90)
      symbol?.draw(at: NSPoint(x: 8, y: (area.height - symbolSize.height) / 2), from: .zero, operation: .sourceOver, fraction: 1)
      words.draw(at: NSPoint(x: textStart, y: (area.height - textSize.height) / 2))
      guard let bars else { return true }
      ink.setFill()
      for (index, share) in [0.6, 1, 0.75].enumerated() {
        let tall = 3 + 9 * share * Double(bars) / Double(mostBars)
        NSBezierPath(roundedRect: NSRect(x: barsStart + Double(index) * 5, y: (area.height - tall) / 2, width: 3, height: tall), xRadius: 1.5, yRadius: 1.5).fill()
      }
      return true
    }
  }
}
