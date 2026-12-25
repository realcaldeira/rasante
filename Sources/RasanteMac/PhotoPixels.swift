import CoreGraphics
import Foundation
import ImageIO
import RasanteCore

struct PhotoPixels {
  private static let mostSamples = 900.0
  private static let smallestShare = 0.45

  let bytes: [UInt8]
  let width: Int, height: Int
  let frame: CGRect

  init?(_ photo: ScreenPhoto, longest: Int = .max) {
    guard let source = CGImageSourceCreateWithData(photo.jpeg as CFData, nil),
          let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else { return nil }
    let width = min(longest, image.width), height = min(longest, image.height)
    var bytes = [UInt8](repeating: 0, count: width * height * 4)
    let isDrawn = bytes.withUnsafeMutableBytes { buffer in
      guard let context = CGContext(data: buffer.baseAddress, width: width, height: height, bitsPerComponent: 8, bytesPerRow: width * 4,
                                    space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return false }
      context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
      return true
    }
    guard isDrawn else { return nil }
    (self.bytes, self.width, self.height, frame) = (bytes, width, height, photo.frame)
  }

  func painted(_ items: [(ref: Int, area: CGRect)]) -> [PaintedItem] {
    items.compactMap { item in
      let seen = item.area.intersection(frame)
      guard !seen.isEmpty, seen.width * seen.height >= item.area.width * item.area.height / 2 else { return nil }
      return PaintedItem(ref: item.ref, area: item.area, tones: tones(in: seen))
    }
  }

  private func tones(in area: CGRect) -> Tones {
    let across = Double(width) / frame.width, down = Double(height) / frame.height
    let left = max(0, Int((area.minX - frame.minX) * across)), right = min(width, Int(((area.maxX - frame.minX) * across).rounded(.up)))
    let top = max(0, Int((area.minY - frame.minY) * down)), bottom = min(height, Int(((area.maxY - frame.minY) * down).rounded(.up)))
    guard left < right, top < bottom else { return [] }
    let step = max(1, Int((Double((right - left) * (bottom - top)) / Self.mostSamples).squareRoot()))
    var counts = [Int](repeating: 0, count: Tones.each.count), samples = 0
    for y in stride(from: top, to: bottom, by: step) {
      for x in stride(from: left, to: right, by: step) {
        let place = (y * width + x) * 4, tones = Tones(red: bytes[place], green: bytes[place + 1], blue: bytes[place + 2])
        samples += 1
        for (index, tone) in Tones.each.enumerated() where tones.contains(tone) { counts[index] += 1 }
      }
    }
    return zip(Tones.each, counts).reduce(into: []) { found, next in if Double(next.1) >= Double(samples) * Self.smallestShare { found.insert(next.0) } }
  }
}
