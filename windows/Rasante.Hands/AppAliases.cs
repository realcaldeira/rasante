using Rasante.Core;

namespace Rasante.Hands;

/// <summary>Um item da pasta de apps do Windows.</summary>
/// <param name="Id">O que abre o app e agrupa as janelas dele. Nos da Loja, tem um "!".</param>
/// <param name="Target">O programa para onde o atalho aponta.</param>
internal sealed record InstalledApp(string Name, string Id, string Target = "", string Arguments = "")
{
    public bool IsPackaged => Id.Contains('!');
}

/// <summary>Os nomes pelos quais os apps são chamados.</summary>
internal static class AppAliases
{
    /// <summary>O mesmo app em português e em inglês, e o jeito como se fala. O Windows só conhece o nome no idioma dele.</summary>
    private static readonly string[][] Groups =
    [
        ["Bloco de Notas", "Notepad"],
        ["Explorador de Arquivos", "File Explorer", "Windows Explorer", "Gerenciador de Arquivos"],
        ["Configurações", "Settings", "Ajustes"],
        ["Calculadora", "Calculator"],
        ["Ferramenta de Captura", "Snipping Tool"],
        ["Fotos", "Photos"],
        ["Câmera", "Camera"],
        ["Relógio", "Clock"],
        ["Calendário", "Calendar"],
        ["Clima", "Weather", "Previsão do Tempo"],
        ["Mapas", "Maps"],
        ["Gravador de Som", "Sound Recorder", "Gravador de Voz", "Voice Recorder"],
        ["Reprodutor Multimídia", "Media Player"],
        ["Notas Autoadesivas", "Sticky Notes"],
        ["Loja", "Microsoft Store"],
        ["Prompt de Comando", "Command Prompt"],
        ["Gerenciador de Tarefas", "Task Manager"],
        ["Painel de Controle", "Control Panel"],
        ["Lixeira", "Recycle Bin"],
    ];

    private static readonly HashSet<string> Removers = ["desinstalar", "uninstall", "remover", "remove"];
    private static readonly string[] Documents = [".url", ".html", ".htm", ".chm", ".txt", ".pdf", ".rtf", ".md"];

    /// <summary>Os programas deixam também atalhos para o manual, o site e o desinstalador, que ninguém quer abrir pela voz.</summary>
    public static bool IsWorthListing(InstalledApp app) =>
        app.Name != "" && app.Id != "" && !app.Id.Contains("://", StringComparison.Ordinal)
        && !Removers.Contains(app.Name.Split(' ')[0].ToLowerInvariant())
        && !Documents.Any(ending => app.Target.EndsWith(ending, StringComparison.OrdinalIgnoreCase) || app.Id.EndsWith(ending, StringComparison.OrdinalIgnoreCase));

    /// <summary>Cada nome leva ao seu app. O nome que veio do Windows ganha de um apelido.</summary>
    public static Dictionary<string, InstalledApp> Index(IEnumerable<InstalledApp> apps)
    {
        Dictionary<string, InstalledApp> byName = new(SameName.Comparer);
        foreach (var app in apps) byName.TryAdd(app.Name, app);
        foreach (var group in Groups)
        {
            if (group.FirstOrDefault(byName.ContainsKey) is not { } known) continue;
            foreach (var name in group) byName.TryAdd(name, byName[known]);
        }
        return byName;
    }

    /// <summary>"Configuracoes" e "Configurações" são o mesmo nome.</summary>
    private sealed class SameName : IEqualityComparer<string>
    {
        public static readonly SameName Comparer = new();
        private static readonly System.Globalization.CompareInfo Culture = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
        private const System.Globalization.CompareOptions Loose = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;

        public bool Equals(string? one, string? other) => Culture.Compare(one, other, Loose) == 0;
        public int GetHashCode(string text) => Culture.GetHashCode(text, Loose);
    }
}
