import ApplicationServices
import Foundation
import RasanteCore

/// Lê a janela em uso pela Acessibilidade, pedindo todos os atributos de cada elemento numa ida só.
struct WindowReader {
  private static let attributes = [
    kAXRoleAttribute, kAXSubroleAttribute, kAXTitleAttribute, kAXDescriptionAttribute, kAXValueAttribute,
    kAXPlaceholderValueAttribute, kAXEnabledAttribute, kAXPositionAttribute, kAXSizeAttribute, kAXChildrenAttribute,
  ]
  static let maxListed = 400
  private static let maxVisited = 4000
  /// Uma imagem maior que esta parte da janela é fundo, não um desenho com texto.
  private static let background = 0.5
  private static let maxDepth = 60

  /// Papéis em que se clica: valem por si, e o que há dentro deles só serve de rótulo.
  private static let controls = [
    kAXButtonRole: "button", "AXLink": "link", kAXCheckBoxRole: "checkbox", kAXRadioButtonRole: "radio",
    kAXPopUpButtonRole: "menu", kAXMenuButtonRole: "menu", kAXMenuItemRole: "item", kAXMenuBarItemRole: "item",
    kAXSliderRole: "slider", kAXDisclosureTriangleRole: "toggle",
  ]
  private static let fields: Set<String> = [kAXTextFieldRole, kAXTextAreaRole, kAXComboBoxRole]

  /// Se há uma página da web na janela.
  private(set) var hasPage = false
  /// Se parou antes do fim, por tamanho ou por tempo.
  private(set) var isCut = false
  private(set) var panes: [ScrollPane] = []
  var goesOn: Set<ScrollDirection> { panes.reduce(into: []) { $0.formUnion($1.goesOn) } }
  private(set) var elements: [ScreenElement] = []
  private(set) var handles: [Int: AXUIElement] = [:]
  /// Os que estão dentro de uma página da web.
  private(set) var pageRefs: Set<Int> = []
  /// Onde há texto, botão, campo ou figura.
  private(set) var areas: [CGRect] = []
  private var windowArea = CGRect.infinite
  private let maxListed: Int
  private var nextRef: Int
  private var visited = 0
  private let deadline: ContinuousClock.Instant

  init(firstRef: Int, limit: Duration = .milliseconds(600), maxListed: Int = maxListed) {
    self.maxListed = maxListed
    nextRef = firstRef
    deadline = .now + limit
  }

  mutating func read(_ window: AXUIElement) {
    let frame = Node(window).frame ?? .infinite
    windowArea = frame
    visit(window, visibleArea: frame, depth: 0)
  }

  /// O nome do botão, link ou caixa. nil se não for nada em que se clica.
  static func controlName(of element: AXUIElement) -> String? {
    let node = Node(element)
    guard controls[node.role] != nil else { return nil }
    var reader = WindowReader(firstRef: 0, limit: .milliseconds(100))
    return node.title.isEmpty ? reader.innerText(node) : node.title
  }

  private struct Node {
    let role: String
    let subrole: String
    let title: String
    let value: String
    /// Se uma caixa ou opção está marcada: nelas, o valor é um número.
    let mark: String?
    let isEnabled: Bool
    let frame: CGRect?
    let children: [AXUIElement]

    init(_ element: AXUIElement) {
      var copied: CFArray?
      AXUIElementCopyMultipleAttributeValues(element, WindowReader.attributes as CFArray, AXCopyMultipleAttributeOptions(), &copied)
      let values = copied as? [AnyObject] ?? []
      func text(_ index: Int) -> String { index < values.count ? values[index] as? String ?? "" : "" }
      role = text(0)
      subrole = text(1)
      title = [text(2), text(3), text(5)].first { !$0.isEmpty } ?? ""
      value = text(4)
      mark = values.count > 4 ? (values[4] as? NSNumber).map { ["unchecked", "checked", "mixed"][min(max($0.intValue, 0), 2)] } : nil
      isEnabled = values.count > 6 ? values[6] as? Bool ?? true : true
      frame = values.count > 8 ? frameFrom(position: values[7], size: values[8]) : nil
      children = values.count > 9 ? values[9] as? [AXUIElement] ?? [] : []
    }
  }

