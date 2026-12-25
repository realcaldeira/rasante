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
  private static let listensKey = "listens"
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
  var isMicrophoneDenied = false
  var access = Access.allApps
  /// A permissão de Gravação de Tela.
  var canPhotograph = true
  var account = Account.checking
  /// Esperando você entrar no navegador.
  private(set) var isSigningIn = false
  var opensAtLogin = false
  var loginProblem: String?

  @ObservationIgnored let level = VoiceLevel()
  @ObservationIgnored let commands = LocalCommands()
  @ObservationIgnored var parser = ReflexParser(installedApps: [])
  @ObservationIgnored var onSwitch: (Bool) -> Void = { _ in }
  @ObservationIgnored var onEditKey: () -> Void = {}
  /// Abre o login no navegador e termina quando ele acaba, com ou sem sucesso.
  @ObservationIgnored var signIn: () async -> Void = {}
  @ObservationIgnored var readAccount: () async -> Credential? = { nil }

  var listening: Binding<Bool> { Binding { self.isOn } set: { self.onSwitch($0) } }
  /// Ligado, com som e com permissão: dá para falar.
  var isHearing: Bool { isOn && microphone == .hearing && access != .none && !isMicrophoneDenied }

  var headline: String {
    if !isOn { return "Desligado" }
    if access == .none || isMicrophoneDenied { return "Falta uma permissão" }
    return switch microphone {
    case .hearing: "Ouvindo"
    case .missing: "Sem microfone"
    case .silent: "Microfone sem som"
    case .opening, nil: "Abrindo o microfone"
    }
  }

  var advice: String {
    if !isOn { return "Ligue para controlar o Mac falando." }
    if isMicrophoneDenied { return "Libere o microfone aqui embaixo." }
    if access == .none { return "Libere o controle dos apps aqui embaixo." }
    return switch microphone {
    case .hearing: "Vá falando. A água se mexe com a sua voz."
    case .missing: "Ligue o fone e eu começo sozinho."
    case .silent: "Desligue e ligue o fone."
    case .opening, nil: "Leva um instante com fone Bluetooth."
    }
  }

  var accessDetail: String {
    switch access {
    case .allApps: "Liberado para todos"
    case .someApps: "Liberado só para alguns"
    case .none: "Sem permissão"
    }
  }

  /// O que a visão faz, ou o que falta para ela.
  func sightDetail(isOn: Bool) -> String {
    isOn && !canPhotograph ? "Falta liberar a Gravação de Tela. O macOS vai reabrir o app."
      : "Para o que não tem nome, como “clica no círculo azul”. Só nesses pedidos uma foto das telas vai para a IA, e a borda pisca em laranja."
  }

  var accountDetail: String {
    if isSigningIn { return "Termine no navegador" }
    return switch account {
    case .checking: "Conferindo…"
    case .browser: "Login do navegador"
    case .key: "Chave da API"
    case .none: "Sem login"
    }
  }

  /// O que muda fora do app, conferido enquanto a janela está aberta.
  func refresh() {
    access = Access.current
    canPhotograph = ScreenEyes.isAllowed
    isMicrophoneDenied = [.denied, .restricted].contains(AVCaptureDevice.authorizationStatus(for: .audio))
    microphoneName = AVCaptureDevice.default(for: .audio)?.localizedName
    opensAtLogin = SMAppService.mainApp.status == .enabled
  }

  func refreshAccount() {
    Task {
      account = switch await readAccount() {
      case .apiKey: .key
      case .token: .browser
      case nil: .none
      }
    }
  }

  func enterAccount() {
    if isSigningIn { return }
    isSigningIn = true
    Task {
      await signIn()
      isSigningIn = false
      refreshAccount()
    }
  }

  func setOpensAtLogin(_ isOn: Bool) {
    do {
      try isOn ? SMAppService.mainApp.register() : SMAppService.mainApp.unregister()
      loginProblem = SMAppService.mainApp.status == .requiresApproval ? "Falta aprovar em Ajustes do Sistema, Itens de Início." : nil
    } catch {
      loginProblem = "O macOS não deixou: \(error.localizedDescription)"
    }
    opensAtLogin = SMAppService.mainApp.status == .enabled
  }
}

final class SettingsWindow: NSWindow {
  private let model: SettingsModel

  init(model: SettingsModel) {
    self.model = model
    super.init(contentRect: .zero, styleMask: [.titled, .closable, .miniaturizable, .fullSizeContentView], backing: .buffered, defer: false)
    title = "Ajustes do Rasante"
    titleVisibility = .hidden
    titlebarAppearsTransparent = true
    isReleasedWhenClosed = false
    let view = NSHostingView(rootView: SettingsView(model: model))
    // O desenho do topo vai até a borda, por baixo dos botões da janela.
    view.safeAreaRegions = []
    contentView = view
    setContentSize(view.fittingSize)
    center()
  }

  func present() {
    model.refresh()
    model.refreshAccount()
    NSApp.activate()
    makeKeyAndOrderFront(nil)
  }
}
