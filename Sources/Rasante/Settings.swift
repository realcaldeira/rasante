import AppKit
import AVFoundation
import os
import RasanteCore
import RasanteMac
import ServiceManagement
import SwiftUI

/// O que você escolheu nos ajustes. Vale na hora, sem reabrir o app.
enum Preferences {
  static let showsCursorKey = "showsCursor", showsCaptionsKey = "showsCaptions", paceKey = "pace", needsNameKey = "needsName", seesScreenKey = "seesScreen"
  private static let listensKey = "listens", providerKey = "provider", knowsPlanUseKey = "knowsPlanUse", languageKey = "language"
  private static var store: UserDefaults { .standard }

  static func register() { store.register(defaults: [listensKey: true, showsCursorKey: true, showsCaptionsKey: true]) }

  static var listens: Bool {
    get { store.bool(forKey: listensKey) }
    set { store.set(newValue, forKey: listensKey) }
  }
  static var showsCursor: Bool { store.bool(forKey: showsCursorKey) }
  static var showsCaptions: Bool { store.bool(forKey: showsCaptionsKey) }
  /// Desligado de fábrica: é só ir falando.
  static var needsName: Bool { store.bool(forKey: needsNameKey) }
  /// Desligado de fábrica: só você decide se a IA pode receber fotos da tela.
  static var seesScreen: Bool { store.bool(forKey: seesScreenKey) }
  /// O "sim" dito na hora em que a visão fez falta.
  static func openEyes() {
    store.set(true, forKey: seesScreenKey)
    if !ScreenEyes.isAllowed { ScreenEyes.request() }
  }
  static var choice: ModelChoice {
    get { choice(of: store.string(forKey: providerKey).flatMap(Provider.init) ?? .claude) }
    set {
      store.set(newValue.provider.rawValue, forKey: providerKey)
      store.set(newValue.model?.id, forKey: modelKey(of: newValue.provider))
    }
  }
  static func choice(of provider: Provider) -> ModelChoice { ModelChoice(provider, model: store.string(forKey: modelKey(of: provider))) }
  private static func modelKey(of provider: Provider) -> String { "model-\(provider.rawValue)" }
  static var knowsPlanUse: Bool {
    get { store.bool(forKey: knowsPlanUseKey) }
    set { store.set(newValue, forKey: knowsPlanUseKey) }
  }
  static var language: Language {
    get { store.string(forKey: languageKey).flatMap(Language.init) ?? .portuguese }
    set { store.set(newValue.rawValue, forKey: languageKey) }
  }
  static var pace: Pace { store.string(forKey: paceKey).flatMap(Pace.init) ?? .quick }
}

/// O volume da sua voz agora, de 0 a 1. A thread de áudio escreve e a janela lê.
final class VoiceLevel: Sendable {
  private let value = OSAllocatedUnfairLock(initialState: 0.0)

  var current: Double { value.withLock(\.self) }
  func set(_ level: Double) { value.withLock { $0 = level } }

  /// Sobe na hora e desce aos poucos, como a água.
  func hear(_ decibels: Double) {
    let level = min(1, max(0, (decibels + 58) / 34))
    value.withLock { $0 = max(level, $0 * 0.93) }
  }
}

@MainActor @Observable final class SettingsModel {
  enum Account { case checking, browser, key, none }

  var isOn = false
  var microphone: Microphone.State?
  var microphoneName: String?
  var voiceDownload: Double?
  var isMicrophoneDenied = false
  var access = Access.allApps
  /// A permissão de Gravação de Tela.
  var canPhotograph = true
  private(set) var accounts: [Provider: Account] = [:]
  var account: Account {
    get { accounts[choice.provider] ?? .checking }
    set { accounts[choice.provider] = newValue }
  }
  var choice = Preferences.choice {
    didSet {
      if choice != oldValue { onChoose(choice) }
      if choice.provider != oldValue.provider { cancelSignIn() }
    }
  }
  var language = Preferences.language { didSet { if language != oldValue { onSpeak(language) } } }
  var explainsPlanUse = false
  var page = SettingsPage.essentials
  private(set) var arrivals = 0
  /// Esperando você entrar no navegador.
  private(set) var isSigningIn = false
  var opensAtLogin = false
  var loginProblem: String?

