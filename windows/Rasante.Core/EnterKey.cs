namespace Rasante.Core;

internal sealed class EnterKey
{
    private readonly string[] order;

    internal string Text { get; }
    internal bool IsCertain { get; }
    internal bool IsExact { get; }

    private EnterKey(string text, bool isCertain, bool isExact, string[] order) => (Text, IsCertain, IsExact, this.order) = (text, isCertain, isExact, order);

    internal static EnterKey? In(string text)
    {
        if (IsEnglish) return null;
        string[] spoken = SplitAtSpaces(text), plain = [.. spoken.Select(ReflexParser.PlainWord)];
        var start = plain.Length - 1;
        while (start >= 0 && EndFrom(start, plain, spoken) is null) start--;
        if (start < 0 || EndFrom(start, plain, spoken) is not { } end) return null;
        bool isPressed = Pressing.Contains(plain[start]), isExact = plain[end - 1] == "enter", followsALink = start > 0 && ReflexParser.Links.Contains(plain[start - 1]);
        var isLinked = start == 0 || followsALink || ReflexParser.EndsAClause(spoken[start - 1]);
        if (!isLinked && !isPressed && !isExact && !IsBlended(plain[start]) && plain[start - 1] is not [.., 'e' or 'i']) return null;
        var order = isExact && isLinked && start > 0 ? Words(string.Join(' ', spoken[..(followsALink ? start - 1 : start)])) : [];
        var isCertain = isLinked && (isExact || !isPressed && !IsAnotherName(start, end, plain, spoken));
        if (isExact && isLinked && ReflexParser.KeyVerbs.Contains(plain[start])) return new(text, isCertain, isExact, order);
        var mark = spoken[end - 1][spoken[end - 1].TrimEnd(Marks).Length..];
        string[] whole = [.. spoken[..start], .. isLinked ? (string[])[] : ["e"], (start == 0 ? "Dá" : "dá") + " enter" + mark, .. spoken[end..]];
        return new(string.Join(' ', whole), isCertain, isExact, order);
    }

    internal bool IsWhatWasLost(string other)
    {
        var said = Words(other);
        return order.Length > 0 && said.Length - order.Length <= LongestLoss && said.Take(order.Length).SequenceEqual(order);
    }

    private static int? EndFrom(int start, string[] plain, string[] spoken)
    {
        string verb = plain[start];
        string[] said = plain[(start + 1)..], name = [.. said.SkipWhile(ReflexParser.KeyFillers.Contains)];
        var isPressed = Pressing.Contains(verb);
        int? end = IsBlended(verb) && (start > 0 || Openings.Any(verb.StartsWith)) ? start + 1
            : verb == "apertem" && said is ["ter" or "t", ..] ? start + 2
            : Slurred.Contains(verb) && name is ["enter", ..] ? plain.Length - name.Length + 1
            : !isPressed && !Giving.Contains(verb) ? null
            : name is [var word, ..] && Misheard.Contains(word) ? plain.Length - name.Length + 1
            : said is ["em", "ter" or "t", ..] || isPressed && said is ["em", "ti", ..] || !isPressed && said is ["um", "inteiro", ..] ? start + 3 : null;
        return end is { } place && (place == plain.Length || After.Contains(plain[place]) || ReflexParser.EndsAClause(spoken[place - 1])) ? place : null;
    }

    private static bool IsBlended(string word) => Glued.Contains(word) || Openings.Any(word.StartsWith) && Endings.Any(word.EndsWith) && Sounds.Any(sound => sound.DistanceTo(new([word])) <= Farthest);

    private static bool IsAnotherName(int start, int end, string[] plain, string[] spoken)
    {
        if (plain[start] != "da" || end - start != 2 || start == 0) return false;
        var before = spoken[..(plain[start - 1] == "e" ? start - 1 : start)];
        var names = Math.Max(1, before.Reverse().TakeWhile(word => char.IsUpper(word[0])).Count());
        return before.Length > names && Prepositions.Contains(plain[before.Length - 1 - names]);
    }

    private const double Farthest = 0.2;
    private const int LongestLoss = 3;
    private static readonly char[] Marks = ['.', ',', ';', '!', '?'];
    private static readonly HashSet<string> Giving = ["da", "dar", "down", "dow"], Pressing = ["aperta", "aperte", "apertar", "apertem", "pressiona", "pressione"];
    private static readonly HashSet<string> Slurred = ["dai", "dal", "dam", "dao", "dda", "ddar", "ta"];
    private static readonly HashSet<string> Glued = ["daente", "dainte", "daite", "deinter", "denter", "diater", "dinder", "dinker", "dinter", "diter", "dynker"];
    private static readonly HashSet<string> Misheard =
    [
        "eender", "einter", "emdir", "encer", "ender", "enker", "ent", "ente", "enter", "enterrai", "entie", "entker", "entre", "eter", "ether", "hinter", "inde", "inker", "inque", "int", "inte", "intem", "inter",
        "interai", "intervai", "intir", "intnter", "intu", "renter", "sinter", "winter", "wintnter",
    ];
    private static readonly HashSet<string> After = ["e", "depois", "ai", "entao", "agora", "ja", "la", "por", "pra"], Prepositions = ["da", "das", "de", "do", "dos"];
    private static readonly string[] Openings = ["da", "daw", "dow"], Endings = ["r", "ry"];
    private static readonly Sound[] Sounds = [new(["da", "enter"]), new(["da", "um", "enter"])];
}
