using System.Text.RegularExpressions;

namespace Rasante.Core;

internal sealed record ItemName(string[] Name, int Least, string Label = "")
{
    public bool IsNamedIn(string[] label) => label is not [] && label.Zip(Name).All(pair => pair.First == pair.Second);
    public bool IsMentionedIn(string[] label) => IsNamedIn(label) || PlacesIn(label).Any();

    public IEnumerable<(int Start, int End)> PlacesIn(string[] said) =>
        from start in Enumerable.Range(0, said.Length)
        let count = said.Skip(start).Zip(Name).TakeWhile(pair => pair.First == pair.Second).Count()
        where count >= Least
        select (start, start + count);
}

internal static partial class Claimed
{
    private static readonly HashSet<string> Untouchable = ["text", "field"];
    private static readonly Worded Within = new(["em", "na", "nas", "no", "nos"], ["in", "on", "inside", "under"]);
    private static readonly Worded Connectors = new(["agora", "ai", "depois", "e", "entao", "ja"], ["now", "then", "and", "next", "so", "also"]);
    private static readonly Worded HandedBack = new(
        ["calcule", "cole", "coloque", "copie", "crie", "digite", "escolha", "escreva", "faca", "insira", "marque", "mova", "preencha", "selecione"],
        ["calculate", "choose", "create", "fill", "insert", "paste", "pick", "please", "put", "select", "write"]);
    private static readonly HashSet<string> Clitics = ["la", "lo", "las", "los"];
    private static readonly Worded Lacks = new(["falta", "faltam", "faltou", "faltaram"], ["missing", "left", "remaining", "pending"]);
    private static readonly Worded Denials = new(["nao", "nada", "ninguem", "nenhum", "nenhuma", "sem"], ["not", "nothing", "nobody", "no", "none", "without", "t", "isn", "aren"]);
    private static readonly Worded Findings = new(
        ["achei", "aparece", "aparecem", "apareceu", "apareceram", "consegui", "encontrei", "localizei", "pude", "vejo", "vi"],
        ["able", "access", "find", "found", "get", "locate", "open", "possible", "reach", "read", "see", "spot", "visible"]);
    private static readonly HashSet<string> Existing = ["ha", "tem", "existe"], Wanted = ["botao", "campo", "como", "lugar", "opcao"];
    private static readonly Worded NobodyElse = new(["mais", "mudanca", "nada", "nenhum", "nenhuma", "ninguem", "outra", "outras", "outro", "outros"], ["another", "else", "more", "other", "others"]);
    private static readonly Worded Links = new(["e", "and"], ["and"]);
    private static readonly Worded Joiners = new(
        ["o", "a", "os", "as", "do", "da", "dos", "das", "no", "na", "r", "reais"],
        ["the", "a", "an", "of", "in", "on", "dollars", "for", "with", "is", "are", "was", "were"]);
    private static readonly Worded Fillers = Joiners.Union(new Worded(["ainda", "apenas", "so", "tambem"], ["still", "only", "just", "also", "to", "do"]));
    private static readonly Worded Unsaid = Joiners.Union(Links, new Worded(
        ["que", "quanto", "valor", "valores", "saldo", "saldos", "divida", "dividas", "preco", "precos"],
        ["that", "what", "how", "much", "value", "values", "amount", "amounts", "balance", "balances", "debt", "debts", "price", "prices"]));
    private static readonly Worded Sums = new(["somei", "soma", "comparei", "calculei", "total"], ["added", "sum", "compared", "calculated", "total", "summed"]);
    private static readonly HashSet<string> Readings = ["percorri", "rolei"], Changes = ["apertar", "arrastar", "clicar", "digitar", "preencher"];
    private static readonly HashSet<string> Deeds = ["abrir", "apertar", "arrastar", "clicar", "desenhar", "digitar", "limpar", "mostrar", "mostrei", "parar", "preencher", "rolar"];
    private static readonly HashSet<string> Marks = ["desenhar", "mostrar", "mostrei"], Writings = ["digitar", "preencher"];
    private static readonly HashSet<string> ReadyTexts = ["colar", "encaminhar", "forward", "modelo", "modelos", "paste", "template", "templates"];
    private static readonly Regex Click = new("^clicar em “([^”]*)”(: deu certo, a tela mudou)?\\z", RegexOptions.CultureInvariant);
    private static readonly Regex Paste = new(@"^apertar (?:cmd|ctrl)\+v\z", RegexOptions.CultureInvariant);
    private static readonly Regex Quoted = new("[“\"][^”\"]*[”\"]", RegexOptions.CultureInvariant), Aside = new(@"\([^)]*\)", RegexOptions.CultureInvariant);
    private static readonly Regex Thousands = new(@"(\d)\.(\d)", RegexOptions.CultureInvariant);
    public const string TourOpening = "percorri e só li, sem mudar nada: ", AtTheEnd = "a tela já está no fim";
    private static readonly Regex TouredNames = new("^(?:“.+?”(?:, )?)+", RegexOptions.CultureInvariant);
    private static readonly Regex FirstName = new("“(.+?)”", RegexOptions.CultureInvariant), LeftOpen = new("A tela de “(.+?)” ficou aberta", RegexOptions.CultureInvariant);
    private static readonly Regex Spoken = new(@"[\p{L}\p{N}\p{M}]+", RegexOptions.CultureInvariant);

