namespace Rasante.Core;

internal sealed class Naming(IEnumerable<string> names, string order)
{
    private static readonly Worded Skipped = new(
        ["o", "a", "os", "as", "um", "uma", "ele", "ela", "eles", "elas", "isso", "isto", "esse", "essa", "este", "esta"],
        ["the", "a", "an", "it", "this", "that", "these", "those", "them"]);
    private static readonly Worded SaidAlone = new(
        ["salvar", "voltar", "continuar", "avancar", "confirmar", "enviar", "fechar"],
        ["save", "back", "continue", "next", "confirm", "send", "close", "submit"]);

    private readonly string[][] names = [.. names.Select(Words)];
    private readonly string[] order = Content(Words(order));

    public static int? OnlyPlace(IReadOnlyList<Naming> namings, IReadOnlyList<string> labels)
    {
        if (namings.Count == 0) return null;
        string[][] written = [.. labels.Select(Words)];
        return namings.SelectMany(naming => naming.Places(written)).Distinct().ToArray() is [var only] ? only : null;
    }

    private static string[] Content(string[] said) => [.. said.Take(1), .. said.Skip(1).Where(word => !Skipped.Contains(word))];

    private IEnumerable<int> Places(string[][] labels)
    {
        var all = Enumerable.Range(0, labels.Length);
        var named = names.Select(name => all.Where(index => labels[index].SequenceEqual(name)).ToArray()).FirstOrDefault(places => places.Length > 0) ?? [];
        return named.Concat(all.Where(index => IsOrder(Content(labels[index]))));
    }

    private bool IsOrder(string[] label)
    {
        if (IsEnglish) return label is [var first, ..] && order.SequenceEqual(label) && (SaidAlone.Contains(first) || order.Length > 1 && Reach.IsAnOrder(first));
        if (order is not [var said, .. var asked] || label is not [{ Length: > 3 } verb, .. var written] || verb[^2..] is not ("ar" or "er" or "ir")) return false;
        if (asked.Length == 0 && !SaidAlone.Contains(verb)) return false;
        var plain = said.EndsWith("que", StringComparison.Ordinal) ? said[..^3] + "ce" : said.EndsWith("gue", StringComparison.Ordinal) ? said[..^3] + "ge" : said;
        return (IsSameVerb(said) || IsSameVerb(plain)) && asked.SequenceEqual(written);

        bool IsSameVerb(string one) => one == verb || one[..^1] == verb[..^2] && one[^1] is 'a' or 'e' or 'i';
    }
}

public sealed partial class Snapshot
{
    private static readonly HashSet<string> Openable = ["button", "link", "radio", "menu", "item"];

    private static readonly HashSet<string> Savers = ["salvar", "gravar", "save"], OtherWaysToSave = ["e", "como", "copia", "and", "as", "copy"];

    internal ScreenElement? SaveButton => SaveButtons is [var only] ? only : null;

    internal IReadOnlyList<ScreenElement> SaveButtons
    {
        get
        {
            (ScreenElement Item, string[] Name)[] buttons = [.. Elements.Where(element => element is { IsEnabled: true, Role: "button" }).Select(element => (element, Words(element.Label)))
                .Where(button => button.Item2 is [var verb, ..] && Savers.Contains(verb))];
            (ScreenElement Item, string[] Name)[] plain = [.. buttons.Where(button => button.Name.Length == 1)];
            return [.. (plain is [] ? buttons.Where(button => !OtherWaysToSave.Contains(button.Name[1])) : plain).Select(button => button.Item)];
        }
    }

    internal ScreenElement? ItemFor(IReadOnlyList<Naming> namings)
    {
        ScreenElement[] items = [.. Elements.Where(element => element.IsEnabled && Openable.Contains(element.Role))];
        return Naming.OnlyPlace(namings, [.. items.Select(item => item.Label)]) is { } place ? items[place] : null;
    }
}
