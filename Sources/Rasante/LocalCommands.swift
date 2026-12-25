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
      Picker("Tipo", selection: $tab) {
        Text("Rotinas").tag(0)
        Text("Correções de voz").tag(1)
      }
      .labelsHidden().pickerStyle(.segmented).onChange(of: tab) { message = "" }
      if tab == 0 { routines } else { corrections }
      HStack {
        Text(message).font(.callout).foregroundStyle(.secondary)
        Spacer()
        Button("Concluir") { dismiss() }.keyboardShortcut(.cancelAction)
      }
    }
    .padding(20).frame(width: 500, height: 480)
  }

  private var routines: some View {
    Group {
      Text("Diga “rotina” e o nome salvo. Revise cada passo antes de aprovar.")
      TextField("Nome da rotina", text: $name)
      Text("Um passo por linha. Ex.: Abre o Safari, Janela à esquerda, Clica em Favoritos, Rola para baixo.").font(.callout)
      TextEditor(text: $commands).frame(height: 92).border(.quaternary).accessibilityLabel("Passos da rotina")
      HStack {
        Button("Usar aberturas e rolagens recentes") { commands = library.recent.joined(separator: "\n") }.disabled(library.recent.isEmpty)
        Spacer()
        Button("Aprovar e salvar") {
          let routine = Routine(name: name, commands: commands.components(separatedBy: .newlines))
          guard library.add(routine, using: parser) else {
            message = "Use um nome novo e de 1 a 12 passos locais. Não inclua ditado nem atalhos."
            return
          }
          name = ""
          commands = ""
          message = "Rotina salva neste Mac."
        }
      }
      List(library.routines, id: \.key) { routine in
        HStack {
          VStack(alignment: .leading) {
            Text(routine.name).bold()
            Text(routine.commands.joined(separator: " → ")).font(.caption)
          }
          Spacer()
          Button("Remover", role: .destructive) { library.remove(routine) }
        }
      }
    }
  }

  private var corrections: some View {
    Group {
      Text("Escolha um app aberto. Ao ouvir “clica em” e o nome corrigido, o Rasante confere o botão e pergunta antes de agir.")
      Picker("Aplicativo", selection: $appID) {
        Text("Escolha…").tag("")
        ForEach(NSWorkspace.shared.runningApplications.filter { $0.activationPolicy == .regular && $0.bundleIdentifier != nil }, id: \.processIdentifier) { app in
          Text(app.localizedName ?? "").tag(app.bundleIdentifier ?? "")
        }
      }
      TextField("Como o Rasante ouviu", text: $heard)
      TextField("Nome exato do botão", text: $label)
      Button("Salvar correção") {
        guard library.add(LabelCorrection(appID: appID, spoken: heard, label: label)) else {
          message = "Confira o app e os nomes. Não use ações sensíveis nem repita uma correção."
          return
        }
        heard = ""
        label = ""
        message = "Correção salva neste Mac."
      }
      List(Array(library.corrections.enumerated()), id: \.offset) { _, correction in
        HStack {
          VStack(alignment: .leading) {
            Text("\(correction.spoken) → \(correction.label)")
            Text(correction.appID).font(.caption)
          }
          Spacer()
          Button("Remover", role: .destructive) { library.remove(correction) }
        }
      }
    }
  }
}
