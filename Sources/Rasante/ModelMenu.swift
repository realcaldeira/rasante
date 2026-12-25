import AppKit
import RasanteCore

@MainActor final class ModelMenu: NSObject, NSMenuDelegate {
  private final class Pick: NSObject {
    let choice: ModelChoice
    init(_ choice: ModelChoice) { self.choice = choice }
  }

  private let settings: SettingsModel
  private let onMissingAccount: () -> Void

  init(settings: SettingsModel, onMissingAccount: @escaping () -> Void) {
    self.settings = settings
    self.onMissingAccount = onMissingAccount
  }

  func item() -> NSMenuItem {
    let item = NSMenuItem(title: tr("Modelo da IA", "AI model"), action: nil, keyEquivalent: ""), menu = NSMenu(title: tr("Modelo da IA", "AI model"))
    menu.delegate = self
    menuNeedsUpdate(menu)
    item.submenu = menu
    return item
  }

  func menuNeedsUpdate(_ menu: NSMenu) {
    menu.removeAllItems()
    for provider in Provider.allCases {
      menu.addItem(.sectionHeader(title: provider.name))
      if settings.accounts[provider] == SettingsModel.Account.none {
        menu.addItem(item(tr("Entrar…", "Sign in…"), ModelChoice(provider)))
        continue
      }
      menu.addItem(item(tr("Automático", "Automatic"), ModelChoice(provider)))
      for model in provider.models { menu.addItem(item(model.name, ModelChoice(provider, model: model.id), detail: model.detail)) }
    }
  }

  private func item(_ title: String, _ choice: ModelChoice, detail: String? = nil) -> NSMenuItem {
    let item = NSMenuItem(title: title, action: #selector(pick), keyEquivalent: "")
    item.target = self
    item.representedObject = Pick(choice)
    item.state = settings.choice == choice && settings.account != .none ? .on : .off
    item.toolTip = detail
    return item
  }

  @objc func pick(_ item: NSMenuItem) {
    guard let choice = (item.representedObject as? Pick)?.choice else { return }
    settings.choice = choice
    if settings.account == .none { onMissingAccount() }
  }
}
