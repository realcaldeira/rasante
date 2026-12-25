using System.Globalization;
using System.Text.RegularExpressions;

namespace Rasante.Core;

internal sealed class Numerals
{
    internal string[] Tokens { get; }
    internal IReadOnlyList<Range> Runs { get; }

    internal Numerals(string text)
    {
        Tokens = SplitAtSpaces(text);
        List<Range> runs = [];
        int? start = null;
        var end = 0;
        for (var place = 0; place < Tokens.Length; place++)
        {
            var word = string.Concat(Words(Tokens[place]));
            if (word.Any(char.IsNumber) || Spelling.ContainsKey(word))
            {
                start ??= place;
                end = place + 1;
            }
            else if (start is { } first)
            {
                if (Tails.Contains(word)) end = place + 1;
                else if (!Links.Contains(word))
                {
                    runs.Add(first..end);
                    start = null;
                }
            }
        }
        if (start is { } last) runs.Add(last..end);
        Runs = runs;
    }

    internal string TextOf(Range run) => string.Join(' ', Tokens[run]);

    internal string Digits => string.Concat(Runs.SelectMany(TextOf).Where(char.IsNumber));

    internal int Span
    {
        get
        {
            var inside = Runs.SelectMany(run => Enumerable.Range(run.Start.Value, run.End.Value - run.Start.Value)).ToHashSet();
            return Runs.Count + Enumerable.Range(0, Tokens.Length).Where(place => !inside.Contains(place)).Sum(place => Words(Tokens[place]).Length);
        }
    }

    internal bool IsSpelled(Range run) => Bits(run).Any(Spelling.ContainsKey);

    internal bool HasAmount => Runs.Any(run => PartsOf(run).Count == 2 && Bits(run).Any(AmountLinks.Contains));

    internal string Value(Range run) => string.Concat(PartsOf(run));

    internal static string[] WordsWithDigits(string text)
    {
        Numerals numerals = new(text);
        List<string> tokens = [.. numerals.Tokens];
        foreach (var run in numerals.Runs.Reverse().Where(numerals.IsSpelled))
        {
            var (start, length) = run.GetOffsetAndLength(tokens.Count);
            tokens.RemoveRange(start, length);
            tokens.Insert(start, numerals.Value(run));
        }
        return Words(string.Join(' ', tokens));
    }

    private List<string> PartsOf(Range run)
    {
        List<string> parts = [];
        long? number = null;
        var room = 0L;
        string before = "", link = ByLanguage("e", "and");
        void Start(long? value)
        {
            if (number is { } whole) parts.Add(whole.ToString(CultureInfo.InvariantCulture));
            (number, room) = (value, RoomAfter(value ?? 0));
        }
        foreach (var word in Bits(run))
        {
            bool isJoined = before == link || IsEnglish && Spelling.ContainsKey(before), isAfterPor = before == "por", isWritten = char.IsNumber(word[0]);
            before = word;
            if (word == link || word == "cento" && isAfterPor) continue;
            if (IsEnglish && word == "hundred" && number is { } hundreds and < 100)
            {
                (number, room) = (hundreds * 100, 100);
                continue;
            }
            if (word == "meia" && isJoined || isWritten && (word[0] == '0' || word.Length > LongestNumber))
            {
                Start(null);
                parts.Add(word);
            }
            else if (Known(word) is not { } value) Start(null);
            else if (!isWritten && value >= 1000)
            {
                if (number is > 0 and var held && held < value) number = held * value;
                else Start(value);
                room = value;
            }
            else if (number is { } sum && value > 0 && value < room && (isJoined || !isWritten && value >= 100)) (number, room) = (sum + value, RoomAfter(value));
            else Start(value);
        }
        Start(null);
        return parts;

        static long? Known(string word) => word == "meia" ? 6 : Spelling.TryGetValue(word, out var spelled) ? spelled
            : long.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var written) ? written : null;
    }

    private IEnumerable<string> Bits(Range run) => Bit.Matches(NoCents.Replace(Fold(TextOf(run)), "")).Select(match => match.Value);

    private static long RoomAfter(long value) => value == 0 ? 0 : value % 1000 == 0 ? 1000 : value % 100 == 0 ? 100 : value >= 20 && value % 10 == 0 ? 10 : 0;

    private const int LongestNumber = 4;
    private static readonly Regex Bit = new(@"\d+|[a-z]+", RegexOptions.CultureInvariant), NoCents = new(@",00\b", RegexOptions.CultureInvariant);
    private static Dictionary<string, int> Spelling => ByLanguage(Spelled, SpelledInEnglish);
    internal static readonly Dictionary<string, int> SpelledInEnglish = new()
    {
        ["zero"] = 0, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12,
        ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19, ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40,
        ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90, ["hundred"] = 100, ["thousand"] = 1000, ["million"] = 1_000_000,
    };
    private static readonly Worded AmountLinks = new(["e"], ["and", "dollars", "point"]);
    internal static readonly Dictionary<string, int> Spelled = new()
    {
        ["zero"] = 0, ["zeros"] = 0, ["um"] = 1, ["uma"] = 1, ["dois"] = 2, ["duas"] = 2, ["tres"] = 3, ["quatro"] = 4, ["cinco"] = 5, ["seis"] = 6, ["sete"] = 7, ["oito"] = 8, ["nove"] = 9,
        ["dez"] = 10, ["onze"] = 11, ["doze"] = 12, ["treze"] = 13, ["quatorze"] = 14, ["catorze"] = 14, ["quinze"] = 15, ["dezesseis"] = 16, ["dezasseis"] = 16, ["dezessete"] = 17,
        ["dezassete"] = 17, ["dezoito"] = 18, ["dezenove"] = 19, ["dezanove"] = 19, ["vinte"] = 20, ["trinta"] = 30, ["quarenta"] = 40, ["cinquenta"] = 50, ["sessenta"] = 60, ["setenta"] = 70,
        ["oitenta"] = 80, ["noventa"] = 90, ["cem"] = 100, ["cento"] = 100, ["duzentos"] = 200, ["duzentas"] = 200, ["trezentos"] = 300, ["trezentas"] = 300, ["quatrocentos"] = 400,
        ["quatrocentas"] = 400, ["quinhentos"] = 500, ["quinhentas"] = 500, ["seiscentos"] = 600, ["seiscentas"] = 600, ["setecentos"] = 700, ["setecentas"] = 700, ["oitocentos"] = 800,
        ["oitocentas"] = 800, ["novecentos"] = 900, ["novecentas"] = 900, ["mil"] = 1000, ["milhao"] = 1_000_000, ["milhoes"] = 1_000_000,
    };
    private static readonly Worded Tails = new(["meia", "real", "reais", "centavo", "centavos"], ["dollar", "dollars", "cent", "cents"]);
    private static readonly Worded Links = new(
        ["", "e", "de", "do", "por", "menos", "virgula", "virgulas", "ponto", "traco", "hifen", "barra"],
        ["", "and", "of", "minus", "point", "dot", "dash", "hyphen", "slash", "by"]);
}
