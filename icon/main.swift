import AppKit

// Desenha o ícone do app nos tamanhos que o macOS pede. Uso: draw-icon pasta.iconset
let folder = URL(filePath: CommandLine.arguments[1])

/// Um voo rasante, na grade de ícones da Apple: 824 de 1024, com cantos de 185.
@MainActor func draw(in context: CGContext) {
  let tile = CGRect(x: 100, y: 100, width: 824, height: 824)
  let shape = CGPath(roundedRect: tile, cornerWidth: 185, cornerHeight: 185, transform: nil)
  context.addPath(shape)
  context.clip()
  let space = CGColorSpaceCreateDeviceRGB()
  func color(_ red: Double, _ green: Double, _ blue: Double) -> CGColor { CGColor(red: red, green: green, blue: blue, alpha: 1) }
  func shade(_ colors: [CGColor], from top: Double, to bottom: Double) {
    guard let gradient = CGGradient(colorsSpace: space, colors: colors as CFArray, locations: nil) else { return }
    context.drawLinearGradient(gradient, start: CGPoint(x: 0, y: top), end: CGPoint(x: 0, y: bottom), options: [.drawsBeforeStartLocation, .drawsAfterEndLocation])
  }
  shade([color(0.72, 0.88, 0.91), color(0.90, 0.96, 0.96)], from: 924, to: 400)
  let sea = CGMutablePath()
  sea.move(to: CGPoint(x: 0, y: 0))
  for x in stride(from: 0.0, through: 1024, by: 4) { sea.addLine(to: CGPoint(x: x, y: 372 + 34 * sin(x / 118 + 0.6))) }
  sea.addLine(to: CGPoint(x: 1024, y: 0))
  sea.closeSubpath()
  func arrow(at place: CGPoint, flipped: Bool) -> CGPath {
    var move = CGAffineTransform(translationX: place.x, y: place.y).scaledBy(x: 13, y: flipped ? -13 : 13).rotated(by: -100 * .pi / 180)
    return Guide.arrow.copy(using: &move) ?? Guide.arrow
  }
  context.saveGState()
  context.addPath(sea)
  context.clip()
  shade([color(0.07, 0.43, 0.52), color(0.03, 0.24, 0.31)], from: 400, to: 100)
  context.setFillColor(CGColor(gray: 1, alpha: 0.13))
  context.addPath(arrow(at: CGPoint(x: 748, y: 175), flipped: true))
  context.fillPath()
  context.restoreGState()
  let bird = arrow(at: CGPoint(x: 748, y: 585), flipped: false)
  context.setShadow(offset: CGSize(width: 0, height: -14), blur: 30, color: CGColor(gray: 0, alpha: 0.28))
  context.addPath(bird)
  context.setStrokeColor(.white)
  context.setLineWidth(52)
  context.setLineJoin(.round)
  context.strokePath()
  context.setShadow(offset: .zero, blur: 0, color: nil)
  context.addPath(bird)
  context.setFillColor(color(1, 0.56, 0.16))
  context.fillPath()
}

try FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
for size in [16, 32, 128, 256, 512] {
  for scale in [1, 2] {
    let pixels = size * scale
    guard let context = CGContext(data: nil, width: pixels, height: pixels, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(),
      bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { continue }
    context.scaleBy(x: Double(pixels) / 1024, y: Double(pixels) / 1024)
    draw(in: context)
    guard let image = context.makeImage() else { continue }
    let name = "icon_\(size)x\(size)\(scale == 2 ? "@2x" : "").png"
    try NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:])?.write(to: folder.appending(path: name))
  }
}
