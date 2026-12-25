import AppKit
import ImageIO
import os
import RasanteCore
@preconcurrency import ScreenCaptureKit
import UniformTypeIdentifiers

/// Tira a foto das telas. Ela fica só na memória: nada é gravado no Mac.
public enum ScreenEyes {
  private static let log = Logger(subsystem: "local.rasante", category: "visão")
  /// Menor que isto é um ícone na barra, e não a janela com as senhas.
  private static let smallestWindow = 100.0
  private static let quality = 0.8
  private static let outlineSide = 1280.0

  /// A permissão de Gravação de Tela.
  public static var isAllowed: Bool { CGPreflightScreenCaptureAccess() }
  /// Mostra o pedido do próprio macOS. Só depois de você ligar a visão nos ajustes.
  public static func request() { CGRequestScreenCaptureAccess() }

  /// Uma foto de cada tela, a primeira a que tem mais da janela em uso.
  static func look(startingAt window: CGRect?) async throws -> [ScreenPhoto] {
    try await look { screens in order(screens, startingAt: window).map { ($0, nil) } }
  }

  /// Só um pedaço da tela, com todos os pontos que ela tem ali.
  static func look(around mouse: CGPoint) async throws -> ScreenPhoto { try await look(at: near(mouse), mouse: mouse) }

  /// Quanto se vê em volta do mouse.
  public static func near(_ mouse: CGPoint) -> CGRect { CGRect(origin: mouse, size: .zero).insetBy(dx: -160, dy: -110) }

  /// Um pedaço da tela em tamanho natural, só para saber se ele mudou.
  static func glance(at area: CGRect) async throws -> ScreenPhoto { try await look(at: area, scale: 1) }

  static func outline(of window: CGRect) async throws -> ScreenPhoto { try await look(at: window, scale: min(1, outlineSide / max(window.width, window.height, 1))) }

  static func look(at area: CGRect, mouse: CGPoint? = nil, scale: Double? = nil) async throws -> ScreenPhoto {
    let photos = try await look(mouse: mouse, scale: scale) { screens in
      let screen = order(screens, startingAt: area)[0]
      return [(screen, area.intersection(screens[screen]))]
    }
    return photos[0]
  }

  static func follow(_ window: CGRect) async throws -> FrameFeed {
    guard isAllowed else { throw SightRefused.notAllowed }
    let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
    if showsPasswords(content.windows.map { (app: $0.owningApplication?.bundleIdentifier ?? "", frame: $0.frame) }) { throw SightRefused.passwords }
    guard let screen = content.displays.max(by: { $0.frame.shared(with: window) < $1.frame.shared(with: window) }) else { throw SightRefused.failed }
    let area = window.intersection(screen.frame).integral
    guard !area.isEmpty else { throw SightRefused.failed }
    let filter = filter(for: screen, in: content)
    return try await FrameFeed.start(filter, area: area, cropping: screen.frame)
  }

  /// choose recebe as telas e diz de quais tirar foto, e de que pedaço. nil é a tela inteira.
  private static func look(mouse: CGPoint? = nil, scale: Double? = nil, _ choose: ([CGRect]) -> [(screen: Int, area: CGRect?)]) async throws -> [ScreenPhoto] {
    guard isAllowed else { throw SightRefused.notAllowed }
    let start = ContinuousClock.now
    do {
      let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
      let windows = content.windows.map { (app: $0.owningApplication?.bundleIdentifier ?? "", frame: $0.frame) }
      if showsPasswords(windows) { throw SightRefused.passwords }
      guard !content.displays.isEmpty else { throw SightRefused.failed }
      let shots = choose(content.displays.map(\.frame)).map { (display: content.displays[$0.screen], area: $0.area) }
      let photos = try await withThrowingTaskGroup(of: (Int, ScreenPhoto).self) { group in
        for (index, shot) in shots.enumerated() {
          let filter = filter(for: shot.display, in: content)
          group.addTask { (index, try await photo(of: filter, frame: shot.display.frame, area: shot.area, mouse: mouse, scale: scale)) }
        }
        return try await group.reduce(into: []) { $0.append($1) }.sorted { $0.0 < $1.0 }.map(\.1)
      }
      log.notice("\(photos.count, privacy: .public) telas em \((.now - start).formatted(.units(allowed: [.milliseconds])), privacy: .public)")
      guard !photos.isEmpty else { throw SightRefused.failed }
      return photos
    } catch let error as SightRefused {
      throw error
    } catch {
      try Task.checkCancellation()
      log.notice("sem foto: \(error.localizedDescription, privacy: .public)")
      throw SightRefused.failed
    }
  }