    public static IEnumerable<string[]> Sentences(this string text) => Quoted.Replace(text, "").Split('.', '!', '?', ';').Select(Words);

    private static string[][] ListsOf(string summary) => [.. Thousands.Replace(Aside.Replace(summary, " "), "$1$2").Replace(",", ByLanguage(" e ", " and ")).Sentences()];

    public static string WithAsides(this string summary) => $"{summary}. {summary.Replace('(', ' ').Replace(')', ';')}";

    private static bool IsInfinitive(string word) => word is [.., 'a' or 'e' or 'i' or 'o', 'r'];

    public static string TellingItIsUnsaved(this string summary)
    {
        var notice = Tr("Falta salvar.", "It isn't saved yet.");
        var said = summary.Trim();
        if (Words(said).Any(word => IsEnglish ? word is ['s', 'a', 'v', ..] : word is ['s', 'a', 'l', 'v', ..] or ['g', 'r', 'a', 'v', ..])) return summary;
        return said switch { "" => notice, [.., '.' or '!' or '?' or '…'] => $"{said} {notice}", _ => $"{said}. {notice}" };
    }

    public static bool PromisesMore(this string summary) => IsEnglish ? PromisesMoreInEnglish(summary) : summary.Sentences().Any(said =>
        Enumerable.Range(0, Math.Max(0, said.Length - 1)).Any(place => said[place] == "vou" && IsInfinitive(said[place + 1])
            && (place == 0 || Connectors.Contains(said[place - 1])) && !said[..place].Contains("que")));

    public static bool HandsItBack(this string summary) => summary.Replace(",", ByLanguage(" e ", " and ")).Sentences().Any(said =>
        Enumerable.Range(0, said.Length).Any(place => HandedBack.Contains(said[place]) && (place == 0 || Connectors.Contains(said[place - 1])) && !said[..place].Contains(ByLanguage("que", "that"))));

    private static bool AdmitsNotSeeing(string summary) => IsEnglish ? AdmitsNotSeeingInEnglish(summary) : summary.Replace(',', ';').Sentences().Any(said => Enumerable.Range(0, said.Length).Any(place => said[place] == "nao" && !said[..place].Contains("que") && said[(place + 1)..] switch
    {
        ["deu", "para" or "pra", ..] or ["foi", "possivel", ..] => true,
        [var verb, var thing, ..] when Existing.Contains(verb) && Wanted.Contains(thing) => true,
        [var verb, .. var rest] => Findings.Contains(verb) && !(rest is [var next, ..] && NobodyElse.Contains(next)),
        _ => false,
    }));

    public static bool AdmitsALack(this string summary, Restrictions restrictions, IEnumerable<Snapshot>? screens = null)
    {
        if (AdmitsNotSeeing(summary)) return true;
        if (summary.Sentences().Any(said => IsEnglish ? LeavesAnOrder(said, restrictions) : Enumerable.Range(0, said.Length).Any(place => Lacks.Contains(said[place]) && !Denials.Overlaps(said[..place].TakeLast(2))
            && said.Skip(place + 1).SkipWhile(word => word is "so" or "apenas").ToArray() is [var first, .. var rest]
            && (rest is [var next, ..] && Clitics.Contains(next) ? first + "r" : first) is var verb && IsInfinitive(verb)
            && restrictions.Forbids(new Step.Click(verb)) is null && !OpenEnd.IsEnding(verb)))) return true;
        var lists = ListsOf(summary);
        return (screens ?? []).SelectMany(screen => NamesIn(screen, summary)).SelectMany(names => names).Any(name => IsLacking(name, lists));
    }

    private static bool IsLacking(ItemName name, string[][] lists) => !(IsEnglish ? Reach.IsAnOrder(name.Name[0]) : IsInfinitive(name.Name[0])) && lists.Any(said => name.PlacesIn(said).Any(place =>
    {
        string[] before = [.. said[..place.Start].Reverse().SkipWhile(Fillers.Contains)], after = said[place.End..];
        if (IsEnglish && SaysItIsMissing(after)) return true;
        var isMissing = before is [var verb, .. var rest] && Lacks.Contains(verb) && !Denials.Overlaps(rest.Take(2));
        return isMissing && (after is [] || Links.Contains(after[0])) || (IsEnglish ? after is ["not", "yet"] : after is ["ainda", "nao"]);
    }));

