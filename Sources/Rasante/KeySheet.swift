import AppKit
import RasanteCore
import SwiftUI

struct KeySheet: View {
  let provider: Provider
  let model: SettingsModel
  @Environment(\.dismiss) private var dismiss
  @Environment(\.openURL) private var openURL
  @State private var key = ""
  @State private var problem: String?
  @State private var isChecking = false

  private var place: (name: String, page: URL?, step: String) {
    switch provider {
    case .claude: ("Claude Console", URL(string: "https://platform.claude.com/settings/keys"), tr("Entre com a sua conta do Claude Console.", "Sign in with your Claude Console account."))
    case .chatGPT: ("OpenAI Platform", URL(string: "https://platform.openai.com/api-keys"), tr("Entre com a sua conta da OpenAI.", "Sign in with your OpenAI account."))
    case .gemini: ("Google AI Studio", URL(string: "https://aistudio.google.com/apikey"), tr("Entre com a sua conta do Google.", "Sign in with your Google account."))
    }
  }

  private var note: String {
    switch provider {
    case .claude: tr("Os pedidos são cobrados por uso na conta do Claude Console.", "Requests are billed by use to your Claude Console account.")
    case .chatGPT: tr("Os pedidos são cobrados por uso, à parte da assinatura do ChatGPT.", "Requests are billed by use, separate from your ChatGPT subscription.")
    case .gemini: tr("Na faixa grátis, o Google pode usar o que o Rasante envia, como o texto da tela, e pessoas podem ler. Com a cobrança ativada na conta do Google, não.", "On the free tier, Google may use what Rasante sends, such as the text on your screen, and people may read it. With billing turned on in your Google account, it doesn't.")
    }
  }

  var body: some View {
    VStack(alignment: .leading, spacing: 18) {
      Text(tr("Conectar o \(provider.name)", "Connect \(provider.name)")).font(.system(size: 21, weight: .bold).width(.expanded))
      Grid(alignment: .leadingFirstTextBaseline, horizontalSpacing: 12, verticalSpacing: 14) {
        step(1) {
          VStack(alignment: .leading, spacing: 8) {
            Text(place.step)
            Button(tr("Abrir o \(place.name)", "Open \(place.name)")) { if let page = place.page { openURL(page) } }.buttonStyle(SeaButton())
          }
        }
        step(2) { Text(tr("Crie uma chave de API e copie.", "Create an API key and copy it.")) }
        step(3) {
          VStack(alignment: .leading, spacing: 8) {
            Text(tr("Cole a chave aqui.", "Paste the key here."))
            HStack {
              SecureField(tr("Chave do \(provider.name)", "\(provider.name) key"), text: $key, prompt: Text(tr("Chave", "Key"))).labelsHidden().onSubmit(connect).modifier(SeaField())
              Button(tr("Colar", "Paste")) { key = NSPasteboard.general.string(forType: .string).map(Provider.cleaned) ?? key }.buttonStyle(SeaButton())
            }
          }
        }
      }
      HStack(alignment: .firstTextBaseline, spacing: 7) {
        if problem != nil { Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(Sea.sun) }
        Text(problem ?? note).foregroundStyle(problem == nil ? Sea.quiet : .white).fixedSize(horizontal: false, vertical: true)
      }
      .font(.system(size: 12))
      .animation(.smooth(duration: 0.25), value: problem)
      HStack {
        if isChecking { ProgressView().controlSize(.small).accessibilityLabel(tr("Conferindo a chave", "Checking the key")) }
        Spacer()
        Button(tr("Cancelar", "Cancel"), role: .cancel) { dismiss() }.keyboardShortcut(.cancelAction).buttonStyle(SeaButton(weight: .quiet))
        Button(tr("Conectar", "Connect"), action: connect).keyboardShortcut(.defaultAction).disabled(isChecking || Provider.cleaned(key).isEmpty).buttonStyle(SeaButton(weight: .main))
      }
    }
    .padding(24)
    .frame(width: 440)
    .modifier(Underwater())
    .onChange(of: key) { problem = nil }
  }

  private func step(_ number: Int, @ViewBuilder _ content: () -> some View) -> some View {
    GridRow {
      Text("\(number)").font(.system(size: 12, weight: .bold).monospacedDigit()).foregroundStyle(Sea.ink).frame(width: 22, height: 22).background(Sea.warmth, in: .circle).gridColumnAlignment(.trailing)
      content()
    }
  }

  private func connect() {
    let key = Provider.cleaned(key)
    if isChecking || key.isEmpty { return }
    isChecking = true
    Task {
      problem = await model.connect(key, to: provider)
      isChecking = false
      if problem == nil { dismiss() }
    }
  }
}
