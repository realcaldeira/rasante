namespace Rasante.Core;

// Numa tela com centenas de itens, o modelo se perde: em 28 pedidos errou 7, e nenhum numa tela curta.
// O tamanho dela não o atrasa, então a tela vai inteira e isto só mostra para onde olhar primeiro.
public sealed partial class Snapshot
{
    private const int Crowd = 60;
    private const int MostMatches = 10;
    private const int MostFields = 10;
    /// <summary>O botão que se quer costuma estar ao lado do nome que se diz: "Quantidade", "+", "−".</summary>
    private const int Reach = 2;
    private static readonly Worded EmptyWords = new(
        ["aqui", "ali", "com", "das", "depois", "dos", "ela", "ele", "essa", "esse", "esta", "este", "favor", "isso", "mais", "nao", "para", "por", "pra", "pro", "que", "uma", "clica", "clique", "coloca", "bota", "abre"],
        ["here", "there", "with", "then", "them", "her", "him", "this", "that", "please", "more", "not", "for", "the", "and", "one", "click", "put", "open", "press", "select", "into", "from", "you", "can"]);

    /// <summary>Os itens que combinam com a fala, os vizinhos deles e os campos, na ordem da tela. Vazio se ela já for curta.</summary>
    internal IReadOnlyList<ScreenElement> Closest(IEnumerable<string> spoken)
    {
        if (Elements.Count <= Crowd) return [];
        var said = spoken.SelectMany(Words).Where(word => word.Length > 2 && !EmptyWords.Contains(word)).Distinct();
        var labels = Elements.Select(element => Words(element.Label)).ToArray();
        var scores = new double[labels.Length];
        foreach (var word in said)
        {
            var hits = Enumerable.Range(0, labels.Length).Where(index => labels[index].Any(other => IsSameWord(other, word))).ToArray();
            // Uma palavra que está em toda parte não aponta para lugar nenhum.
            foreach (var hit in hits) scores[hit] += 1.0 / hits.Length;
        }
        List<int> best = [];
        foreach (var group in Enumerable.Range(0, scores.Length).Where(index => scores[index] > 0).GroupBy(index => scores[index]).OrderByDescending(group => group.Key))
        {
            if (best.Count + group.Count() > MostMatches) break;
            best.AddRange(group);
        }
        var around = best.SelectMany(index => Enumerable.Range(index - Reach, 2 * Reach + 1)).Where(index => index >= 0 && index < labels.Length);
        var fields = Enumerable.Range(0, labels.Length).Where(index => Elements[index].Role == "field").Take(MostFields);
        return [.. around.Union(fields).Order().Select(index => Elements[index])];
    }

    /// <summary>"salva" e "Salvar", "conversa" e "Conversas": o mesmo começo, com até três letras de diferença no fim.</summary>
    internal static bool IsSameWord(string first, string second) =>
        first == second || first.AsSpan().CommonPrefixLength(second) >= Math.Max(4, Math.Max(first.Length, second.Length) - 3);
}
