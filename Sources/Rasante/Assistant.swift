import AppKit
import AVFoundation
import os
import RasanteCore
import RasanteMac

/// Com a escuta ligada, faz o que você vai falando. O botão na barra de menus liga e desliga; "para", Esc ou a sua mão
/// no mouse interrompem. Um toque em Option direita abre a caixa para escrever.
@MainActor final class Assistant: NSObject, NSApplicationDelegate {
  private static let log = Logger(subsystem: "local.rasante", category: "escuta")

  private let statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
  private let menu = NSMenu()
  private let settings = SettingsModel()
  private lazy var bubble = Bubble(level: settings.level)
  private lazy var settingsWindow = SettingsWindow(model: settings)
  private let guide = Guide()
  private let board = Board()
  private let input = UserInput()
  private let signIn = BrowserSignIn(route: Route())
  private let apps = InstalledApps()
  private lazy var parser = ReflexParser(installedApps: apps.names)
  /// O que estava escrito na tela quando você começou a falar.
  private let labels = OSAllocatedUnfairLock(initialState: [String]())
  private let moment = OSAllocatedUnfairLock(initialState: Moment.idle)
  private lazy var listener = Listener(neededPause: { [parser, labels, moment] in
    parser.neededPause(after: $0, labels: labels.withLock(\.self), pace: Preferences.pace, moment: moment.withLock(\.self))
  })
  private lazy var hands = MacHands(apps: apps, willTouch: { [weak self] in await self?.watchMouse() }, willPoint: { [bubble, guide] point in
    await bubble.avoid(point)
    if Preferences.showsCursor { await guide.point(at: point) }
  }, canvas: board, sight: Sight(isOn: { Preferences.seesScreen }, turnOn: { Preferences.openEyes() }))
  private lazy var conversation = Conversation(parser: parser, hands: hands, brain: signIn.brain, display: bubble)

