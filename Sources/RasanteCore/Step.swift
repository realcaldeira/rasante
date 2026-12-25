public enum ScrollDirection: String, Sendable {
  case up, down, left, right
}

/// O botão do mouse, ou quantas vezes ele é apertado.
public enum MouseClick: Equatable, Sendable {
  case single, double, right
}

public enum Step: Equatable, Sendable {
  case openApp(String)
  case click(String)
  /// Marca uma opção pelo nome. Uma caixa que já está marcada fica como está.
  case choose(String)
  case clickRef(Int, MouseClick = .single)
  /// Só mostra onde fica.
  case pointRef(Int, Mark = Mark())
  /// Os mesmos dois, achados na foto da tela.
  case clickAt(Spot)
  case pointAt(Spot, Mark = Mark())
  /// Arrasta de um lugar da foto e solta em outro.
  case drag(Spot, to: Spot)
  case fill(ref: Int, text: String)
  /// Preenche um campo pelo nome. replaces diz se é para trocar o que já estiver nele.
  case fillField(name: String, text: String, replaces: Bool)
  case type(String)
  case key(String)
  case scroll(ScrollDirection)
  /// Desenha por cima da tela, sem tocar em nada.
  case draw(Sketch)
  /// Tira da tela tudo que o Rasante desenhou.
  case clear
  /// Para de vigiar o que tinha sido pedido.
  case stopWatching
  case stop

  /// Só dá para fazer achando um nome na tela.
  var needsScreen: Bool {
    switch self {
    case .click, .choose, .fillField: true
    default: false
    }
  }

  var opensApp: Bool { if case .openApp = self { true } else { false } }

  var onlyShows: Bool {
    switch self {
    case .pointRef, .pointAt, .draw, .clear: true
    default: false
    }
  }
}
