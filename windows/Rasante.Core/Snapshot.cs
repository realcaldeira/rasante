namespace Rasante.Core;

public sealed record ScreenElement(int Ref, string Role, string Label, string Value = "", bool IsEnabled = true, bool IsSecure = false)
{
    internal string Name => $"{Role}\n{Label}";
}

/// <summary>A janela em uso, como o modelo a vê.</summary>
public sealed partial class Snapshot(string appId, string appName, string windowTitle = "", IReadOnlyList<ScreenElement>? elements = null, bool isCut = false, IEnumerable<ScrollDirection>? goesOn = null)
{
    public string AppId { get; } = appId;
    public string AppName { get; } = appName;
    public string WindowTitle { get; } = windowTitle;
    public IReadOnlyList<ScreenElement> Elements { get; } = elements ?? [];
    /// <summary>Se a janela tem mais do que coube na leitura.</summary>
    public bool IsCut { get; } = isCut;
    public IReadOnlySet<ScrollDirection> GoesOn { get; } = (goesOn ?? []).ToHashSet();

    private const int LongestName = 120;
    /// <summary>O que cabe das telas anteriores. Mais do que isso atrasaria a resposta.</summary>
    internal const int LongestMemory = 12_000;

    /// <summary>Cada leitura dá números novos aos elementos, então eles não contam.</summary>
    internal bool LooksLike(Snapshot other) =>
        AppId == other.AppId && WindowTitle == other.WindowTitle && Elements.Count == other.Elements.Count
        && Elements.Zip(other.Elements).All(pair =>
            (pair.First.Role, pair.First.Label, pair.First.Value, pair.First.IsEnabled) == (pair.Second.Role, pair.Second.Label, pair.Second.Value, pair.Second.IsEnabled));

    /// <summary>O número que tem agora o item que na outra leitura tinha este. null se não dá para ter certeza de qual é.</summary>
    internal int? NumberOf(int old, Snapshot before)
    {
        if (before.Elements.FirstOrDefault(element => element.Ref == old) is not { } item || TwinOf(item, before) is not { } same || !IsInPlace(same, item, before)) return null;
        // Uma caixa que já não está como ele viu seria marcada ao contrário.
        return item.Role is "checkbox" or "toggle" && same.Value != item.Value ? null : same.Ref;
    }

    internal ScreenElement? TwinOf(ScreenElement item, Snapshot before)
    {
        ScreenElement[] Twins(Snapshot screen) => [.. screen.Elements.Where(element => element.Role == item.Role && Words(element.Label).SequenceEqual(Words(item.Label)))];
        ScreenElement[] then = Twins(before), now = Twins(this);
        return then.Length == now.Length && Array.IndexOf(then, item) is >= 0 and var place ? now[place] : null;
    }

    internal bool IsInPlace(ScreenElement item, ScreenElement old, Snapshot before)
    {
        ScreenElement[] then = [.. before.Elements];
        int here = Array.IndexOf([.. Elements], item), there = Array.IndexOf(then, old);
        if (here < 0 || there < 0) return true;
        var times = then.CountBy(element => element.Name).ToDictionary();
        int[] marks = [.. Enumerable.Range(0, then.Length).Where(place => place != there && then[place].Label != "" && times[then[place].Name] == 1)];
        int[] nearby = [.. marks.TakeWhile(mark => mark < there).TakeLast(1), .. marks.SkipWhile(mark => mark < there).Take(1)];
        if (nearby is [] || nearby.Any(mark => Elements.ElementAtOrDefault(here + mark - there)?.Name == then[mark].Name)) return true;
        var now = Elements.Select((element, place) => (element.Name, Place: place)).GroupBy(element => element.Name).Where(same => same.Count() == 1).ToDictionary(same => same.Key, same => same.First().Place);
        var hasTurned = marks.Any(mark => now.TryGetValue(then[mark].Name, out var place) && place < here != mark < there);
        return !hasTurned && (before.GoesOn.Count == 0 || !HasOtherContent(before) || !before.HasOtherContent(this));
    }

    internal const int OtherContent = 3;

    internal IEnumerable<string> Names => Elements.Where(element => element.Label != "").Select(element => element.Name).Distinct();

    internal bool HasOtherContent(Snapshot before) => Names.Except(before.Names).Count() >= OtherContent;

    /// <summary>Se este item já estava assim na outra leitura, e a página ainda é aquela: o que estava escrito nela continua aqui.</summary>
    internal bool HasKept(ScreenElement item, Snapshot before)
    {
        static HashSet<string> Written(Snapshot screen) => [.. screen.Elements.Where(element => element.Role is not ("button" or "checkbox" or "toggle" or "radio")).Select(PlainLine)];
        return WindowTitle == before.WindowTitle && before.Elements.Any(element => PlainLine(element) == PlainLine(item)) && Written(before).IsSubsetOf(Written(this));
    }

    /// <summary>
    /// Uma linha por elemento. O texto da tela nunca abre linha, fecha aspas ou forma uma marca, para não se passar por
    /// outro elemento nem pelo pedido.
    /// </summary>
    public string Outline => OutlineOf(Line);

