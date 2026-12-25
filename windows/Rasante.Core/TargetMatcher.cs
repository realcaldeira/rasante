namespace Rasante.Core;

public abstract record TargetMatch
{
    public sealed record Found(ScreenElement Element) : TargetMatch;
    public sealed record Ambiguous(IReadOnlyList<ScreenElement> Elements) : TargetMatch;
    public sealed record Disabled(ScreenElement Element) : TargetMatch;
    public sealed record Missing : TargetMatch;
}

public static class TargetMatcher
{
    /// <summary>Vence o rótulo igual ao pedido; sem ele, o que contém o pedido em palavras inteiras. Entre iguais, não adivinha.</summary>
    public static TargetMatch MatchTarget(string query, IReadOnlyList<ScreenElement> elements)
    {
        var wanted = Words(query);
        if (wanted.Length == 0) return new TargetMatch.Missing();
        var labeled = elements.Select(element => (Element: element, Words: Words(element.Label))).ToArray();
        var candidates = labeled.Where(item => item.Words.SequenceEqual(wanted)).Select(item => item.Element).ToArray();
        if (candidates.Length == 0) candidates = [.. labeled.Where(item => Contains(item.Words, wanted)).Select(item => item.Element)];
        return candidates.Where(element => element.IsEnabled).ToArray() switch
        {
            [var only] => new TargetMatch.Found(only),
            { Length: > 1 } enabled => new TargetMatch.Ambiguous(enabled),
            _ => candidates is [var first, ..] ? new TargetMatch.Disabled(first) : new TargetMatch.Missing(),
        };
    }

    /// <summary>
    /// O modelo acerta o nome do item e às vezes copia o número do vizinho. Quando os dois não batem, vale o nome.
    /// Sem nenhum item com esse nome, não há como conferir, e fica o número.
    /// </summary>
    internal static int Corrected(int number, string name, IReadOnlyList<ScreenElement> elements)
    {
        var wanted = Words(name);
        if (wanted.Length == 0) return number;
        if (elements.FirstOrDefault(element => element.Ref == number) is { } chosen)
        {
            var label = Words(chosen.Label);
            if (label.Length == 0 || Contains(label, wanted) || Contains(wanted, label)) return number;
        }
        return elements.Where(element => Words(element.Label).SequenceEqual(wanted)).MinBy(element => Math.Abs((long)element.Ref - number))?.Ref ?? number;
    }

    /// <summary>As palavras seguidas, na mesma ordem.</summary>
    private static bool Contains(string[] words, string[] wanted) => words.AsSpan().IndexOf(wanted) >= 0;
}
