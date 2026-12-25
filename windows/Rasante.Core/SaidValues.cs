namespace Rasante.Core;

internal sealed class SaidValues
{
    private const int Shortest = 3;
    private static readonly ReflexParser Parser = new([]);

    private readonly (HashSet<string> Field, string Value)[] orders;
    private readonly HashSet<string> spoken;

    public SaidValues(IReadOnlyList<string> said)
    {
        spoken = [.. said.SelectMany(Words)];
        orders = [.. said.SelectMany(Parser.Pieces).Select(piece => Parser.Parse(piece) ?? ReflexParser.FieldOrder(piece, isSure: false)).OfType<Step.FillField>()
            .Where(order => !ReflexParser.StandsForAnother(order.Text)).Select(order => (Words(order.Name).ToHashSet(), order.Text))];
    }

    public string AsSaid(string text, string label)
    {
        string[] written = Words(text), field = Words(label);
        var hasAdditions = Adds(text);
        return orders.Where(order => order.Field.IsSubsetOf(field)).Select(order => order.Value).FirstOrDefault(value => IsChanged(Words(value))) ?? text;

        bool IsChanged(string[] value) => !written.SequenceEqual(value) && (written.Order(StringComparer.Ordinal).SequenceEqual(value.Order(StringComparer.Ordinal))
            || hasAdditions && value.Length < written.Length && Holds(written, value));
    }

    private bool Adds(string text) => SplitAtSpaces(text).Select(WithoutPunctuation)
        .Any(word => word.Length > Shortest && word.All(char.IsLetter) && char.IsLower(word[0]) && !Words(word).All(spoken.Contains));

    private static string WithoutPunctuation(string piece) => string.Concat(piece.SkipWhile(char.IsPunctuation).Reverse().SkipWhile(char.IsPunctuation).Reverse());
}
