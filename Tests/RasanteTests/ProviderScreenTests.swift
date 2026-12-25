import AppKit
import RasanteCore
import SwiftUI
import Testing
@testable import Rasante

extension ScreenTests {
  @MainActor struct ProviderScreenTests {
    init() {
      _ = NSApplication.shared
      Self.forget()
    }

    private static func forget() { for key in ["provider", "model-claude", "model-chatGPT", "model-gemini", "knowsPlanUse"] { UserDefaults.standard.removeObject(forKey: key) } }

    private func menu(_ model: SettingsModel, onMissingAccount: @escaping () -> Void = {}) -> (menu: NSMenu, owner: ModelMenu) {
      let owner = ModelMenu(settings: model, onMissingAccount: onMissingAccount)
      return (owner.item().submenu ?? NSMenu(), owner)
    }

    private func signedIn(_ providers: Provider...) async throws -> SettingsModel {
      let model = SettingsModel()
      model.readAccount = { providers.contains($0) ? .apiKey("chave") : nil }
      model.refreshAccount()
      for _ in 0..<100 where model.accounts.count < Provider.allCases.count { try await Task.sleep(for: .milliseconds(5)) }
      return model
    }

    @Test func theMenuChangesTheModelInOneClick() async throws {
      let model = try await signedIn(.claude, .chatGPT)
      var chosen: [ModelChoice] = []
      model.onChoose = { chosen.append($0) }
      let (menu, owner) = menu(model)
      #expect(menu.items.filter { $0.state == .on }.map(\.title) == ["Automático"])
      let item = try #require(menu.items.first { $0.title == "GPT-6.2 Sol" })
      owner.pick(item)
      #expect(chosen == [ModelChoice(.chatGPT, model: "gpt-6.2-sol")])
      owner.menuNeedsUpdate(menu)
      #expect(menu.items.filter { $0.state == .on }.map(\.title) == ["GPT-6.2 Sol"])
    }

    @Test func whoHasNoAccountIsTakenToTheSettings() async throws {
      let model = try await signedIn(.claude)
      var opened = 0
      let (menu, owner) = menu(model) { opened += 1 }
      #expect(menu.items.filter { $0.title == "Entrar…" }.count == 2)
      #expect(!menu.items.contains { $0.title == "Gemini 3.6 Flash" })
      owner.pick(try #require(menu.items.last { $0.title == "Entrar…" }))
      #expect(opened == 1 && model.choice == ModelChoice(.gemini))
    }

    @Test func eachServiceRemembersItsModel() {
      defer { Self.forget() }
      let model = SettingsModel()
      model.onChoose = { Preferences.choice = $0 }
      #expect(model.choice == ModelChoice(.claude))
      model.choice = ModelChoice(.claude, model: "claude-opus-5-6")
      model.choose(.gemini)
      #expect(Preferences.choice == ModelChoice(.gemini))
      model.choose(.claude)
      #expect(Preferences.choice == ModelChoice(.claude, model: "claude-opus-5-6"))
      model.choice = ModelChoice(.claude)
      #expect(Preferences.choice(of: .claude).model == nil)
      #expect(SettingsModel().choice == ModelChoice(.claude))
    }

    @Test func aKeyIsKeptOnlyWhenTheServiceAcceptsIt() async {
      let model = SettingsModel()
      var saved: [String] = [], canSave = true
      model.saveKey = { key, provider in
        if canSave { saved.append("\(provider.name): \(key)") }
        return canSave
      }
      model.readAccount = { _ in saved.isEmpty ? nil : .apiKey("chave") }
      model.checkKey = { key, _ in key == "boa" }
      #expect(await model.connect("ruim", to: .gemini)?.contains("não aceitou") == true)
      model.checkKey = { _, _ in throw URLError(.notConnectedToInternet) }
      #expect(await model.connect("boa", to: .gemini)?.contains("internet") == true)
      model.checkKey = { _, _ in true }
      canSave = false
      #expect(await model.connect("boa", to: .gemini)?.contains("Chaves") == true)
      #expect(saved.isEmpty)
      canSave = true
      #expect(await model.connect("boa", to: .gemini) == nil)
      #expect(saved == ["Gemini: boa"] && model.accounts[.gemini] == .key)
    }

    @Test func givingUpTheLoginFreesTheButton() async throws {
      let model = SettingsModel()
      model.choice = ModelChoice(.chatGPT)
      var entries: [Provider] = [], wasCancelled = false
      model.signIn = {
        entries.append($0)
        do { try await Task.sleep(for: .seconds(30)) } catch { wasCancelled = true }
      }
      model.enterAccount()
      try await Task.sleep(for: .milliseconds(20))
      model.cancelSignIn()
      #expect(!model.isSigningIn)
      for _ in 0..<100 where !wasCancelled { try await Task.sleep(for: .milliseconds(5)) }
      #expect(wasCancelled && entries == [.chatGPT])
      model.enterAccount()
      #expect(model.isSigningIn)
      model.choose(.claude)
      #expect(!model.isSigningIn)
    }

    @Test func thePlanUseIsExplainedOnce() async throws {
      defer { Self.forget() }
      let model = SettingsModel()
      model.choice = ModelChoice(.chatGPT)
      model.readAccount = { $0 == .chatGPT ? .token("acesso") : nil }
      for isFirst in [true, false] {
        model.explainsPlanUse = false
        model.enterAccount()
        for _ in 0..<100 where model.isSigningIn || model.account != .browser { try await Task.sleep(for: .milliseconds(5)) }
        try await Task.sleep(for: .milliseconds(20))
        #expect(model.explainsPlanUse == isFirst)
        #expect(model.accountDetail == "Usando o plano do ChatGPT")
        Preferences.knowsPlanUse = true
      }
    }

    @Test func everyServiceFitsInTheWindow() async throws {
      let folder = ProcessInfo.processInfo.environment["RASANTE_FOTOS"]
      let states: [(String, Provider, SettingsModel.Account, Bool)] = [
        ("ia-claude-entrar", .claude, .none, false), ("ia-claude", .claude, .browser, false), ("ia-chatgpt-entrar", .chatGPT, .none, false), ("ia-chatgpt", .chatGPT, .browser, true),
        ("ia-gemini-entrar", .gemini, .none, false), ("ia-gemini", .gemini, .key, false),
      ]
      for (name, provider, account, isDark) in states {
        let model = SettingsModel()
        model.choice = ModelChoice(provider)
        (model.isOn, model.microphone, model.microphoneName, model.account) = (true, .hearing, "Zone Vibe 100", account)
        let window = SettingsWindow(model: model)
        window.appearance = NSAppearance(named: isDark ? .darkAqua : .aqua)
        window.orderFrontRegardless()
        try await Task.sleep(for: .milliseconds(400))
        #expect(window.frame.height < 720, "\(name): \(window.frame.height)")
        try photograph(try #require(window.contentView), name, folder)
        window.orderOut(nil)
      }
      for provider in Provider.allCases {
        let view = NSHostingView(rootView: KeySheet(provider: provider, model: SettingsModel()))
        let window = NSWindow(contentRect: CGRect(origin: .zero, size: view.fittingSize), styleMask: .titled, backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.appearance = NSAppearance(named: .aqua)
        window.contentView = view
        window.orderFrontRegardless()
        try await Task.sleep(for: .milliseconds(200))
        try photograph(view, "chave-\(provider.rawValue)", folder)
        window.orderOut(nil)
      }
    }
  }
}
