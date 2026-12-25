import AppKit
import RasanteCore
import RasanteMac
import SwiftUI
import Testing
@testable import Rasante

extension ScreenTests {
  @MainActor struct SettingsTests {
    init() { _ = NSApplication.shared }

    /// Sem legendas, some o que vai sendo ouvido. Avisos e perguntas continuam aparecendo.
    @Test func withoutCaptionsOnlyWhatMattersIsShown() {
      let bubble = Bubble()
      bubble.showsCaptions = { false }
      bubble.caption("rola para baixo", .heard, hidingAfter: nil)
      #expect(!bubble.isShown)
      bubble.show("Sem microfone.", hidingAfter: nil)
      #expect(bubble.isShown)
      bubble.stepAside()
      bubble.showsCaptions = { true }
      bubble.caption("rola para baixo", .heard, hidingAfter: nil)
      #expect(bubble.isShown)
      bubble.stepAside()
    }

    @Test func theSwitchTurnsListeningOnAndOff() {
      let model = SettingsModel()
      var asked: [Bool] = []
      model.onSwitch = { asked.append($0) }
      model.isOn = true
      let isOn = model.listening
      isOn.wrappedValue = false
      isOn.wrappedValue = true
      #expect(asked == [false, true])
    }

    @Test func saysWhatIsMissing() {
      let model = SettingsModel()
      #expect(model.headline == "Desligado")
      model.isOn = true
      model.voiceDownload = 0.42
      #expect(model.headline == "Baixando a voz" && model.advice.hasPrefix("42%"))
      model.voiceDownload = nil
      model.microphone = .missing
      #expect(model.headline == "Sem microfone")
      model.microphone = .hearing
      #expect(model.headline == "Ouvindo")
      model.access = .none
      #expect(model.headline == "Falta uma permissão")
    }

    @Test func knowsWhenItRunsOutsideTheApplicationsFolder() {
      #expect(Assistant.isOutOfPlace("/Volumes/Rasante/Rasante.app"))
      #expect(Assistant.isOutOfPlace("/private/var/folders/x/AppTranslocation/1/d/Rasante.app"))
      #expect(!Assistant.isOutOfPlace("/Applications/Rasante.app"))
    }

    /// Ligada sem a permissão, ela não funciona, e isso precisa estar escrito ali.
    @Test func sightIsOffUntilYouTurnItOn() {
      #expect(UserDefaults(suiteName: "teste-visao")?.bool(forKey: Preferences.seesScreenKey) == false)
      let model = SettingsModel()
      model.canPhotograph = false
      #expect(model.sightDetail(isOn: false).contains("Só nesses pedidos"))
      #expect(model.sightDetail(isOn: true).contains("Falta liberar"))
      model.canPhotograph = true
      #expect(!model.sightDetail(isOn: true).contains("Falta"))
    }

    /// Com RASANTE_FOTOS=pasta, guarda uma foto de cada estado da janela.
    @Test func theWholeWindowFitsWithoutScrolling() async throws {
      let folder = ProcessInfo.processInfo.environment["RASANTE_FOTOS"]
      for (name, isOn, isDark, access) in [("ligado", true, false, Access.allApps), ("desligado", false, false, .allApps), ("escuro", true, true, .allApps), ("faltando", true, false, .none)] {
        let model = SettingsModel()
        model.isOn = isOn
        model.microphone = isOn ? .hearing : nil
        model.access = access
        model.canPhotograph = access != .none
        UserDefaults.standard.set(access == .none, forKey: Preferences.seesScreenKey)
        defer { UserDefaults.standard.removeObject(forKey: Preferences.seesScreenKey) }
        model.account = access == .none ? SettingsModel.Account.none : .browser
        model.microphoneName = "Zone Vibe 100"
        model.level.set(0.8)
        let window = SettingsWindow(model: model)
        window.appearance = NSAppearance(named: isDark ? .darkAqua : .aqua)
        window.orderFrontRegardless()
        try await Task.sleep(for: .milliseconds(400))
        #expect(window.frame.height < 720, "\(window.frame.height)")
        try photograph(try #require(window.contentView), name, folder)
        window.orderOut(nil)
      }
    }

    @Test func everyPageFitsInBothLanguages() async throws {
      let folder = ProcessInfo.processInfo.environment["RASANTE_FOTOS"], language = Language.current
      defer { Language.current = language }
      for (language, page, isDark) in [(Language.portuguese, SettingsPage.preferences, false), (.portuguese, .phrases, false), (.english, .essentials, false), (.english, .preferences, true), (.english, .phrases, true)] {
        Language.current = language
        let model = SettingsModel()
        (model.isOn, model.microphone, model.microphoneName, model.account, model.page, model.language) = (true, .hearing, "Zone Vibe 100", .browser, page, language)
        model.level.set(0.35)
        let window = SettingsWindow(model: model)
        window.appearance = NSAppearance(named: isDark ? .darkAqua : .aqua)
        window.orderFrontRegardless()
        try await Task.sleep(for: .milliseconds(300))
        #expect(window.frame.height < 720, "\(language) \(page): \(window.frame.height)")
        try photograph(try #require(window.contentView), "\(page)-\(language.rawValue)", folder)
        window.orderOut(nil)
      }
    }

    @Test func theRoutinesSheetFitsItsContent() async throws {
      guard let folder = ProcessInfo.processInfo.environment["RASANTE_FOTOS"] else { return }
      let view = NSHostingView(rootView: CommandEditor(library: LocalCommands(), parser: ReflexParser(installedApps: [])))
      let window = NSWindow(contentRect: CGRect(origin: .zero, size: view.fittingSize), styleMask: .titled, backing: .buffered, defer: false)
      window.isReleasedWhenClosed = false
      window.appearance = NSAppearance(named: .aqua)
      window.contentView = view
      window.orderFrontRegardless()
      try await Task.sleep(for: .milliseconds(300))
      try photograph(view, "rotinas", folder)
      window.orderOut(nil)
    }

    /// Com a janela aberta e a água se mexendo, cada clique não pode demorar mais.
    @Test func theOpenWindowDoesNotHoldTheClicks() async throws {
      let model = SettingsModel()
      model.isOn = true
      model.microphone = .hearing
      model.level.set(1)
      let window = SettingsWindow(model: model), guide = Guide()
      window.orderFrontRegardless()
      try await Task.sleep(for: .milliseconds(500))
      for x in [100.0, 900, 300] {
        let start = ContinuousClock.now
        await guide.point(at: CGPoint(x: x, y: 400))
        #expect(.now - start < .milliseconds(300), "\(ContinuousClock.now - start)")
      }
      guide.panel.orderOut(nil)
      window.orderOut(nil)
    }
  }
}

@MainActor func photograph(_ view: NSView, _ name: String, _ folder: String?) throws {
  guard let folder, let image = view.bitmapImageRepForCachingDisplay(in: view.bounds) else { return }
  view.cacheDisplay(in: view.bounds, to: image)
  try image.representation(using: .png, properties: [:])?.write(to: URL(filePath: folder).appending(path: "\(name).png"))
}
