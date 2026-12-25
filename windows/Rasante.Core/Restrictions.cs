namespace Rasante.Core;

internal sealed class Restrictions
{
    private sealed record Ban(string Name, HashSet<string> Spoken, HashSet<string> Written, Func<KeyCombo, string, bool, bool> Covers);

    private readonly record struct Spoken(string Word, bool EndsClause);

    private sealed class Wishes
    {
        public HashSet<Ban> Forbidden { get; } = [];
        public HashSet<Ban> Asked { get; } = [];
        public HashSet<Ban> Reconsidered { get; } = [];
        public HashSet<string> ForbiddenLabels { get; } = [];
        public HashSet<string> AskedLabels { get; } = [];
        public HashSet<string> CorrectedLabels { get; } = [];
        public bool HasBan { get; set; }
    }

    private const string ClauseEnds = ",.;:!?…";

    private static readonly KeyCombo LineBreak = KeyCombo.Parse("return")!;
    private static readonly KeyCombo[] Senders = [KeyCombo.Parse("ctrl+return")!, KeyCombo.Parse("alt+s")!];
    private static readonly KeyCombo[] Savers = [KeyCombo.Parse("ctrl+s")!, KeyCombo.Parse("ctrl+shift+s")!];

    private static readonly Ban Send = new("enviar",
        [
            "envia", "envie", "enviar", "manda", "mande", "mandar", "publica", "publique", "publicar", "posta", "poste", "postar",
            "compartilha", "compartilhe", "compartilhar",
        ],
        ["enviar", "reenviar", "mandar", "publicar", "postar", "compartilhar", "send", "resend", "submit", "publish", "post", "share"],
        (combo, _, enterSends) => Senders.Contains(combo) || enterSends && combo == LineBreak);

    private static readonly Ban[] All =
    [
        Send,
        new("salvar", ["salva", "salve", "salvar", "grava", "grave", "gravar"], ["salvar", "gravar", "save"], (combo, _, _) => Savers.Contains(combo)),
        new("apagar",
            [
                "apaga", "apague", "apagar", "exclui", "exclua", "excluir", "deleta", "delete", "deletar", "remove", "remova", "remover",
                "descarta", "descarte", "descartar",
            ],
            [
                "apagar", "excluir", "deletar", "remover", "descartar", "eliminar", "lixo", "lixeira", "delete", "remove", "discard", "erase", "trash", "recycle",
            ],
            (combo, app, _) => SafetyPolicy.Deletes(combo, app)),
        new("finalizar a compra", ["compra", "compre", "comprar", "paga", "pague", "pagar", "finaliza", "finalize", "finalizar"],
            ["comprar", "pagar", "finalizar", "buy", "pay", "purchase", "checkout"], (_, _, _) => false),
    ];

    private static readonly HashSet<string> Negations = ["nao", "nem", "nunca", "jamais"];
    private static readonly HashSet<string> Connectors = ["e", "mas", "porem", "so", "ainda", "entao", "ai", "favor", "ok"];
    private static readonly HashSet<string> Helpers = ["pode", "precisa", "deve", "quero", "vai", "e", "para", "pra", "me", "os", "as", "o", "a", "que", "voce", "eu"];
    private static readonly HashSet<string> LeadIns =
    [
        "pode", "vai", "quero", "agora", "ja", "so", "depois", "entao", "ai", "tambem", "bom", "ok", "isso", "sim", "claro", "certo", "beleza", "por", "favor",
    ];
    private static readonly HashSet<string> Clicks = ["clica", "clique", "clicar", "aperta", "aperte", "apertar", "pica", "quica"];
    private static readonly HashSet<string> Fillers = ["em", "no", "na", "nos", "nas", "o", "a", "botao", "link", "ainda", "agora", "nada"];
    private static readonly HashSet<string> Links = ["e", "mas", "porem", "depois", "entao", "so"], Inside = ["em", "no", "na", "nos", "nas"];
    private static readonly HashSet<string> Watching = ["mostra", "mostre", "espera", "espere"];
    private static readonly HashSet<string> Leavings =
    [
        "ate", "enquanto", "porque", "pois", "nem", "ou", "mas", "porem", "quero", "por favor", "ainda nao", "que eu", "sem eu",
        "nao", "e nao", "ta", "viu", "ok", "para mim", "pra mim", "de jeito", "e em", "e no", "e na", "e nos", "e nas", "e para", "e nem",
    ];

    private static readonly HashSet<string> TurnsAround = ["nao", "sem", "nunca", "don", "dont", "not", "without", "never"];
    private static readonly HashSet<string> Agreements =
        ["sim", "pode", "claro", "quero", "isso", "ok", "certo", "beleza", "por", "favor", "ta", "bom", "com", "certeza", "confirmo", "ser"];

