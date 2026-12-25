using System.Globalization;
using System.Text.RegularExpressions;

namespace Rasante.Core;

public enum Verdict { Allow, Confirm, Block }

/// <summary>Decide no código, e não no modelo, o que roda direto, o que pede confirmação e o que nunca roda.</summary>
public sealed class SafetyPolicy
{
    public bool Blocks(string app) => BlockedApps.Contains(app);

    /// <param name="replacing">O texto que já está no campo a preencher.</param>
    /// <param name="beside">Os textos perto do botão.</param>
    public Verdict VerdictFor(Step step, string frontmostApp, string windowTitle = "", string replacing = "", IReadOnlyList<string>? beside = null)
    {
        var notices = beside ?? [];
        bool EnterActs() => this.EnterActs(frontmostApp, windowTitle);
        // Nada disto toca no app da frente.
        if (step is Step.Stop or Step.OpenApp or Step.Clear or Step.StopWatching) return Verdict.Allow;
        if (Blocks(frontmostApp)) return Verdict.Block;
        if (step is Step.ClickAt(var spot)) return VerdictFor(new Step.Click(spot.Name), frontmostApp, windowTitle, "", notices);
        // O que é arrastado não faz nada; onde solta, sim. Soltar na Lixeira é apagar, em qualquer das duas línguas.
        if (step is Step.Drag(_, var goal)) return goal.Name == "" ? Verdict.Confirm : VerdictFor(new Step.Click($"mover move {goal.Name}"), frontmostApp);
        var asks = step switch
        {
            Step.Click or Step.Choose => step.AsClick is Step.Click(var text) && Words(text) is var said && (!IsPlainSymbol(text) && IsIrreversible(said) && !IsRecord(text) || said.All(PlainAnswers.Contains) && Warning(notices) is not null),
            Step.Key(var keys) => KeyCombo.Parse(keys) is not { } combo || combo == LineBreak && (EnterActs() || Warning(notices) is not null) || IsIrreversible(combo, frontmostApp),
            Step.Type(var text) => HasLineBreak(text) && EnterActs(),
            Step.Fill(_, var text) => HasLineBreak(text) && EnterActs() || Loses(replacing, text),
            Step.FillField(_, var text, _) => HasLineBreak(text) && EnterActs() || Loses(replacing, text),
            _ => false,
        };
        return asks ? Verdict.Confirm : Verdict.Allow;
    }

    internal bool EnterActs(string app, string windowTitle) => AppsWhereEnterActs.Contains(app) || ChatNames.Overlaps(Words(windowTitle));

    /// <summary>O texto que faz de um "OK" uma decisão: diz que não tem volta, ou pergunta por algo que não tem.</summary>
    internal string? Warning(IReadOnlyList<string> notices) => notices.FirstOrDefault(notice =>
        Words(notice) is var said && (Warnings.Overlaps(said) || said.Length > 0 && notice.Contains('?') && IsIrreversible(said, IrreversibleWords)));

    /// <summary>Um botão sem nome também conta: não dá para saber o que ele faz.</summary>
    private static bool IsIrreversible(string[] said, HashSet<string>? verbs = null)
    {
        var label = said.ToHashSet();
        var risky = label.Where((verbs ?? IrreversibleOrders).Contains).ToArray();
        // "Novo pedido" só abre um formulário. Quem compra é o "Finalizar".
        var onlyOpens = risky.All(Deals.Contains) && label.Overlaps(Openings) && !AsksForADeed(said);
        return label.Count == 0 || risky.Length > 0 && !onlyOpens || WaysToLoseWork.Any(way => way.IsSubsetOf(label))
            || Decisions.Any(decision => label.Overlaps(decision.Verbs) && label.Overlaps(decision.Objects)) || said is [var only] && WholeOrders.Contains(only);
    }