  @ObservationIgnored let level = VoiceLevel()
  @ObservationIgnored let commands = LocalCommands()
  @ObservationIgnored var parser = ReflexParser(installedApps: [])
  @ObservationIgnored var onSwitch: (Bool) -> Void = { _ in }
  @ObservationIgnored var onSpeak: (Language) -> Void = { _ in }
  @ObservationIgnored var onChoose: (ModelChoice) -> Void = { _ in }
  /// Abre o login no navegador e termina quando ele acaba, com ou sem sucesso.
  @ObservationIgnored var signIn: (Provider) async -> Void = { _ in }
  @ObservationIgnored var signOut: (Provider) async -> Void = { _ in }
  @ObservationIgnored var readAccount: (Provider) async -> Credential? = { _ in nil }
  @ObservationIgnored var checkKey: (String, Provider) async throws -> Bool = { try await $1.accepts($0) }
  @ObservationIgnored var saveKey: (String, Provider) -> Bool = { _, _ in false }
  @ObservationIgnored private var entering: Task<Void, Never>?

  var listening: Binding<Bool> { Binding { self.isOn } set: { self.onSwitch($0) } }
  /// Ligado, com som e com permissão: dá para falar.
  var isHearing: Bool { isOn && microphone == .hearing && access != .none && !isMicrophoneDenied }

  var headline: String {
    if !isOn { return tr("Desligado", "Off") }
    if access == .none || isMicrophoneDenied { return tr("Falta uma permissão", "Permission needed") }
    if voiceDownload != nil { return tr("Baixando a voz", "Downloading speech") }
    return switch microphone {
    case .hearing: tr("Ouvindo", "Listening")
    case .missing: tr("Sem microfone", "No microphone")
    case .silent: tr("Microfone sem som", "Microphone is silent")
    case .opening, nil: tr("Abrindo o microfone", "Opening the microphone")
    }
  }

  var advice: String {
    if !isOn { return tr("Ligue para controlar o Mac falando.", "Turn it on to control your Mac by voice.") }
    if isMicrophoneDenied { return tr("Libere o microfone aqui embaixo.", "Allow the microphone below.") }
    if access == .none { return tr("Libere o controle dos apps aqui embaixo.", "Allow app control below.") }
    if let voiceDownload { return tr("\(Int(voiceDownload * 100))% do reconhecimento em português. É só na primeira vez.", "\(Int(voiceDownload * 100))% of English speech recognition. Only this first time.") }
    return switch microphone {
    case .hearing: tr("Vá falando. A água se mexe com a sua voz.", "Just talk. The water moves with your voice.")
    case .missing: tr("Ligue o fone e eu começo sozinho.", "Turn on your headset and I'll start on my own.")
    case .silent: tr("Desligue e ligue o fone.", "Turn your headset off and on.")
    case .opening, nil: tr("Leva um instante com fone Bluetooth.", "This takes a moment with Bluetooth headsets.")
    }
  }

  var accessDetail: String {
    switch access {
    case .allApps: tr("Liberado para todos", "Allowed for all apps")
    case .someApps: tr("Liberado só para alguns", "Allowed for some apps only")
    case .none: tr("Sem permissão", "Not allowed")
    }
  }

  /// O que a visão faz, ou o que falta para ela.
  func sightDetail(isOn: Bool) -> String {
    isOn && !canPhotograph ? tr("Falta liberar a Gravação de Tela. O macOS vai reabrir o app.", "Screen Recording isn't allowed yet. macOS will reopen the app.")
      : tr("Para o que não tem nome, como “clica no círculo azul”. Só nesses pedidos uma foto das telas vai para a IA, e a borda pisca em laranja.", "For things without a name, like “click the blue circle”. Only then does a picture of your screens go to the AI, and the border flashes orange.")
  }

  var accountDetail: String {
    if isSigningIn { return tr("Termine no navegador", "Finish in the browser") }
    return switch account {
    case .checking: tr("Conferindo…", "Checking…")
    case .browser: choice.provider == .chatGPT ? tr("Usando o plano do ChatGPT", "Using ChatGPT plan") : tr("Login do navegador", "Browser sign-in")
    case .key: tr("Chave da API", "API key")
    case .none: tr("Sem login", "Not signed in")
    }
  }

