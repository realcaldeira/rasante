public enum Verdict: Equatable, Sendable {
  case allow
  case confirm
  case block
}

/// Decide no código, e não no modelo, o que roda direto, o que pede confirmação e o que nunca roda.
public struct SafetyPolicy: Sendable {
  public init() {}

  public func blocks(app: String) -> Bool { Self.blockedApps.contains(app) }

  /// old é o texto que já está no campo a preencher. notices são os textos perto do botão.
  public func verdict(for step: Step, frontmostApp: String, windowTitle: String = "", replacing old: String = "", beside notices: [String] = []) -> Verdict {
    lazy var enterActs = enterActs(in: frontmostApp, windowTitle: windowTitle)
    switch step {
    // Nada disto toca no app da frente.
    case .stop, .openApp, .clear, .stopWatching:
      return .allow
    case _ where blocks(app: frontmostApp):
      return .block
    case .click(let name), .choose(let name):
      let label = Set(words(name)), symbols = name.filter { !$0.isWhitespace }
      let isPlainSymbol = !symbols.isEmpty && symbols.allSatisfy(Self.plainSymbols.contains)
      return !isPlainSymbol && isIrreversible(words(name)) && !isRecord(name) || label.isSubset(of: Self.plainAnswers) && warning(in: notices) != nil ? .confirm : .allow
    case .key(let key):
      guard let combo = KeyCombo(key) else { return .confirm }
      return combo == Self.lineBreak && (enterActs || warning(in: notices) != nil) || isIrreversible(combo) ? .confirm : .allow
    case .type(let text):
      return text.contains(where: \.isNewline) && enterActs ? .confirm : .allow
    case .fill(_, let text), .fillField(_, let text, _):
      return text.contains(where: \.isNewline) && enterActs || loses(old, to: text) ? .confirm : .allow
    case .clickAt(let spot):
      return verdict(for: .click(spot.name), frontmostApp: frontmostApp, windowTitle: windowTitle, beside: notices)
    case .drag(_, let goal):
      // O que é arrastado não faz nada; onde solta, sim. Soltar no Lixo é apagar, em qualquer das duas línguas.
      return goal.name.isEmpty ? .confirm : verdict(for: .click("mover move \(goal.name)"), frontmostApp: frontmostApp)
    case .scroll, .clickRef, .pointRef, .pointAt, .draw:
      return .allow
    }
  }

  func enterActs(in app: String, windowTitle: String) -> Bool {
    Self.appsWhereEnterActs.contains(app) || !Self.chatNames.isDisjoint(with: words(windowTitle))
  }

  /// O texto que faz de um "OK" uma decisão: diz que não tem volta, ou pergunta por algo que não tem.
  func warning(in notices: [String]) -> String? {
    notices.first { notice in
      let said = words(notice)
      return !Self.warnings.isDisjoint(with: said) || !said.isEmpty && notice.contains("?") && isIrreversible(said, among: Self.irreversibleWords)
    }
  }

  /// Um botão sem nome também conta: não dá para saber o que ele faz.
  private func isIrreversible(_ said: [String], among verbs: Set<String> = irreversibleOrders) -> Bool {
    let label = Set(said), risky = label.intersection(verbs)
    // "Novo pedido" só abre um formulário. Quem compra é o "Finalizar".
    let onlyOpens = risky.isSubset(of: Self.deals) && !label.isDisjoint(with: Self.openings) && !asksForADeed(said)
    return label.isEmpty || !risky.isEmpty && !onlyOpens || Self.waysToLoseWork.contains { $0.isSubset(of: label) }
      || Self.decisions.contains { !label.isDisjoint(with: $0.verbs) && !label.isDisjoint(with: $0.objects) } || said.count == 1 && Self.wholeOrders.contains(said[0])
  }