    internal string OutlineOf(Func<ScreenElement, string> line) => string.Join('\n', [Header, .. Elements.Select(line), .. Mark("more above", GoesOn.Contains(ScrollDirection.Up)), .. Mark("more below", GoesOn.Contains(ScrollDirection.Down)), .. Mark("cut", IsCut)]);

    private static string[] Mark(string line, bool isShown) => isShown ? [line] : [];

    /// <summary>O que estava escrito nas telas anteriores, da mais antiga à mais nova. Sem os números: ali já não dá para clicar.</summary>
    internal IReadOnlyList<string> Memory(IReadOnlyList<Snapshot> earlier, Snapshot? saidOn = null)
    {
        List<Snapshot> distinct = [];
        foreach (var screen in Enumerable.Reverse(earlier))
            if (!distinct.Prepend(this).Any(screen.LooksLike)) distinct.Add(screen);
        var whole = Recall(distinct, [], saidOn);
        if (whole.IsComplete) return whole.Lines;
        var common = distinct.SelectMany(screen => screen.Elements.Select(PlainLine).Distinct()).GroupBy(line => line)
            .Where(times => times.Count() is >= ManyScreens and var count && count * 5 >= distinct.Count * 3).Select(times => times.Key).ToHashSet();
        var room = LongestMemory / 6;
        string[] shared = [.. distinct[0].Elements.Select(PlainLine).Where(common.Contains).TakeWhile(line => (room -= line.Length) >= 0)];
        return [.. shared.Length == 0 ? [] : shared.Prepend("on most of the screens below"), .. Recall(distinct, common, saidOn).Lines];
    }

    private const int ManyScreens = 3;

    private const string WhereTheUserSpoke = "the user was on this screen when they made the request:";

    private (IReadOnlyList<string> Lines, bool IsComplete) Recall(IReadOnlyList<Snapshot> distinct, HashSet<string> common, Snapshot? saidOn)
    {
        var known = Elements.Where(element => element.Role != "text").Select(PlainLine).ToHashSet();
        var room = common.Count == 0 ? LongestMemory : LongestMemory * 5 / 6;
        List<string[]> screens = [];
        foreach (var screen in distinct)
        {
            // Um botão repetido é só o menu do site. Já um texto repetido pode ser de outra coisa: dois clientes na mesma cidade.
            var same = EdgesOf(screen);
            var middle = screen.Elements.Skip(same.Top).SkipLast(same.Bottom);
            string[] lines = [.. middle.Where(element => element.Role == "text" || element.Value != "" || known.Add(PlainLine(element))).Select(PlainLine).Where(line => !common.Contains(line))];
            if (lines.Length == 0) continue;
            string[] heading = [.. Mark(WhereTheUserSpoke, saidOn is not null && screen.LooksLike(saidOn)), screen.Header, .. Mark($"starts with the same {same.Top} items as <screen>", same.Top > 0)];
            string[] fitting = [.. heading.Concat(lines).Concat(Mark($"ends with the same {same.Bottom} items as <screen>", same.Bottom > 0)).TakeWhile(line => (room -= line.Length) >= 0)];
            if (fitting.Length > heading.Length) screens.Add(fitting);
            if (room < 0) break;
        }
        return ([.. Enumerable.Reverse(screens).SelectMany(lines => lines)], room >= 0);
    }

    private const int ShortestEdge = 8;

    private (int Top, int Bottom) EdgesOf(Snapshot screen)
    {
        static bool IsSame((ScreenElement Earlier, ScreenElement Now) pair) => pair.Earlier.Value == "" && PlainLine(pair.Earlier) == PlainLine(pair.Now);
        var top = screen.Elements.Zip(Elements).TakeWhile(IsSame).Count();
        var bottom = screen.Elements.Skip(top).Reverse().Zip(Elements.Skip(top).Reverse()).TakeWhile(IsSame).Count();
        return (top < ShortestEdge ? 0 : top, bottom < ShortestEdge ? 0 : bottom);
    }

    private string Header => $"app {Quoted(AppName)}" + (WindowTitle == "" ? "" : $" window {Quoted(WindowTitle)}");

    internal string Line(ScreenElement element) => $"{element.Ref} {PlainLine(element)}";

    internal static string PlainLine(ScreenElement element)
    {
        var line = $"{element.Role} {Quoted(element.Label)}";
        if (element.IsSecure) line += " secure";
        else if (element.Value != "") line += $" = {Quoted(element.Value)}";
        return element.IsEnabled ? line : line + " off";
    }

    /// <summary>O que veio da tela ou do modelo, numa linha só e sem nada que forme uma marca.</summary>
    internal static string Tamed(string text) => string.Join(' ', SplitAtSpaces(text)).Replace('<', '‹').Replace('>', '›');

    /// <summary>O nome de um elemento, que num site pode ser um parágrafo inteiro.</summary>
    internal static string ShortName(string label)
    {
        // Conta o que se vê, para não cortar um emoji ao meio.
        return Beginning(Tamed(label), LongestName);
    }

    private static string Quoted(string text) => $"\"{ShortName(text).Replace('"', '\'')}\"";
}