  var accountNote: String {
    switch (choice.provider, account) {
    case (.claude, .none): tr("O uso é cobrado na conta do Claude Console, à parte da assinatura. Os planos Max, Ultra e Team têm créditos mensais para isso.", "Use is billed to your Claude Console account, separate from your subscription. Max, Ultra and Team plans include monthly credits for this.")
    case (.chatGPT, .none): tr("Entre com a sua conta e use o plano que você já tem. Os pedidos contam no limite dele.", "Sign in with your account and use the plan you already have. Requests count toward its limit.")
    case (.gemini, .none): tr("O Google dá uma chave grátis, com limite por dia. Eu mostro o caminho.", "Google gives you a free key with a daily limit. I'll show you how.")
    case (.gemini, _): tr("Na faixa grátis, o Google pode usar o que o Rasante envia, como o texto da tela, e pessoas podem ler.", "On the free tier, Google may use what Rasante sends, such as the text on your screen, and people may read it.")
    default: tr("No automático, um modelo leve cuida dos pedidos simples, e um mais forte entra quando precisa.", "On automatic, a light model handles simple requests and a stronger one steps in when needed.")
    }
  }

  func arrive() {
    arrivals += 1
    page = .essentials
  }

  func choose(_ provider: Provider) { choice = Preferences.choice(of: provider) }

  /// O que muda fora do app, conferido enquanto a janela está aberta.
  func refresh() {
    access = Access.current
    canPhotograph = ScreenEyes.isAllowed
    isMicrophoneDenied = [.denied, .restricted].contains(AVCaptureDevice.authorizationStatus(for: .audio))
    microphoneName = AVCaptureDevice.default(for: .audio)?.localizedName
    opensAtLogin = SMAppService.mainApp.status == .enabled
  }

  func refreshAccount() { Task { for provider in Provider.allCases { await refreshAccount(of: provider) } } }

  private func refreshAccount(of provider: Provider) async {
    accounts[provider] = switch await readAccount(provider) {
    case .apiKey: .key
    case .token: .browser
    case nil: Account.none
    }
  }

  func enterAccount() {
    if isSigningIn { return }
    isSigningIn = true
    let provider = choice.provider
    entering = Task {
      await signIn(provider)
      if Task.isCancelled { return }
      isSigningIn = false
      await refreshAccount(of: provider)
      if provider == .chatGPT, accounts[provider] == .browser, !Preferences.knowsPlanUse { explainsPlanUse = true }
    }
  }

  func cancelSignIn() {
    entering?.cancel()
    entering = nil
    isSigningIn = false
  }

  func leaveAccount() {
    let provider = choice.provider
    Task {
      await signOut(provider)
      await refreshAccount(of: provider)
    }
  }

  func connect(_ key: String, to provider: Provider) async -> String? {
    do {
      guard try await checkKey(key, provider) else { return tr("O \(provider.name) não aceitou essa chave. Confira se você copiou inteira.", "\(provider.name) didn't accept this key. Check that you copied all of it.") }
    } catch {
      return tr("Não consegui conferir a chave. Veja a internet e tente de novo.", "I couldn't check the key. Check your internet and try again.")
    }
    guard saveKey(key, provider) else { return tr("Não consegui guardar a chave nas Chaves do macOS.", "I couldn't save the key in the macOS Keychain.") }
    await refreshAccount(of: provider)
    return nil
  }

  func setOpensAtLogin(_ isOn: Bool) {
    do {
      try isOn ? SMAppService.mainApp.register() : SMAppService.mainApp.unregister()
      loginProblem = SMAppService.mainApp.status == .requiresApproval ? tr("Falta aprovar em Ajustes do Sistema, Itens de Início.", "Approve it in System Settings, Login Items.") : nil
    } catch {
      loginProblem = tr("O macOS não deixou: \(error.localizedDescription)", "macOS didn't allow it: \(error.localizedDescription)")
    }
    opensAtLogin = SMAppService.mainApp.status == .enabled
  }
}

final class SettingsWindow: NSWindow {
  private let model: SettingsModel

  init(model: SettingsModel) {
    self.model = model
    super.init(contentRect: .zero, styleMask: [.titled, .closable, .miniaturizable, .fullSizeContentView], backing: .buffered, defer: false)
    title = Self.name
    titleVisibility = .hidden
    titlebarAppearsTransparent = true
    isReleasedWhenClosed = false
    isMovableByWindowBackground = true
    let view = NSHostingView(rootView: SettingsScreen(model: model))
    // O desenho do topo vai até a borda, por baixo dos botões da janela.
    view.safeAreaRegions = []
    contentView = view
    setContentSize(view.fittingSize)
    center()
  }

  private static var name: String { tr("Ajustes do Rasante", "Rasante Settings") }

  func languageChanged() {
    title = Self.name
    if let contentView { setContentSize(contentView.fittingSize) }
  }

  func present() {
    if !isVisible { model.arrive() }
    model.refresh()
    model.refreshAccount()
    NSApp.activate()
    makeKeyAndOrderFront(nil)
  }
}
