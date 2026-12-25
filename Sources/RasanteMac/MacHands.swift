import AppKit
import ApplicationServices
import os
import RasanteCore

public enum HandsError: LocalizedError {
  case noPermission, appNotAllowed(String), noWindow, unknownApp(String), unknownKey(String), covered, nothingDrawn, appDidNotOpen(String), frontChanged

  public var errorDescription: String? {
    switch self {
    case .noPermission: tr("Falta a permissão de Acessibilidade em Ajustes do Sistema › Privacidade e Segurança.", "Accessibility permission is missing in System Settings › Privacy & Security.")
    case .appNotAllowed(let name): tr("O macOS ainda não me deixa mexer no \(name). Libere em Ajustes do Sistema › Privacidade e Segurança › Acessibilidade.", "macOS doesn't let me control \(name) yet. Allow it in System Settings › Privacy & Security › Accessibility.")
    case .noWindow: tr("Não há janela em uso.", "There's no window in use.")
    case .unknownApp(let name): tr("Não achei o app \(name).", "I couldn't find the app \(name).")
    case .unknownKey(let key): tr("Não conheço a tecla \(key).", "I don't know the key \(key).")
    case .nothingDrawn: tr("Não há nada desenhado na tela.", "Nothing is drawn on the screen.")
    case .covered: tr("O elemento está coberto por outra janela.", "That item is covered by another window.")
    case .appDidNotOpen(let name): tr("O app \(name) não abriu a tempo.", "\(name) didn't open in time.")
    case .frontChanged: tr("A janela da frente mudou, e eu parei de clicar.", "The front window changed, so I stopped clicking.")
    }
  }
}

