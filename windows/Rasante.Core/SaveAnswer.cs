namespace Rasante.Core;

internal abstract record SaveAnswer
{
    public sealed record Kept : SaveAnswer;
    public sealed record Refused(string Text) : SaveAnswer;

    private const int MostNews = 4;
    private static readonly HashSet<string> KeptWords =
    [
        "salvo", "salva", "salvos", "salvas", "gravado", "gravada", "gravados", "gravadas", "guardado", "guardada", "guardados", "guardadas",
        "atualizado", "atualizada", "atualizados", "atualizadas", "sucesso", "saved", "updated", "success", "successfully",
    ];
    private static readonly HashSet<string> Hopes =
    [
        "salvar", "salvei", "salvou", "gravar", "gravei", "gravou", "guardar", "consegui", "conseguimos", "possivel", "permitido", "permissao", "autorizado", "certo", "conexao",
        "save", "connection", "possible", "allowed", "permission",
    ];
    private static readonly HashSet<string> Denials = ["nao", "sem", "nenhum", "nenhuma", "not", "never", "without", "t", "0"];
    private static readonly HashSet<string> Refusals =
    [
        "erro", "erros", "errado", "falha", "falhou", "problema", "problemas", "preencha", "informe", "corrija", "tente", "impossivel", "negado", "negada",
        "obrigatorio", "obrigatoria", "obrigatorios", "obrigatorias", "invalido", "invalida", "invalidos", "invalidas",
        "error", "errors", "failed", "failure", "problem", "wrong", "required", "missing", "invalid", "denied", "unable", "cannot", "try", "offline",
    ];

    public static SaveAnswer? On(Snapshot screen, Snapshot before, IEnumerable<Snapshot>? passed = null, IEnumerable<string>? refusals = null)
    {
        HashSet<string> there = NamesOn([before]), known = NamesOn([before, .. passed ?? []]);
        known.ExceptWith(refusals ?? []);
        string[] texts = [.. screen.Elements.Where(element => element.Role == "text").Select(element => element.Label)], news = [.. texts.Where(text => !known.Contains(OpenEnd.Name(text)))];
        if (news.Length > MostNews && !screen.Elements.Any(OpenEnd.IsLast)) return null;
        if (news.FirstOrDefault(text => IsKept(text) == false) is { } refusal) return new Refused(refusal);
        return texts.Any(text => !there.Contains(OpenEnd.Name(text)) && IsKept(text) == true) ? new Kept() : null;
    }

    private static HashSet<string> NamesOn(IEnumerable<Snapshot> screens) => [.. screens.SelectMany(screen => screen.Elements).Select(element => OpenEnd.Name(element.Label))];

    private static bool? IsKept(string text)
    {
        foreach (var said in text.Sentences())
        {
            if (Refuses(said)) return false;
            if (KeptWords.Overlaps(said)) return true;
        }
        return null;
    }

    private static bool Refuses(string[] said) => Enumerable.Range(0, said.Length).Any(place => Refusals.Contains(said[place])
        ? place == 0 || !Denials.Contains(said[place - 1])
        : (KeptWords.Contains(said[place]) || Hopes.Contains(said[place])) && Denials.Overlaps(said[..place].TakeLast(3)));
}
