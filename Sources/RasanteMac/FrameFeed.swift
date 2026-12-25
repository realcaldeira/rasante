import CoreMedia
import Foundation
import RasanteCore
@preconcurrency import ScreenCaptureKit

struct ScreenFrame: @unchecked Sendable {
  let pixels: CVPixelBuffer
  let area: CGRect
  let time: Double
}

public final class FrameFeed: NSObject, SCStreamOutput, @unchecked Sendable {
  private static let mostPixels = 720.0
  private static let framesPerSecond: CMTimeScale = 120
  private let lock = NSLock()
  private let queue = DispatchQueue(label: "local.rasante.frames", qos: .userInteractive)
  private let area: CGRect
  private var latest: ScreenFrame?
  private var stream: SCStream?

  public static var now: Double { CMClockGetTime(CMClockGetHostTimeClock()).seconds }

  init(area: CGRect) {
    self.area = area
    super.init()
  }

  public static func start(_ filter: SCContentFilter, area: CGRect, cropping screen: CGRect? = nil) async throws -> FrameFeed {
    let feed = FrameFeed(area: area), setup = SCStreamConfiguration()
    let scale = min(1, mostPixels / max(area.width, area.height, 1))
    if let screen { setup.sourceRect = area.offsetBy(dx: -screen.minX, dy: -screen.minY) }
    (setup.width, setup.height) = (Int(area.width * scale), Int(area.height * scale))
    setup.minimumFrameInterval = CMTime(value: 1, timescale: framesPerSecond)
    setup.pixelFormat = kCVPixelFormatType_32BGRA
    setup.showsCursor = false
    setup.queueDepth = 4
    let stream = SCStream(filter: filter, configuration: setup, delegate: nil)
    try stream.addStreamOutput(feed, type: .screen, sampleHandlerQueue: feed.queue)
    feed.stream = stream
    try await stream.startCapture()
    return feed
  }

  public func stop() async {
    try? await stream?.stopCapture()
    stream = nil
  }

  var frame: ScreenFrame? { lock.withLock { latest } }

  public func stream(_ stream: SCStream, didOutputSampleBuffer sample: CMSampleBuffer, of type: SCStreamOutputType) {
    let notes = (CMSampleBufferGetSampleAttachmentsArray(sample, createIfNecessary: false) as? [[SCStreamFrameInfo: Any]])?.first
    guard notes?[.status] as? Int == SCFrameStatus.complete.rawValue, let pixels = sample.imageBuffer else { return }
    lock.withLock { latest = ScreenFrame(pixels: pixels, area: area, time: sample.presentationTimeStamp.seconds) }
  }
}

public struct Pursuit: Sendable {
  private static let pause = Duration.milliseconds(3)
  private static let sameTargetWait = 0.35
  private let shape: ColorTarget
  private let times: Int?
  private let limit: Duration

  public init?(_ chase: Chase) {
    guard case .shape(let name) = chase.target, let shape = ColorTarget(name) else { return nil }
    self.shape = shape
    times = chase.times
    limit = chase.limit
  }

  public func run(_ feed: FrameFeed, signal: @Sendable () -> ChaseSignal = { .go }, click: @Sendable (CGPoint) async throws -> Void) async throws -> Int {
    let start = ContinuousClock.now
    var count = 0, seen = 0.0, recent: [(area: CGRect, time: Double)] = []
    while .now - start < limit, times.map({ count < $0 }) ?? true {
      try Task.checkCancellation()
      let now = FrameFeed.now, order = signal()
      if order == .stop { break }
      if order == .hold {
        try await Task.sleep(for: Self.pause)
        continue
      }
      guard let frame = feed.frame, frame.time > seen || recent.contains(where: { now - $0.time > Self.sameTargetWait }) else {
        try await Task.sleep(for: Self.pause)
        continue
      }
      seen = frame.time
      let shown = shape.areas(in: frame)
      recent.removeAll { old in now - old.time > Self.sameTargetWait || frame.time > old.time && !shown.contains { $0.intersects(old.area) } }
      let fresh = shown.filter { found in !recent.contains { $0.area.intersects(found) } }
      for area in fresh where signal() == .go && times.map({ count < $0 }) ?? true {
        try Task.checkCancellation()
        try await click(CGPoint(x: area.midX, y: area.midY))
        recent.append((area, FrameFeed.now))
        count += 1
      }
    }
    return count
  }
}
