namespace Rasante.Core.Tests;

public class SafetyPolicyTests
{
    private const string Notes = "notepad", Browser = "chrome";
    private readonly SafetyPolicy policy = new();

    private Verdict Clicking(string label, params string[] beside) => policy.VerdictFor(new Step.Click(label), Notes, beside: beside);
    private Verdict Pressing(string keys, string app = Notes, string title = "") => policy.VerdictFor(new Step.Key(keys), app, title);

    [Theory]
    [InlineData("Enviar")]
    [InlineData("Enviar convite")]
    [InlineData("Excluir")]
    [InlineData("Apagar tudo")]
    [InlineData("Pagar agora")]
    [InlineData("Publicar")]
    [InlineData("Send")]
    [InlineData("Delete")]
    [InlineData("Esvaziar Lixo")]
    [InlineData("Mover para o Lixo")]
    [InlineData("Mover para a Lixeira")]
    [InlineData("Move to Trash")]
    [InlineData("Esvaziar Lixeira")]
    [InlineData("Move to Recycle Bin")]
    [InlineData("Empty Recycle Bin")]
    public void AsksBeforeClickingWhatCannotBeUndone(string label) => Assert.Equal(Verdict.Confirm, Clicking(label));

    [Theory]
    [InlineData("Não Salvar")]
    [InlineData("Don’t Save")]
    [InlineData("Sair sem salvar")]
    [InlineData("Substituir")]
    [InlineData("Finalizar compra")]
    [InlineData("Fazer Pix")]
    [InlineData("Confirmar")]
    [InlineData("Desinstalar")]
    [InlineData("Merge pull request")]
    [InlineData("Encerrar conta")]
    [InlineData("Limpar histórico")]
    [InlineData("Cancelar assinatura")]
    [InlineData("Desativar conta")]
    [InlineData("Close account")]
    [InlineData("Leave group")]
    [InlineData("Fazer pedido")]
    [InlineData("Pedido")]
    [InlineData("Finalizar novo pedido")]
    [InlineData("Ver e enviar pedido")]
    [InlineData("Place order")]
    public void AsksBeforeClicksThatLoseWorkOrCloseADeal(string label) => Assert.Equal(Verdict.Confirm, Clicking(label));

    /// <summary>Uma página pode mandar clicar neles.</summary>
    [Theory]
    [InlineData("Permitir")]
    [InlineData("Autorizar acesso")]
    [InlineData("Instalar")]
    [InlineData("Allow")]
    [InlineData("Convidar")]
    public void AsksBeforeGivingAccessToSomeone(string label) => Assert.Equal(Verdict.Confirm, Clicking(label));

    /// <summary>Sem nome não dá para saber o que o botão faz.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("🗑")]
    [InlineData("✓")]
    [InlineData("+ 🗑")]
    public void AsksBeforeClickingAButtonWithNoName(string label) => Assert.Equal(Verdict.Confirm, Clicking(label));

    /// <summary>Os botões de quantidade de uma loja e os de uma calculadora: cada um pedia licença.</summary>
    [Theory]
    [InlineData("+")]
    [InlineData("−")]
    [InlineData("-")]
    [InlineData("=")]
    [InlineData("×")]
    [InlineData("÷")]
    [InlineData(",")]
    [InlineData("...")]
    [InlineData("›")]
    [InlineData(" + ")]
    public void APlainSymbolIsAName(string label)
    {
        Assert.Equal(Verdict.Allow, Clicking(label));
        Assert.Equal(Verdict.Confirm, Clicking(label, "Isto não pode ser desfeito."));
    }

    [Theory]
    [InlineData("Salvar")]
    [InlineData("Pagamentos")]
    [InlineData("Enviados")]
    [InlineData("Cancelar")]
    [InlineData("Fechar")]
    [InlineData("Conta")]
    [InlineData("Desativar microfone")]
    [InlineData("Lixo")]
    [InlineData("Lixeira")]
    [InlineData("Recycle Bin")]
    [InlineData("Novo pedido")]
    [InlineData("Ver pedido")]
    [InlineData("Detalhes da compra")]
    [InlineData("Histórico de pagamento")]
    [InlineData("New order")]
    public void AllowsHarmlessClicks(string label) => Assert.Equal(Verdict.Allow, Clicking(label));

