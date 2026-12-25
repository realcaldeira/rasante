import RasanteCore
import RasanteMac
import SwiftUI

enum SettingsPage: CaseIterable {
  case essentials, preferences, phrases

  var name: String {
    switch self {
    case .essentials: tr("Essencial", "Essentials")
    case .preferences: tr("Preferências", "Preferences")
    case .phrases: tr("O que dizer", "What to say")
    }
  }
}

struct SettingsScreen: View {
  let model: SettingsModel

  var body: some View { SettingsView(model: model).id(model.language) }
}

struct SettingsView: View {
  @Bindable var model: SettingsModel
  @State private var editingCommands = false
  @State private var connecting: Provider?
  @State private var isForward = true
  @AppStorage(Preferences.showsCursorKey) private var showsCursor = true
  @AppStorage(Preferences.showsCaptionsKey) private var showsCaptions = true
  @AppStorage(Preferences.needsNameKey) private var needsName = false
  @AppStorage(Preferences.seesScreenKey) private var seesScreen = false
  @AppStorage(Preferences.paceKey) private var pace = Pace.quick.rawValue
  @Environment(\.colorScheme) private var scheme
  @Environment(\.accessibilityReduceMotion) private var reducesMotion

  var body: some View {
    VStack(spacing: 0) {
      header
      ZStack(alignment: .top) {
        ForEach(SettingsPage.allCases, id: \.self) { page($0).hidden() }
        page(model.page).id(model.page).transition(turning)
      }
      .animation(.smooth(duration: 0.3), value: model.page)
      .padding(EdgeInsets(top: 6, leading: 28, bottom: 20, trailing: 28))
      .modifier(Underwater())
      .clipped()
    }
    .frame(width: 540)
    .onChange(of: seesScreen) { if seesScreen, !model.canPhotograph { ScreenEyes.request() } }
    .sheet(isPresented: $editingCommands) { CommandEditor(library: model.commands, parser: model.parser) }
    .sheet(item: $connecting) { KeySheet(provider: $0, model: model) }
    .alert(tr("Você está usando o seu plano do ChatGPT", "You're using your ChatGPT plan"), isPresented: $model.explainsPlanUse) {
      Button(tr("Entendi", "Got it")) { Preferences.knowsPlanUse = true }
    } message: {
      Text(tr("Cada pedido ao Rasante conta no limite do seu plano, junto com o que você usa no ChatGPT.", "Each request to Rasante counts toward your plan's limit, along with what you use in ChatGPT."))
    }
    .task {
      while !Task.isCancelled {
        try? await Task.sleep(for: .seconds(1))
        if NSApp.windows.contains(where: { $0 is SettingsWindow && $0.isVisible }) { model.refresh() }
      }
    }
  }

  private var header: some View {
    ZStack(alignment: .topLeading) {
      Seascape(isAwake: model.isHearing, level: model.level, arrivals: model.arrivals)
      HStack(alignment: .top) {
        VStack(alignment: .leading, spacing: 5) {
          Text(model.headline).font(.system(size: 30, weight: .bold).width(.expanded)).id(model.headline).transition(reducesMotion ? .opacity : AnyTransition(.blurReplace))
          Text(model.advice).font(.system(size: 13.5, weight: .medium)).id(model.advice).transition(.opacity)
        }
        .foregroundStyle(scheme == .dark ? .white : Color(red: 0.03, green: 0.17, blue: 0.21))
        .animation(.smooth(duration: 0.4), value: model.headline)
        Spacer()
        Toggle(tr("Escuta", "Listening"), isOn: model.listening).toggleStyle(BigSwitch())
      }
      .padding(EdgeInsets(top: 42, leading: 28, bottom: 0, trailing: 28))
      Choice(name: tr("Página", "Page"), options: SettingsPage.allCases, selection: Binding { model.page } set: { turn(to: $0) }) { Text($0.name) }
        .padding(.leading, 28)
        .frame(maxHeight: .infinity, alignment: .bottom)
        .padding(.bottom, 8)
    }
    .frame(height: Seascape.height)
  }

  private var turning: AnyTransition {
    if reducesMotion { return .opacity }
    return .asymmetric(insertion: .offset(x: isForward ? 40 : -40).combined(with: .opacity).animation(.smooth(duration: 0.32).delay(0.07)), removal: .opacity.animation(.easeOut(duration: 0.1)))
  }

