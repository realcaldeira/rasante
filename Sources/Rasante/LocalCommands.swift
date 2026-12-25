import AppKit
import RasanteCore
import RasanteMac
import SwiftUI

@MainActor @Observable final class LocalCommands {
  private struct Library: Codable {
    var routines: [Routine] = []
    var corrections: [LabelCorrection] = []
  }

  private let store: UserDefaults
  private static let key = "localCommands"
  private var library: Library
  private(set) var recent: [String] = []
  var routines: [Routine] { library.routines }
  var corrections: [LabelCorrection] { library.corrections }

  init(store: UserDefaults = .standard) {
    self.store = store
    library = store.data(forKey: Self.key).flatMap { try? JSONDecoder().decode(Library.self, from: $0) } ?? Library()
  }

  func remember(_ step: String) {
    recent = Array((recent + [step]).suffix(12))
  }

  private func save() {
    if let data = try? JSONEncoder().encode(library) { store.set(data, forKey: Self.key) }
  }

  func add(_ routine: Routine, using parser: ReflexParser) -> Bool {
    guard routine.isValid(using: parser), !routines.contains(where: { $0.key == routine.key }) else { return false }
    library.routines.append(routine)
    save()
    return true
  }

  func add(_ correction: LabelCorrection) -> Bool {
    guard !correction.appID.isEmpty, !SafetyPolicy().blocks(app: correction.appID),
          [correction.label, correction.spoken].allSatisfy({ !$0.trimmingCharacters(in: .whitespaces).isEmpty && $0.count <= 80 }),
          SafetyPolicy().verdict(for: .click(correction.label), frontmostApp: correction.appID) == .allow,
          !corrections.contains(where: { $0.appID == correction.appID && $0.spoken.localizedCaseInsensitiveCompare(correction.spoken) == .orderedSame }) else { return false }
    library.corrections.append(correction)
    save()
    return true
  }

  func remove(_ routine: Routine) {
    library.routines.removeAll { $0 == routine }
    save()
  }

  func remove(_ correction: LabelCorrection) {
    library.corrections.removeAll { $0 == correction }
    save()
  }
}

struct CommandEditor: View {
  let library: LocalCommands
  let parser: ReflexParser
  @Environment(\.dismiss) private var dismiss
  @State private var name = ""
  @State private var commands = ""
  @State private var appID = ""
  @State private var heard = ""
  @State private var label = ""
  @State private var message = ""
  @State private var tab = 0

  var body: some View {
    VStack(alignment: .leading, spacing: 14) {
      Choice(name: tr("Tipo", "Type"), options: [0, 1], selection: $tab, isWide: true) { Text($0 == 0 ? tr("Rotinas", "Routines") : tr("Correções de voz", "Voice corrections")) }
        .onChange(of: tab) { message = "" }
      if tab == 0 { routines } else { corrections }
      HStack {
        Text(message).font(.system(size: 12)).foregroundStyle(Sea.quiet).fixedSize(horizontal: false, vertical: true)
        Spacer()
        Button(tr("Concluir", "Done")) { dismiss() }.keyboardShortcut(.cancelAction).buttonStyle(SeaButton())
      }
    }
    .font(.system(size: 13))
    .padding(22).frame(width: 520, height: 520)
    .modifier(Underwater())
  }

