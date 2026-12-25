import RasanteCore
import RasanteMac
import SwiftUI

struct SettingsView: View {
  let model: SettingsModel
  @State private var editingCommands = false
  @AppStorage(Preferences.showsCursorKey) private var showsCursor = true
  @AppStorage(Preferences.showsCaptionsKey) private var showsCaptions = true
  @AppStorage(Preferences.needsNameKey) private var needsName = false
  @AppStorage(Preferences.seesScreenKey) private var seesScreen = false
  @AppStorage(Preferences.paceKey) private var pace = Pace.quick.rawValue

  var body: some View {
    VStack(spacing: 0) {
      Horizon(model: model).zIndex(1)
      Form {
        Section {
          microphone
          control
          account
        }
        Section {
          LabeledContent {
            HStack(spacing: 10) {
              if seesScreen, !model.canPhotograph { Button("Liberar…") { openPrivacy("ScreenCapture") } }
              Toggle("Ver a tela", isOn: $seesScreen).labelsHidden().toggleStyle(.switch).controlSize(.mini)
                .onChange(of: seesScreen) { if seesScreen, !model.canPhotograph { ScreenEyes.request() } }
            }
          } label: {
            Name("Ver a tela", model.sightDetail(isOn: seesScreen))
          }
          Toggle(isOn: $needsName) { Name("Só atender pelo nome", "Comece com “Rasante”. Vale por 10 segundos depois de cada pedido.") }
          Toggle(isOn: $showsCursor) { Name("Mostrar o cursor", "Uma seta vai até o lugar antes de cada clique.") }
          Toggle(isOn: $showsCaptions) { Name("Mostrar legendas", "O que ele ouviu e está fazendo. Avisos e perguntas aparecem sempre.") }
          Picker(selection: $pace) {
            Text("Na hora").tag(Pace.quick.rawValue)
            Text("Com uma pausa").tag(Pace.relaxed.rawValue)
            Text("Com calma").tag(Pace.calm.rawValue)
          } label: {
            Name("Agir depois que eu falo", "Se ele corta as suas frases, escolha um mais calmo.")
          }
          Toggle(isOn: Binding { model.opensAtLogin } set: { model.setOpensAtLogin($0) }) {
            Name("Abrir ao ligar o Mac", model.loginProblem)
          }
        }
        Section {
          LabeledContent("Interromper") { Text("diga “para”, aperte Esc ou mexa o mouse") }
          LabeledContent("Escrever um pedido") { Text("toque em Option direita") }
          LabeledContent("Rotinas e correções de voz") { Button("Editar…") { editingCommands = true } }
          LabeledContent("Ligar e desligar") { Text("clique em “Ouvindo”, no topo da tela") }
        }
      }
      .formStyle(.grouped)
      .scrollDisabled(true)
      .tint(.orange)
      .fixedSize(horizontal: false, vertical: true)
      .padding(.vertical, -12)
    }
    .frame(width: 500)
    .sheet(isPresented: $editingCommands) { CommandEditor(library: model.commands, parser: model.parser) }
    .task {
      while !Task.isCancelled {
        try? await Task.sleep(for: .seconds(1))
        if NSApp.windows.contains(where: { $0 is SettingsWindow && $0.isVisible }) { model.refresh() }
      }
    }
  }

  private var microphone: some View {
    Status(symbol: "mic", name: "Microfone", isReady: !model.isMicrophoneDenied && model.microphoneName != nil,
           detail: model.isMicrophoneDenied ? "Sem permissão" : model.microphoneName ?? "Nenhum conectado") {
      if model.isMicrophoneDenied { Button("Liberar…") { openPrivacy("Microphone") } }
    }
  }

  private var control: some View {
    Status(symbol: "cursorarrow.click.2", name: "Controle dos apps", isReady: model.access == .allApps,
           detail: model.accessDetail) {
      if model.access != .allApps { Button("Liberar…") { Access.request() } }
    }
  }

  private var account: some View {
    Status(symbol: "person.crop.circle", name: "Conta da IA", isReady: model.account != .none,
           detail: model.accountDetail) {
      if model.account == .none, !model.isSigningIn { Button("Entrar") { model.enterAccount() }.buttonStyle(.borderedProminent).tint(.orange) }
      Menu {
        Button(model.account == .key ? "Trocar a chave…" : "Usar uma chave da API…") { model.onEditKey() }
        if model.account == .key {
          Button("Remover a chave") {
            KeyVault.remove()
            model.refreshAccount()
          }
        }
        Button("Conferir de novo") { model.refreshAccount() }
      } label: {
        Image(systemName: "ellipsis")
      }
      .menuIndicator(.hidden)
      .fixedSize()
      .accessibilityLabel("Opções da conta")
    }
  }

  private func openPrivacy(_ pane: String) {
    if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_\(pane)") { NSWorkspace.shared.open(url) }
  }
}

private struct Name: View {
  let title: String, detail: String?

  init(_ title: String, _ detail: String?) {
    self.title = title
    self.detail = detail
  }

  var body: some View {
    Text(title)
    if let detail { Text(detail) }
  }
}

/// Uma coisa de que o Rasante precisa. Quando falta, o botão que resolve fica na mesma linha.
private struct Status<Action: View>: View {
  let symbol: String, name: String, isReady: Bool, detail: String
  @ViewBuilder let action: Action