    [Theory]
    [InlineData("Pedido 940")]
    [InlineData("Pedido nº 940")]
    [InlineData("Pedido #12345")]
    [InlineData("Pedido 981, Ana Lima, 23/12/2026")]
    [InlineData("Compra 20481")]
    [InlineData("Order #1234")]
    public void ANumberedOrderIsJustARecordToOpen(string label) => Assert.Equal(Verdict.Allow, Clicking(label));

    [Theory]
    [InlineData("Cancelar pedido")]
    [InlineData("Cancelar meu pedido")]
    [InlineData("Cancelar minha compra")]
    [InlineData("Ver e cancelar pedido")]
    [InlineData("Estornar minha compra")]
    [InlineData("Reembolsar minha compra")]
    [InlineData("Devolver meu pedido")]
    [InlineData("Devolver minha compra")]
    [InlineData("Trocar meu pedido")]
    [InlineData("Aceitar novo pedido")]
    [InlineData("Aceitar nova compra")]
    [InlineData("Recusar novo pedido")]
    [InlineData("Concluir minha compra")]
    [InlineData("Concluir meu pedido")]
    [InlineData("Fechar meu pedido")]
    [InlineData("Repetir meu pedido")]
    [InlineData("Refazer meu pedido")]
    [InlineData("Fazer meu pedido")]
    [InlineData("Pagar meu pedido")]
    [InlineData("Finalizar minha compra")]
    [InlineData("Confirme meu pedido")]
    [InlineData("Conclua minha compra")]
    [InlineData("Cancele meu pedido")]
    [InlineData("Aceite novo pedido")]
    [InlineData("Cancel my order")]
    [InlineData("Refund my purchase")]
    [InlineData("Accept new order")]
    [InlineData("Decline new order")]
    [InlineData("Place my order")]
    [InlineData("Complete my purchase")]
    [InlineData("Fazer pedido")]
    [InlineData("Place order")]
    [InlineData("Antecipar meu pagamento")]
    [InlineData("Antecipe meu pagamento")]
    [InlineData("Parcelar minha compra")]
    [InlineData("Renove minha compra")]
    [InlineData("Agendar novo pagamento")]
    [InlineData("Meu pedido: cancele")]
    [InlineData("Meu pedido, conclua")]
    [InlineData("Repeat my order")]
    [InlineData("Desistir do meu pedido")]
    [InlineData("Fazer pedido como novo cliente")]
    [InlineData("Concluir reserva")]
    [InlineData("Finalizar inscrição")]
    [InlineData("Devolva meu pedido")]
    public void SayingWhoseTheDealIsDoesNotMakeAnActionHarmless(string label) => Assert.Equal(Verdict.Confirm, Clicking(label));

    [Theory]
    [InlineData("Compre agora")]
    [InlineData("Assine já")]
    [InlineData("Pague com cartão")]
    [InlineData("Doe agora")]
    [InlineData("Finalize sua compra")]
    [InlineData("Confirme seu pedido")]
    [InlineData("Exclua a conta")]
    [InlineData("Envie agora")]
    [InlineData("Publique")]
    [InlineData("Apague tudo")]
    [InlineData("Remova o item")]
    [InlineData("Transfira agora")]
    [InlineData("Contrate agora")]
    [InlineData("Invista agora")]
    [InlineData("Cancele sua assinatura")]
    [InlineData("Permita o acesso")]
    public void AnOrderInTheImperativeAsksTheSame(string label) => Assert.Equal(Verdict.Confirm, Clicking(label));