  struct Listed: Equatable {
    let id: CGWindowID, app: String, owner: pid_t, layer: Int
  }

  /// O app de senhas que abrir neste instante também fica de fora da foto. Do Rasante, só a janela de ajustes aparece.
  private static func filter(for display: SCDisplay, in content: SCShareableContent) -> SCContentFilter {
    let own = ProcessInfo.processInfo.processIdentifier
    guard !hasTwin else {
      let hidden = hidden(listed(content.windows), from: own)
      return SCContentFilter(display: display, excludingWindows: content.windows.filter { hidden.contains($0.windowID) })
    }
    let apps = content.applications.filter { $0.processID == own || SafetyPolicy().blocks(app: $0.bundleIdentifier) }
    return SCContentFilter(display: display, excludingApplications: apps, exceptingWindows: content.windows.filter { $0.owningApplication?.processID == own && $0.windowLayer == 0 })
  }

  static func hidden(_ windows: [Listed], from own: pid_t) -> Set<CGWindowID> {
    Set(windows.filter { $0.owner == own && $0.layer != 0 || SafetyPolicy().blocks(app: $0.app) }.map(\.id))
  }

  private static var hasTwin: Bool {
    guard let app = Bundle.main.bundleIdentifier else { return false }
    return NSRunningApplication.runningApplications(withBundleIdentifier: app).contains { $0.processIdentifier != ProcessInfo.processInfo.processIdentifier }
  }

  private static func listed(_ windows: [SCWindow]) -> [Listed] {
    let all = CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as? [[String: Any]] ?? []
    let owners = Dictionary(all.compactMap { window in
      (window[kCGWindowNumber as String] as? CGWindowID).flatMap { id in (window[kCGWindowOwnerPID as String] as? pid_t).map { (id, $0) } }
    }, uniquingKeysWith: { first, _ in first })
    return windows.map { Listed(id: $0.windowID, app: $0.owningApplication?.bundleIdentifier ?? "", owner: owners[$0.windowID] ?? $0.owningApplication?.processID ?? 0, layer: $0.windowLayer) }
  }

  static func showsPasswords(_ windows: [(app: String, frame: CGRect)]) -> Bool {
    windows.contains { SafetyPolicy().blocks(app: $0.app) && min($0.frame.width, $0.frame.height) >= smallestWindow }
  }

  /// A ordem das telas, começando pela que tem mais da janela.
  static func order(_ screens: [CGRect], startingAt window: CGRect?) -> [Int] {
    func share(_ screen: CGRect) -> Double {
      guard let common = window?.intersection(screen), !common.isNull else { return 0 }
      return common.width * common.height
    }
    guard let first = screens.indices.max(by: { share(screens[$0]) < share(screens[$1]) }), share(screens[first]) > 0 else { return Array(screens.indices) }
    return [first] + screens.indices.filter { $0 != first }
  }

