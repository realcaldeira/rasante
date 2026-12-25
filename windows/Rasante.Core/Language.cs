using System.Collections;

namespace Rasante.Core;

public enum Language { Portuguese, English }

public static class Languages
{
    private static readonly AsyncLocal<Language?> Here = new();
    private static volatile Language chosen;

    public static readonly IReadOnlyList<Language> All = [Language.Portuguese, Language.English];

    public static Language Current { get => Here.Value ?? chosen; set => chosen = value; }

    public static bool IsEnglish => Current == Language.English;

    internal static T In<T>(Language language, Func<T> work)
    {
        var before = Here.Value;
        Here.Value = language;
        try { return work(); }
        finally { Here.Value = before; }
    }

    internal static async Task In(Language language, Func<Task> work)
    {
        Here.Value = language;
        await work();
    }

    internal static async Task<T> In<T>(Language language, Func<Task<T>> work)
    {
        Here.Value = language;
        return await work();
    }

    public static string Tr(string portuguese, string english) => IsEnglish ? english : portuguese;

    internal static T ByLanguage<T>(T portuguese, T english) => IsEnglish ? english : portuguese;

    extension(Language language)
    {
        public string Code => language == Language.English ? "en-US" : "pt-BR";
        public string Name => language == Language.English ? "English" : "Português (Brasil)";
    }

    public static Language Named(string? code) => All.FirstOrDefault(each => each.Code == code);
}

internal sealed class Worded(HashSet<string> portuguese, HashSet<string> english)
{
    public Worded(HashSet<string> words) : this(words, words) { }

    public HashSet<string> Portuguese => portuguese;
    public HashSet<string> English => english;
    public HashSet<string> Words => IsEnglish ? english : portuguese;

    public bool Contains(string word) => Words.Contains(word);
    public bool Overlaps(IEnumerable<string> others) => Words.Overlaps(others);
    public bool IsSupersetOf(IEnumerable<string> others) => Words.IsSupersetOf(others);

    public Worded Union(params Worded[] others) =>
        new([.. portuguese, .. others.SelectMany(each => each.Portuguese)], [.. english, .. others.SelectMany(each => each.English)]);

    public Worded Except(params Worded[] others) =>
        new([.. portuguese.Except(others.SelectMany(each => each.Portuguese))], [.. english.Except(others.SelectMany(each => each.English))]);
}

internal sealed class Phrases(string[] portuguese, string[] english) : IEnumerable<string>
{
    public string[] Portuguese => portuguese;
    public string[] English => english;
    public Worded AsWords { get; } = new([.. portuguese], [.. english]);

    public static implicit operator string[](Phrases phrases) => IsEnglish ? phrases.English : phrases.Portuguese;
    public static Phrases operator +(Phrases first, Phrases second) => new([.. first.Portuguese, .. second.Portuguese], [.. first.English, .. second.English]);

    public IEnumerator<string> GetEnumerator() => ((IEnumerable<string>)(string[])this).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
