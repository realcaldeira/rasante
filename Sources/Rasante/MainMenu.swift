import AppKit

/// A barra de menus do app. Sem o menu Editar, um app não entende nem ⌘V.
@MainActor enum MainMenu {
  static func make(settings: Selector, target: AnyObject?) -> NSMenu {
    let app = NSMenu(title: "Rasante")
    app.addItem(withTitle: "Ajustes…", action: settings, keyEquivalent: ",").target = target
    app.addItem(.separator())
    app.addItem(withTitle: "Ocultar Rasante", action: #selector(NSApplication.hide(_:)), keyEquivalent: "h")
    app.addItem(withTitle: "Sair do Rasante", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
    let edit = NSMenu(title: "Editar")
    edit.addItem(withTitle: "Recortar", action: #selector(NSText.cut(_:)), keyEquivalent: "x")
    edit.addItem(withTitle: "Copiar", action: #selector(NSText.copy(_:)), keyEquivalent: "c")
    edit.addItem(withTitle: "Colar", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
    edit.addItem(withTitle: "Selecionar Tudo", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
    let window = NSMenu(title: "Janela")
    window.addItem(withTitle: "Fechar", action: #selector(NSWindow.performClose(_:)), keyEquivalent: "w")
    window.addItem(withTitle: "Minimizar", action: #selector(NSWindow.performMiniaturize(_:)), keyEquivalent: "m")
    let bar = NSMenu()
    for menu in [app, edit, window] {
      let item = NSMenuItem()
      item.submenu = menu
      bar.addItem(item)
    }
    return bar
  }
}