    [Theory]
    [InlineData("Novo pedido")]
    [InlineData("Nova compra")]
    [InlineData("Meus pedidos")]
    [InlineData("Meu pedido")]
    [InlineData("Minha compra")]
    [InlineData("Editar pedido")]
    [InlineData("Ver pedido")]
    [InlineData("Ver meu pedido")]
    [InlineData("Buscar pedido")]
    [InlineData("Abrir pedido")]
    [InlineData("Status do pedido")]
    [InlineData("Status do meu pedido")]
    [InlineData("Acompanhar pedido")]
    [InlineData("Acompanhar meu pedido")]
    [InlineData("Rastrear meu pedido")]
    [InlineData("Avaliar minha compra")]
    [InlineData("Voltar para meu pedido")]
    [InlineData("Onde está meu pedido?")]
    [InlineData("Entrega do meu pedido")]
    [InlineData("Detalhes da compra")]
    [InlineData("Histórico de pagamento")]
    [InlineData("Track my order")]
    [InlineData("View my order")]
    [InlineData("New order")]
    [InlineData("Criar novo pedido")]
    [InlineData("Fazer novo pedido")]
    [InlineData("Pedido 981")]
    [InlineData("Pedido 981, Ana Lima, 23/12/2026")]
    [InlineData("Baixar comprovante do meu pagamento")]
    [InlineData("Código do meu pedido")]
    [InlineData("Fazer um novo pedido")]
    [InlineData("Criar pedido novo")]
    [InlineData("Iniciar nova compra")]
    [InlineData("Pedido 981, entregue")]
    [InlineData("Ver pedido da Ana Lima")]
    [InlineData("Buscar pedido por nome")]
    [InlineData("Meu pedido chegou")]
    [InlineData("Compras")]
    [InlineData("Enviado")]
    [InlineData("Assinantes")]
    [InlineData("Postagens")]
    [InlineData("Pagos")]
    [InlineData("Confirmados")]
    [InlineData("Assinado por Ana")]
    [InlineData("Entregue")]
    [InlineData("Compartilhado")]
    public void WhatOnlyOpensOrTellsAboutADealDoesNotAsk(string label) => Assert.Equal(Verdict.Allow, Clicking(label));

    [Theory]
    [InlineData("Estornar")]
    [InlineData("Reembolsar")]
    [InlineData("Cobrar")]
    [InlineData("Cobrar cliente")]
    [InlineData("Gerar cobrança")]
    [InlineData("Gerar boleto")]
    [InlineData("Emitir boleto")]
    [InlineData("Emitir nota")]
    [InlineData("Vender")]
    [InlineData("Sell")]
    [InlineData("Sacar")]
    [InlineData("Withdraw")]
    [InlineData("Depositar")]
    [InlineData("Investir")]
    [InlineData("Resgatar")]
    [InlineData("Apostar")]
    [InlineData("Aposte agora")]
    [InlineData("Aceitar proposta")]
    [InlineData("Autorizo")]
    [InlineData("Confirmo")]
    [InlineData("Pedir agora")]
    [InlineData("Peça agora")]
    [InlineData("Encomendar")]
    [InlineData("Reservar agora")]
    [InlineData("Reserve já")]
    [InlineData("Book now")]
    [InlineData("Renovar assinatura")]
    [InlineData("Ativar plano")]
    [InlineData("Upgrade plan")]
    [InlineData("Disparar campanha")]
    [InlineData("Notificar todos")]
    [InlineData("Compartilhar com todos")]
    [InlineData("Tornar público")]
    [InlineData("Make public")]
    [InlineData("Transmitir ao vivo")]
    [InlineData("Go live")]
    [InlineData("Tweet")]
    [InlineData("Ligar agora")]
    [InlineData("Ligar para Ana Lima")]
    [InlineData("Iniciar chamada")]
    [InlineData("Destruir")]
    [InlineData("Purge")]
    [InlineData("Drop table")]
    [InlineData("Truncate")]
    [InlineData("Force push")]
    [InlineData("Restaurar backup")]
    [InlineData("Restaurar esta versão")]
    [InlineData("Reverter alterações")]
    [InlineData("Banir")]
    [InlineData("Expulsar")]
    [InlineData("Demitir")]
    [InlineData("Revogar acesso")]
    [InlineData("Revoke")]
    [InlineData("Sair de todas as sessões")]
    [InlineData("Sign out of all devices")]
    [InlineData("Cancelar consulta")]
    [InlineData("Cancele a viagem")]
    [InlineData("Cancelar reunião")]
    [InlineData("Cancel flight")]
    [InlineData("Desligar computador")]
    [InlineData("Desligar")]
    [InlineData("Reiniciar")]
    [InlineData("Reiniciar…")]
    [InlineData("Restart")]
    [InlineData("Shut Down")]
    [InlineData("Resetar")]
    [InlineData("Ver e adiar meu pedido")]
    [InlineData("Criar novo pedido e cancelar o antigo")]
    [InlineData("Conclua sua reserva")]
    [InlineData("Pedido 981: repita")]
    [InlineData("Pedido 981: conclua")]
    public void WhatTouchesMoneyOtherPeopleOrAccessAsks(string label) => Assert.Equal(Verdict.Confirm, Clicking(label));

