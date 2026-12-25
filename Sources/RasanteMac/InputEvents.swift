import CoreGraphics
import RasanteCore

/// Mouse e teclado. Todo evento sai marcado, para não ser confundido com você pegando o mouse.
enum InputEvents {
  static let mark: Int64 = 0x5241_5341

  static func click(at point: CGPoint, _ click: MouseClick = .single) {
    movePointer(to: point)
    for time in 1...(click == .double ? 2 : 1) {
      for type in click == .right ? [CGEventType.rightMouseDown, .rightMouseUp] : [.leftMouseDown, .leftMouseUp] {
        let event = CGEvent(mouseEventSource: nil, mouseType: type, mouseCursorPosition: point, mouseButton: click == .right ? .right : .left)
        // É por este número que o macOS sabe que o segundo faz par com o primeiro.
        event?.setIntegerValueField(.mouseEventClickState, value: Int64(time))
        post(event)
      }
    }
  }

  /// Os apps só percebem que algo foi arrastado se o ponteiro passar pelo caminho. Interrompido, solta onde pegou.
  static func drag(from start: CGPoint, to end: CGPoint) async throws {
    let moves = 24
    movePointer(to: start)
    post(CGEvent(mouseEventSource: nil, mouseType: .leftMouseDown, mouseCursorPosition: start, mouseButton: .left))
    var place = start
    defer { post(CGEvent(mouseEventSource: nil, mouseType: .leftMouseUp, mouseCursorPosition: place, mouseButton: .left)) }
    do {
      try await Task.sleep(for: .milliseconds(80))
      for move in 1...moves {
        let share = Double(move) / Double(moves)
        place = CGPoint(x: start.x + (end.x - start.x) * share, y: start.y + (end.y - start.y) * share)
        post(CGEvent(mouseEventSource: nil, mouseType: .leftMouseDragged, mouseCursorPosition: place, mouseButton: .left))
        try await Task.sleep(for: .milliseconds(10))
      }
      // A pasta precisa de um instante para notar o que está em cima dela.
      try await Task.sleep(for: .milliseconds(120))
    } catch {
      place = start
      throw error
    }
  }

  static func press(_ combo: KeyCombo) {
    for isDown in [true, false] {
      let event = CGEvent(keyboardEventSource: nil, virtualKey: combo.keyCode, keyDown: isDown)
      event?.flags = combo.modifiers.reduce(into: CGEventFlags()) { $0.insert($1.flag) }
      post(event)
    }
  }

  /// O macOS aceita até 20 unidades por evento; quebra por caractere, para não partir um emoji.
  static func type(_ text: String) {
    var chunk: [UniChar] = []
    for character in text {
      let units = Array(String(character).utf16)
      if chunk.count + units.count > 20 { typeChunk(chunk); chunk = [] }
      chunk += units
    }
    typeChunk(chunk)
  }

  /// O macOS rola a janela que está embaixo do ponteiro, que pode ser outra, até na outra tela. Então o ponteiro vai até a
  /// janela certa e volta.
  static func scroll(_ direction: ScrollDirection, at spot: ScrollSpot) {
    let distance = Int32(spot.distance)
    let (vertical, horizontal): (Int32, Int32) = switch direction {
    case .up: (distance, 0)
    case .down: (-distance, 0)
    case .left: (0, distance)
    case .right: (0, -distance)
    }
    let event = CGEvent(scrollWheelEvent2Source: nil, units: .pixel, wheelCount: 2, wheel1: vertical, wheel2: horizontal, wheel3: 0)
    guard let place = spot.place, let pointer = CGEvent(source: nil)?.location else { return post(event) }
    event?.location = place
    movePointer(to: place)
    post(event)
    movePointer(to: pointer)
  }

  private static func movePointer(to point: CGPoint) {
    post(CGEvent(mouseEventSource: nil, mouseType: .mouseMoved, mouseCursorPosition: point, mouseButton: .left))
  }

  private static func typeChunk(_ units: [UniChar]) {
    guard !units.isEmpty else { return }
    for isDown in [true, false] {
      let event = CGEvent(keyboardEventSource: nil, virtualKey: 0, keyDown: isDown)
      event?.flags = []
      event?.keyboardSetUnicodeString(stringLength: units.count, unicodeString: units)
      post(event)
    }
  }

  private static func post(_ event: CGEvent?) {
    event?.setIntegerValueField(.eventSourceUserData, value: mark)
    event?.post(tap: .cghidEventTap)
  }
}

private extension KeyCombo.Modifier {
  var flag: CGEventFlags {
    switch self {
    case .command: .maskCommand
    case .shift: .maskShift
    case .option: .maskAlternate
    case .control: .maskControl
    }
  }
}