  @ViewBuilder private var routines: some View {
    Text(tr("Diga “rotina” e o nome salvo. Revise cada passo antes de aprovar.", "Say “routine” and the saved name. Review each step before you approve it.")).foregroundStyle(Sea.quiet)
    TextField(tr("Nome da rotina", "Routine name"), text: $name).modifier(SeaField())
    TextEditor(text: $commands).scrollContentBackground(.hidden).padding(.vertical, 7).frame(height: 96).modifier(SeaField()).accessibilityLabel(tr("Passos da rotina", "Routine steps"))
    Text(tr("Um passo por linha. Ex.: Abre o Safari, Janela à esquerda, Clica em Favoritos, Rola para baixo.", "One step per line. E.g.: Open Safari, Window left, Click Favorites, Scroll down.")).font(.system(size: 11.5)).foregroundStyle(Sea.quiet)
    HStack {
      Button(tr("Usar aberturas e rolagens recentes", "Use recent openings and scrolls")) { commands = library.recent.joined(separator: "\n") }.disabled(library.recent.isEmpty).buttonStyle(SeaButton())
      Spacer()
      Button(tr("Aprovar e salvar", "Approve and save")) {
        let routine = Routine(name: name, commands: commands.components(separatedBy: .newlines))
        guard library.add(routine, using: parser) else {
          message = tr("Use um nome novo e de 1 a 12 passos locais. Não inclua ditado nem atalhos.", "Use a new name and 1 to 12 local steps. Leave out dictation and shortcuts.")
          return
        }
        name = ""
        commands = ""
        message = tr("Rotina salva neste Mac.", "Routine saved on this Mac.")
      }
      .buttonStyle(SeaButton(weight: .main))
    }
    saved(library.routines, empty: tr("Nenhuma rotina salva ainda.", "No saved routines yet."), name: \.name, detail: { $0.commands.joined(separator: ", ") }) { library.remove($0) }
  }

  @ViewBuilder private var corrections: some View {
    Text(tr("Escolha um app aberto. Ao ouvir “clica em” e o nome corrigido, o Rasante confere o botão e pergunta antes de agir.", "Choose an open app. When it hears “click” and the corrected name, Rasante checks the button and asks before acting.")).foregroundStyle(Sea.quiet).fixedSize(horizontal: false, vertical: true)
    let apps = NSWorkspace.shared.runningApplications.filter { $0.activationPolicy == .regular && $0.bundleIdentifier != nil }
    Pick(name: tr("Aplicativo", "App"), detail: nil, value: apps.first { $0.bundleIdentifier == appID }?.localizedName ?? tr("Escolha…", "Choose…")) {
      Picker(tr("Aplicativo", "App"), selection: $appID) { ForEach(apps, id: \.processIdentifier) { app in Text(app.localizedName ?? "").tag(app.bundleIdentifier ?? "") } }.pickerStyle(.inline).labelsHidden()
    }
    TextField(tr("Como o Rasante ouviu", "What Rasante heard"), text: $heard).modifier(SeaField())
    TextField(tr("Nome exato do botão", "Exact button name"), text: $label).modifier(SeaField())
    Button(tr("Salvar correção", "Save correction")) {
      guard library.add(LabelCorrection(appID: appID, spoken: heard, label: label)) else {
        message = tr("Confira o app e os nomes. Não use ações sensíveis nem repita uma correção.", "Check the app and the names. Don't use sensitive actions or repeat a correction.")
        return
      }
      heard = ""
      label = ""
      message = tr("Correção salva neste Mac.", "Correction saved on this Mac.")
    }
    .buttonStyle(SeaButton(weight: .main))
    .frame(maxWidth: .infinity, alignment: .trailing)
    saved(library.corrections, empty: tr("Nenhuma correção salva ainda.", "No saved corrections yet."), name: { tr("“\($0.spoken)” vira “\($0.label)”", "“\($0.spoken)” becomes “\($0.label)”") }, detail: \.appID) { library.remove($0) }
  }

  private func saved<Item>(_ items: [Item], empty: String, name: @escaping (Item) -> String, detail: @escaping (Item) -> String, remove: @escaping (Item) -> Void) -> some View {
    ScrollView {
      if items.isEmpty { Text(empty).foregroundStyle(Sea.quiet).frame(maxWidth: .infinity).padding(.top, 26) }
      Rows {
        ForEach(Array(items.enumerated()), id: \.offset) { _, item in
          HStack {
            Name(name(item), detail(item))
            Spacer()
            Button(tr("Remover", "Remove"), role: .destructive) { remove(item) }.buttonStyle(SeaButton())
          }
        }
      }
    }
    .frame(maxHeight: .infinity)
  }
}