  private func turn(to page: SettingsPage) {
    let pages = SettingsPage.allCases
    isForward = pages.firstIndex(of: page) ?? 0 > pages.firstIndex(of: model.page) ?? 0
    model.page = page
  }

  @ViewBuilder private func page(_ page: SettingsPage) -> some View {
    switch page {
    case .essentials: essentials
    case .preferences: preferences
    case .phrases: phrases
    }
  }

  private var essentials: some View {
    VStack(alignment: .leading, spacing: 0) {
      Rows {
        microphone
        control
      }
      Choice(name: tr("Inteligência artificial", "Artificial intelligence"), options: Provider.allCases, selection: Binding { provider } set: { model.choose($0) }, isWide: true) { option in
        HStack(spacing: 6) {
          Text(option.name)
          if [.browser, .key].contains(model.accounts[option]) { Image(systemName: "checkmark").font(.system(size: 10, weight: .heavy)).accessibilityLabel(tr("Conectado", "Connected")) }
        }
      }
      .padding(.vertical, 12)
      Rows {
        account
        Pick(symbol: "sparkles", name: tr("Modelo", "Model"), detail: nil, value: model.choice.model.map(\.name) ?? tr("Automático (recomendado)", "Automatic (recommended)")) {
          Picker(tr("Modelo", "Model"), selection: Binding { model.choice.model?.id ?? "" } set: { model.choice = ModelChoice(provider, model: $0) }) {
            Text(tr("Automático (recomendado)", "Automatic (recommended)")).tag("")
            ForEach(provider.models) { Text("\($0.name), \($0.detail)").tag($0.id) }
          }
          .pickerStyle(.inline).labelsHidden()
        }
        Text(model.accountNote).font(.system(size: 11.5)).foregroundStyle(Sea.quiet).fixedSize(horizontal: false, vertical: true).frame(maxWidth: .infinity, alignment: .leading).padding(.leading, 31)
      }
    }
  }

  private var preferences: some View {
    Rows {
      Pick(name: tr("Idioma (Language)", "Language"), detail: nil, value: model.language.name) {
        Picker(tr("Idioma", "Language"), selection: $model.language) { ForEach(Language.allCases, id: \.self) { Text($0.name).tag($0) } }.pickerStyle(.inline).labelsHidden()
      }
      Pick(name: tr("Agir depois que eu falo", "Act after I speak"), detail: tr("Se ele corta as suas frases, escolha um mais calmo.", "If it cuts you off, choose a slower one."), value: name(of: Pace(rawValue: pace) ?? .quick)) {
        Picker(tr("Agir depois que eu falo", "Act after I speak"), selection: $pace) { ForEach([Pace.quick, .relaxed, .calm], id: \.self) { Text(name(of: $0)).tag($0.rawValue) } }.pickerStyle(.inline).labelsHidden()
      }
      VStack(alignment: .leading, spacing: 8) {
        Toggle(isOn: $seesScreen) { Name(tr("Ver a tela", "See the screen"), model.sightDetail(isOn: seesScreen)) }
        if seesScreen, !model.canPhotograph { Button(tr("Liberar…", "Allow…")) { openPrivacy("ScreenCapture") }.buttonStyle(SeaButton(weight: .main)) }
      }
      Toggle(isOn: $needsName) { Name(tr("Só atender pelo nome", "Only answer to its name"), tr("Comece com “Rasante”. Vale por 10 segundos depois de cada pedido.", "Start with “Rasante”. It keeps listening for 10 seconds after each request.")) }
      Toggle(isOn: $showsCursor) { Name(tr("Mostrar o cursor", "Show the cursor"), tr("Uma seta vai até o lugar antes de cada clique.", "An arrow moves to the spot before each click.")) }
      Toggle(isOn: $showsCaptions) { Name(tr("Mostrar legendas", "Show captions"), tr("O que ele ouviu e está fazendo. Avisos e perguntas aparecem sempre.", "What it heard and is doing. Alerts and questions always show.")) }
      Toggle(isOn: Binding { model.opensAtLogin } set: { model.setOpensAtLogin($0) }) { Name(tr("Abrir ao ligar o Mac", "Open when the Mac starts"), model.loginProblem) }
    }
    .toggleStyle(Buoy())
  }