public actor MacHands: Hands {
  private let apps: InstalledApps
  private static let log = Logger(subsystem: "local.rasante", category: "mãos")
  private let willTouch: @Sendable () async -> Void
  private let willPoint: @Sendable (CGPoint) async -> Void
  private let canvas: (any Canvas)?
  private let sight: Sight
  /// Quanto o Chrome pode levar para montar a página.
  private static let pageLimit = Duration.seconds(1.5)
  private static let windowLimit = Duration.seconds(3)
  private static let hitAttempts = 4
  private static let mostParents = 12
  /// Um desenho dentro de um botão fica a poucos passos dele.
  private static let nearParents = 4
  private var handles: [Int: AXUIElement] = [:]
  private var panes: (window: CGRect?, all: [ScrollPane]) = (nil, [])
  private var pageRefs: Set<Int> = []
  private var nextRef = 1
  /// O último clicado pela Acessibilidade.
  private var lastPressed: AXUIElement?
  /// Os apps que já sabem que vão ser lidos.
  private var awakenedApps: Set<pid_t> = []
  /// O app que acabou de ser aberto e ainda pode estar sem janela.
  private var opened: (app: pid_t, at: ContinuousClock.Instant)?
  /// Um pedido de permissão por app: com a escuta aberta, repetir seria um aviso a cada frase.
  private var requestedApps: Set<String> = []

  /// willTouch avisa que as mãos vão mexer na janela, no teclado ou no mouse. willPoint mostra na tela onde vai ser, e as mãos
  /// esperam ele terminar. canvas é quem desenha por cima da tela. As medidas contam de cima para baixo,
  /// a partir da tela principal.
  public init(apps: InstalledApps, willTouch: @escaping @Sendable () async -> Void = {},
              willPoint: @escaping @Sendable (CGPoint) async -> Void = { _ in },
              canvas: (any Canvas)? = nil,
              sight: Sight = Sight()) {
    self.apps = apps
    self.sight = sight
    self.canvas = canvas
    self.willPoint = willPoint
    self.willTouch = willTouch
    // Vale para tudo que este processo perguntar: um app travado não pode segurar o pedido.
    AXUIElementSetMessagingTimeout(AXUIElementCreateSystemWide(), 0.5)
  }

  public func frontmostAppID() async -> String {
    await AppInUse.bringForward()
    return NSWorkspace.shared.frontmostApplication?.bundleIdentifier ?? ""
  }

  public func windowTitle() -> String {
    NSWorkspace.shared.frontmostApplication.flatMap(focusedWindow).flatMap { attribute(kAXTitleAttribute, of: $0) as? String } ?? ""
  }

  /// Avisa o app da frente que ele vai ser lido e diz o nome do que dá para clicar nele. Chamado quando você começa a falar,
  /// para a página já estar pronta no fim. Os números da última leitura continuam valendo.
  @discardableResult public func getReady() -> [String] {
    guard let app = AppInUse.current, let appID = app.bundleIdentifier, !SafetyPolicy().blocks(app: appID) else { return [] }
    awaken(app)
    guard let window = focusedWindow(of: app) else { return [] }
    var reader = WindowReader(firstRef: nextRef)
    reader.read(window)
    return reader.elements.filter { $0.isEnabled && $0.role != "text" }.map(\.label)
  }

  public func snapshot() async throws -> Snapshot {
    await AppInUse.bringForward()
    guard let app = NSWorkspace.shared.frontmostApplication else { throw HandsError.noWindow }
    try requireAccess(to: app)
    let appID = app.bundleIdentifier ?? "", appName = app.localizedName ?? ""
    // O conteúdo de um app bloqueado nem chega a ser lido.
    if SafetyPolicy().blocks(app: appID) { return Snapshot(appID: appID, appName: appName) }
    awaken(app)
    var window = focusedWindow(of: app)
    // Um app recém-aberto vem para a frente antes de ter janela.
    while window == nil, let opened, opened.app == app.processIdentifier, .now - opened.at < Self.windowLimit {
      try await Task.sleep(for: .milliseconds(30))
      window = focusedWindow(of: app)
    }
    guard let window else { return Snapshot(appID: appID, appName: appName) }
    let reader = try await read(window, of: app)
    handles = reader.handles
    pageRefs = reader.pageRefs
    panes = (frame(of: window), reader.panes)
    nextRef += reader.elements.count
    let title = attribute(kAXTitleAttribute, of: window) as? String ?? ""
    return Snapshot(appID: appID, appName: appName, windowTitle: title, elements: reader.elements, isCut: reader.isCut, goesOn: reader.goesOn)
  }

  public func peek() -> Snapshot? {
    guard let app = NSWorkspace.shared.frontmostApplication, (try? requireAccess(to: app)) != nil else { return nil }
    let appID = app.bundleIdentifier ?? "", appName = app.localizedName ?? ""
    guard !SafetyPolicy().blocks(app: appID), let window = focusedWindow(of: app) else { return nil }
    var reader = WindowReader(firstRef: nextRef)
    reader.read(window)
    return Snapshot(appID: appID, appName: appName, windowTitle: attribute(kAXTitleAttribute, of: window) as? String ?? "", elements: reader.elements, isCut: reader.isCut, goesOn: reader.goesOn)
  }

  public func canSee() -> Bool { sight.isOn() }
  public func allowSight() async { await sight.turnOn() }

  public func look() async throws -> [ScreenPhoto] { try await ScreenEyes.look(startingAt: frontWindowFrame()) }
  public func look(at area: CGRect) async throws -> ScreenPhoto { try await ScreenEyes.look(at: area) }
  public func look(around mouse: CGPoint) async throws -> ScreenPhoto { try await ScreenEyes.look(around: mouse) }

  public func inspect(_ spot: Spot) async throws -> (Spot, ScreenPhoto?) {
    guard sight.isOn() else { throw SightRefused.notAllowed }
    let center = CGPoint(x: spot.area.midX, y: spot.area.midY)
    try refuseBlockedApp(at: center)
    let region = try await look(at: CGRect(origin: center, size: .zero).insetBy(dx: -82, dy: -82))
    guard region.frame.contains(center) else { throw HandsError.covered }
    guard let shape = ColorTarget(spot.name) else { return (spot, region) }
    guard let area = shape.locate(in: region, near: center) else { throw ElementGone() }
    return (Spot(name: spot.name, area: area, click: spot.click), region)
  }

  public func painted(_ refs: [Int]) async throws -> [PaintedItem] {
    guard let pixels = try await outline() else { return [] }
    return pixels.painted(refs.compactMap { ref in handles[ref].flatMap(frame).map { (ref, $0) } })
  }

  public func shapes(_ name: ShapeName) async throws -> [CGRect] { try await outline().map(ColorTarget(name).areas) ?? [] }

  private func outline() async throws -> PhotoPixels? {
    guard sight.isOn(), let window = frontWindowFrame() else { return nil }
    return PhotoPixels(try await ScreenEyes.outline(of: window))
  }

  public func chase(_ chase: Chase, signal: @escaping @Sendable () -> ChaseSignal, mayClick: @escaping @Sendable (String) -> Bool) async throws -> Int? {
    guard let pursuit = Pursuit(chase), sight.isOn(), let window = frontWindowFrame() else { return nil }
    let app = await frontmostAppID(), feed = try await ScreenEyes.follow(window)
    await willTouch()
    do {
      let count = try await pursuit.run(feed, signal: signal) { [self] in try await strike(at: $0, in: app, mayClick: mayClick) }
      await feed.stop()
      return count
    } catch {
      await feed.stop()
      throw error
    }
  }

  private func strike(at point: CGPoint, in app: String, mayClick: @Sendable (String) -> Bool) async throws {
    guard await frontmostAppID() == app else { throw HandsError.frontChanged }
    guard let element = element(at: point), !isBlocked(element) else { throw SecureFieldRefused() }
    let label = controlName(of: element)
    guard mayClick(label) else { throw ChaseStopped(name: label) }
    InputEvents.click(at: point)
    Trace.current?.acted()
  }

  public func drawings() async -> [Sketch] { await canvas?.drawings() ?? [] }

  public func pointer() -> Pointer? {
    guard let place = CGEvent(source: nil)?.location else { return nil }
    guard let element = element(at: place), !isBlocked(element) else { return nil }
    // Do texto para o botão que o contém, até achar um dos lidos.
    var next: AXUIElement? = element
    for _ in 0..<Self.nearParents {
      guard let current = next else { break }
      if let ref = handles.first(where: { CFEqual($0.value, current) })?.key { return Pointer(place, ref: ref) }
      next = elementAttribute(kAXParentAttribute, of: current)
    }
    return Pointer(place)
  }

  private func isBlocked(_ element: AXUIElement) -> Bool {
    NSRunningApplication(processIdentifier: owner(of: element))?.bundleIdentifier.map(SafetyPolicy().blocks) ?? false
  }

  /// O que está embaixo de um lugar da foto, para o desenho ir junto com ele.
  private func anchor(at area: CGRect) -> Anchor? { element(at: area.center).flatMap { isBlocked($0) ? nil : Anchor($0) } }

  public func name(at point: CGPoint) async -> String {
    guard var element = element(at: point) else { return "" }
    // A primeira resposta do Chrome sobre um ponto é um palpite.
    if NSRunningApplication(processIdentifier: owner(of: element))?.isChromium ?? false {
      try? await Task.sleep(for: .milliseconds(40))
      element = self.element(at: point) ?? element
    }
    return controlName(of: element)
  }

  private func controlName(of element: AXUIElement) -> String {
    var next: AXUIElement? = element
    for _ in 0..<Self.nearParents {
      guard let current = next else { break }
      if let name = WindowReader.controlName(of: current) { return name }
      next = elementAttribute(kAXParentAttribute, of: current)
    }
    return ""
  }

  private func element(at point: CGPoint) -> AXUIElement? {
    var hit: AXUIElement?
    AXUIElementCopyElementAtPosition(AXUIElementCreateSystemWide(), Float(point.x), Float(point.y), &hit)
    if let found = hit, owner(of: found) != ProcessInfo.processInfo.processIdentifier { return found }
    for app in ScreenPanes.owners(at: point) {
      hit = nil
      AXUIElementCopyElementAtPosition(AXUIElementCreateApplication(app), Float(point.x), Float(point.y), &hit)
      if let hit { return hit }
    }
    return nil
  }

  /// A foto mostra todas as janelas, e a de um app de senhas pode ter aparecido depois dela.
  private func refuseBlockedApp(at point: CGPoint) throws {
    if let element = element(at: point), isBlocked(element) { throw SecureFieldRefused() }
  }

  public func perform(_ action: HandAction) async throws {
    // Abrir um app não depende de permissão nenhuma.
    if case .openApp(let name) = action { return try await open(name) }
    if case .clear = action {
      guard await canvas?.clear() ?? false else { throw HandsError.nothingDrawn }
      return
    }
    if case .unflag = action { return await canvas?.unmark() ?? () }
    try requireAccess(to: NSWorkspace.shared.frontmostApplication)
    // Mostrar e desenhar não mexem em nada: a sua mão pode estar no mouse.
    switch action {
    case .point(let ref, let mark): return try await outline(ref, as: mark)
    case .flag(let ref): return try await outline(ref, as: Mark())
    case .mark(let area, let mark): await canvas?.mark(area, as: mark, on: anchor(at: area)); return
    case .draw(let sketch): await canvas?.draw(sketch, on: anchor(at: sketch.area)); return
    default: break
    }
    await willTouch()
    try Task.checkCancellation()
    let aim = try aim(of: action), planned = try destinations(of: action), area = watchedArea(for: action), start = ContinuousClock.now
    async let flight: Void = fly(to: aim)
    async let photo = glance(at: area)
    let evidence = try evidence(for: action)
    let before = await photo
    await flight
    try Task.checkCancellation()
    guard zip(planned, try destinations(of: action)).allSatisfy({ CFEqual($0, $1) }) else { throw HandsError.covered }
    let aimed = ContinuousClock.now
    try await act(action)
    let acted = ContinuousClock.now, trace = Trace.current
    trace?.acted()
    trace?.spent(.aim, aimed - start)
    trace?.spent(.act, acted - aimed)
    guard evidence != nil || before != nil else { return }
    defer {
      trace?.spent(.confirm, .now - acted)
      Self.log.notice("mira \((aimed - start) / .milliseconds(1), format: .fixed(precision: 0), privacy: .public) ms, passo \((acted - aimed) / .milliseconds(1), format: .fixed(precision: 0), privacy: .public) ms, conferência \((ContinuousClock.now - acted) / .milliseconds(1), format: .fixed(precision: 0), privacy: .public) ms")
    }
    do {
      try await Effect.confirm { evidence?() } hasChanged: {
        guard let before, let now = await self.glance(at: before.frame), now.frame == before.frame else { return nil }
        return now.hasChangedWidely(since: before)
      } finally: { self.unexpected(after: action) }
    } catch let error as UnconfirmedEffect {
      Self.log.notice("nada mudou à vista, com foto: \(before != nil, privacy: .public)")
      throw error
    }
  }

  private func unexpected(after action: HandAction) -> String? {
    guard case .fill(let ref, let text) = action, let field = handles[ref] else { return nil }
    return Effect.other(text, now: Self.readableValue(field))
  }

  /// Quem vê o cursor indo ao lugar errado aperta Esc nesta hora: depois dele, nada mais acontece.
  private nonisolated func fly(to aim: CGPoint?) async {
    if let aim { await willPoint(aim) }
  }

  private func aim(of action: HandAction) throws -> CGPoint? {
    switch action {
    case .press(let ref, let click):
      guard let element = handles[ref] else { throw ElementGone() }
      let center = frame(of: element).flatMap { $0.isEmpty ? nil : $0.center }
      if center == nil, click != .single { throw ElementGone() }
      // A primeira resposta do Chrome sobre um ponto é um palpite; a certa chega enquanto o cursor voa até lá.
      if pageRefs.contains(ref), let center { _ = topElement(at: center, over: element) }
      return center
    case .fill(let ref, _):
      guard let element = handles[ref] else { throw ElementGone() }
      return frame(of: element).flatMap { $0.isEmpty ? nil : $0.center }
    case .clickAt(let point, _), .drag(let point, _): return point
    case .scroll(let direction):
      let window = frontWindowFrame()
      return spot(for: direction, in: window).place ?? window?.center
    default: return nil
    }
  }

  private func spot(for direction: ScrollDirection, in window: CGRect?) -> ScrollSpot {
    ScrollSpot(direction, in: window, panes: window == panes.window ? panes.all : [], pointer: CGEvent(source: nil)?.location)
  }

  private func destinations(of action: HandAction) throws -> [AXUIElement] {
    switch action {
    case .clickAt(let point, _): [try destination(at: point)]
    case .drag(let start, let end): [try destination(at: start), try destination(at: end)]
    default: []
    }
  }

  private func outline(_ ref: Int, as mark: Mark) async throws {
    guard let element = handles[ref], let area = frame(of: element), !area.isEmpty else { throw ElementGone() }
    await canvas?.mark(area, as: mark, on: Anchor(element))
  }

  private func act(_ action: HandAction) async throws {
    switch action {
    case .openApp, .point, .mark, .draw, .clear, .flag, .unflag: break
    case .press(let ref, .single): try await press(ref)
    case .press(let ref, let click):
      guard let area = handles[ref].flatMap(frame), !area.isEmpty else { throw ElementGone() }
      InputEvents.click(at: area.center, click)
    case .clickAt(let point, let click):
      InputEvents.click(at: point, click)
      Self.log.notice("clique pela foto")
    case .drag(let start, let end): try await InputEvents.drag(from: start, to: end)
    case .fill(let ref, let text): try await fill(ref, with: text)
    case .type(let text):
      try refuseSecureField()
      InputEvents.type(text)
    case .key(let key):
      guard let combo = KeyCombo(key) else { throw HandsError.unknownKey(key) }
      InputEvents.press(combo)
    case .scroll(let direction): InputEvents.scroll(direction, at: spot(for: direction, in: frontWindowFrame()))
    }
  }

  private nonisolated func glance(at area: CGRect?) async -> ScreenPhoto? {
    guard let area, !area.isEmpty, sight.isOn() else { return nil }
    return try? await ScreenEyes.glance(at: area)
  }

  /// Onde o passo deve aparecer. No campo, o contorno fica de fora: ele muda só por receber o foco.
  private func watchedArea(for action: HandAction) -> CGRect? {
    switch action {
    case .fill(let ref, _): handles[ref].flatMap(frame)?.insetBy(dx: 3, dy: 3)
    case .type: elementAttribute(kAXFocusedUIElementAttribute, of: AXUIElementCreateSystemWide()).flatMap(frame)?.insetBy(dx: 3, dy: 3)
    case .key(let key) where KeyCombo(key)?.pastes ?? false: elementAttribute(kAXFocusedUIElementAttribute, of: AXUIElementCreateSystemWide()).flatMap(frame)?.insetBy(dx: 3, dy: 3)
    case .press: frontWindowFrame()
    default: nil
    }
  }

  /// nil quando o app não tem como contar.
  private func evidence(for action: HandAction) throws -> (() -> Bool?)? {
    switch action {
    case .fill(let ref, let text):
      guard let field = handles[ref] else { throw ElementGone() }
      let old = Self.readableValue(field)
      return { Effect.isFilled(with: text, from: old, now: Self.readableValue(field)) }
    case .type(let text):
      try refuseSecureField()
      guard let field = elementAttribute(kAXFocusedUIElementAttribute, of: AXUIElementCreateSystemWide()),
            let old = Self.readableValue(field) else { return nil }
      let range = Self.selection(field)
      return {
        let now = Self.readableValue(field)
        return Self.acceptsText(text, replacing: range, in: old, now: now) ? true : now == old ? false : nil
      }
    case .key(let key) where KeyCombo(key)?.pastes ?? false:
      guard let field = elementAttribute(kAXFocusedUIElementAttribute, of: AXUIElementCreateSystemWide()),
            let old = Self.readableValue(field) else { return nil }
      return { Self.readableValue(field).map { $0 != old } }
    case .press(let ref, _):
      guard let target = handles[ref] else { throw ElementGone() }
      let old = Self.readableValue(target)
      let role = attribute(kAXRoleAttribute, of: target) as? String
      let app = NSWorkspace.shared.frontmostApplication, window = app.flatMap(focusedWindow)
      let title = window.flatMap { attribute(kAXTitleAttribute, of: $0) as? String }
      let initial = visibleState()
      return {
        if let new = Self.readableValue(target), new != old { return true }
        if let app, let window, let now = self.focusedWindow(of: app),
           !CFEqual(now, window) || attribute(kAXTitleAttribute, of: now) as? String != title { return true }
        if [kAXTextFieldRole, kAXTextAreaRole, kAXComboBoxRole].contains(role),
           attribute(kAXFocusedAttribute, of: target) as? Bool == true { return true }
        // Uma página grande não é lida a tempo.
        guard let initial, let current = self.visibleState() else { return nil }
        return current != initial
      }
    default: return nil
    }
  }

  private func destination(at point: CGPoint) throws -> AXUIElement {
    guard let hit = element(at: point), !isBlocked(hit),
          let app = NSRunningApplication(processIdentifier: owner(of: hit)),
          app.processIdentifier != ProcessInfo.processInfo.processIdentifier else { throw HandsError.covered }
    try requireAccess(to: app)
    return hit
  }

  private func visibleState() -> Snapshot? {
    guard let app = NSWorkspace.shared.frontmostApplication, let id = app.bundleIdentifier,
          !SafetyPolicy().blocks(app: id), let window = focusedWindow(of: app) else { return nil }
    var reader = WindowReader(firstRef: 0, limit: .milliseconds(100))
    reader.read(window)
    guard !reader.isCut else { return nil }
    return Snapshot(appID: id, appName: "", windowTitle: attribute(kAXTitleAttribute, of: window) as? String ?? "", elements: reader.elements)
  }

  private static func readableValue(_ field: AXUIElement) -> String? {
    guard attribute(kAXSubroleAttribute, of: field) as? String != kAXSecureTextFieldSubrole else { return nil }
    return attribute(kAXValueAttribute, of: field) as? String
  }

  private static func selection(_ field: AXUIElement) -> NSRange? {
    guard let value = attribute(kAXSelectedTextRangeAttribute, of: field), CFGetTypeID(value) == AXValueGetTypeID() else { return nil }
    var selected = CFRange()
    guard AXValueGetValue(value as! AXValue, .cfRange, &selected) else { return nil }
    return NSRange(location: selected.location, length: selected.length)
  }

  nonisolated static func acceptsText(_ text: String, replacing selection: NSRange?, in old: String, now: String?) -> Bool {
    guard let now, !text.isEmpty else { return false }
    if let selection, let range = Range(selection, in: old) {
      return old.replacingCharacters(in: range, with: text) == now
    }
    return now != old && now.contains(text) && now.components(separatedBy: text).count > old.components(separatedBy: text).count
  }

  /// O que falta pode mudar a qualquer momento, por isso a pergunta é feita a cada vez.
  private func requireAccess(to app: NSRunningApplication?) throws {
    guard let app, let appID = app.bundleIdentifier else {
      if Access.current == .none { throw HandsError.noPermission }
      return
    }
    if Access.covers(appID) { return }
    if Access.current == .none { throw HandsError.noPermission }
    if requestedApps.insert(appID).inserted { Access.request(for: appID) }
    throw HandsError.appNotAllowed(app.localizedName ?? appID)
  }

  /// Chrome, Edge e os apps em Electron só montam a página para leitura quando sabem que alguém vai ler. Os em Electron têm
  /// um atributo para isso. Os navegadores percebem quando alguém pergunta o papel do app e depois o de cada parte da janela.
  private func awaken(_ app: NSRunningApplication) {
    let pid = app.processIdentifier, element = AXUIElementCreateApplication(pid)
    guard !awakenedApps.contains(pid), attribute(kAXRoleAttribute, of: element) != nil else { return }
    awakenedApps.insert(pid)
    guard app.isChromium else { return }
    AXUIElementSetAttributeValue(element, "AXManualAccessibility" as CFString, kCFBooleanTrue)
  }

  /// Numa aba nova, ou que ficou minutos escondida, o Chrome mostra a janela antes da página.
  private func read(_ window: AXUIElement, of app: NSRunningApplication) async throws -> WindowReader {
    let start = ContinuousClock.now
    while true {
      var reader = WindowReader(firstRef: nextRef)
      reader.read(window)
      guard !reader.hasPage, app.isChromium, !isDialog(window), .now - start < Self.pageLimit else { return reader }
      try await Task.sleep(for: .milliseconds(30))
    }
  }

  private func isDialog(_ window: AXUIElement) -> Bool {
    [kAXDialogSubrole, kAXSystemDialogSubrole].contains(attribute(kAXSubroleAttribute, of: window) as? String)
  }

  private func open(_ name: String) async throws {
    // A lista é de quando o Rasante abriu. Um app instalado depois só aparece numa nova.
    guard let url = apps.url(named: name) ?? InstalledApps().url(named: name) else { throw HandsError.unknownApp(name) }
    let app = try await NSWorkspace.shared.openApplication(at: url, configuration: .init())
    try await waitUntil(.seconds(4), orThrow: HandsError.appDidNotOpen(name)) {
      NSWorkspace.shared.frontmostApplication?.processIdentifier == app.processIdentifier
    }
    opened = (app.processIdentifier, .now)
    getReady()
  }

  private func frontWindowFrame() -> CGRect? {
    NSWorkspace.shared.frontmostApplication.flatMap(focusedWindow).flatMap(frame)
  }

  public func placeWindow(_ placement: WindowPlacement) async throws {
    guard let app = NSWorkspace.shared.frontmostApplication, !SafetyPolicy().blocks(app: app.bundleIdentifier ?? ""),
          let window = focusedWindow(of: app), let old = frame(of: window) else { throw HandsError.noWindow }
    try requireAccess(to: app)
    let bounds = await MainActor.run {
      let height = NSScreen.screens.first?.frame.maxY ?? 0
      return NSScreen.screens.map { screen in
        let rect = screen.visibleFrame
        return CGRect(x: rect.minX, y: height - rect.maxY, width: rect.width, height: rect.height)
      }
    }
    guard let screen = bounds.first(where: { $0.contains(old.center) }) else { throw HandsError.noWindow }
    await willTouch()
    let width = placement == .full ? screen.width : floor(screen.width / 2)
    var position = CGPoint(x: placement == .right ? screen.maxX - width : screen.minX, y: screen.minY)
    var size = CGSize(width: width, height: screen.height)
    try Task.checkCancellation()
    guard NSWorkspace.shared.frontmostApplication == app, let current = focusedWindow(of: app), CFEqual(current, window),
          let resize = AXValueCreate(.cgSize, &size), let move = AXValueCreate(.cgPoint, &position),
          AXUIElementSetAttributeValue(window, kAXSizeAttribute as CFString, resize) == .success,
          AXUIElementSetAttributeValue(window, kAXPositionAttribute as CFString, move) == .success else { throw UnconfirmedEffect() }
    try await Task.sleep(for: .milliseconds(110))
    // Um app pode ter tamanho mínimo ou crescer em passos, como o Terminal. Basta a janela ter ido.
    guard let new = frame(of: window), new != old || new.contains(CGRect(origin: position, size: size).center) else { throw UnconfirmedEffect() }
  }

  private func focusedWindow(of app: NSRunningApplication) -> AXUIElement? {
    elementAttribute(kAXFocusedWindowAttribute, of: AXUIElementCreateApplication(app.processIdentifier))
  }

  private func press(_ ref: Int) async throws {
    guard let element = handles[ref] else { throw ElementGone() }
    let center = frame(of: element).flatMap { $0.isEmpty ? nil : $0.center }
    let isInPage = pageRefs.contains(ref)
    // Numa página, o clique pela Acessibilidade já se perdeu dizendo que deu certo. O do mouse é o mesmo que o seu.
    if isInPage, let center, try await isOnTop(element, at: center) {
      Self.log.notice("clique com o mouse")
      return InputEvents.click(at: center)
    }
    // O mesmo de novo: o clique de antes pode não ter pegado, e o do mouse é o que resta. Coberto por outra janela, segue como antes.
    let isRepeated = lastPressed.map { CFEqual($0, element) } ?? false
    lastPressed = isRepeated ? nil : element
    if isRepeated, (try? clickCenter(of: element)) != nil { return Self.log.notice("clique repetido, com o mouse") }
    let result = AXUIElementPerformAction(element, kAXPressAction as CFString)
    Self.log.notice("clique pela Acessibilidade: \(result.rawValue, privacy: .public), página: \(isInPage, privacy: .public)")
    switch result {
    // Sem resposta a tempo, o clique quase sempre valeu, como num botão que abre um aviso. Outro faria tudo duas vezes.
    case .success, .cannotComplete: break
    default: try clickCenter(of: element)
    }
  }

  private func owner(of element: AXUIElement) -> pid_t {
    var app: pid_t = 0
    AXUIElementGetPid(element, &app)
    return app
  }

  /// O que está à vista no ponto. O cursor e a legenda do próprio Rasante não contam: o mouse passa através deles.
  private func topElement(at point: CGPoint, over element: AXUIElement) -> AXUIElement? {
    var hit: AXUIElement?
    AXUIElementCopyElementAtPosition(AXUIElementCreateSystemWide(), Float(point.x), Float(point.y), &hit)
    if let found = hit, owner(of: found) == ProcessInfo.processInfo.processIdentifier {
      hit = nil
      AXUIElementCopyElementAtPosition(AXUIElementCreateApplication(owner(of: element)), Float(point.x), Float(point.y), &hit)
    }
    return hit
  }

  /// Se é nele mesmo que o mouse vai bater, e não num cabeçalho ou aviso por cima.
  private func isOnTop(_ element: AXUIElement, at point: CGPoint) async throws -> Bool {
    for attempt in 1...Self.hitAttempts {
      let hit = topElement(at: point, over: element)
      // Bater em algo que contém o elemento também serve: nada de outro galho está na frente dele.
      if let hit, isInside(hit, element) || isInside(element, hit) { return true }
      if attempt < Self.hitAttempts { try await Task.sleep(for: .milliseconds(40)) }
      else { Self.log.notice("por cima: \(hit.flatMap { attribute(kAXRoleAttribute, of: $0) as? String } ?? "nada", privacy: .public)") }
    }
    return false
  }

  private func isInside(_ element: AXUIElement, _ container: AXUIElement) -> Bool {
    var next: AXUIElement? = element
    for _ in 0..<Self.mostParents {
      guard let current = next else { return false }
      if CFEqual(current, container) { return true }
      next = elementAttribute(kAXParentAttribute, of: current)
    }
    return false
  }

  private func clickCenter(of element: AXUIElement) throws {
    guard let frame = frame(of: element), !frame.isEmpty else { throw ElementGone() }
    let center = frame.center
    guard let hit = topElement(at: center, over: element), owner(of: hit) == owner(of: element) else { throw HandsError.covered }
    InputEvents.click(at: center)
  }

  private func fill(_ ref: Int, with text: String) async throws {
    guard let element = handles[ref] else { throw ElementGone() }
    if AXUIElementSetAttributeValue(element, kAXFocusedAttribute as CFString, kCFBooleanTrue) != .success { try clickCenter(of: element) }
    try refuseSecureField()
    if AXUIElementSetAttributeValue(element, kAXValueAttribute as CFString, text as CFString) == .success,
       attribute(kAXValueAttribute, of: element) as? String == text { return }
    // Campo que não aceita o valor direto: seleciona tudo e digita por cima, só depois de o foco chegar nele.
    try await waitUntil(.milliseconds(400), orThrow: ElementGone()) {
      attribute(kAXFocusedAttribute, of: element) as? Bool == true
    }
    InputEvents.press(KeyCombo("cmd+a")!)
    text.isEmpty ? InputEvents.press(KeyCombo("delete")!) : InputEvents.type(text)
  }

  private func refuseSecureField() throws {
    guard let focused = elementAttribute(kAXFocusedUIElementAttribute, of: AXUIElementCreateSystemWide()) else { return }
    if attribute(kAXSubroleAttribute, of: focused) as? String == kAXSecureTextFieldSubrole { throw SecureFieldRefused() }
  }

  private func waitUntil(_ limit: Duration, orThrow error: any Error, _ isReached: () -> Bool) async throws {
    let deadline = ContinuousClock.now + limit
    while !isReached() {
      guard .now < deadline else { throw error }
      try await Task.sleep(for: .milliseconds(8))
    }
  }
}

private extension CGRect {
  var center: CGPoint { CGPoint(x: midX, y: midY) }
}

extension NSRunningApplication {
  /// Todo app dessa família leva o motor numa pasta "… Framework.framework".
  var isChromium: Bool {
    guard let bundleURL else { return false }
    let frameworks = (try? FileManager.default.contentsOfDirectory(atPath: bundleURL.appending(path: "Contents/Frameworks").path)) ?? []
    return frameworks.contains { $0.hasSuffix(" Framework.framework") }
  }
}