    private static bool AsksForADeed(string[] said)
    {
        if (said.SkipWhile(Articles.Contains).ToArray() is not [var first, .. var rest]) return false;
        var isNew = Makers.Contains(first) && said.Zip(said.Skip(1)).Any(pair =>
            News.Contains(pair.First) && Deals.Contains(pair.Second) || Deals.Contains(pair.First) && News.Contains(pair.Second));
        var isNoun = rest is [var next, ..] && Genitives.Contains(next);
        bool IsHarmless(string word) => Openings.Contains(word) || Lookups.Contains(word) || Deals.Contains(word) || isNew && word == first;
        static bool IsDeed(string word) => RecordOrders.Contains(word) || word is [_, _, .., 'a' or 'e' or 'i', 'r'];
        return !IsHarmless(first) && !isNoun || said.Any(word => !IsHarmless(word) && IsDeed(word));
    }

    private static bool IsRecord(string name)
    {
        if (Words(name) is not [var kind, .. var after] || after.SkipWhile(NumberSigns.Contains).ToArray() is not [{ Length: >= ShortestRecord } number, .. var others]) return false;
        return (Records.Contains(kind) || VerbLikeRecords.Contains(kind) && others.Length == 0) && number.All(char.IsNumber)
            && (others.Length == 0 || !IsIrreversible(others) && !RecordOrders.Overlaps(others) && !StartsWithAVerb(name, number));
    }

    private static bool StartsWithAVerb(string name, string number)
    {
        if (WrittenWord.Matches(name).Select(word => word.Value).SkipWhile(word => word != number).Skip(1).ToArray() is not [var verb, .. var after]) return false;
        var isFullName = char.IsUpper(verb[0]) && after is [var next, ..] && char.IsUpper(next[0]);
        return !isFullName && Fold(verb) is [_, _, .., 'a' or 'e' or 'i', 'r'];
    }

    private static readonly Regex WrittenWord = new(@"[\p{L}\p{M}\p{N}]+", RegexOptions.CultureInvariant);

    /// <summary>Estas teclas enviam, apagam ou encerram, seja qual for o resto do atalho. No Explorador, Delete sozinho já apaga.</summary>
    private static bool IsIrreversible(KeyCombo combo, string frontmostApp)
    {
        bool Holds(KeyCombo.Modifier modifier) => combo.Modifiers.HasFlag(modifier);
        return combo == SendMail
            || Holds(KeyCombo.Modifier.Control) && (combo.KeyCode == LineBreak.KeyCode || combo.KeyCode == Quit.KeyCode)
            || Holds(KeyCombo.Modifier.Alt) && combo.KeyCode == CloseApp.KeyCode
            || Deletes(combo, frontmostApp);
    }

    internal static bool Deletes(KeyCombo combo, string app) =>
        combo.KeyCode == Delete.KeyCode && (combo.Modifiers.HasFlag(KeyCombo.Modifier.Shift) || app == FileManager)
        || combo.Modifiers.HasFlag(KeyCombo.Modifier.Control) && combo.KeyCode == AlsoDelete.KeyCode && app == FileManager;

    /// <summary>Trocar um assunto ou uma busca é comum. Trocar um texto inteiro quase sempre é engano, e nem todo app desfaz.</summary>
    private static bool Loses(string old, string text) =>
        (new StringInfo(old).LengthInTextElements > LongestField || HasLineBreak(old)) && !text.Contains(old, StringComparison.Ordinal);

    /// <summary>Os botões de quantidade, de calculadora e de passar a página têm só um sinal no nome.</summary>
    private static bool IsPlainSymbol(string name) => name.Trim() is { Length: > 0 } symbols && symbols.All("+-−–=×÷*/%,.…<>‹›«»←→↑↓ ".Contains);

