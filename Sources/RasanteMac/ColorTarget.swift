import CoreVideo
import Foundation
import RasanteCore

struct ColorTarget {
  private let channel: Int
  private let round: Bool
  private let side: Int

  init?(_ name: String) {
    guard let shape = ShapeName(name) else { return nil }
    self.init(shape)
  }

  init(_ shape: ShapeName) {
    channel = shape.color.rawValue
    round = shape.form == .circle
    side = shape.side
  }

  func locate(in photo: ScreenPhoto, near point: CGPoint) -> CGRect? {
    guard let pixels = PhotoPixels(photo, longest: 256) else { return nil }
    return locate(pixels.bytes, width: pixels.width, height: pixels.height, frame: photo.frame, near: point)
  }

  func locate(_ pixels: [UInt8], width: Int, height: Int, frame: CGRect, near point: CGPoint) -> CGRect? {
    guard width > 0, height > 0, pixels.count == width * height * 4 else { return nil }
    let matches = pixels.withUnsafeBufferPointer { bytes in
      areas(in: bytes, width: width, height: height, rowBytes: width * 4, channels: (0, 1, 2), frame: frame)
    }.filter { hypot($0.midX - point.x, $0.midY - point.y) <= max(22, $0.width * 0.8) }
    if matches.count == 1 { return matches.first }
    if side == 0 { return nil }
    let sorted = matches.sorted { $0.midX < $1.midX }
    return side < 0 ? sorted.first : sorted.last
  }

  func areas(in photo: PhotoPixels) -> [CGRect] {
    photo.bytes.withUnsafeBufferPointer { areas(in: $0, width: photo.width, height: photo.height, rowBytes: photo.width * 4, channels: (0, 1, 2), frame: photo.frame) }
  }

  func areas(in frame: ScreenFrame) -> [CGRect] {
    CVPixelBufferLockBaseAddress(frame.pixels, .readOnly)
    defer { CVPixelBufferUnlockBaseAddress(frame.pixels, .readOnly) }
    guard let base = CVPixelBufferGetBaseAddress(frame.pixels) else { return [] }
    let width = CVPixelBufferGetWidth(frame.pixels), height = CVPixelBufferGetHeight(frame.pixels), rowBytes = CVPixelBufferGetBytesPerRow(frame.pixels)
    let bytes = UnsafeBufferPointer(start: base.assumingMemoryBound(to: UInt8.self), count: rowBytes * height)
    return areas(in: bytes, width: width, height: height, rowBytes: rowBytes, channels: (2, 1, 0), frame: frame.area)
  }

  private func areas(in bytes: UnsafeBufferPointer<UInt8>, width: Int, height: Int, rowBytes: Int, channels: (Int, Int, Int), frame: CGRect) -> [CGRect] {
    let order = [channels.0, channels.1, channels.2]
    let wanted = order[channel], first = order[(channel + 1) % 3], second = order[(channel + 2) % 3]
    var mask = [Bool](unsafeUninitializedCapacity: width * height) { buffer, count in
      for y in 0..<height {
        for x in 0..<width {
          let offset = y * rowBytes + x * 4
          buffer[y * width + x] = Int(bytes[offset + wanted]) > Int(max(bytes[offset + first], bytes[offset + second])) + 40
        }
      }
      count = width * height
    }
    let dx = frame.width / Double(width), dy = frame.height / Double(height)
    var matches: [CGRect] = [], stack: [Int] = []
    for start in 0..<(width * height) where mask[start] {
      stack.append(start)
      var count = 0, left = width, top = height, right = 0, bottom = 0
      mask[start] = false
      while let next = stack.popLast() {
        count += 1
        let x = next % width, y = next / width
        left = min(x, left)
        top = min(y, top)
        right = max(x, right)
        bottom = max(y, bottom)
        if x > 0, mask[next - 1] { mask[next - 1] = false; stack.append(next - 1) }
        if x + 1 < width, mask[next + 1] { mask[next + 1] = false; stack.append(next + 1) }
        if y > 0, mask[next - width] { mask[next - width] = false; stack.append(next - width) }
        if y + 1 < height, mask[next + width] { mask[next + width] = false; stack.append(next + width) }
      }
      let w = right - left + 1, h = bottom - top + 1
      let ratio = Double(count) / Double(w * h)
      let center = (top + bottom) / 2 * rowBytes + (left + right) / 2 * 4
      guard min(w, h) >= 5, left > 0, top > 0, right + 1 < width, bottom + 1 < height,
            abs(Double(w) * dx - Double(h) * dy) <= Double(w) * dx * 0.25,
            !round || Int(bytes[center + wanted]) > Int(max(bytes[center + first], bytes[center + second])) + 40,
            round ? (0.61...0.9).contains(ratio) : ratio > 0.91 else { continue }
      matches.append(CGRect(x: frame.minX + Double(left) * dx, y: frame.minY + Double(top) * dy, width: Double(w) * dx, height: Double(h) * dy))
    }
    return matches
  }
}