  private mutating func visit(_ element: AXUIElement, visibleArea: CGRect, depth: Int, isInPage: Bool = false) {
    visited += 1
    guard visited < Self.maxVisited, elements.count < maxListed, .now < deadline else {
      isCut = true
      return
    }
    guard depth < Self.maxDepth else { return }
    let node = Node(element)
    // Só tem botões sem nome, e para rolar há o comando próprio.
    if node.role == kAXScrollBarRole { return }
    if let frame = node.frame, !frame.isEmpty, !frame.intersects(visibleArea) { return noteWhatIsBeyond(frame, visibleArea) }
    let isInPage = isInPage || node.role == "AXWebArea"
    if isInPage { hasPage = true }
    if let frame = node.frame, showsSomething(node, frame) { areas.append(frame.intersection(visibleArea)) }
    let firstListed = nextRef
    defer { if isInPage { pageRefs.formUnion(firstListed..<nextRef) } }

    if let role = Self.controls[node.role] {
      let mark = [kAXCheckBoxRole, kAXRadioButtonRole].contains(node.role) ? node.mark : nil
      list(element, node, role: role, label: node.title.isEmpty ? innerText(node) : node.title, value: mark ?? node.value)
      if role == "menu" { visitOpenMenu(of: node, depth: depth, isInPage: isInPage) }
      return
    }
    if Self.fields.contains(node.role) {
      list(element, node, role: "field", label: node.title, value: node.value)
      return
    }
    if node.role == kAXStaticTextRole {
      let label = node.value.isEmpty ? node.title : node.value
      if !label.isEmpty { list(element, node, role: "text", label: label) }
      return
    }
    let clip = node.role == kAXScrollAreaRole ? node.frame.map(visibleArea.intersection) ?? visibleArea : visibleArea
    if node.role == kAXScrollAreaRole, !clip.isEmpty { panes.append(ScrollPane(area: clip)) }
    for child in node.children { visit(child, visibleArea: clip, depth: depth + 1, isInPage: isInPage) }
  }

  private mutating func noteWhatIsBeyond(_ frame: CGRect, _ visibleArea: CGRect) {
    guard let place = panes.lastIndex(where: { $0.area == visibleArea }) else { return }
    if frame.minX < visibleArea.maxX, frame.maxX > visibleArea.minX {
      if frame.minY >= visibleArea.maxY { panes[place].goesOn.insert(.down) }
      if frame.maxY <= visibleArea.minY { panes[place].goesOn.insert(.up) }
    }
    if frame.minY < visibleArea.maxY, frame.maxY > visibleArea.minY {
      if frame.minX >= visibleArea.maxX { panes[place].goesOn.insert(.right) }
      if frame.maxX <= visibleArea.minX { panes[place].goesOn.insert(.left) }
    }
  }

  private func showsSomething(_ node: Node, _ frame: CGRect) -> Bool {
    if frame.isEmpty { return false }
    if Self.controls[node.role] != nil || Self.fields.contains(node.role) { return true }
    if node.role == kAXImageRole { return frame.width * frame.height < windowArea.width * windowArea.height * Self.background }
    return (node.role == kAXStaticTextRole || node.children.isEmpty) && !(node.title + node.value).isEmpty
  }

  /// As opções de um menu aberto ficam dentro do botão dele, e podem passar da borda da janela.
  private mutating func visitOpenMenu(of button: Node, depth: Int, isInPage: Bool) {
    for child in button.children {
      let menu = Node(child)
      guard menu.role == kAXMenuRole, let frame = menu.frame, !frame.isEmpty else { continue }
      for item in menu.children { visit(item, visibleArea: .infinite, depth: depth + 2, isInPage: isInPage) }
    }
  }

  private mutating func list(_ element: AXUIElement, _ node: Node, role: String, label: String, value: String = "") {
    let isSecure = node.subrole == kAXSecureTextFieldSubrole
    elements.append(ScreenElement(
      ref: nextRef, role: role, label: label, value: isSecure ? "" : value,
      isEnabled: node.isEnabled, isSecure: isSecure
    ))
    handles[nextRef] = element
    nextRef += 1
  }

  private mutating func innerText(_ node: Node, depth: Int = 0) -> String {
    guard depth < 4 else { return "" }
    for child in node.children.prefix(8) {
      visited += 1
      let inner = Node(child)
      let own = inner.role == kAXStaticTextRole && !inner.value.isEmpty ? inner.value : inner.title
      let text = own.isEmpty ? innerText(inner, depth: depth + 1) : own
      if !text.isEmpty { return text }
    }
    return ""
  }
}

func frame(of element: AXUIElement) -> CGRect? {
  guard let position = attribute(kAXPositionAttribute, of: element), let size = attribute(kAXSizeAttribute, of: element) else { return nil }
  return frameFrom(position: position, size: size)
}

func frameFrom(position: AnyObject, size: AnyObject) -> CGRect? {
  guard CFGetTypeID(position) == AXValueGetTypeID(), CFGetTypeID(size) == AXValueGetTypeID() else { return nil }
  var frame = CGRect.zero
  guard AXValueGetValue(position as! AXValue, .cgPoint, &frame.origin),
        AXValueGetValue(size as! AXValue, .cgSize, &frame.size) else { return nil }
  return frame
}

func attribute(_ name: String, of element: AXUIElement) -> AnyObject? {
  var value: CFTypeRef?
  return AXUIElementCopyAttributeValue(element, name as CFString, &value) == .success ? value : nil
}

func elementAttribute(_ name: String, of element: AXUIElement) -> AXUIElement? {
  guard let value = attribute(name, of: element), CFGetTypeID(value) == AXUIElementGetTypeID() else { return nil }
  return (value as! AXUIElement)
}
