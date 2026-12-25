namespace Rasante.Core;

internal static class LostComma
{
    private static readonly HashSet<string> Picks =
    [
        "abra", "abre", "anota", "anote", "aperta", "aperte", "bota", "bote", "clica", "clique", "coloca", "coloque", "copia", "copie", "desmarca", "desmarque", "edita", "edite", "escolha", "escolhe",
        "escreva", "escreve", "le", "leia", "marca", "marque", "mostra", "mostre", "muda", "mude", "pega", "pegue", "poe", "ponha", "preencha", "preenche", "procura", "procure", "rola", "role", "seleciona", "selecione",
        "tira", "tire", "troca", "troque", "usa", "use", "va", "vai", "ve", "veja",
    ];
    private static readonly HashSet<string> These = ["aquela", "aquelas", "aquele", "aqueles", "essa", "essas", "esse", "esses", "esta", "estas", "este", "estes", "isso", "isto"];
    private static readonly HashSet<string> Articles = ["a", "as", "da", "das", "do", "dos", "em", "na", "nas", "no", "nos", "o", "os"];
    private static readonly string[][] Sides = [["de", "cima"], ["de", "baixo"], ["da", "direita"], ["da", "esquerda"], ["do", "meio"], ["do", "lado"], ["do", "fim"], ["do", "comeco"]];
    private static readonly HashSet<string> Others = [.. Topics.Places.Portuguese, "outra", "outras", "outro", "outros", "proxima", "proximo", "anterior"];
    private static readonly HashSet<string> Inside = ["da", "das", "do", "dos", "em", "na", "nas", "no", "nos"], Clicks = ["aperta", "aperte", "clica", "clique", "va", "vai"];
    private static readonly HashSet<string> Openers = ["agora", "ah", "e", "ei", "entao", "espera", "mas", "opa", "perai"];

    public static string WithLostComma(this string said, Snapshot screen)
    {
        if (IsEnglish) return said;
        var spoken = SplitAtSpaces(said);
        string[] plain = [.. spoken.Select(word => string.Join(' ', Words(word)))];
        var no = Array.FindIndex(plain, Math.Min(1, plain.Length), word => word == "nao");
        if (no < 0 || no + 2 >= plain.Length || !Picks.Contains(plain[no + 1]) || char.IsPunctuation(spoken[no][^1])) return said;
        var start = Array.FindLastIndex(spoken, no - 1, word => char.IsPunctuation(word[^1])) + 1;
        string[] subject = [.. plain[start..no].SkipWhile(Openers.Contains)], wanted = plain[(no + 2)..];
        if (subject.Length == 0 || !Clicks.Contains(plain[no + 1]) && (Inside.Contains(subject[0]) || Inside.Contains(wanted[0]))) return said;
        if (!(Pointing(subject) == subject.Length && Pointing(wanted) > 0 || AreTwoItems(subject, wanted, screen))) return said;
        spoken[no] += ",";
        return string.Join(' ', spoken);
    }

    private static int Pointing(string[] said)
    {
        if (said is not [var first, .. var rest]) return 0;
        var side = Sides.Any(side => rest.Length >= side.Length && rest[..side.Length].SequenceEqual(side)) ? 2 : 0;
        var other = rest is [var next, ..] && Others.Contains(next) ? 1 : 0;
        if (These.Contains(first)) return 1 + Math.Max(Math.Max(side, other), rest is ["aqui" or "ai" or "ali", ..] ? 1 : 0);
        return Articles.Contains(first) && side + other > 0 ? 1 + Math.Max(side, other) : 0;
    }

    private static bool AreTwoItems(string[] subject, string[] wanted, Snapshot screen)
    {
        string[] refused = [.. subject.SkipWhile(Articles.Contains)];
        if (refused is not [{ Length: > 2 }, ..] || wanted.SkipWhile(Articles.Contains).FirstOrDefault() is not { Length: > 2 } name) return false;
        string[][] labels = [.. screen.Elements.Where(element => element.Role != "text").Select(element => Words(element.Label))];
        return labels.FirstOrDefault(label => label.Take(refused.Length).SequenceEqual(refused)) is { } one
            && labels.FirstOrDefault(label => label is [var first, ..] && first == name) is { } other && !one.SequenceEqual(other);
    }
}