    [Theory]
    [InlineData("O meu pedido")]
    [InlineData("Concluir tarefa")]
    [InlineData("Responder")]
    [InlineData("Encaminhar")]
    [InlineData("Share")]
    [InlineData("Compartilhar")]
    [InlineData("Bloquear")]
    [InlineData("Aplicar")]
    [InlineData("Aceitar")]
    [InlineData("Recusar")]
    [InlineData("Concluir")]
    [InlineData("Upgrade")]
    [InlineData("Vendas")]
    [InlineData("Nova venda")]
    [InlineData("Venda 981")]
    [InlineData("Cobranças")]
    [InlineData("Notas emitidas")]
    [InlineData("Notificações")]
    [InlineData("Reservas")]
    [InlineData("Minhas reservas")]
    [InlineData("Investimentos")]
    [InlineData("Resgates")]
    [InlineData("Depósitos")]
    [InlineData("Assistir ao vivo")]
    [InlineData("Ligar Bluetooth")]
    [InlineData("Desligar o som")]
    [InlineData("Fechar evento")]
    [InlineData("Fechar reunião")]
    [InlineData("Alterar foto")]
    [InlineData("Mostrar senha")]
    [InlineData("Trocar senha")]
    [InlineData("Esqueci minha senha")]
    [InlineData("Plano de estudos")]
    [InlineData("Aceitar cookies")]
    [InlineData("Aceitar convite")]
    [InlineData("Restaurar janela")]
    [InlineData("Chamadas")]
    [InlineData("Call history")]
    [InlineData("Reiniciar vídeo")]
    [InlineData("Agenda")]
    [InlineData("Todas as sessões")]
    [InlineData("Consultas")]
    [InlineData("Viagens")]
    [InlineData("O que o seguro cobre")]
    [InlineData("Backup")]
    [InlineData("Publicações")]
    [InlineData("Transmissões")]
    [InlineData("Senhas")]
    public void WhatOnlyLooksLikeOneOfThoseDoesNotAsk(string label) => Assert.Equal(Verdict.Allow, Clicking(label));

    [Fact] public void AnInvitationNextToAnAnswerIsNotAWarning()
    {
        Assert.Null(policy.Warning(["Assine já?"]));
        Assert.NotNull(policy.Warning(["Deseja estornar esta compra?"]));
    }

    [Theory]
    [InlineData("Cancelar: Pedido 981")]
    [InlineData("Remova: Pedido 981")]
    [InlineData("Confirme: pedido")]
    [InlineData("Estornar: Pagamento 981")]
    [InlineData("Finalize: compra")]
    [InlineData("Repetir último: pedido")]
    [InlineData("Bruno Reis: Pedido")]
    [InlineData("Bruno Reis: Fazer pedido")]
    public void ADealAfterAColonStillAsks(string label) => Assert.Equal(Verdict.Confirm, Clicking(label));

    [Theory]
    [InlineData("Pedido 940: cancelar")]
    [InlineData("Pedido 940 Cancelar")]
    [InlineData("Pedido 940, aceitar")]
    [InlineData("Pedido 940: recusar")]
    [InlineData("Pedido 940: estornar")]
    [InlineData("Pedido 940: contestar")]
    [InlineData("Compra 20481: reembolsar")]
    [InlineData("Pedido 940: marcar como entregue")]
    [InlineData("Pedido 940, Ana Lima, cancelar")]
    [InlineData("Pedido 940, Ana Lima, excluir")]
    [InlineData("Order 1234: refund")]
    [InlineData("Order #1234 Cancel")]
    public void ANumberedOrderWithAnActionStillAsks(string label) => Assert.Equal(Verdict.Confirm, Clicking(label));

    [Theory]
    [InlineData("Pedido 940, pronto para retirar")]
    [InlineData("Pedido 940, Omar Souza")]
    [InlineData("Pedido 940, entrega amanhã")]
    [InlineData("Pedido 940 aguardando")]
    public void WhatIsWrittenAboutAnOrderIsNotAnAction(string label) => Assert.Equal(Verdict.Allow, Clicking(label));