  private var phrases: some View {
    VStack(alignment: .leading, spacing: 0) {
      VStack(alignment: .leading, spacing: 9) {
        ForEach(Array(Self.examples.enumerated()), id: \.offset) { index, example in
          Text(example).font(.system(size: 17, weight: .medium)).foregroundStyle(.white.opacity(1 - 0.055 * Double(index))).fixedSize(horizontal: false, vertical: true)
        }
      }
      .padding(.top, 10)
      .padding(.bottom, 16)
      Rows {
        tip("hand.raised", tr("Para interromper", "To interrupt"), tr("Diga “para”, aperte Esc ou mexa o mouse. O Esc é o mais garantido.", "Say “stop”, press Esc or move the mouse. Esc is the surest."))
        tip("keyboard", tr("Para escrever em vez de falar", "To type instead of talking"), tr("Toque na tecla Option direita.", "Tap the right Option key."))
        HStack(spacing: 14) {
          tip("text.badge.checkmark", tr("Rotinas e correções", "Routines and corrections"), tr("Junte vários passos num nome só, ou ensine um nome que ele ouve errado.", "Group steps under one name, or teach it a name it mishears."))
          Button(tr("Abrir…", "Open…")) { editingCommands = true }.buttonStyle(SeaButton())
        }
      }
    }
  }

  private static var examples: [String] {
    [
      tr("“Abre a Calculadora”", "“Open Calculator”"),
      tr("“Clica em Salvar”", "“Click Save”"),
      tr("“Coloca Ana Lima no nome e Recife na cidade”", "“Put Ana Lima in the name and Recife in the city”"),
      tr("“Responde a Ana dizendo que mando amanhã, mas não envia”", "“Reply to Ana saying I'll send it tomorrow, but don't send it”"),
      tr("“Onde fica o botão Continuar?”", "“Where is the Continue button?”"),
    ]
  }

  private func tip(_ symbol: String, _ name: String, _ detail: String) -> some View {
    HStack(spacing: 12) {
      Image(systemName: symbol).font(.system(size: 15, weight: .medium)).foregroundStyle(Sea.sun).frame(width: 22)
      Name(name, detail)
      Spacer(minLength: 0)
    }
  }

  private func name(of pace: Pace) -> String {
    switch pace {
    case .quick: tr("Na hora", "Right away")
    case .relaxed: tr("Com uma pausa", "After a pause")
    case .calm: tr("Com calma", "Unhurried")
    }
  }

  private var microphone: some View {
    Status(symbol: "mic", name: tr("Microfone", "Microphone"), isReady: !model.isMicrophoneDenied && model.microphoneName != nil,
           detail: model.isMicrophoneDenied ? tr("Sem permissão", "Not allowed") : model.microphoneName ?? tr("Nenhum conectado", "None connected")) {
      if model.isMicrophoneDenied { Button(tr("Liberar…", "Allow…")) { openPrivacy("Microphone") }.buttonStyle(SeaButton(weight: .main)) }
    }
  }

  private var control: some View {
    Status(symbol: "cursorarrow.click.2", name: tr("Controle dos apps", "App control"), isReady: model.access == .allApps,
           detail: model.accessDetail) {
      if model.access != .allApps { Button(tr("Liberar…", "Allow…")) { Access.request() }.buttonStyle(SeaButton(weight: .main)) }
    }
  }