    private readonly HashSet<Ban> bans = [];
    private readonly HashSet<string> labels = [];

    public Restrictions(IEnumerable<string> said)
    {
        foreach (var text in said) Listen([text]);
    }

    public Restrictions(Heard heard, IReadOnlyList<Heard>? later = null)
    {
        foreach (var (question, said) in heard.Pending?.Turns ?? []) Listen([said], question);
        Listen(SidesOf(heard), heard.Pending?.Question);
        foreach (var more in later ?? []) Listen(SidesOf(more));
    }

    public bool IsEmpty { get; private set; } = true;

    private static string[] SidesOf(Heard heard) => [.. new[] { heard.Sentence.Text, heard.Dictation.Text }.Where(text => text != "")];

    private void Listen(string[] texts, string? question = null)
    {
        Wishes[] readings = [.. texts.Select(WishesIn)];
        if (question is not null && texts.Any(text => Agreements.IsSupersetOf(Words(text))) && !texts.Any(text => Words(text).Contains("nao")))
            bans.RemoveWhere(ban => ban.Spoken.Overlaps(Words(question)));
        foreach (var reading in readings)
        {
            bans.ExceptWith(reading.Asked);
            labels.ExceptWith(reading.AskedLabels);
        }
        string[] corrected = [.. readings.SelectMany(reading => reading.CorrectedLabels)];
        foreach (var reading in readings)
        {
            bans.UnionWith(reading.Forbidden.Where(ban => !readings.Any(other => other.Reconsidered.Contains(ban))));
            labels.UnionWith(reading.ForbiddenLabels.Except(corrected));
        }
        if (readings.Any(reading => reading.HasBan)) IsEmpty = false;
    }

    private static Wishes WishesIn(string text)
    {
        var spoken = SpokenWords(text);
        Wishes wishes = new();
        for (var place = 0; place < spoken.Length; place++)
        {
            var word = spoken[place].Word;
            Spoken? previous = place > 0 ? spoken[place - 1] : null;
            var start = place;
            while (start > 0 && spoken[start - 1] is { Word: "eu" or "voce", EndsClause: false }) start--;
            var isBut = start > 1 && spoken[start - 2].Word == "so" && spoken[start - 1].Word == "que";
            var startsClause = start == 0 || isBut || spoken[start - 1].EndsClause || Connectors.Contains(spoken[start - 1].Word) || wishes.Forbidden.Any(ban => ban.Spoken.Contains(spoken[start - 1].Word));
            var isCorrection = previous is { Word: "nao", EndsClause: true } && Clicks.Contains(word);
            Spoken[] next = [.. spoken.Skip(place + 1).SkipWhile(item => Helpers.Contains(item.Word))];
            if (word == "nem" || Negations.Contains(word) && startsClause)
            {
                if (next is not [var verb, ..]) continue;
                Forbid([.. All.Where(ban => ban.Spoken.Contains(verb.Word))]);
                var isAnotherName = word == "nem" && Inside.Contains(verb.Word) && wishes.ForbiddenLabels.Count > 0;
                if (!spoken[place].EndsClause) ForbidLabels(isAnotherName ? LabelsIn(next) : ClickedLabels(next));
            }
            else if (word == "sem" && next is [var left, ..])
            {
                Forbid([.. All.Where(ban => ban.Spoken.Contains(left.Word) && left.Word.EndsWith('r'))]);
                ForbidLabels(ClickedLabels(next));
            }
            else if (word is "rascunho" or "rascunhos" && previous?.Word is "como" or "de" or "em" or "no" or "nos") Forbid([Send]);
            else if (IsOrder(spoken, place) || isCorrection)
            {
                Ban[] asked = [.. All.Where(ban => ban.Spoken.Contains(word))];
                wishes.Reconsidered.UnionWith(asked.Where(wishes.Forbidden.Contains));
                wishes.Forbidden.ExceptWith(asked);
                wishes.Asked.UnionWith(asked);
                var clicked = ClickedLabels(spoken[place..]);
                wishes.ForbiddenLabels.ExceptWith(clicked);
                wishes.AskedLabels.UnionWith(clicked);
                if (isCorrection) wishes.CorrectedLabels.UnionWith(clicked);
            }
        }
        return wishes;

        void Forbid(Ban[] forbidden)
        {
            if (forbidden.Length == 0) return;
            wishes.Forbidden.UnionWith(forbidden);
            wishes.Asked.ExceptWith(forbidden);
            wishes.Reconsidered.ExceptWith(forbidden);
            wishes.HasBan = true;
        }

        void ForbidLabels(string[] forbidden)
        {
            wishes.ForbiddenLabels.UnionWith(forbidden);
            wishes.AskedLabels.ExceptWith(forbidden);
            wishes.HasBan |= forbidden.Length > 0;
        }
    }