  private func asksForADeed(_ said: [String]) -> Bool {
    let start = said.drop(while: Self.articles.contains)
    guard let first = start.first else { return false }
    let isNew = Self.makers.contains(first) && zip(said, said.dropFirst()).contains { Self.news.contains($0) && Self.deals.contains($1) || Self.deals.contains($0) && Self.news.contains($1) }
    let isNoun = start.dropFirst().first.map(Self.genitives.contains) ?? false
    func isHarmless(_ word: String) -> Bool { Self.openings.contains(word) || Self.lookups.contains(word) || Self.deals.contains(word) || isNew && word == first }
    func isDeed(_ word: String) -> Bool { Self.recordOrders.contains(word) || word.count > 3 && ["ar", "er", "ir"].contains(where: word.hasSuffix) }
    return !isHarmless(first) && !isNoun || said.contains { !isHarmless($0) && isDeed($0) }
  }

  private func isRecord(_ name: String) -> Bool {
    let said = words(name), rest = said.dropFirst().drop(while: Self.numberSigns.contains), others = Array(rest.dropFirst())
    guard let kind = said.first, Self.records.contains(kind) || Self.verbLikeRecords.contains(kind) && others.isEmpty,
          let number = rest.first, number.count >= Self.shortestRecord, number.allSatisfy(\.isNumber) else { return false }
    return others.isEmpty || !isIrreversible(others) && Self.recordOrders.isDisjoint(with: others) && !startsWithAVerb(name, after: number)
  }

  private func startsWithAVerb(_ name: String, after number: String) -> Bool {
    let written = name.split { !$0.isLetter && !$0.isNumber }
    guard let place = written.firstIndex(where: { $0 == number }), let verb = written[(place + 1)...].first, verb.count > 3, ["ar", "er", "ir"].contains(where: fold(String(verb)).hasSuffix) else { return false }
    let isFullName = verb.first?.isUppercase == true && written[(place + 2)...].first?.first?.isUppercase == true
    return !isFullName
  }

  /// Com ⌘, estas teclas enviam, apagam ou encerram, seja qual for o resto do atalho: ⌥⇧⌘⌫ esvazia o Lixo sem perguntar.
  private func isIrreversible(_ combo: KeyCombo) -> Bool {
    combo == Self.sendMail || combo.modifiers.contains(.command) && Self.irreversibleKeys.contains(combo.keyCode)
  }

  /// Trocar um assunto ou uma busca é comum. Trocar um texto inteiro quase sempre é engano, e nem todo app desfaz.
  private func loses(_ old: String, to new: String) -> Bool {
    (old.count > Self.longestField || old.contains(where: \.isNewline)) && !new.contains(old)
  }