  /// A escuta que está de pé. nil com o botão desligado.
  private var hearing: Task<Void, Never>? {
    didSet {
      conversation.isListening = hearing != nil
      settings.isOn = hearing != nil
    }
  }
  private var microphone: Microphone.State? { didSet { settings.microphone = microphone } }
  private var hasHeardVoice = false
  /// A legenda que não coube na tela e está no topo.
  private var barCaption: Caption? {
    didSet {
      guard barCaption != oldValue else { return }
      barSince = .now
      showState()
    }
  }
  private var barSince = ContinuousClock.now
  /// O que está sendo vigiado na tela.
  private var watched: [String] = [] {
    didSet {
      stopWatchingItem.isHidden = watched.isEmpty
      stopWatchingItem.toolTip = watched.joined(separator: "\n")
      showState()
    }
  }
  private let stopWatchingItem = NSMenuItem(title: "Parar de olhar a tela", action: #selector(stopWatching), keyEquivalent: "")
  private let heardFile: FileHandle? = {
    let arguments = CommandLine.arguments
    guard let flag = arguments.firstIndex(of: "--heard"), arguments.indices.contains(flag + 1) else { return nil }
    _ = FileManager.default.createFile(atPath: arguments[flag + 1], contents: nil)
    return FileHandle(forWritingAtPath: arguments[flag + 1])
  }()
  private var readyAt: ContinuousClock.Instant?

  func applicationDidFinishLaunching(_ notification: Notification) {
    let event = NSAppleEventManager.shared().currentAppleEvent
    let isLoginItem = event?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
    start(showsSettings: Self.showsSettings(arguments: Array(CommandLine.arguments.dropFirst()), isLoginItem: isLoginItem))
  }

  /// Quem abre o app espera ver algo. Junto com o Mac, ou durante um teste, a janela só atrapalharia.
  static func showsSettings(arguments: [String], isLoginItem: Bool) -> Bool { arguments.isEmpty && !isLoginItem }

  /// O menu do ícone no Dock.
  func applicationDockMenu(_ sender: NSApplication) -> NSMenu? {
    let menu = NSMenu()
    menu.addItem(withTitle: settings.isOn ? "Desligar a escuta" : "Ligar a escuta", action: #selector(toggleListening), keyEquivalent: "").target = self
    menu.addItem(withTitle: "Ajustes…", action: #selector(showSettings), keyEquivalent: "").target = self
    return menu
  }

  @objc private func toggleListening() { setListening(hearing == nil) }

  /// Clicar no ícone do Dock, ou abrir o app de novo, mostra os ajustes.
  func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
    showSettings()
    return false
  }

  func start(showsSettings: Bool) {
    NSApp.delegate = self
    NSApp.setActivationPolicy(.regular)
    Preferences.register()
    buildMenu()
    bubble.showsCaptions = { Preferences.showsCaptions }
    bubble.readTexts = { await ScreenText.read() }
    bubble.onFlash = { [guide] in guide.flash() }
    bubble.onPage = { [board] in board.turnPage() }
    bubble.onWatching = { [weak self] in self?.watched = $0 }
    bubble.drawn = { [board] in board.occupied }
    board.readTexts = { await ScreenText.read() }
    board.onChange = { [bubble] in bubble.drawingsChanged() }
    board.willMark = { [guide] in if Preferences.showsCursor { await guide.show($0) } }
    board.willDraw = { [guide] in if Preferences.showsCursor { await guide.reach($0) } }
    board.onDraw = { [guide] in if Preferences.showsCursor { guide.trace($0, during: $1) } }
    bubble.onBar = { [weak self] in self?.barCaption = $0 }
    settings.onSwitch = { [weak self] in self?.setListening($0) }
    settings.onEditKey = { [weak self] in self?.editKey() }
    settings.signIn = { [weak self] in await self?.signInWithBrowser() }
    settings.readAccount = { [signIn] in await signIn.credential() }
    settings.refresh()
    Task { await followVoice() }
    listener.onVoice = { [weak self] in self?.voiceBegan() }
    listener.onPreview = { [conversation] in conversation.preview($0) }
    listener.onPause = { [conversation] in conversation.mayHaveEnded($0) }
    listener.onUtterance = { [weak self, conversation, unowned listener] in
      self?.note("ouviu", $0)
      conversation.ended($0, after: listener.silence)
    }
    conversation.onMeasure = { MeasureLog.use.add($0) }
    conversation.onMoment = { [moment] now in moment.withLock { $0 = now } }
    listener.onNoise = { [weak self] in self?.discard($0) }
    listener.onLostStart = { [weak self] in self?.askToRepeat() }
    conversation.needsName = { Preferences.needsName }
    settings.parser = parser
    conversation.corrections = { [commands = settings.commands] in commands.corrections }
    conversation.routines = { [commands = settings.commands] in commands.routines }
    conversation.onLocalStep = { [commands = settings.commands] in commands.remember($0) }
    conversation.labels = { [labels] in labels.withLock(\.self) }
    conversation.onRest = { [weak self] in self?.rest() }
    input.onTap = { [weak self] in self?.askInWriting() }
    input.onInterrupt = { [weak self] in self?.interrupt() }
    input.onClick = { [board] in board.clicked(at: $0) }
    input.onTyping = { [bubble] in bubble.stepAside() }
    Task { await startInputOnceTrusted() }
    if Preferences.listens { startListening() }
    if showsSettings || Access.current != .allApps { showSettings() }
  }

  private func watchMouse() { input.isWatchingMouse = true }

  /// O que foi feito pode ter mudado a tela, e a frase talvez ainda esteja no meio.
  private func rest() {
    input.isWatchingMouse = false
    readLabels()
  }

  private func readLabels() {
    Task { [hands, labels] in
      let written = await hands.getReady()
      labels.withLock { $0 = written }
    }
  }

  /// O macOS só entrega o teclado depois da permissão, então o atalho começa quando ela chega.
  private func startInputOnceTrusted() async {
    if Access.current == .none { Access.request() }
    while Access.current == .none { try? await Task.sleep(for: .seconds(1)) }
    input.start()
    settings.refresh()
    showState()
  }

  // MARK: - Escuta

  @objc private func pressStatusItem() {
    if NSApp.currentEvent?.type == .rightMouseUp {
      statusItem.menu = menu
      statusItem.button?.performClick(nil)
      statusItem.menu = nil
    } else {
      setListening(hearing == nil)
    }
  }

  private func setListening(_ isOn: Bool) {
    guard isOn != (hearing != nil) else { return }
    Preferences.listens = isOn
    if isOn { return startListening() }
    stopListening()
    interrupt()
    bubble.show("Escuta desligada.", hidingAfter: .seconds(1))
  }

  @objc private func showSettings() { settingsWindow.present() }

  private func startListening() {
    hasHeardVoice = false
    hearing = Task {
      do {
        guard await AVCaptureDevice.requestAccess(for: .audio) else { throw SpeechError.microphoneNotAllowed }
        let format = try await Recording.prepare()
        try Task.checkCancellation()
        listener.start()
        await Microphone().listen(in: format, onState: { state in
          Task { @MainActor in self.microphoneChanged(to: state) }
        }, onAudio: { [level = settings.level, listen = listener.audioInput] sound in
          level.hear(sound.decibels)
          listen(sound)
        })
      } catch {
        guard !Task.isCancelled else { return }
        stopListening()
        bubble.show(error.localizedDescription, hidingAfter: .seconds(8))
      }
    }
    showState()
  }

  private func stopListening() {
    hearing?.cancel()
    hearing = nil
    microphone = nil
    settings.level.set(0)
    listener.stop()
    showState()
  }

  private func microphoneChanged(to state: Microphone.State) {
    guard hearing != nil else { return }
    microphone = state
    showState()
    // O som parou de chegar. A frase cortada no meio não pode ser feita minutos depois, quando ele voltar.
    if state != .hearing {
      listener.start()
      conversation.forget()
    }
    switch state {
    case .opening: bubble.show("Abrindo o microfone…", hidingAfter: .seconds(5))
    case .hearing:
      bubble.show("Pode falar.", hidingAfter: .seconds(2))
      Task { await hintIfMuted() }
    case .missing: bubble.show("Sem microfone. Ligue o fone e eu começo a ouvir.", hidingAfter: .seconds(6))
    case .silent: bubble.show("O microfone abriu, mas não manda som. Desligue e ligue o fone.", hidingAfter: .seconds(8))
    }
  }

  /// Um microfone no mudo manda som, só que sem voz: sem este aviso, pareceria defeito.
  private func hintIfMuted() async {
    try? await Task.sleep(for: .seconds(10))
    guard microphone == .hearing, !hasHeardVoice else { return }
    bubble.show("Ainda não ouvi a sua voz. Veja se o microfone está no mudo.", hidingAfter: .seconds(6))
  }

  private func voiceBegan() {
    hasHeardVoice = true
    conversation.voiceBegan()
    getReady()
  }

  /// Só durante a prova, que passa o arquivo: no dia a dia, o que você diz não é gravado em lugar nenhum.
  private func note(_ what: String, _ heard: Heard) {
    guard let heardFile else { return }
    let line = "\(Date.now.formatted(date: .omitted, time: .standard)) \(what): \(heard.readings.map(\.text).joined(separator: " | "))\n"
    try? heardFile.write(contentsOf: Data(line.utf8))
  }

  private func discard(_ noise: Heard) {
    note("descartou", noise)
    conversation.forget()
    if noise.isCalled { return conversation.called() }
    Self.log.notice("descartado, certeza \(noise.sentence.confidence, format: .fixed(precision: 2)) e \(noise.dictation.confidence, format: .fixed(precision: 2))")
  }

  private func askToRepeat() {
    conversation.forget()
    bubble.show("Perdi o começo da frase. Pode repetir.", hidingAfter: .seconds(4))
    Self.log.notice("frase sem o começo")
  }

  /// Esc ou a sua mão no mouse: larga tudo, até a frase que ainda está sendo dita.
  private func interrupt() {
    listener.forget()
    board.clearMarks()
    conversation.interrupt()
  }

  /// Adianta a leitura da janela, a conexão e o login enquanto a pessoa ainda fala ou escreve.
  private func getReady() {
    bubble.lookAround()
    readLabels()
    if let readyAt, .now - readyAt < .seconds(30) { return }
    readyAt = .now
    Task { await ClaudeBrain.warmUp() }
    Task { [signIn] in _ = await signIn.credential() }
  }

  @objc private func askInWriting() {
    guard !bubble.isTyping else { return }
    if bubble.isAsking {
      Task { await bubble.writeAnswer() }
      return
    }
    getReady()
    Task {
      if let request = await bubble.readRequest("O que você quer fazer?"), !request.isEmpty { conversation.wrote(request) }
    }
  }

  // MARK: - Barra de menus

  /// "Ouvindo", ou o que falta para ouvir. Desligado, só o microfone riscado.
  private func showState() {
    let isOn = settings.isOn
    showBadge(isOn || barCaption != nil ? badge(bars: 0) : Badge.off)
    let eye = watched.isEmpty ? "" : " De olho: \(watched.joined(separator: "; "))."
    statusItem.button?.toolTip = "\(settings.headline).\(eye) Clique para \(isOn ? "desligar" : "ligar") a escuta."
    statusItem.button?.setAccessibilityLabel("Rasante: \(settings.headline).\(eye)")
  }

  private func showBadge(_ image: NSImage) { statusItem.button?.image = watched.isEmpty ? image : Badge.watching(image) }

  @objc private func stopWatching() { conversation.stopWatching() }

  private func badge(bars: Int) -> NSImage {
    if let barCaption { return Badge.caption(barCaption, bars: bars, after: .now - barSince) }
    return Badge.image(settings.headline, bars: settings.isHearing ? bars : nil)
  }

  /// Só redesenha quando a altura das barrinhas muda.
  private func followVoice() async {
    var shown = 0, part = 0
    while !Task.isCancelled {
      try? await Task.sleep(for: .milliseconds(40))
      let bars = settings.isHearing ? Int((settings.level.current * Double(Badge.mostBars)).rounded()) : 0
      let nowPart = barCaption == nil ? 0 : Int((.now - barSince) / Badge.partTime)
      guard bars != shown || nowPart != part, !Task.isCancelled else { continue }
      (shown, part) = (bars, nowPart)
      if settings.isHearing || barCaption != nil { showBadge(badge(bars: bars)) }
    }
  }

  private func buildMenu() {
    statusItem.button?.target = self
    statusItem.button?.action = #selector(pressStatusItem)
    statusItem.button?.sendAction(on: [.leftMouseUp, .rightMouseUp])
    showState()
    menu.addItem(withTitle: "Escrever um pedido…", action: #selector(askInWriting), keyEquivalent: "").target = self
    menu.addItem(withTitle: "Ajustes…", action: #selector(showSettings), keyEquivalent: ",").target = self
    stopWatchingItem.target = self
    stopWatchingItem.isHidden = true
    menu.addItem(stopWatchingItem)
    menu.addItem(.separator())
    menu.addItem(withTitle: "Sair", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")

    NSApp.mainMenu = MainMenu.make(settings: #selector(showSettings), target: self)
  }

  private func signInWithBrowser() async {
    do {
      let isIn = try await LoginProgram.signIn()
      bubble.show(isIn ? "Pronto, você entrou." : "O login não terminou. Pode tentar de novo.", hidingAfter: .seconds(4))
    } catch {
      bubble.show("Não consegui abrir o login. Confira a internet e tente de novo.", hidingAfter: .seconds(6))
    }
  }

  private func editKey() {
    let field = NSSecureTextField(frame: NSRect(x: 0, y: 0, width: 320, height: 24))
    let alert = NSAlert()
    alert.messageText = "Chave da API da Anthropic"
    alert.informativeText = "Só é preciso se você não usa o login do navegador. Fica guardada nas Chaves do macOS."
    alert.accessoryView = field
    alert.addButton(withTitle: "Salvar")
    alert.addButton(withTitle: "Cancelar")
    NSApp.activate()
    alert.window.initialFirstResponder = field
    guard alert.runModal() == .alertFirstButtonReturn else { return }
    let key = field.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
    guard !key.isEmpty else { return }
    let isSaved = KeyVault.save(key)
    settings.refreshAccount()
    bubble.show(isSaved ? "Chave salva." : "Não consegui salvar a chave.", hidingAfter: .seconds(3))
  }
}