    private static bool IsOrder(Spoken[] spoken, int place)
    {
        var before = place - 1;
        if (before >= 0 && Negations.Contains(spoken[before].Word)) return false;
        while (before >= 0 && !spoken[before].EndsClause && IsLeadIn(before)) before--;
        return before < 0 || !Negations.Contains(spoken[before].Word) && (spoken[before].EndsClause || Connectors.Contains(spoken[before].Word));

        bool IsLeadIn(int at) => LeadIns.Contains(spoken[at].Word) || spoken[at].Word == "ta" && at + 1 < place && LeadIns.Contains(spoken[at + 1].Word);
    }

    private static string[] ClickedLabels(Spoken[] spoken) =>
        spoken is [var verb, .. var rest] && Clicks.Contains(verb.Word) && !verb.EndsClause ? LabelsIn(rest) : [];

    private static string[] LabelsIn(Spoken[] spoken)
    {
        var end = Array.FindIndex(spoken, item => item.EndsClause);
        Spoken[] whole = [.. (end < 0 ? spoken : spoken[..(end + 1)]).SkipWhile(item => item.Word == "mais")];
        int[] places = [.. Enumerable.Range(0, whole.Length)];
        var names = places.Skip(1).Where(place => StartsAnotherOrder(whole[place..]) || LeavesTheName(whole[place..])).Append(whole.Length)
            .Select(place => string.Join(' ', whole[..place].Select(item => item.Word).Where(word => !Fillers.Contains(word)))).Where(name => name != "");
        return [.. names, .. places.Where(place => StartsAnotherName(whole[place..])).SelectMany(place => LabelsIn(whole[(place + 1)..]))];
    }

    private static bool StartsAnotherName(Spoken[] spoken) =>
        spoken[0].Word is "nem" or "ou" || spoken is [{ Word: "e" }, var inside, ..] && Inside.Contains(inside.Word);

    private static bool StartsAnotherOrder(Spoken[] spoken)
    {
        if (!Links.Contains(spoken[0].Word)) return false;
        string[] rest = [.. spoken.Skip(1).Select(item => item.Word)];
        return Reach.OrderIn(rest) is not null || rest.FirstOrDefault(word => IsOrder(word) || !Helpers.Contains(word) && !LeadIns.Contains(word) && word != "voce") is { } next && IsOrder(next);

        static bool IsOrder(string word) => Reach.Orders.Contains(word) || Watching.Contains(word);
    }

    private static bool LeavesTheName(Spoken[] spoken) =>
        Leavings.Contains(spoken[0].Word) || spoken is [var first, var second, ..] && Leavings.Contains($"{first.Word} {second.Word}");

    public string? Forbids(Step step, string app = "", bool enterSends = false) => step switch
    {
        Step.Click(var name) => Forbids(name),
        Step.Choose(var name) => Forbids(name),
        Step.ClickAt(var spot) => Forbids(spot.Name),
        Step.Drag(_, var goal) => Forbids(goal.Name),
        Step.Key(var keys) => KeyCombo.Parse(keys) is { } combo ? All.FirstOrDefault(ban => bans.Contains(ban) && ban.Covers(combo, app, enterSends))?.Name : null,
        Step.Type(var text) => ForbidsSending(text, enterSends),
        Step.Fill(_, var text) => ForbidsSending(text, enterSends),
        Step.FillField(_, var text, _) => ForbidsSending(text, enterSends),
        _ => null,
    };

    private string? ForbidsSending(string text, bool enterSends) => enterSends && bans.Contains(Send) && HasLineBreak(text) ? Send.Name : null;

    private string? Forbids(string name)
    {
        string[] label = [.. Words(name).Where(word => word != "t")];
        string[] does = [.. label.Where((_, place) => place == 0 || !TurnsAround.Contains(label[place - 1]))];
        if (All.FirstOrDefault(ban => bans.Contains(ban) && ban.Written.Overlaps(does)) is { } found) return found.Name;
        return labels.Contains(string.Join(' ', label.Where(word => !Fillers.Contains(word)))) ? $"clicar em “{name}”" : null;
    }

    private static Spoken[] SpokenWords(string text) =>
    [
        .. SplitAtSpaces(text).SelectMany(piece =>
        {
            var parts = Words(piece);
            return parts.Select((word, place) => new Spoken(word, place == parts.Length - 1 && ClauseEnds.Contains(piece[^1])));
        }),
    ];
}
