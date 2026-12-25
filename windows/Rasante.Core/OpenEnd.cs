namespace Rasante.Core;

internal sealed record OpenEnd
{
    private static readonly HashSet<string> Keepers = ["salvar", "gravar", "guardar", "aplicar", "save", "apply"];
    private static readonly Worded Movers = new(["continuar", "avancar", "prosseguir", "continue"], ["continuar", "avancar", "prosseguir", "continue", "next", "proceed"]);
    private static readonly HashSet<string> Choices = ["radio", "checkbox", "toggle", "slider", "item"];
    private static readonly HashSet<string> Searches = ["busca", "buscar", "filtrar", "filtro", "find", "pesquisa", "pesquisar", "procurar", "search"];
    private static readonly KeyCombo SaveKeys = KeyCombo.Parse("ctrl+s")!;

    private IReadOnlyList<string> Moved { get; init; } = [];
    private IReadOnlyList<string> Refusals { get; init; } = [];
    public bool IsUnsaved { get; private init; }
    public bool IsKept { get; private init; }
    public bool HasLeftAChange { get; private init; }
    public bool HasChanged { get; private init; }
    public bool IsSent { get; private init; }
    public (int Line, Snapshot Before)? Saved { get; private init; }
    private bool IsListening { get; init; }
    public Snapshot? Unanswered => IsKept && IsListening ? Saved?.Before : null;
    public bool WasRefused => Refusals.Count > 0;
    public bool IsUntouched => !HasChanged && Moved.Count == 0 && !IsSent;

    public bool WasRefusedAt(int line) => WasRefused && !IsKept && Saved?.Line == line;

    public static string Name(string label) => string.Join(' ', Words(label));

    public static bool IsEnding(string verb) => Keepers.Contains(verb) || Movers.Contains(verb);

    public static bool IsLast(ScreenElement item) => item is { IsEnabled: true, Role: "button" } && Words(item.Label) is [var verb, ..] && IsEnding(verb);

    public static bool IsLast(Step step, Snapshot screen) => step switch
    {
        Step.Key(var keys) => KeyCombo.Parse(keys) == SaveKeys,
        Step.Click(var name) => IsLast(new ScreenElement(0, "button", name)),
        Step.ClickRef(var number, _) => screen.Elements.FirstOrDefault(element => element.Ref == number) is { } item && IsLast(item),
        _ => false,
    };

    public OpenEnd Hear(Step step, Snapshot? screen, int line)
    {
        var next = Add(step, screen, line);
        return next with { IsUnsaved = IsUnsaved && next.IsUnsaved };
    }

    public OpenEnd Add(Step step, Snapshot? screen, int line, Snapshot? before = null)
    {
        var next = step switch
        {
            Step.Fill(var number, _) => IsSearch(screen?.Elements.FirstOrDefault(element => element.Ref == number)?.Label ?? "") ? this : Changed,
            Step.FillField(var name, _, _) => IsSearch(name) ? this : Changed,
            Step.Type => Changed with { IsSent = step.PressesReturn },
            Step.Key(var keys) when KeyCombo.Parse(keys) == SaveKeys => Kept,
            Step.Key when step.PressesReturn => this with { IsSent = true },
            Step.ClickRef(var number, _) => Press(screen?.Elements.FirstOrDefault(element => element.Ref == number)),
            Step.Click(var name) => Press(screen?.Elements.FirstOrDefault(element => element.IsEnabled && Name(element.Label) == Name(name))),
            _ => this,
        };
        return next.IsKept && screen is not null && IsLast(step, screen) ? next with { Saved = (line, before ?? screen), IsListening = true } : next;
    }

    public bool Awaits(ScreenElement item) => Moved.Contains(Name(item.Label)) || IsUnsaved && Words(item.Label) is [var verb, ..] && Keepers.Contains(verb);

    private OpenEnd Press(ScreenElement? item)
    {
        if (item is null || Words(item.Label) is not [var verb, ..]) return this;
        if (Keepers.Contains(verb)) return Kept;
        if (Choices.Contains(item.Role)) return Changed;
        return Movers.Contains(verb) ? this with { IsKept = false, Moved = [.. Moved, Name(item.Label)] } : this with { IsKept = false, HasLeftAChange = HasLeftAChange || IsUnsaved };
    }

    public bool IsSaved(Snapshot screen, IEnumerable<Snapshot> passed) => AnswerOn(screen, passed) is SaveAnswer.Kept;

    public (OpenEnd Next, (int Line, string Told)? Refusal) Listen(Snapshot screen, IEnumerable<Snapshot> passed, IReadOnlyList<string> history)
    {
        var next = this with { IsListening = false };
        return Saved is { Line: var line } && line < history.Count && AnswerOn(screen, passed) is SaveAnswer.Refused(var answer)
            ? (next with { IsUnsaved = true, IsKept = false, Refusals = [.. Refusals, Name(answer)] }, (line, $"{history[line]}: a tela respondeu “{Snapshot.ShortName(answer)}”"))
            : (next, null);
    }

    private SaveAnswer? AnswerOn(Snapshot screen, IEnumerable<Snapshot> passed) => IsKept && Saved is { Before: var before } ? SaveAnswer.On(screen, before, passed, Refusals) : null;

    private static bool IsSearch(string field) => Searches.Overlaps(Words(field));

    private OpenEnd Changed => this with { IsUnsaved = true, IsKept = false, HasChanged = true, IsSent = false };
    private OpenEnd Kept => this with { IsUnsaved = false, IsKept = true, HasChanged = true };
}