  /// area é o pedaço da tela, nas mesmas medidas de frame.
  static func photo(of filter: SCContentFilter, frame: CGRect, area: CGRect? = nil, mouse: CGPoint? = nil, scale: Double? = nil) async throws -> ScreenPhoto {
    if let area, area.isEmpty { throw SightRefused.failed }
    let scale = scale ?? Double(filter.pointPixelScale)
    let size = area.map { ScreenPhoto.closeUpSize(for: $0.size, scale: scale) } ?? ScreenPhoto.size(for: frame.size)
    let setup = SCStreamConfiguration()
    if let area { setup.sourceRect = area.offsetBy(dx: -frame.minX, dy: -frame.minY) }
    (setup.width, setup.height) = (size.width, size.height)
    setup.showsCursor = false
    let image = try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: setup)
    return try photo(from: image, frame: area ?? frame, isCloseUp: area != nil, mouse: mouse)
  }

  /// image já vem no tamanho certo.
  public static func photo(from image: CGImage, frame: CGRect, isCloseUp: Bool = false, mouse: CGPoint? = nil) throws -> ScreenPhoto {
    let image = mouse.flatMap { ring(at: $0, on: image, frame: frame) } ?? image
    let data = NSMutableData()
    guard let file = CGImageDestinationCreateWithData(data, UTType.jpeg.identifier as CFString, 1, nil) else { throw SightRefused.failed }
    CGImageDestinationAddImage(file, image, [kCGImageDestinationLossyCompressionQuality: quality] as CFDictionary)
    guard CGImageDestinationFinalize(file) else { throw SightRefused.failed }
    return ScreenPhoto(jpeg: data as Data, width: image.width, height: image.height, frame: frame, grays: try grays(of: image), isCloseUp: isCloseUp, showsMouse: mouse != nil)
  }

  /// Um anel em volta do ponto, para dar para ver o que há dentro dele.
  private static func ring(at mouse: CGPoint, on image: CGImage, frame: CGRect) -> CGImage? {
    guard let context = CGContext(data: nil, width: image.width, height: image.height, bitsPerComponent: 8, bytesPerRow: 0,
                                  space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue) else { return nil }
    context.draw(image, in: CGRect(x: 0, y: 0, width: image.width, height: image.height))
    let scale = Double(image.width) / frame.width
    let center = CGPoint(x: (mouse.x - frame.minX) * scale, y: (frame.maxY - mouse.y) * scale)
    for (color, width) in [(CGColor(gray: 1, alpha: 1), 5.0), (CGColor(red: 1, green: 0, blue: 1, alpha: 1), 3)] {
      context.setStrokeColor(color)
      context.setLineWidth(width * scale)
      context.strokeEllipse(in: CGRect(origin: center, size: .zero).insetBy(dx: -14 * scale, dy: -14 * scale))
    }
    return context.makeImage()
  }

  private static func grays(of image: CGImage) throws -> [Int16] {
    let width = max(1, image.width / ScreenPhoto.cell), height = max(1, image.height / ScreenPhoto.cell)
    var pixels = [UInt8](repeating: 0, count: width * height)
    let isDrawn = pixels.withUnsafeMutableBytes { bytes in
      guard let context = CGContext(data: bytes.baseAddress, width: width, height: height, bitsPerComponent: 8, bytesPerRow: width,
                                    space: CGColorSpaceCreateDeviceGray(), bitmapInfo: CGImageAlphaInfo.none.rawValue) else { return false }
      context.interpolationQuality = .medium
      context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
      return true
    }
    guard isDrawn else { throw SightRefused.failed }
    return pixels.map(Int16.init)
  }
}

/// Se você deixou ver a tela, e o que fazer quando deixar.
public struct Sight: Sendable {
  let isOn: @Sendable () -> Bool
  let turnOn: @Sendable () async -> Void

  public init(isOn: @escaping @Sendable () -> Bool = { false }, turnOn: @escaping @Sendable () async -> Void = {}) {
    self.isOn = isOn
    self.turnOn = turnOn
  }
}

private extension CGRect {
  func shared(with other: CGRect) -> Double {
    let common = intersection(other)
    return common.isEmpty ? 0 : common.width * common.height
  }
}
