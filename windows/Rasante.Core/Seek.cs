using System.Text;

namespace Rasante.Core;

internal static class WrittenText
{
    public static bool Mentions(this string whole, string wanted)
    {
        string text = Fold(whole), piece = Fold(wanted);
        if (piece == "") return false;
        for (var place = text.IndexOf(piece, StringComparison.Ordinal); place >= 0; place = text.IndexOf(piece, place + 1, StringComparison.Ordinal))
        {
            Rune.DecodeLastFromUtf16(text.AsSpan(0, place), out var before, out _);
            Rune.DecodeFromUtf16(text.AsSpan(place + piece.Length), out var after, out _);
            if (!IsInsideAWord(before) && !IsInsideAWord(after)) return true;
        }
        return false;

        static bool IsInsideAWord(Rune letter) => Rune.IsLetter(letter) || Rune.IsNumber(letter);
    }
}

public sealed partial class Snapshot
{
    internal (string Text, string Label)? Mention(IReadOnlyList<string> texts)
    {
        foreach (var item in Elements)
            foreach (var text in texts)
            {
                if (item.Label.Mentions(text)) return (text, item.Label);
                if (item.Value.Mentions(text)) return (text, item.Value);
            }
        return null;
    }
}

public sealed partial class Snapshot
{
    internal string[]? NumbersThatChanged(Snapshot other)
    {
        if (AppId != other.AppId || WithoutNumbers(WindowTitle) != WithoutNumbers(other.WindowTitle) || Elements.Count != other.Elements.Count) return null;
        List<string> names = [];
        foreach (var (item, before) in Elements.Zip(other.Elements))
        {
            if (item.Label == before.Label && item.Value == before.Value) continue;
            if (Named(item) != Named(before)) return null;
            names.Add(Named(item));
        }
        return [.. names];

        static string Named(ScreenElement item) => $"{item.Role}\n{WithoutNumbers(item.Label)}\n{WithoutNumbers(item.Value)}";
        static string WithoutNumbers(string text) => string.Concat(text.Where(letter => !char.IsNumber(letter)));
    }
}

internal sealed class Clocks
{
    private const int MostAtOnce = 2;
    private static readonly TimeSpan LongestTick = TimeSpan.FromMilliseconds(1100);
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    private readonly HashSet<string> ticking = [];
    private readonly HashSet<string> steady = [];

    public async Task<(Snapshot Screen, bool IsStill)> Settle(Snapshot screen, Snapshot before, Func<Task<Snapshot>> look, CancellationToken cancel)
    {
        if (screen.LooksLike(before)) return (screen, true);
        if (screen.NumbersThatChanged(before) is not { } changed) return (screen, false);
        if (changed.All(ticking.Contains)) return (screen, true);
        if (changed.Length > MostAtOnce || steady.Overlaps(changed)) return (screen, false);
        var start = Clock.Now;
        while (Clock.Now - start < LongestTick)
        {
            await Task.Delay(Pause, cancel);
            var now = await look();
            if (now.NumbersThatChanged(screen) is not { } alone) return (now, false);
            ticking.UnionWith(alone);
            if (changed.All(ticking.Contains)) return (now, true);
        }
        steady.UnionWith(changed.Where(name => !ticking.Contains(name)));
        return (screen, false);
    }
}

internal sealed class Trail
{
    private const int Room = Snapshot.LongestMemory * 3 / 4;
    private const int ShortestRun = 8;

    private sealed record Page(ScreenElement[] Items, string[] Lines);

    private readonly List<Page> pages;
    private readonly bool isUpward, isWhole;
    private int size;

    public Trail(ScrollDirection direction, Snapshot first, bool isWhole)
    {
        (isUpward, this.isWhole) = (direction == ScrollDirection.Up, isWhole);
        pages = [Read(first)];
        size = pages[0].Lines.Sum(line => line.Length);
    }

    public bool IsFull { get; private set; }

    public void Add(Snapshot next)
    {
        var page = Read(next);
        var known = pages[^1].Lines.ToHashSet();
        pages.Add(page);
        size += page.Lines.Where(line => !known.Contains(line)).Sum(line => line.Length);
        IsFull = size >= Room;
    }

