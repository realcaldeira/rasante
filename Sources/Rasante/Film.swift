import AppKit

@MainActor final class Film {
  private static let scale = 2.0

  static func folder(in arguments: [String]) -> URL? {
    arguments.first { $0.hasPrefix("--films=") }.map { URL(filePath: String($0.dropFirst(8))) }
  }

  private let folder: URL
  private let view: () -> NSView?
  private let start = ContinuousClock.now
  private var last: Data?
  private var work: Task<Void, Never>?
  private var saves: [Task<Void, Never>] = []

  init(in folder: URL, every pause: Duration = .milliseconds(100), of view: @escaping () -> NSView?) {
    (self.folder, self.view) = (folder, view)
    try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
    work = Task { [weak self] in
      while !Task.isCancelled {
        self?.shoot()
        try? await Task.sleep(for: pause)
      }
    }
  }

  func stop() async {
    work?.cancel()
    shoot()
    for save in saves { await save.value }
  }

  private func shoot() {
    let time = Int((ContinuousClock.now - start) / .milliseconds(1))
    guard let picture = view()?.picture(scale: Self.scale), let pixels = picture.dataProvider?.data as Data?, pixels != last else { return }
    last = pixels
    let place = folder.appending(path: String(format: "%08d.png", time))
    saves.append(Task.detached { try? NSBitmapImageRep(cgImage: picture).representation(using: .png, properties: [:])?.write(to: place) })
  }
}

private extension NSView {
  func picture(scale: Double) -> CGImage? {
    let width = Int(bounds.width * scale), height = Int(bounds.height * scale)
    guard width > 0, height > 0,
          let drawing = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: width, pixelsHigh: height, bitsPerSample: 8, samplesPerPixel: 4,
                                         hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0),
          let paper = CGContext(data: nil, width: width, height: height, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(),
                                bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return nil }
    drawing.size = bounds.size
    cacheDisplay(in: bounds, to: drawing)
    let area = CGRect(x: 0, y: 0, width: width, height: height)
    paper.setFillColor(.white)
    paper.fill(area)
    if let image = drawing.cgImage { paper.draw(image, in: area) }
    return paper.makeImage()
  }
}
