namespace Rasante.Core;

/// <summary>Os apps do computador pelo nome, do jeito que as pessoas dizem e que o reconhecedor escuta.</summary>
internal sealed class AppNames
{
    private const int ShortestMisheard = 4;
    private static readonly HashSet<string> Links = ["de", "do", "da", "dos", "das", "as"];

    private readonly Dictionary<string, string> byFoldedName = [];
    /// <summary>Os nomes que têm uma marca. Em "Captura de Imagem", a palavra solta é comum: "abre a imagem" não é esse app.</summary>
    private readonly (string[] Words, string App)[] brands;

    public AppNames(IEnumerable<string> names)
    {
        foreach (var name in names) byFoldedName.TryAdd(Fold(name), name);
        brands = [.. byFoldedName.Select(pair => (Words(pair.Key), pair.Value)).Where(brand => !Links.Overlaps(brand.Item1))];
    }

    public string? Exact(string spoken) => byFoldedName.GetValueOrDefault(Fold(spoken));

    /// <summary>O nome inteiro; senão o único app com essas palavras no nome; senão o único que soa quase igual.</summary>
    public string? Closest(string spoken)
    {
        if (byFoldedName.TryGetValue(Fold(spoken), out var app)) return app;
        var spokenWords = Words(spoken);
        if (spokenWords.Length == 0) return null;
        // A marca costuma vir no fim ("Google Chrome"); senão, no começo ("Visual Studio"). Entre dois apps, decide o modelo.
        var matches = brands.Where(brand => brand.Words.TakeLast(spokenWords.Length).SequenceEqual(spokenWords)).ToArray();
        if (matches.Length == 0) matches = [.. brands.Where(brand => brand.Words.Take(spokenWords.Length).SequenceEqual(spokenWords))];
        if (matches.Length > 0) return matches.Length == 1 ? matches[0].App : null;
        return Soundalike(spoken);
    }

    /// <summary>Só vale para abrir: um clique errado pode não ter volta.</summary>
    private string? Soundalike(string spoken)
    {
        var heard = Letters(spoken);
        if (heard.Length < ShortestMisheard) return null;
        var closest = int.MaxValue;
        var matches = new List<string>();
        foreach (var (name, app) in byFoldedName)
        {
            var nameLetters = Letters(name);
            var distance = EditDistance(heard, nameLetters);
            // Duas letras de diferença só quando o reconhecedor as engoliu ("Fder"); trocadas, já é outra palavra ("site", "Siri").
            var onlySwallowed = distance == 2 && nameLetters.Length == heard.Length + 2;
            if (distance > 1 && !onlySwallowed || distance > closest) continue;
            if (distance < closest) matches.Clear();
            closest = distance;
            matches.Add(app);
        }
        return matches.Count == 1 ? matches[0] : null;
    }
}