    public IReadOnlyList<ScreenElement> Rows(IReadOnlyList<Snapshot> known)
    {
        var pairs = pages.Zip(pages.Skip(1)).ToArray();
        var head = pairs.Select(pair => Shared(pair.First.Lines, pair.Second.Lines)).DefaultIfEmpty().Min();
        var tail = Math.Min(pairs.Select(pair => Shared(Enumerable.Reverse(pair.First.Lines), Enumerable.Reverse(pair.Second.Lines))).DefaultIfEmpty().Min(), pages.Min(page => page.Lines.Length) - head);
        List<(ScreenElement Item, string Line)> passed = [.. Cut(pages[0], ..head)];
        foreach (var (old, next) in pairs)
        {
            ReadOnlySpan<string> middle = old.Lines.AsSpan(head..^tail), other = next.Lines.AsSpan(head..^tail);
            var overlap = Math.Min(middle.Length, other.Length);
            while (!middle[^overlap..].SequenceEqual(other[..overlap])) overlap--;
            passed.AddRange(Cut(old, head..(overlap == 0 ? old.Lines.Length : old.Lines.Length - tail - overlap)));
        }
        if (!isWhole)
        {
            var room = Room;
            passed = [.. Enumerable.Reverse(passed).TakeWhile(line => (room -= line.Line.Length) >= 0).Reverse()];
        }
        if (isUpward) passed.Reverse();
        foreach (var screen in known)
        {
            var (start, count) = Known([.. passed.Select(line => line.Line)], [.. screen.Elements.Select(Snapshot.PlainLine)]);
            passed.RemoveRange(start, count);
        }
        return [.. passed.Select(line => line.Item)];
    }

    private Page Read(Snapshot screen)
    {
        ScreenElement[] items = [.. isUpward ? Enumerable.Reverse(screen.Elements) : screen.Elements];
        return new(items, [.. items.Select(Snapshot.PlainLine)]);
    }

    private static IEnumerable<(ScreenElement, string)> Cut(Page page, Range range) => page.Items[range].Zip(page.Lines[range]);

    private static int Shared(IEnumerable<string> first, IEnumerable<string> second) => first.Zip(second).TakeWhile(pair => pair.First == pair.Second).Count();

    private static (int Start, int Count) Known(string[] lines, string[] seen)
    {
        var best = (Start: 0, Count: 0);
        var runs = new int[seen.Length + 1];
        for (var end = 1; end <= lines.Length; end++)
        {
            var diagonal = 0;
            for (var other = 1; other <= seen.Length; other++)
            {
                (runs[other], diagonal) = (lines[end - 1] == seen[other - 1] ? diagonal + 1 : 0, runs[other]);
                var length = runs[other];
                var touchesAnEnd = end == lines.Length || end == length;
                if (length > best.Count && (length == lines.Length || touchesAnEnd && length >= ShortestRun)) best = (end - length, length);
            }
        }
        return best;
    }
}

public sealed partial class Snapshot
{
    private const int EdgeItems = 4, LongestRow = 8;

    internal IReadOnlyList<string> Edge(ScrollDirection direction, Snapshot before)
    {
        var known = before.Elements.Select(PlainLine).ToHashSet();
        int[] fresh = [.. Enumerable.Range(0, Elements.Count).Where(index => !known.Contains(PlainLine(Elements[index])))];
        if (fresh is []) return [];
        if (direction is not (ScrollDirection.Down or ScrollDirection.Right)) return [.. Elements.Skip(fresh[0]).Take(EdgeItems).Select(item => item.Label)];
        var place = fresh[^1];
        var row = Enumerable.Range(0, Math.Min(LongestRow, place + 1)).Select(back => place - back).FirstOrDefault(index => Elements[index].Role != "text", place);
        var start = Math.Min(row, Math.Max(0, place - EdgeItems + 1));
        return [.. Elements.Take(place + 1).Skip(start).Select(item => item.Label)];
    }
}