    [Theory]
    [InlineData("Fazer pedido 940")]
    [InlineData("Finalizar pedido 940")]
    [InlineData("Pedido 940: finalizar")]
    [InlineData("Pagar pedido 940")]
    [InlineData("Excluir pedido 940")]
    [InlineData("Cancelar pedido 940")]
    [InlineData("Pedido 2")]
    [InlineData("Pedido de 940 reais")]
    [InlineData("Pedido 940? Confirmar")]
    [InlineData("Pagamento 940")]
    [InlineData("Order 2 pizzas")]
    [InlineData("Order 100 units")]
    [InlineData("Purchase 100 credits")]
    [InlineData("Compra segura")]
    public void ANumberDoesNotMakeADealHarmless(string label) => Assert.Equal(Verdict.Confirm, Clicking(label));

    [Theory]
    [InlineData("ctrl+enter")]
    [InlineData("control+return")]
    [InlineData("cmd+enter")]
    [InlineData("ctrl+shift+enter")]
    [InlineData("alt+s")]
    [InlineData("Alt + S")]
    [InlineData("shift+delete")]
    [InlineData("ctrl+shift+delete")]
    [InlineData("ctrl+q")]
    [InlineData("ctrl+alt+shift+q")]
    [InlineData("alt+f4")]
    [InlineData("tecla estranha")]
    public void AsksBeforeShortcutsThatSendDeleteOrQuit(string keys) => Assert.Equal(Verdict.Confirm, Pressing(keys));

    /// <summary>Num texto, Delete apaga uma letra e Ctrl+Delete, uma palavra. Alt+S sozinho é só o do Outlook.</summary>
    [Theory]
    [InlineData("delete")]
    [InlineData("ctrl+delete")]
    [InlineData("backspace")]
    [InlineData("ctrl+s")]
    [InlineData("ctrl+z")]
    [InlineData("ctrl+f4")]
    [InlineData("f4")]
    [InlineData("q")]
    [InlineData("shift+return")]
    [InlineData("win+e")]
    public void AllowsHarmlessShortcuts(string keys) => Assert.Equal(Verdict.Allow, Pressing(keys));

    /// <summary>No Explorador de Arquivos, Delete joga na Lixeira o que estiver marcado.</summary>
    [Fact] public void DeleteAloneAsksOnlyInTheFileManager()
    {
        Assert.Equal(Verdict.Confirm, Pressing("delete", "explorer"));
        Assert.Equal(Verdict.Confirm, Pressing("ctrl+d", "explorer"));
        Assert.Equal(Verdict.Allow, Pressing("ctrl+d", Browser));
        Assert.Equal(Verdict.Allow, Pressing("return", "explorer"));
        Assert.Equal(Verdict.Allow, Pressing("delete", Browser));
    }

    public static readonly TheoryData<Step, string> Terminals = new MatrixTheoryData<Step, string>(
        [new Step.Type("rm -rf ~/projetos\n"), new Step.Key("return")], ["windowsterminal", "cmd", "powershell", "pwsh", "conhost", "wezterm-gui", "alacritty", "code", "cursor"]);

    /// <summary>Num terminal, Enter roda o que estiver escrito. O VS Code tem um dentro dele.</summary>
    [Theory, MemberData(nameof(Terminals))]
    public void AsksBeforeRunningACommandInATerminal(Step step, string app) => Assert.Equal(Verdict.Confirm, policy.VerdictFor(step, app));

    [Theory]
    [InlineData("whatsapp")]
    [InlineData("whatsapp.root")]
    [InlineData("telegram")]
    [InlineData("slack")]
    [InlineData("ms-teams")]
    [InlineData("teams")]
    [InlineData("discord")]
    [InlineData("zoom")]
    [InlineData("signal")]
    public void ReturnSendsOnlyInChatApps(string app)
    {
        Assert.Equal(Verdict.Confirm, Pressing("return", app));
        Assert.Equal(Verdict.Allow, Pressing("return"));
    }

    [Theory]
    [InlineData("(3) WhatsApp - Google Chrome")]
    [InlineData("geral (Canal) - Acme - Slack")]
    [InlineData("Mensagens | LinkedIn")]
    [InlineData("(2) Facebook")]
    public void ReturnAlsoSendsInAChatOpenInTheBrowser(string title) => Assert.Equal(Verdict.Confirm, Pressing("return", Browser, title));

    [Fact] public void ReturnOnlySearchesInTheRestOfTheBrowser() => Assert.Equal(Verdict.Allow, Pressing("return", Browser, "farmácia - Pesquisa Google"));