    private static readonly HashSet<string> PlainAnswers =
        ["ok", "sim", "yes", "continuar", "continue", "prosseguir", "proceed", "aceitar", "accept", "concordo", "agree"];
    private static readonly HashSet<string> Warnings =
    [
        "certeza", "desfeita", "desfeito", "desfazer", "permanentemente", "irreversivel", "sure", "undone", "undo", "permanently", "irreversible",
    ];
    private const int LongestField = 60;
    private static readonly HashSet<string>[] WaysToLoseWork =
    [
        ["nao", "salvar"], ["sem", "salvar"], ["don", "save"], ["without", "saving"],
        // "Lixeira" e "Recycle Bin" sozinhos são só a pasta.
        ["mover", "lixo"], ["mover", "lixeira"], ["move", "trash"], ["move", "bin"], ["move", "recycle"],
    ];
    private static readonly HashSet<string> IrreversibleWords =
    [
        "enviar", "reenviar", "mandar", "excluir", "apagar", "deletar", "remover", "descartar", "esvaziar", "substituir", "sobrescrever",
        "desinstalar", "formatar", "redefinir", "pagar", "comprar", "transferir", "publicar", "postar", "assinar", "finalizar",
        "confirmar", "aprovar", "compra", "pedido", "pagamento", "pix", "encerrar", "limpar", "eliminar", "zerar", "doar", "contratar",
        "permitir", "autorizar", "instalar", "convidar", "estornar", "reembolsar", "cobrar", "emitir", "vender", "sacar", "depositar", "investir", "resgatar", "apostar", "encomendar", "reservar",
        "disparar", "notificar", "transmitir", "destruir", "banir", "expulsar", "demitir", "revogar", "resetar", "tweetar", "autorizo", "confirmo",
        "send", "submit", "delete", "remove", "discard", "erase", "empty", "replace", "overwrite", "uninstall", "reset", "pay", "buy",
        "purchase", "transfer", "publish", "post", "confirm", "approve", "checkout", "order", "merge", "deploy",
        "clear", "wipe", "destroy", "leave", "donate", "subscribe", "allow", "authorize", "grant", "install", "invite",
        "refund", "charge", "sell", "withdraw", "deposit", "invest", "bet", "tweet", "purge", "truncate", "ban", "kick", "revoke",
    ];
    private static readonly HashSet<string> IrreversibleOrders = [.. WithImperatives(IrreversibleWords).Except(["venda", "cobre"]), "transfira", "invista"];
    private static readonly HashSet<string> Deals = ["compra", "pedido", "pagamento", "order", "purchase"];
    private static readonly HashSet<string> Openings =
    [
        "novo", "nova", "ver", "meu", "minha", "meus", "minhas", "abrir", "editar", "detalhes", "historico", "acompanhar", "buscar", "status",
        "new", "view", "my", "open", "edit", "details", "history", "track",
    ];
    private static readonly HashSet<string> Records = ["pedido", "compra"], VerbLikeRecords = ["order", "purchase"];
    private static readonly HashSet<string> RecordActions =
    [
        "cancelar", "cancele", "recusar", "rejeitar", "aceitar", "estornar", "reembolsar", "devolver", "marcar", "arquivar", "faturar", "despachar", "entregar", "concluir",
        "fechar", "reabrir", "liberar", "bloquear", "cobrar", "trocar", "desistir", "repetir", "refazer", "renovar", "antecipar", "suspender",
        "cancel", "refund", "accept", "reject", "decline", "return", "archive", "void", "ship", "fulfill", "complete", "close", "mark", "release", "charge",
    ];
    private static readonly HashSet<string> RecordOrders = [.. WithImperatives(RecordActions).Except(["entregue"]), "repita", "refaca"];
    private static readonly HashSet<string> Lookups =
    [
        "rastrear", "rastreie", "consultar", "consulte", "visualizar", "visualize", "mostrar", "mostre", "voltar", "volte", "avaliar", "avalie", "localizar", "localize", "baixar", "baixe",
        "onde", "qual", "quais", "como", "quando", "seu", "sua", "seus", "suas", "veja", "where", "back", "show", "see", "your",
    ];
    private static readonly HashSet<string> Makers =
    [
        "fazer", "faca", "criar", "crie", "iniciar", "inicie", "comecar", "comece", "adicionar", "adicione", "incluir", "inclua", "cadastrar", "cadastre", "create", "start", "make", "add",
    ];
    private static readonly HashSet<string> News = ["novo", "nova", "new"], Genitives = ["do", "da", "dos", "das", "de", "of"];
    private static readonly HashSet<string> Articles = ["o", "a", "os", "as", "um", "uma", "the", "an"];

    private static HashSet<string> WithImperatives(IEnumerable<string> verbs) => [.. verbs, .. verbs.Select(verb => verb switch
    {
        [.. var stem, 'c', 'a', 'r'] => stem + "que",
        [.. var stem, 'a', 'r'] => stem + (stem.EndsWith('g') ? "ue" : "e"),
        [.. var stem, 'e' or 'i', 'r'] => stem + "a",
        _ => verb,
    })];

