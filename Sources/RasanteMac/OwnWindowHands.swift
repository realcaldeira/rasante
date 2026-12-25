import AppKit
import ApplicationServices
import RasanteCore

/// Mãos que só mexem numa janela do próprio Rasante. O macOS não pede permissão para isso, então servem para o ensaio.
/// Ler, clicar e preencher são de verdade; o resto vai para quem as criou.
/// Dentro do mesmo programa, a leitura roda em quem pede, e a janela só aceita a linha principal.
@MainActor public final class OwnWindowHands: Hands {
  private let title: String
  private let pretend: @Sendable (HandAction) async -> Void
  /// O nome do item que foi pedido para mostrar.
  public var onPoint: (String, Mark) -> Void = { _, _ in }
  /// Um pedaço da janela visto de perto, onde o mouse está e o que já foi desenhado, para o ensaio.
  public var onCloseUp: ((CGRect, CGPoint?) throws -> ScreenPhoto)?
  public var onMouse: () -> CGPoint? = { nil }
  public var drawn: () -> [Sketch] = { [] }
  /// A foto da janela, para o ensaio da visão. Sem ela, as mãos não enxergam.
  public var onLook: (() throws -> ScreenPhoto)?
  public var surroundings: (Snapshot) -> Snapshot = { $0 }
  private var handles: [Int: AXUIElement] = [:]
  private var nextRef = 1

  public init(windowTitled title: String, pretend: @escaping @Sendable (HandAction) async -> Void) {
    self.title = title
    self.pretend = pretend
  }

  public func frontmostAppID() -> String { "local.rasante" }
  public func windowTitle() -> String { title }

  public func canSee() -> Bool { onLook != nil }
  public func look() throws -> [ScreenPhoto] {
    guard let onLook else { throw SightRefused.failed }
    return [try onLook()]
  }

  public func look(at area: CGRect) throws -> ScreenPhoto {
    guard let onCloseUp else { throw SightRefused.failed }
    return try onCloseUp(area, nil)
  }
  public func look(around mouse: CGPoint) throws -> ScreenPhoto {
    guard let onCloseUp else { throw SightRefused.failed }
    return try onCloseUp(ScreenEyes.near(mouse), mouse)
  }
  public func painted(_ refs: [Int]) throws -> [PaintedItem] {
    try PhotoPixels(look()[0])?.painted(refs.compactMap { ref in handles[ref].flatMap(frame).map { (ref, $0) } }) ?? []
  }
  public func shapes(_ name: ShapeName) throws -> [CGRect] { try PhotoPixels(look()[0]).map(ColorTarget(name).areas) ?? [] }
  public func pointer() -> Pointer? { onMouse().map { Pointer($0) } }
  public func drawings() -> [Sketch] { drawn() }

  /// O que dá para clicar. Como no app de verdade, os números da última leitura continuam valendo: a voz pode voltar no meio de um passo.
  public func labels() -> [String] {
    peek()?.elements.filter { $0.isEnabled && $0.role != "text" }.map(\.label) ?? []
  }

  public func snapshot() throws -> Snapshot {
    let reader = try read()
    handles = reader.handles
    nextRef += reader.elements.count
    return screen(from: reader)
  }

  public func peek() -> Snapshot? {
    (try? read()).map(screen)
  }

  private func screen(from reader: WindowReader) -> Snapshot {
    surroundings(Snapshot(appID: frontmostAppID(), appName: title, windowTitle: title, elements: reader.elements, isCut: reader.isCut, goesOn: reader.goesOn))
  }

  private func read() throws -> WindowReader {
    let app = AXUIElementCreateApplication(ProcessInfo.processInfo.processIdentifier)
    let windows = attribute(kAXWindowsAttribute, of: app) as? [AXUIElement] ?? []
    guard let window = windows.first(where: { attribute(kAXTitleAttribute, of: $0) as? String == title }) else { throw HandsError.noWindow }
    var reader = WindowReader(firstRef: nextRef)
    reader.read(window)
    return reader
  }

  public func perform(_ action: HandAction) async throws {
    switch action {
    case .press(let ref, _):
      guard let element = handles[ref] else { throw ElementGone() }
      if AXUIElementPerformAction(element, kAXPressAction as CFString) == .invalidUIElement { throw ElementGone() }
    case .fill(let ref, let text):
      guard let element = handles[ref] else { throw ElementGone() }
      if AXUIElementSetAttributeValue(element, kAXValueAttribute as CFString, text as CFString) == .invalidUIElement { throw ElementGone() }
    case .point(let ref, let mark):
      guard let element = handles[ref] else { throw ElementGone() }
      onPoint([kAXTitleAttribute, kAXDescriptionAttribute, kAXValueAttribute].lazy.compactMap { attribute($0, of: element) as? String }.first { !$0.isEmpty } ?? "", mark)
    case .key(let key) where KeyCombo(key)?.pastes ?? false:
      let before = try read().elements.map(\.value)
      await pretend(action)
      if try read().elements.map(\.value) == before { throw UnconfirmedEffect() }
    case .flag(let ref):
      guard handles[ref] != nil else { throw ElementGone() }
    case .unflag: break
    case .clear where drawn().isEmpty: throw HandsError.nothingDrawn
    default: await pretend(action)
    }
  }
}