    private static IEnumerable<ItemName[]> NamesIn(Snapshot screen, string summary)
    {
        HashSet<string> firsts = [.. Words(summary)], capitals = [.. Spoken.Matches(summary).Where(word => char.IsUpper(word.Value[0])).SelectMany(word => Words(word.Value))];
        return screen.Elements.Where(element => !Untouchable.Contains(element.Role)).Select(element => (element.Role, IsProper: char.IsUpper(element.Label.FirstOrDefault(char.IsLetter)), Name: Words(element.Label), Label: Snapshot.ShortName(element.Label)))
            .Where(item => item.Name is [var first, ..] && (item.IsProper ? capitals : firsts).Contains(first)).GroupBy(item => item.Role)
            .Select(group => group.Select(item => new ItemName(item.Name, item.Name[0].Length > 2 && group.Count(other => other.Name[0] == item.Name[0]) == 1 ? 1 : item.Name.Length, item.Label)).ToArray());
    }

    private static string[] Toured(IEnumerable<string> history) =>
        [.. history.Where(line => line.StartsWith(TourOpening, StringComparison.Ordinal)).SelectMany(line => FirstName.Matches(TouredNames.Match(line[TourOpening.Length..]).Value)).Select(name => name.Groups[1].Value)];

    private static bool HasRolled(IEnumerable<string> history) => history.Any(line => line == AtTheEnd || Words(line).Any(word => word is "rolar" or "rolei"));

    public static bool TellsOnlyWhatWasRead(this IEnumerable<string> history) => !StartingWith(Deeds, history).Any();

    public static bool HasWritten(this IReadOnlyCollection<string> history) => StartingWith(Marks, history).Any() || history.Any(Writes);

    public static IEnumerable<string> WhatWasTried(this IEnumerable<string> history) => StartingWith([.. Deeds, .. Readings], history);

    private static bool HasTouched(IEnumerable<string> history, ItemName item, ItemName[] names)
    {
        bool isOpen = false, wasClicked = false;
        foreach (var line in history)
        {
            var (verb, label) = PartsOf(line);
            if (verb == "percorri") (isOpen, wasClicked) = (item.IsNamedIn(label), false);
            else if (verb == "clicar" && item.IsNamedIn(label)) (isOpen, wasClicked) = (true, true);
            else if (verb == "clicar" && label is [var first, ..] && Engine.WaysBack.Contains(first) || line.StartsWith("apertar alt+left", StringComparison.Ordinal)) (isOpen, wasClicked) = (false, false);
            else if (isOpen && Changes.Contains(verb))
            {
                if (wasClicked || verb != "clicar" || !names.Any(name => name.IsNamedIn(label))) return true;
                isOpen = false;
            }
        }
        return wasClicked;
    }

    private static bool HasWritten(IEnumerable<string> history, ItemName item, ItemName[] names)
    {
        bool isOpen = false, wasChosen = false, isForwarding = false;
        foreach (var line in history)
        {
            var (verb, label) = PartsOf(line);
            var isChosen = verb == "clicar" && names.Any(name => name.IsMentionedIn(label));
            if (verb == "percorri" || isChosen) isOpen = item.IsMentionedIn(label) || isOpen && wasChosen && isChosen;
            if (isChosen || verb == "percorri" || Changes.Contains(verb)) (wasChosen, isForwarding) = (isChosen, isForwarding && isChosen || UsesAReadyText(line));
            if ((Writes(line) || isForwarding && isChosen) && (isOpen || item.PlacesIn(Words(line)).Any())) return true;
        }
        return false;
    }

    private static bool Writes(string line) => Words(line) is [var verb, ..] && Writings.Contains(verb) || Paste.IsMatch(line) || UsesAReadyText(line);

    private static bool UsesAReadyText(string line) => PartsOf(line) is ("clicar", var label) && ReadyTexts.Overlaps(label);

    private static (string Verb, string[] Label) PartsOf(string line)
    {
        var verb = Words(line).FirstOrDefault() ?? "";
        return (verb, (verb == "percorri" ? LeftOpen : FirstName).Match(line) is { Success: true } match ? Words(match.Groups[1].Value) : []);
    }

    private static IEnumerable<string> StartingWith(HashSet<string> verbs, IEnumerable<string> history) => history.Where(line => Words(line) is [var first, ..] && verbs.Contains(first));

    public static bool Lists(this string summary, ItemName one, ItemName other) => AreListed(one, other, ListsOf(summary), []);