    private static readonly HashSet<string> NumberSigns = ["n", "no", "nº", "numero", "number"];
    private const int ShortestRecord = 3;
    /// <summary>"Cancelar" sozinho não faz nada. "Cancelar assinatura" faz.</summary>
    private static readonly (HashSet<string> Verbs, HashSet<string> Objects)[] Decisions =
    [
        (WithImperatives(["cancelar", "fechar", "desativar", "sair", "cancel", "close", "deactivate"]),
            ["conta", "assinatura", "plano", "reserva", "inscricao", "grupo", "account", "subscription", "plan", "booking", "group"]),
        (WithImperatives(["concluir", "completar", "efetuar", "efetivar", "renovar", "ativar", "aceitar", "complete", "finish", "renew", "activate", "upgrade", "accept"]),
            ["reserva", "assinatura", "inscricao", "matricula", "contrato", "plano", "proposta", "oferta", "emprestimo", "booking", "reservation", "subscription", "enrollment", "contract", "plan", "proposal", "offer", "loan"]),
        (WithImperatives(["cancelar", "desmarcar", "cancel"]),
            ["consulta", "viagem", "agendamento", "passagem", "voo", "evento", "reuniao", "contrato", "matricula", "appointment", "trip", "flight", "event", "meeting", "contract"]),
        (WithImperatives(["gerar", "generate"]), ["cobranca", "boleto", "invoice"]),
        (WithImperatives(["restaurar", "restore"]), ["backup", "versao", "version"]),
        (WithImperatives(["reverter", "revert"]), ["alteracoes", "mudancas", "changes"]),
        (["tornar", "torne", "make"], ["publico", "publica", "public"]),
        (WithImperatives(["compartilhar", "share"]), ["todos", "everyone"]),
        (["sair", "saia", "sign", "log"], ["todas", "todos", "all"]),
        (["ligar", "ligue", "call"], ["agora", "para", "now"]),
        (WithImperatives(["iniciar", "comecar", "start"]), ["chamada", "ligacao", "transmissao", "call", "stream"]),
        (["pedir", "peca", "book"], ["agora", "now"]),
        (WithImperatives(["desligar", "reiniciar", "shut", "restart"]), ["computador", "computer", "mac", "pc", "down"]),
        (["drop"], ["table", "database"]), (["force"], ["push"]), (["go"], ["live"]),
    ];
    private static readonly HashSet<string> WholeOrders = ["desligar", "reiniciar", "restart", "reboot", "shutdown", "call"];
    private static readonly KeyCombo LineBreak = KeyCombo.Parse("return")!;
    /// <summary>Envia no Outlook.</summary>
    private static readonly KeyCombo SendMail = KeyCombo.Parse("alt+s")!;
    private static readonly KeyCombo Delete = KeyCombo.Parse("delete")!;
    /// <summary>Ctrl+D apaga no Explorador, e guarda a página nos favoritos no navegador.</summary>
    private static readonly KeyCombo AlsoDelete = KeyCombo.Parse("d")!;
    private static readonly KeyCombo Quit = KeyCombo.Parse("q")!;
    private static readonly KeyCombo CloseApp = KeyCombo.Parse("f4")!;
    private const string FileManager = "explorer";
    /// <summary>Neles, Enter envia a mensagem ou roda o comando.</summary>
    private static readonly HashSet<string> AppsWhereEnterActs =
    [
        "whatsapp", "whatsapp.root", "telegram", "slack", "ms-teams", "teams", "discord", "zoom", "signal",
        "windowsterminal", "cmd", "powershell", "pwsh", "conhost", "wezterm-gui", "alacritty", "code", "cursor",
    ];
    /// <summary>As mesmas conversas abertas no navegador, pelo título da janela.</summary>
    private static readonly HashSet<string> ChatNames =
    [
        "whatsapp", "messenger", "telegram", "slack", "teams", "discord", "signal", "instagram", "facebook", "chat",
        "mensagens", "messages", "messaging",
    ];
    private static readonly HashSet<string> BlockedApps =
        ["1password", "bitwarden", "keepass", "keepassxc", "dashlane", "lastpass", "credentialuibroker", "consent"];
}