  /// Os botões de quantidade, de calculadora e de passar a página têm só um sinal no nome.
  private static let plainSymbols = Set("+-−–=×÷*/%,.…<>‹›«»←→↑↓")
  private static let plainAnswers: Set<String> = ["ok", "sim", "yes", "continuar", "continue", "prosseguir", "proceed", "aceitar", "accept", "concordo", "agree"]
  private static let warnings: Set<String> = [
    "certeza", "desfeita", "desfeito", "desfazer", "permanentemente", "irreversivel", "sure", "undone", "undo", "permanently", "irreversible",
  ]
  private static let longestField = 60
  private static let waysToLoseWork: [Set<String>] = [
    ["nao", "salvar"], ["sem", "salvar"], ["don", "save"], ["without", "saving"],
    // "Lixo" sozinho é só a pasta.
    ["mover", "lixo"], ["mover", "lixeira"], ["move", "trash"], ["move", "bin"],
  ]
  private static let irreversibleWords: Set<String> = [
    "enviar", "reenviar", "mandar", "excluir", "apagar", "deletar", "remover", "descartar", "esvaziar", "substituir", "sobrescrever",
    "desinstalar", "formatar", "redefinir", "pagar", "comprar", "transferir", "publicar", "postar", "assinar", "finalizar",
    "confirmar", "aprovar", "compra", "pedido", "pagamento", "pix", "encerrar", "limpar", "eliminar", "zerar", "doar", "contratar",
    "permitir", "autorizar", "instalar", "convidar", "estornar", "reembolsar", "cobrar", "emitir", "vender", "sacar", "depositar", "investir", "resgatar", "apostar", "encomendar", "reservar",
    "disparar", "notificar", "transmitir", "destruir", "banir", "expulsar", "demitir", "revogar", "resetar", "tweetar", "autorizo", "confirmo",
    "send", "submit", "delete", "remove", "discard", "erase", "empty", "replace", "overwrite", "uninstall", "reset", "pay", "buy",
    "purchase", "transfer", "publish", "post", "confirm", "approve", "checkout", "order", "merge", "deploy",
    "clear", "wipe", "destroy", "leave", "donate", "subscribe", "allow", "authorize", "grant", "install", "invite",
    "refund", "charge", "sell", "withdraw", "deposit", "invest", "bet", "tweet", "purge", "truncate", "ban", "kick", "revoke",
  ]
  private static let irreversibleOrders = withImperatives(irreversibleWords).union(["transfira", "invista"]).subtracting(["venda", "cobre"])
  private static let deals: Set<String> = ["compra", "pedido", "pagamento", "order", "purchase"]
  private static let openings: Set<String> = [
    "novo", "nova", "ver", "meu", "minha", "meus", "minhas", "abrir", "editar", "detalhes", "historico", "acompanhar", "buscar", "status",
    "new", "view", "my", "open", "edit", "details", "history", "track",
  ]
  private static let records: Set<String> = ["pedido", "compra"], verbLikeRecords: Set<String> = ["order", "purchase"]
  private static let recordActions: Set<String> = [
    "cancelar", "cancele", "recusar", "rejeitar", "aceitar", "estornar", "reembolsar", "devolver", "marcar", "arquivar", "faturar", "despachar", "entregar", "concluir",
    "fechar", "reabrir", "liberar", "bloquear", "cobrar", "trocar", "desistir", "repetir", "refazer", "renovar", "antecipar", "suspender",
    "cancel", "refund", "accept", "reject", "decline", "return", "archive", "void", "ship", "fulfill", "complete", "close", "mark", "release", "charge",
  ]
  private static let recordOrders = withImperatives(recordActions).union(["repita", "refaca"]).subtracting(["entregue"])
  private static let lookups: Set<String> = [
    "rastrear", "rastreie", "consultar", "consulte", "visualizar", "visualize", "mostrar", "mostre", "voltar", "volte", "avaliar", "avalie", "localizar", "localize", "baixar", "baixe",
    "onde", "qual", "quais", "como", "quando", "seu", "sua", "seus", "suas", "veja", "where", "back", "show", "see", "your",
  ]
  private static let makers: Set<String> = [
    "fazer", "faca", "criar", "crie", "iniciar", "inicie", "comecar", "comece", "adicionar", "adicione", "incluir", "inclua", "cadastrar", "cadastre", "create", "start", "make", "add",
  ]
  private static let news: Set<String> = ["novo", "nova", "new"], genitives: Set<String> = ["do", "da", "dos", "das", "de", "of"]
  private static let articles: Set<String> = ["o", "a", "os", "as", "um", "uma", "the", "an"]

  private static func withImperatives(_ verbs: Set<String>) -> Set<String> {
    verbs.union(verbs.compactMap { verb in
      let stem = String(verb.dropLast(2))
      switch verb.suffix(2) {
      case "ar" where stem.hasSuffix("c"): return stem.dropLast() + "que"
      case "ar" where stem.hasSuffix("g"): return stem + "ue"
      case "ar": return stem + "e"
      case "er", "ir": return stem + "a"
      default: return nil
      }
    })
  }

