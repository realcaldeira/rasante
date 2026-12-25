import RasanteCore

extension Snapshot {
  private static let menu: [(role: String, label: String)] = [
    ("link", "Pular para o conteúdo"), ("button", "Abrir menu"), ("link", "Início"), ("link", "Painel"), ("link", "Equipe"), ("link", "Integrações"), ("link", "Planos"), ("link", "Novidades"),
    ("button", "Notificações, 3 novas"), ("button", "Perfil"), ("field", "Pesquisar no site"), ("button", "Salvar busca"), ("button", "Tema escuro"), ("button", "Atalhos do teclado"), ("button", "Fixar"), ("button", "Recolher"),
  ]
  private static let footer: [(role: String, label: String)] = [
    ("link", "Sobre nós"), ("link", "Trabalhe conosco"), ("link", "Política de privacidade"), ("link", "Termos de uso"), ("link", "Acessibilidade"), ("link", "Mapa do site"), ("link", "Fale conosco"), ("link", "Baixe o aplicativo"),
    ("field", "Seu e-mail para receber novidades"), ("button", "Assinar"), ("button", "Aceitar cookies"), ("text", "© 2026 Todos os direitos reservados"),
  ]
  private static let headlines = [
    "Feira de artesanato movimenta o bairro", "Chuva deve seguir no litoral", "Ciclovia será entregue em março", "Museu abre exposição de fotografia", "Time da casa vence fora", "Receita de bolo de milho",
    "Como arrumar a mesa de trabalho", "Cinco trilhas para o feriado", "Mercado reabre depois da reforma", "Concurso recebe inscrições",
  ]

  func amongOthers(_ count: Int = 200) -> Snapshot {
    let page = elements.first { $0.role == "text" }.map { $0.label.unicodeScalars.reduce(7) { ($0 * 31 + Int($1.value)) % 997 } } ?? 0
    let others = max(0, count - elements.count), before = others / 2
    func card(_ index: Int, on page: Int) -> [(role: String, label: String)] {
      let turn = index + page
      return [("text", "\(Self.headlines[turn % Self.headlines.count]), parte \(turn % 40 + 1)"), ("text", "há \(turn % 23 + 1) horas, \(turn * 7 % 90) comentários"), ("link", "Continuar lendo"), ("button", "Compartilhar")]
    }
    let top = Self.menu + (0..<count).flatMap { card($0, on: 0) }, bottom = (0..<count).flatMap { card($0, on: page) }
    let around = top.prefix(before) + bottom.prefix(max(0, others - before - Self.footer.count)) + Self.footer.prefix(others - before)
    let items = around.enumerated().map { ScreenElement(ref: 100_000 + $0.offset, role: $0.element.role, label: $0.element.label) }
    return Snapshot(appID: appID, appName: appName, windowTitle: windowTitle, elements: items[..<before] + elements + items[before...], isCut: isCut, goesOn: goesOn)
  }
}