  private var account: some View {
    Status(symbol: "person.crop.circle", name: tr("Conta", "Account"), isReady: model.account != .none, detail: model.accountDetail) {
      if model.isSigningIn {
        Button(tr("Cancelar", "Cancel")) { model.cancelSignIn() }.buttonStyle(SeaButton())
      } else if model.account == .none {
        Button(enterTitle) { if provider == .gemini { connecting = provider } else { model.enterAccount() } }.buttonStyle(SeaButton(weight: .main))
      } else if provider == .chatGPT, model.account == .browser, let page = URL(string: "https://chatgpt.com/settings/usage") {
        Link(tr("Ver uso", "View usage"), destination: page).buttonStyle(SeaButton())
      }
      Menu {
        if provider == .chatGPT, model.account == .key { Button(tr("Continuar com o ChatGPT", "Continue with ChatGPT")) { model.enterAccount() } }
        Button(model.account == .key ? tr("Trocar a chave…", "Change the key…") : tr("Usar uma chave da API…", "Use an API key…")) { connecting = provider }
        if model.account == .key { Button(tr("Remover a chave", "Remove the key")) { model.leaveAccount() } }
        if provider == .chatGPT, model.account == .browser { Button(tr("Sair do ChatGPT", "Sign out of ChatGPT")) { model.leaveAccount() } }
        Button(tr("Conferir de novo", "Check again")) { model.refreshAccount() }
      } label: {
        Image(systemName: "ellipsis").font(.system(size: 13, weight: .bold)).frame(width: 30, height: 30).background(.white.opacity(0.13), in: .circle).contentShape(.circle)
      }
      .menuStyle(.button)
      .buttonStyle(.plain)
      .menuIndicator(.hidden)
      .fixedSize()
      .accessibilityLabel(tr("Opções da conta", "Account options"))
    }
  }

  private var provider: Provider { model.choice.provider }

  private var enterTitle: String {
    switch provider {
    case .claude: tr("Entrar", "Sign in")
    case .chatGPT: tr("Continuar com o ChatGPT", "Continue with ChatGPT")
    case .gemini: tr("Pegar a chave grátis", "Get the free key")
    }
  }

  private func openPrivacy(_ pane: String) {
    if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_\(pane)") { NSWorkspace.shared.open(url) }
  }
}

/// Uma coisa de que o Rasante precisa. Quando falta, o botão que resolve fica na mesma linha.
private struct Status<Action: View>: View {
  let symbol: String, name: String, isReady: Bool, detail: String
  @ViewBuilder let action: Action

  var body: some View {
    HStack(spacing: 9) {
      Image(systemName: symbol).font(.system(size: 15, weight: .medium)).frame(width: 22).foregroundStyle(Sea.foam)
      Text(name).font(.system(size: 13.5, weight: .medium))
      Spacer(minLength: 8)
      Text(detail).font(.system(size: 13)).foregroundStyle(isReady ? Sea.quiet : .white).lineLimit(1)
      Image(systemName: isReady ? "checkmark.circle.fill" : "exclamationmark.triangle.fill")
        .font(.system(size: 14))
        .foregroundStyle(isReady ? Sea.mint : Sea.sun)
        .contentTransition(.symbolEffect(.replace))
        .accessibilityLabel(isReady ? tr("Pronto", "Ready") : tr("Falta resolver", "Needs attention"))
      action
    }
    .frame(minHeight: 30)
    .animation(.smooth(duration: 0.3), value: isReady)
  }
}

/// O do sistema fica cinza quando a janela perde o foco, e aí não dá para saber se a escuta está ligada.
private struct BigSwitch: ToggleStyle {
  func makeBody(configuration: Configuration) -> some View {
    Button { configuration.isOn.toggle() } label: {
      Capsule()
        .fill(configuration.isOn ? AnyShapeStyle(Sea.warmth) : AnyShapeStyle(Color(red: 0.42, green: 0.48, blue: 0.51)))
        .shadow(color: configuration.isOn ? Sea.ember.opacity(0.45) : .black.opacity(0.15), radius: configuration.isOn ? 12 : 4, y: 3)
        .frame(width: 80, height: 44)
        .background { Capsule().fill(.white.opacity(0.6)).padding(-1.5) }
        .overlay(alignment: configuration.isOn ? .trailing : .leading) {
          Circle().fill(.white).shadow(color: .black.opacity(0.2), radius: 2, y: 1).padding(5)
            .overlay { Image(systemName: configuration.isOn ? "mic.fill" : "mic.slash").font(.system(size: 15, weight: .semibold)).contentTransition(.symbolEffect(.replace)).foregroundStyle(configuration.isOn ? Sea.ember : Color(white: 0.3)) }
        }
        .contentShape(Capsule())
    }
    .buttonStyle(.plain)
    .animation(.spring(duration: 0.4, bounce: 0.32), value: configuration.isOn)
    .accessibilityRepresentation { Toggle(isOn: configuration.$isOn) { configuration.label } }
  }
}
