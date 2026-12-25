namespace Rasante.Core;

internal sealed class Listing
{
    private const int FewestMarks = 2, ShortestEdge = 3;

    private readonly string appId, windowTitle;
    private readonly HashSet<string> edges, names;
    private readonly Dictionary<string, int> places;

    private Listing(string appId, string windowTitle, HashSet<string> edges, ScreenElement[] rows)
    {
        (this.appId, this.windowTitle, this.edges, Rows) = (appId, windowTitle, edges, rows);
        (names, places) = ([.. rows.Select(row => row.Name)], PlacesOf(rows));
    }

    public ScreenElement[] Rows { get; }

    public static Listing Of(IReadOnlyList<Snapshot> pages, ScrollDirection direction) => new Listing(pages[0].AppId, pages[0].WindowTitle, [], []).With(pages, direction);

    public Listing With(IReadOnlyList<Snapshot> pages, ScrollDirection direction)
    {
        HashSet<string> known = [.. edges, .. EdgesOf(pages)];
        Listing list = new(appId, windowTitle, known, [.. Rows.Where(row => !known.Contains(row.Name))]);
        var last = list.ShiftOf(pages[0]) is { } start ? (start, list.ItemsOf(pages[0]).Length) : ((int Shift, int Count)?)null;
        foreach (var page in pages.Select(list.ItemsOf).ToArray())
        {
            var nearby = last is var (at, count) ? direction == ScrollDirection.Down ? (at, at + count) : (at - page.Length, at) : ((int First, int Last)?)null;
            var shift = list.PlaceOf(page, nearby)?.Shift ?? (direction == ScrollDirection.Down ? nearby?.Last : nearby?.First) ?? 0;
            int above = Math.Max(0, -shift), below = Math.Max(0, page.Length + shift - list.Rows.Length);
            list = new(appId, windowTitle, known, [.. page.Take(above), .. list.Rows, .. page.TakeLast(below)]);
            last = (shift + above, page.Length);
        }
        return list;
    }

    public int? ShiftOf(Snapshot screen) =>
        appId == screen.AppId && windowTitle == screen.WindowTitle && screen.Names.Except(names).Except(edges).Count() < Snapshot.OtherContent
        && PlaceOf(ItemsOf(screen)) is { Marks: >= FewestMarks } best ? best.Shift : null;

    public int? IndexOf(ScreenElement item, Snapshot screen)
    {
        var items = ItemsOf(screen);
        if (ShiftOf(screen) is not { } shift || Array.IndexOf(items, item) is not (>= 0 and var place) || !IsInside(place + shift)) return null;
        return Enumerable.Range(place - 1, 3).Where(at => at >= 0 && at < items.Length && IsInside(at + shift)).All(at => items[at].Name == Rows[at + shift].Name) ? place + shift : null;
    }

    public ScrollDirection? WayFrom(Snapshot screen, int goal)
    {
        if (ShiftOf(screen) is not { } shift) return null;
        var items = ItemsOf(screen);
        int[] shown = [.. PlacesOf(items).Where(mark => places.TryGetValue(mark.Key, out var row) && Math.Abs(row - mark.Value - shift) <= items.Length).Select(mark => places[mark.Key])];
        if (shown is []) return null;
        return goal < shown.Min() ? ScrollDirection.Up : goal > shown.Max() ? ScrollDirection.Down : null;
    }

    private bool IsInside(int place) => place >= 0 && place < Rows.Length;

    private ScreenElement[] ItemsOf(Snapshot screen) => [.. screen.Elements.Where(element => element.Label != "" && !edges.Contains(element.Name))];

    private static Dictionary<string, int> PlacesOf(ScreenElement[] items) =>
        items.Select((item, place) => (item.Name, Place: place)).GroupBy(item => item.Name).Where(same => same.Count() == 1).ToDictionary(same => same.Key, same => same.First().Place);

    private (int Shift, int Marks)? PlaceOf(ScreenElement[] page, (int First, int Last)? nearby = null)
    {
        var marks = PlacesOf(page).Where(mark => places.ContainsKey(mark.Key)).Select(mark => places[mark.Key] - mark.Value).Where(shift => nearby is not var (first, last) || first <= shift && shift <= last);
        return marks.GroupBy(shift => shift).Select(same => (Shift: same.Key, Marks: same.Count(), Likeness: LikenessOf(page, same.Key))).Where(fit => fit.Likeness > 0)
            .OrderByDescending(fit => fit.Likeness).ThenByDescending(fit => fit.Shift).Select(fit => ((int, int)?)(fit.Shift, fit.Marks)).FirstOrDefault();
    }

    private int LikenessOf(ScreenElement[] page, int shift) => page.Select((item, place) => !IsInside(place + shift) ? 0 : item.Name == Rows[place + shift].Name ? 1 : -1).Sum();

    private static IEnumerable<string> EdgesOf(IReadOnlyList<Snapshot> pages)
    {
        string[][] names = [.. pages.Select(page => page.Elements.Select(element => element.Name).ToArray())], backwards = [.. names.Select(page => Enumerable.Reverse(page).ToArray())];
        return names.All(page => page.SequenceEqual(names[0])) ? [] : [.. names[0].Take(EdgeOf(names)), .. backwards[0].Take(EdgeOf(backwards))];
    }

    private static int EdgeOf(string[][] pages)
    {
        bool[] same = [.. Enumerable.Range(0, pages.Min(page => page.Length)).Select(place => pages.All(page => page[place] == pages[0][place]))];
        int RunFrom(int place) => same.Skip(place).TakeWhile(isSame => isSame).Count();
        var end = RunFrom(0);
        while (end < same.Length && RunFrom(end + 1) is >= ShortestEdge and var run) end += 1 + run;
        return end;
    }
}

internal sealed record Bearing(Listing List, int? Goal, bool IsShared)
{
    public ScrollDirection? WayFrom(Snapshot screen) => Goal is { } goal ? List.WayFrom(screen, goal) : null;

    public bool IsAnother(ScreenElement item, Snapshot screen) => IsShared && List.ShiftOf(screen) is not null && (Goal is null || List.IndexOf(item, screen) != Goal);
}

internal static class Listings
{
    public static void Remember(this List<Listing> lists, IReadOnlyList<Snapshot> pages, ScrollDirection direction)
    {
        if (direction is not (ScrollDirection.Down or ScrollDirection.Up)) return;
        var known = lists.FindLastIndex(list => list.ShiftOf(pages[0]) is not null);
        if (known < 0) lists.Add(Listing.Of(pages, direction));
        else lists[known] = lists[known].With(pages, direction);
    }
}