    private static bool AreListed(ItemName one, ItemName other, string[][] lists, ItemName[] names) => lists.Any(said =>
    {
        (int Start, int End)[] named = [.. names.SelectMany(name => name.PlacesIn(said))];
        return one.PlacesIn(said).Any(first => other.PlacesIn(said).Any(second =>
        {
            var (start, end) = first.Start < second.Start ? (first.End, second.Start) : (second.End, first.Start);
            if (start >= end) return false;
            var gap = said[start..end];
            var lead = Enumerable.Range(0, Math.Min(first.Start, second.Start)).LastOrDefault(place =>
                !Unsaid.Contains(said[place]) && !long.TryParse(said[place], out _) && !named.Any(at => at.Start <= place && place < at.End), -1);
            return !(lead >= 0 && Sums.Contains(said[lead])) && Links.Overlaps(gap) && gap.All(word => Links.Contains(word) || Joiners.Contains(word) || long.TryParse(word, out _));
        }));
    });

    public static string? TellingWhoReceivedNoText(this string summary, IReadOnlyCollection<string> history, IEnumerable<Snapshot> screens)
    {
        static (string Names, string Verb) Told(IEnumerable<ItemName> names)
        {
            string[] labels = [.. names.Select(name => $"“{name.Label}”").Distinct()];
            return labels is [.. [_, ..] others, var last] ? ($"{string.Join(", ", others)} e {last}", "receberam") : (labels[0], "recebeu");
        }
        var lists = ListsOf(summary);
        foreach (var names in screens.SelectMany(screen => NamesIn(screen, summary)))
        {
            ItemName[] written = [.. names.Where(name => HasWritten(history, name, names))];
            HashSet<ItemName> together = [.. written];
            while (names.FirstOrDefault(name => !together.Contains(name) && together.Any(one => AreListed(one, name, lists, names))) is { } next) together.Add(next);
            ItemName[] missing = [.. names.Where(name => together.Contains(name) && !written.Contains(name))];
            if (missing is []) continue;
            var (left, right) = (Told(missing), Told(written));
            return $"falta: {left.Names} não {left.Verb} texto nenhum. {right.Names} {right.Verb}.";
        }
        return null;
    }

    internal static bool StillShowsWhatWasClicked(this BrainRequest request) => request is { Screens: > 0, Claim: null, History: [.., var last] } && Click.Match(last) is { Success: true } click
        && (click.Groups[2].Success || request.Snapshot.Elements.Any(element => element.IsEnabled && Snapshot.ShortName(element.Label) == click.Groups[1].Value));

    public static string? UnseenRest(this BrainRequest request, IReadOnlyCollection<string> history, IReadOnlyList<Snapshot> screens)
    {
        if (!request.IsAboutAll() || HasRolled(history) || Toured(history) is not [var first, ..] toured) return null;
        var list = screens.LastOrDefault(screen => toured.All(name => screen.Elements.Any(item => item.Role != "text" && item.Label.Mentions(name))));
        string[] sides = [.. new[] { (Side: ScrollDirection.Up, Told: "mais acima"), (Side: ScrollDirection.Down, Told: "mais abaixo") }.Where(way => list?.GoesOn.Contains(way.Side) == true).Select(way => way.Told)];
        return sides is [] ? null : $"falta: a lista de “{first}” continua {string.Join(" e ", sides)}, e o resto dela ainda não foi visto.";
    }

    public static bool ListsUntouched(this string summary, IReadOnlyList<string> history, IEnumerable<Snapshot> screens)
    {
        var lists = ListsOf(summary);
        return screens.Any(screen => NamesIn(screen, summary).Any(names => names.Any(one => HasTouched(history, one, names) && names.Any(other => !HasTouched(history, other, names) && AreListed(one, other, lists, names)))));
    }

    public static bool SkipsThePlace(this BrainRequest request, IEnumerable<string> history, IReadOnlyList<Snapshot> screens)
    {
        var clauses = Reach.ClausesIn([request.Utterance, .. request.Later]).Select(clause => clause.SkipWhile(Reach.Openings.Contains).ToArray());
        string[][] places = [.. clauses.Where(clause => clause is [var first, ..] && Within.Contains(first)).Select(clause => clause[1..])];
        if (places is []) return false;
        string[][] visited = [.. history.WhatWasTried().Select(Words), .. screens.Select(screen => Words(screen.WindowTitle))];
        return screens.SelectMany(screen => screen.Elements).Where(element => !Untouchable.Contains(element.Role)).Select(element => Words(element.Label)).Any(name =>
            name is not [] && places.Any(said => said.AsSpan().StartsWith(name)) && !visited.Any(said => new ItemName(name, name.Length).PlacesIn(said).Any()));
    }
}