  var body: some View {
    LabeledContent {
      HStack(spacing: 8) {
        Text(detail).foregroundStyle(isReady ? .secondary : .primary).lineLimit(1)
        Image(systemName: isReady ? "checkmark.circle.fill" : "exclamationmark.triangle.fill")
          .foregroundStyle(isReady ? Color.green : .orange)
          .accessibilityLabel(isReady ? "Pronto" : "Falta resolver")
        action
      }
    } label: {
      Label(name, systemImage: symbol)
    }
  }
}

/// O do sistema fica cinza quando a janela perde o foco, e aí não dá para saber se a escuta está ligada.
private struct BigSwitch: ToggleStyle {
  func makeBody(configuration: Configuration) -> some View {
    Button { configuration.isOn.toggle() } label: {
      Capsule()
        .fill(configuration.isOn ? Color.orange : Color.gray.opacity(0.55))
        .frame(width: 76, height: 42)
        .overlay(alignment: configuration.isOn ? .trailing : .leading) {
          Circle().fill(.white).shadow(color: .black.opacity(0.2), radius: 2, y: 1).padding(4)
            .overlay { Image(systemName: configuration.isOn ? "mic.fill" : "mic.slash").font(.system(size: 15, weight: .medium)).foregroundStyle(Color(white: 0.25)) }
        }
        .contentShape(Capsule())
    }
    .buttonStyle(.plain)
    .animation(.snappy(duration: 0.2), value: configuration.isOn)
    .accessibilityRepresentation { Toggle(isOn: configuration.$isOn) { configuration.label } }
  }
}

/// Um voo rasante: a água sobe e desce com a sua voz, e a seta que clica na tela voa rente a ela. Parada, o app não está ouvindo.
private struct Horizon: View {
  let model: SettingsModel
  @Environment(\.colorScheme) private var scheme
  @Environment(\.accessibilityReduceMotion) private var reducesMotion

  private var isDark: Bool { scheme == .dark }
  private var sky: Color {
    if !model.isHearing { return isDark ? Color(white: 0.17) : Color(white: 0.9) }
    return isDark ? Color(red: 0.05, green: 0.16, blue: 0.2) : Color(red: 0.8, green: 0.91, blue: 0.93)
  }
  private var water: Color {
    if !model.isHearing { return isDark ? Color(white: 0.27) : Color(white: 0.76) }
    return isDark ? Color(red: 0.1, green: 0.42, blue: 0.5) : Color(red: 0.05, green: 0.36, blue: 0.44)
  }
  private var ink: Color { isDark ? .white : Color(red: 0.03, green: 0.17, blue: 0.21) }

  var body: some View {
    ZStack(alignment: .topLeading) {
      sky
      TimelineView(.animation(minimumInterval: 1 / 60, paused: !model.isHearing)) { timeline in
        Canvas { context, size in draw(in: context, size, at: timeline.date.timeIntervalSinceReferenceDate) }
      }
      .accessibilityHidden(true)
      HStack(alignment: .top) {
        VStack(alignment: .leading, spacing: 4) {
          Text(model.headline).font(.system(size: 28, weight: .semibold).width(.expanded))
          Text(model.advice).font(.system(size: 13)).opacity(0.8)
        }
        .foregroundStyle(ink)
        Spacer()
        Toggle("Escuta", isOn: model.listening)
          .toggleStyle(BigSwitch())
      }
      .padding(EdgeInsets(top: 40, leading: 28, bottom: 0, trailing: 28))
    }
    .frame(height: 176)
    .clipped()
    .animation(.easeInOut(duration: 0.35), value: model.isHearing)
  }

  private func draw(in context: GraphicsContext, _ size: CGSize, at time: Double) {
    let voice = model.isHearing ? model.level.current : 0
    let calm = model.isHearing ? 1.5 : 0, height = calm + voice * 13, clock = reducesMotion ? 0 : time
    func surface(_ x: Double) -> Double {
      let far = sin(x / 46 - clock * 2.6), near = sin(x / 21 - clock * 4.1 + 1.3)
      return size.height - 46 - height * (far * 0.7 + near * 0.3)
    }
    var sea = Path()
    sea.move(to: CGPoint(x: 0, y: size.height))
    for x in stride(from: 0, through: size.width, by: 3) { sea.addLine(to: CGPoint(x: x, y: surface(x))) }
    sea.addLine(to: CGPoint(x: size.width, y: surface(size.width)))
    sea.addLine(to: CGPoint(x: size.width, y: size.height))
    context.fill(sea, with: .color(water))

    // A seta aponta para cima e um pouco para a esquerda; aqui ela voa para a direita.
    let x = size.width * 0.7, level = (surface(x - 26) + surface(x + 26)) / 2
    let slope = atan2(surface(x + 26) - surface(x - 26), 52) * 0.6
    func arrow(at y: Double, isReflected: Bool) -> Path {
      let place = CGAffineTransform(translationX: x + 26, y: y).scaledBy(x: 1.35, y: isReflected ? -1.35 : 1.35)
        .rotated(by: (isReflected ? -slope : slope) + 108 * .pi / 180).scaledBy(x: 1, y: -1)
      return Path(Guide.arrow).applying(place)
    }
    let flight = level - (model.isHearing ? 26 : 17)
    context.drawLayer { layer in
      layer.clip(to: sea)
      layer.fill(arrow(at: 2 * level - flight, isReflected: true), with: .color(.white.opacity(0.14)))
    }
    let body = arrow(at: flight, isReflected: false)
    context.stroke(body, with: .color(.white), style: StrokeStyle(lineWidth: 5, lineJoin: .round))
    context.fill(body, with: .color(model.isHearing ? .orange : Color(white: 0.55)))
  }
}
