import AppKit
import os

/// O que você faz no teclado e no mouse, sem contar os eventos que o próprio Rasante cria.
@MainActor public final class UserInput {
  /// Um toque em Option direita sozinha. Com outra tecla ou um clique no meio, é você usando a tecla para outra coisa.
  public var onTap: () -> Void = {}
  public var onInterrupt: () -> Void = {}
  public var onTyping: () -> Void = {}
  /// Onde você clicou, contado de cima para baixo.
  public var onClick: (CGPoint) -> Void = { _ in }
  /// Só enquanto o Rasante mexe no Mac a sua mão no mouse o interrompe. Esc interrompe sempre.
  public var isWatchingMouse = false { didSet { travelled = 0 } }

  private static let log = Logger(subsystem: "local.rasante", category: "pedido")
  private static let rightOption: UInt16 = 61
  private static let escape: UInt16 = 53
  /// Um esbarrão no mouse não interrompe.
  private static let deliberateMove = 120.0

  private var monitors: [Any] = []
  private var travelled = 0.0
  private var isTapping = false

  public init() {}

  public static var mouseMoves: UInt32 { CGEventSource.counterForEventType(.hidSystemState, eventType: .mouseMoved) }

  public func start() {
    let events: NSEvent.EventTypeMask = [.flagsChanged, .keyDown, .leftMouseDown, .rightMouseDown, .mouseMoved, .leftMouseDragged]
    if let monitor = NSEvent.addGlobalMonitorForEvents(matching: events, handler: { [weak self] event in self?.handle(event) }) {
      monitors.append(monitor)
    }
  }

  private func handle(_ event: NSEvent) {
    if event.cgEvent?.getIntegerValueField(.eventSourceUserData) == InputEvents.mark { return }
    switch event.type {
    case .flagsChanged:
      let isDown = event.keyCode == Self.rightOption && event.modifierFlags.contains(.option)
      if isTapping, event.keyCode == Self.rightOption, !isDown { onTap() }
      isTapping = isDown
    case .keyDown:
      isTapping = false
      event.keyCode == Self.escape ? interrupt(by: "Esc") : onTyping()
    case .leftMouseDown, .rightMouseDown:
      isTapping = false
      if let place = event.cgEvent?.location { onClick(place) }
      if isWatchingMouse { interrupt(by: "clique") }
    case .mouseMoved, .leftMouseDragged:
      guard isWatchingMouse else { return }
      travelled += hypot(event.deltaX, event.deltaY)
      if travelled > Self.deliberateMove { interrupt(by: "mouse") }
    default: break
    }
  }

  private func interrupt(by cause: String) {
    if isWatchingMouse { Self.log.notice("interrompido: \(cause, privacy: .public)") }
    onInterrupt()
  }
}