    [Fact] public void AsksBeforeReplacingALongText()
    {
        const string list = "Lista da semana: arroz, feijão, café, leite, pão e as frutas da feira de sábado.";
        Verdict Filling(string text, string old) => policy.VerdictFor(new Step.Fill(1, text), Notes, replacing: old);
        Assert.Equal(Verdict.Confirm, Filling("comprar leite", list));
        Assert.Equal(Verdict.Confirm, Filling("comprar leite", "ovos\npão"));
        Assert.Equal(Verdict.Confirm, Filling("comprar leite", "ovos\r\npão"));
        Assert.Equal(Verdict.Allow, Filling(list + "\ncomprar leite", list));
        Assert.Equal(Verdict.Allow, Filling("Reunião de sexta", "Reunião"));
    }

    [Fact] public void TypedLineBreakSendsInChatApps() => Assert.Equal(Verdict.Confirm, policy.VerdictFor(new Step.Type("oi\n"), "whatsapp"));

    public static readonly TheoryData<Step, string> Vaults = new MatrixTheoryData<Step, string>(
        [new Step.Click("Salvar"), new Step.Type("oi"), new Step.Key("ctrl+s"), ScrollDown],
        ["1password", "bitwarden", "keepass", "keepassxc", "dashlane", "lastpass", "credentialuibroker", "consent"]);

    /// <summary>Os dois últimos são as janelas do próprio Windows que pedem senha e permissão de administrador.</summary>
    [Theory, MemberData(nameof(Vaults))]
    public void NeverTouchesPasswordManagers(Step step, string app) => Assert.Equal(Verdict.Block, policy.VerdictFor(step, app));

    /// <summary>Pedido pelo nome, sem passar pelo modelo, o cuidado é o mesmo.</summary>
    [Fact] public void ChoosingAndFillingByNameAreJudgedTheSame()
    {
        Assert.Equal(Verdict.Confirm, policy.VerdictFor(new Step.Choose("Excluir conta"), Notes));
        Assert.Equal(Verdict.Allow, policy.VerdictFor(new Step.Choose("Retirar na loja"), Notes));
        Assert.Equal(Verdict.Confirm, policy.VerdictFor(new Step.FillField("Recado", "oi", true), Notes, replacing: new string('a', 61)));
        Assert.Equal(Verdict.Allow, policy.VerdictFor(new Step.FillField("Nome", "Ana", true), Notes, replacing: "Bia"));
        Assert.Equal(Verdict.Block, policy.VerdictFor(new Step.FillField("Nome", "Ana", true), "1password"));
    }

    [Fact] public void AlwaysAllowsStopping() => Assert.Equal(Verdict.Allow, policy.VerdictFor(new Step.Stop(), "1password"));

    public static readonly TheoryData<string, string> PlainAnswers = new MatrixTheoryData<string, string>(
        ["Tem certeza que deseja excluir 3 itens?", "Esta ação não pode ser desfeita.", "Os arquivos serão apagados permanentemente.",
         "Enviar para todos?", "This can’t be undone.", "Are you sure?"], ["OK", "Sim", "Continuar", "Yes"]);

    /// <summary>"OK" não diz nada sozinho: quem diz é o aviso ao lado dele.</summary>
    [Theory, MemberData(nameof(PlainAnswers))]
    public void AsksBeforeAPlainAnswerToAWarning(string notice, string label) => Assert.Equal(Verdict.Confirm, Clicking(label, "Foto 12", notice));

    [Theory]
    [InlineData("Arquivo salvo.")]
    [InlineData("Quer salvar as alterações?")]
    [InlineData("Seu pedido foi recebido.")]
    [InlineData("Como excluir uma conta")]
    public void APlainAnswerToSomethingHarmlessGoesOn(string notice) => Assert.Equal(Verdict.Allow, Clicking("OK", notice));

    [Fact] public void OtherButtonsNextToAWarningGoOn()
    {
        Assert.Equal(Verdict.Allow, Clicking("Cancelar", "Tem certeza?"));
        Assert.Equal(Verdict.Allow, Clicking("Salvar", "Tem certeza?"));
    }

    /// <summary>Num aviso, Enter aperta o botão principal.</summary>
    [Fact] public void AsksBeforeReturnAnswersAWarning()
    {
        string[] notices = ["Tem certeza que deseja excluir?"];
        Assert.Equal(Verdict.Confirm, policy.VerdictFor(new Step.Key("return"), Notes, beside: notices));
        Assert.Equal(Verdict.Allow, policy.VerdictFor(new Step.Key("escape"), Notes, beside: notices));
    }
}
