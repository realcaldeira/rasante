import Testing
@testable import RasanteCore

struct SafetyPolicyTests {
  let policy = SafetyPolicy()
  let notes = "com.apple.Notes"

  @Test(arguments: ["Enviar", "Enviar convite", "Excluir", "Apagar tudo", "Pagar agora", "Publicar", "Send", "Delete", "Esvaziar Lixo",
                    "Mover para o Lixo", "Mover para a Lixeira", "Move to Trash"])
  func asksBeforeClickingWhatCannotBeUndone(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .confirm)
  }

  @Test(arguments: ["Não Salvar", "Don’t Save", "Sair sem salvar", "Substituir", "Finalizar compra", "Fazer Pix", "Confirmar", "Desinstalar", "Merge pull request",
                    "Encerrar conta", "Limpar histórico", "Cancelar assinatura", "Desativar conta", "Close account", "Leave group",
                    "Fazer pedido", "Pedido", "Finalizar novo pedido", "Ver e enviar pedido", "Place order"])
  func asksBeforeClicksThatLoseWorkOrCloseADeal(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .confirm)
  }

  /// Uma página pode mandar clicar neles.
  @Test(arguments: ["Permitir", "Autorizar acesso", "Instalar", "Allow", "Convidar"])
  func asksBeforeGivingAccessToSomeone(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .confirm)
  }

  /// Sem nome não dá para saber o que o botão faz.
  @Test(arguments: ["", " ", "🗑", "✓", "+ 🗑"]) func asksBeforeClickingAButtonWithNoName(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .confirm)
  }

  /// Os botões de quantidade de uma loja e os de uma calculadora: cada um pedia licença.
  @Test(arguments: ["+", "−", "-", "=", "×", "÷", ",", "...", "›", " + "]) func aPlainSymbolIsAName(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .allow)
    #expect(policy.verdict(for: .click(label), frontmostApp: notes, beside: ["Isto não pode ser desfeito."]) == .confirm)
  }

  @Test(arguments: ["Salvar", "Pagamentos", "Enviados", "Cancelar", "Fechar", "Conta", "Desativar microfone", "Lixo",
                    "Novo pedido", "Ver pedido", "Detalhes da compra", "Histórico de pagamento", "New order"])
  func allowsHarmlessClicks(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .allow)
  }

  @Test(arguments: ["Pedido 940", "Pedido nº 940", "Pedido #12345", "Pedido 981, Ana Lima, 23/12/2026", "Compra 20481", "Order #1234"])
  func aNumberedOrderIsJustARecordToOpen(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .allow)
  }

  @Test(arguments: ["Pedido 940: cancelar", "Pedido 940 Cancelar", "Pedido 940, aceitar", "Pedido 940: recusar", "Pedido 940: estornar", "Compra 20481: reembolsar",
                    "Pedido 940: marcar como entregue", "Pedido 940, Ana Lima, cancelar", "Order 1234: refund", "Order #1234 Cancel"])
  func aNumberedOrderWithAnActionStillAsks(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .confirm)
  }

  @Test(arguments: ["Pedido 940, pronto para retirar", "Pedido 940, Omar Souza", "Pedido 940, entrega amanhã", "Pedido 940 aguardando"])
  func whatIsWrittenAboutAnOrderIsNotAnAction(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .allow)
  }

  @Test(arguments: ["Fazer pedido 940", "Finalizar pedido 940", "Pedido 940: finalizar", "Pagar pedido 940", "Excluir pedido 940", "Cancelar pedido 940", "Pedido 2", "Pedido de 940 reais",
                    "Pedido 940? Confirmar", "Pagamento 940", "Order 2 pizzas", "Order 100 units", "Purchase 100 credits"])
  func aNumberDoesNotMakeADealHarmless(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .confirm)
  }

  @Test(arguments: ["Cancelar pedido", "Cancelar meu pedido", "Cancelar minha compra", "Ver e cancelar pedido", "Estornar minha compra", "Reembolsar minha compra", "Devolver meu pedido",
                    "Devolver minha compra", "Trocar meu pedido", "Aceitar novo pedido", "Aceitar nova compra", "Recusar novo pedido", "Concluir minha compra", "Concluir meu pedido",
                    "Fechar meu pedido", "Repetir meu pedido", "Refazer meu pedido", "Fazer meu pedido", "Pagar meu pedido", "Finalizar minha compra", "Confirme meu pedido",
                    "Conclua minha compra", "Cancele meu pedido", "Aceite novo pedido", "Cancel my order", "Refund my purchase", "Accept new order", "Decline new order", "Place my order",
                    "Complete my purchase", "Fazer pedido", "Place order", "Antecipar meu pagamento", "Antecipe meu pagamento", "Parcelar minha compra", "Renove minha compra",
                    "Agendar novo pagamento", "Meu pedido: cancele", "Meu pedido, conclua", "Repeat my order", "Desistir do meu pedido", "Fazer pedido como novo cliente", "Concluir reserva", "Finalizar inscrição"])
  func sayingWhoseTheDealIsDoesNotMakeAnActionHarmless(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .confirm)
  }

  @Test(arguments: ["Compre agora", "Assine já", "Pague com cartão", "Doe agora", "Finalize sua compra", "Confirme seu pedido", "Exclua a conta", "Envie agora", "Publique", "Apague tudo",
                    "Remova o item", "Transfira agora", "Contrate agora", "Cancele sua assinatura", "Permita o acesso"])
  func anOrderInTheImperativeAsksTheSame(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .confirm)
  }

  @Test(arguments: ["Novo pedido", "Nova compra", "Meus pedidos", "Meu pedido", "Minha compra", "Editar pedido", "Ver pedido", "Ver meu pedido", "Buscar pedido", "Abrir pedido",
                    "Status do pedido", "Status do meu pedido", "Acompanhar pedido", "Acompanhar meu pedido", "Rastrear meu pedido", "Avaliar minha compra", "Voltar para meu pedido",
                    "Onde está meu pedido?", "Entrega do meu pedido", "Detalhes da compra", "Histórico de pagamento", "Track my order", "View my order", "New order", "Criar novo pedido",
                    "Fazer novo pedido", "Pedido 981", "Pedido 981, Ana Lima, 23/12/2026", "Baixar comprovante do meu pagamento", "Código do meu pedido", "Fazer um novo pedido", "Criar pedido novo",
                    "Iniciar nova compra", "Pedido 981, entregue", "Ver pedido da Ana Lima", "Buscar pedido por nome", "Meu pedido chegou", "Compras", "Enviado", "Assinantes", "Postagens",
                    "Pagos", "Confirmados", "Assinado por Ana", "Entregue", "Compartilhado"])
  func whatOnlyOpensOrTellsAboutADealDoesNotAsk(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .allow)
  }

  @Test(arguments: ["Estornar", "Reembolsar", "Cobrar", "Cobrar cliente", "Gerar cobrança", "Gerar boleto", "Emitir boleto", "Emitir nota", "Vender", "Sell", "Sacar", "Withdraw",
                    "Depositar", "Investir", "Resgatar", "Apostar", "Aposte agora", "Aceitar proposta", "Autorizo", "Confirmo", "Pedir agora", "Peça agora", "Encomendar", "Reservar agora",
                    "Reserve já", "Book now", "Renovar assinatura", "Ativar plano", "Upgrade plan", "Disparar campanha", "Notificar todos", "Compartilhar com todos", "Tornar público",
                    "Make public", "Transmitir ao vivo", "Go live", "Tweet", "Ligar agora", "Ligar para Ana Lima", "Iniciar chamada", "Destruir", "Purge", "Drop table", "Truncate",
                    "Force push", "Restaurar backup", "Restaurar esta versão", "Reverter alterações", "Banir", "Expulsar", "Demitir", "Revogar acesso", "Revoke", 
                    "Sair de todas as sessões", "Sign out of all devices", "Cancelar consulta", "Cancele a viagem", "Cancelar reunião", "Cancel flight",
                    "Desligar computador", "Desligar", "Reiniciar", "Reiniciar…", "Restart", "Shut Down", "Resetar", "Ver e adiar meu pedido", "Criar novo pedido e cancelar o antigo",
                    "Conclua sua reserva", "Pedido 981: repita", "Pedido 981: conclua"])
  func whatTouchesMoneyOtherPeopleOrAccessAsks(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .confirm)
  }

  @Test(arguments: ["O meu pedido", "Concluir tarefa", "Responder", "Encaminhar", "Share", "Compartilhar", "Bloquear", "Aplicar", "Aceitar", "Recusar", "Concluir", "Upgrade", "Vendas",
                    "Nova venda", "Venda 981", "Cobranças", "Notas emitidas", "Notificações", "Reservas", "Minhas reservas", "Investimentos", "Resgates", "Depósitos", "Assistir ao vivo",
                    "Ligar Bluetooth", "Desligar o som", "Fechar evento", "Fechar reunião", "Alterar foto", "Mostrar senha", "Trocar senha", "Esqueci minha senha", "Plano de estudos", "Aceitar cookies",
                    "Aceitar convite", "Restaurar janela", "Chamadas", "Call history", "Reiniciar vídeo", "Agenda", "Todas as sessões", "Consultas", "Viagens", "O que o seguro cobre",
                    "Backup", "Publicações", "Transmissões", "Senhas"])
  func whatOnlyLooksLikeOneOfThoseDoesNotAsk(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .allow)
  }

  @Test func anInvitationNextToAnAnswerIsNotAWarning() {
    #expect(policy.warning(in: ["Assine já?"]) == nil)
    #expect(policy.warning(in: ["Deseja estornar esta compra?"]) != nil)
  }

  @Test(arguments: ["Cancelar: Pedido 981", "Remova: Pedido 981", "Confirme: pedido", "Estornar: Pagamento 981", "Finalize: compra", "Repetir último: pedido", "Bruno Reis: Pedido", "Bruno Reis: Fazer pedido"])
  func aDealAfterAColonStillAsks(label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes) == .confirm)
  }

  @Test(arguments: ["cmd+return", "cmd+shift+d", "cmd+delete", "cmd+q", "command+enter", "Shift+Cmd+D", "tecla estranha",
                    "cmd+option+shift+delete", "cmd+forwarddelete", "cmd+option+shift+q", "cmd+shift+return"])
  func asksBeforeShortcutsThatSendDeleteOrQuit(key: String) {
    #expect(policy.verdict(for: .key(key), frontmostApp: notes) == .confirm)
  }

  /// Num terminal, Enter roda o que estiver escrito. O VS Code tem um dentro dele.
  @Test(arguments: [Step.type("rm -rf ~/projetos\n"), .key("return")], ["com.apple.Terminal", "com.googlecode.iterm2", "com.microsoft.VSCode"])
  func asksBeforeRunningACommandInATerminal(step: Step, app: String) {
    #expect(policy.verdict(for: step, frontmostApp: app) == .confirm)
  }

  @Test func returnSendsOnlyInChatApps() {
    #expect(policy.verdict(for: .key("return"), frontmostApp: "net.whatsapp.WhatsApp") == .confirm)
    #expect(policy.verdict(for: .key("return"), frontmostApp: notes) == .allow)
  }

  @Test(arguments: ["(3) WhatsApp - Google Chrome", "geral (Canal) - Acme - Slack", "Mensagens | LinkedIn", "(2) Facebook"])
  func returnAlsoSendsInAChatOpenInTheBrowser(title: String) {
    #expect(policy.verdict(for: .key("return"), frontmostApp: "com.google.Chrome", windowTitle: title) == .confirm)
  }

  @Test func returnOnlySearchesInTheRestOfTheBrowser() {
    #expect(policy.verdict(for: .key("return"), frontmostApp: "com.google.Chrome", windowTitle: "farmácia - Pesquisa Google") == .allow)
  }

  @Test func asksBeforeReplacingALongText() {
    let list = "Lista da semana: arroz, feijão, café, leite, pão e as frutas da feira de sábado."
    func verdict(_ text: String, replacing old: String) -> Verdict {
      policy.verdict(for: .fill(ref: 1, text: text), frontmostApp: notes, replacing: old)
    }
    #expect(verdict("comprar leite", replacing: list) == .confirm)
    #expect(verdict("comprar leite", replacing: "ovos\npão") == .confirm)
    #expect(verdict(list + "\ncomprar leite", replacing: list) == .allow)
    #expect(verdict("Reunião de sexta", replacing: "Reunião") == .allow)
  }

  @Test func typedLineBreakSendsInChatApps() {
    #expect(policy.verdict(for: .type("oi\n"), frontmostApp: "net.whatsapp.WhatsApp") == .confirm)
  }

  @Test(arguments: [Step.click("Salvar"), .type("oi"), .key("cmd+s"), .scroll(.down)])
  func neverTouchesPasswordManagers(step: Step) {
    #expect(policy.verdict(for: step, frontmostApp: "com.apple.Passwords") == .block)
  }

  @Test func alwaysAllowsStopping() {
    #expect(policy.verdict(for: .stop, frontmostApp: "com.apple.Passwords") == .allow)
  }

  /// "OK" não diz nada sozinho: quem diz é o aviso ao lado dele.
  @Test(arguments: ["Tem certeza que deseja excluir 3 itens?", "Esta ação não pode ser desfeita.", "Os arquivos serão apagados permanentemente.",
                    "Enviar para todos?", "This can’t be undone.", "Are you sure?"], ["OK", "Sim", "Continuar", "Yes"])
  func asksBeforeAPlainAnswerToAWarning(notice: String, label: String) {
    #expect(policy.verdict(for: .click(label), frontmostApp: notes, beside: ["Foto 12", notice]) == .confirm)
  }

  @Test(arguments: ["Arquivo salvo.", "Quer salvar as alterações?", "Seu pedido foi recebido.", "Como excluir uma conta"])
  func aPlainAnswerToSomethingHarmlessGoesOn(notice: String) {
    #expect(policy.verdict(for: .click("OK"), frontmostApp: notes, beside: [notice]) == .allow)
  }

  @Test func otherButtonsNextToAWarningGoOn() {
    #expect(policy.verdict(for: .click("Cancelar"), frontmostApp: notes, beside: ["Tem certeza?"]) == .allow)
    #expect(policy.verdict(for: .click("Salvar"), frontmostApp: notes, beside: ["Tem certeza?"]) == .allow)
  }

  /// Num aviso, Enter aperta o botão principal.
  @Test func asksBeforeReturnAnswersAWarning() {
    #expect(policy.verdict(for: .key("return"), frontmostApp: notes, beside: ["Tem certeza que deseja excluir?"]) == .confirm)
    #expect(policy.verdict(for: .key("escape"), frontmostApp: notes, beside: ["Tem certeza que deseja excluir?"]) == .allow)
  }
}
