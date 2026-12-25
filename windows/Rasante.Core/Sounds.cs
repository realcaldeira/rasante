namespace Rasante.Core;

internal sealed class Sound
{
    private static readonly (string Written, string Spoken)[] Spellings =
    [
        ("sh", "x"), ("ch", "x"), ("th", "t"), ("ph", "f"), ("oo", "u"), ("ee", "i"), ("ck", "k"), ("qu", "k"), ("ss", "s"), ("rr", "r"),
        ("lh", "li"), ("nh", "ni"), ("ge", "je"), ("gi", "ji"), ("ce", "se"), ("ci", "si"), ("c", "k"), ("w", "u"), ("y", "i"), ("z", "s"),
        ("h", ""), ("ou", "o"), ("ei", "e"),
    ];
    private const string Vowels = "aeiou";
    private static readonly string[] Kin = ["bp", "td", "kg", "fv", "sxj", "mn", "lru"];

    private readonly char[] letters;

    public Sound(IEnumerable<string> words)
    {
        var text = Spellings.Aggregate(string.Concat(words), (text, spelling) => text.Replace(spelling.Written, spelling.Spoken, StringComparison.Ordinal));
        if (text.Length > 4) text = text.TrimEnd([.. Vowels]);
        letters = [.. text.Where((letter, place) => place == 0 || text[place - 1] != letter)];
    }

    public double DistanceTo(Sound other)
    {
        var longest = Math.Max(letters.Length, other.letters.Length);
        if (longest == 0) return 1;
        List<double> previous = [0];
        foreach (var target in other.letters) previous.Add(previous[^1] + Weight(target));
        foreach (var letter in letters)
        {
            List<double> current = [previous[0] + Weight(letter)];
            for (var column = 0; column < other.letters.Length; column++)
            {
                var target = other.letters[column];
                current.Add(Math.Min(previous[column] + Cost(letter, target), Math.Min(previous[column + 1] + Weight(letter), current[column] + Weight(target))));
            }
            previous = current;
        }
        return previous[^1] / longest;
    }

    private static double Weight(char letter) => Vowels.Contains(letter) ? 0.5 : 1;

    private static double Cost(char first, char second)
    {
        if (first == second) return 0;
        if (Vowels.Contains(first) && Vowels.Contains(second)) return 0.4;
        return Kin.Any(group => group.Contains(first) && group.Contains(second)) ? 0.4 : 1;
    }
}

public sealed partial class Snapshot
{
    private const double FarthestSound = 0.45;
    private const int MostSounds = 4;
    private const int LongestSpokenName = 5;
    private static readonly Worded Openers = new(
        ["clica", "clique", "clicar", "abre", "abra", "abrir", "aperta", "aperte", "seleciona", "escolhe", "marca", "entra", "vai"],
        ["click", "open", "press", "tap", "hit", "select", "choose", "pick", "go", "launch"]);
    private static readonly Worded Links = new(
        ["em", "no", "na", "nos", "nas", "o", "a", "os", "as", "ai", "de", "do", "da", "aqui", "ou", "com", "para", "pra"],
        ["on", "in", "at", "the", "a", "an", "to", "into", "here", "there", "or", "with", "for", "up"]);
    private static readonly HashSet<string> Pressable = ["button", "link", "item", "menu", "radio", "toggle", "checkbox", "tab"];

    internal IReadOnlyList<ScreenElement> SoundingLike(IReadOnlyList<string> spoken)
    {
        string[][] names =
        [
            .. spoken.Select(Words).Where(said => said is [var opener, ..] && Openers.Contains(opener))
                .Select(said => said.Skip(1).SkipWhile(Links.Contains).ToArray()).Where(name => name.Length is > 0 and <= LongestSpokenName),
        ];
        ScreenElement[] known = [.. Elements.Where(element => Pressable.Contains(element.Role) && element.IsEnabled && !element.IsSecure && Words(element.Label).Length is > 0 and <= LongestSpokenName)];
        if (names.Length == 0 || known.Any(item => names.Any(name => Holds(name, Words(item.Label))))) return [];
        Sound[] heard = [.. names.Select(name => new Sound(name))];
        return
        [
            .. known.Select(item => (Item: item, Distance: heard.Min(new Sound(Words(item.Label)).DistanceTo))).Where(near => near.Distance <= FarthestSound)
                .OrderBy(near => near.Distance).ThenBy(near => near.Item.Ref).Select(near => near.Item).DistinctBy(item => string.Join(' ', Words(item.Label))).Take(MostSounds),
        ];
    }
}

internal static class SoundsOfRequest
{
    public static IReadOnlyList<ScreenElement> Soundalikes(this BrainRequest request) =>
        request.Screens != 0 || request.History.Count > 0 || request.Pending is not null || request.Watching is not null ? []
            : request.Snapshot.SoundingLike([.. new[] { request.Utterance, request.OtherReading }.OfType<string>()]);
}