  private static let numberSigns: Set<String> = ["n", "no", "nº", "numero", "number"]
  private static let shortestRecord = 3
  /// "Cancelar" sozinho não faz nada. "Cancelar assinatura" faz.
  private static let decisions: [(verbs: Set<String>, objects: Set<String>)] = [
    (withImperatives(["cancelar", "fechar", "desativar", "sair", "cancel", "close", "deactivate"]),
     ["conta", "assinatura", "plano", "reserva", "inscricao", "grupo", "account", "subscription", "plan", "booking", "group"]),
    (withImperatives(["concluir", "completar", "efetuar", "efetivar", "renovar", "ativar", "aceitar", "complete", "finish", "renew", "activate", "upgrade", "accept"]),
     ["reserva", "assinatura", "inscricao", "matricula", "contrato", "plano", "proposta", "oferta", "emprestimo", "booking", "reservation", "subscription", "enrollment", "contract", "plan", "proposal", "offer", "loan"]),
    (withImperatives(["cancelar", "desmarcar", "cancel"]),
     ["consulta", "viagem", "agendamento", "passagem", "voo", "evento", "reuniao", "contrato", "matricula", "appointment", "trip", "flight", "event", "meeting", "contract"]),
    (withImperatives(["gerar", "generate"]), ["cobranca", "boleto", "invoice"]),
    (withImperatives(["restaurar", "restore"]), ["backup", "versao", "version"]),
    (withImperatives(["reverter", "revert"]), ["alteracoes", "mudancas", "changes"]),
    (["tornar", "torne", "make"], ["publico", "publica", "public"]),
    (withImperatives(["compartilhar", "share"]), ["todos", "everyone"]),
    (["sair", "saia", "sign", "log"], ["todas", "todos", "all"]),
    (["ligar", "ligue", "call"], ["agora", "para", "now"]),
    (withImperatives(["iniciar", "comecar", "start"]), ["chamada", "ligacao", "transmissao", "call", "stream"]),
    (["pedir", "peca", "book"], ["agora", "now"]),
    (withImperatives(["desligar", "reiniciar", "shut", "restart"]), ["computador", "computer", "mac", "pc", "down"]),
    (["drop"], ["table", "database"]), (["force"], ["push"]), (["go"], ["live"]),
  ]
  private static let wholeOrders: Set<String> = ["desligar", "reiniciar", "restart", "reboot", "shutdown", "call"]
  private static let lineBreak = KeyCombo("return")
  private static let sendMail = KeyCombo("cmd+shift+d")
  private static let irreversibleKeys = Set(["return", "delete", "forwarddelete", "q"].compactMap { KeyCombo($0)?.keyCode })
  /// Neles, Enter envia a mensagem ou roda o comando. O último é o Cursor.
  private static let appsWhereEnterActs: Set<String> = [
    "net.whatsapp.WhatsApp", "com.apple.MobileSMS", "ru.keepcoder.Telegram", "com.tinyspeck.slackmacgap",
    "com.microsoft.teams2", "com.hnc.Discord", "us.zoom.xos",
    "com.apple.Terminal", "com.googlecode.iterm2", "dev.warp.Warp-Stable", "com.mitchellh.ghostty", "net.kovidgoyal.kitty",
    "org.alacritty", "com.github.wez.wezterm", "co.zeit.hyper", "com.microsoft.VSCode", "com.todesktop.230313mzl4w4u92",
  ]
  /// As mesmas conversas abertas no navegador, pelo título da janela.
  private static let chatNames: Set<String> = [
    "whatsapp", "messenger", "telegram", "slack", "teams", "discord", "signal", "instagram", "facebook", "chat",
    "mensagens", "messages", "messaging",
  ]
  private static let blockedApps: Set<String> = [
    "com.apple.Passwords", "com.apple.keychainaccess", "com.1password.1password", "com.agilebits.onepassword7",
    "com.bitwarden.desktop", "org.keepassxc.keepassxc",
  ]
}
