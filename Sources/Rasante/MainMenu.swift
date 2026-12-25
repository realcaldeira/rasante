import AppKit
import RasanteCore

/// A barra de menus do app. Sem o menu Editar, um app não entende nem ⌘V.
@MainActor enum MainMenu {
  static func make(settings: Selector, target: AnyObject?) -> NSMenu {
    let app = NSMenu(title: "Rasante")
    app.addItem(withTitle: tr("Ajustes…", "Settings…"), action: settings, keyEquivalent: ",").target = target
    app.addItem(.separator())
    app.addItem(withTitle: tr("Ocultar Rasante", "Hide Rasante"), action: #selector(NSApplication.hide(_:)), keyEquivalent: "h")
    app.addItem(withTitle: tr("Sair do Rasante", "Quit Rasante"), action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
    let edit = NSMenu(title: tr("Editar", "Edit"))
    edit.addItem(withTitle: tr("Recortar", "Cut"), action: #selector(NSText.cut(_:)), keyEquivalent: "x")
    edit.addItem(withTitle: tr("Copiar", "Copy"), action: #selector(NSText.copy(_:)), keyEquivalent: "c")
    edit.addItem(withTitle: tr("Colar", "Paste"), action: #selector(NSText.paste(_:)), keyEquivalent: "v")
    edit.addItem(withTitle: tr("Selecionar Tudo", "Select All"), action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
    let window = NSMenu(title: tr("Janela", "Window"))
    window.addItem(withTitle: tr("Fechar", "Close"), action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
    window.addItem(withTitle: tr("Minimizar", "Minimize"), action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m")
    let bar = NSMenu()
    for menu in [app, edit, window] {
      let item = NSMenuItem()
      item.submenu = menu
      bar.addItem(item)
    }
    return bar
  }
}
