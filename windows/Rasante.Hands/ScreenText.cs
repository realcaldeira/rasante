using System.Diagnostics;
using System.Drawing;
using Rasante.Core;

namespace Rasante.Hands;

/// <summary>
/// Onde há texto na tela agora, em todas as janelas à vista, para a legenda não ficar em cima. Só guarda lugares, nunca o texto.
/// O que não dá para ler conta como texto: é melhor a legenda desviar à toa do que cobrir.
/// </summary>
public static class ScreenText
{
    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(700), WindowLimit = TimeSpan.FromMilliseconds(400), Slack = TimeSpan.FromMilliseconds(500);
    private const int MaxListed = 4000;

    // Própria, para a legenda nunca atrasar um clique.
    private static readonly AutomationThread Thread = new();
    private static string reported = "";

    /// <summary>
    /// Da janela da frente para a de trás, em pixels de verdade e com o Y crescendo para baixo, como o Windows entrega: quem
    /// chama inverte. Nunca falha.
    /// </summary>
    public static async Task<IReadOnlyList<TextLayer>> Read()
    {
        try
        {
            var start = Stopwatch.GetTimestamp();
            var windows = await Task.Run(() => Desktop.Windows().Where(window => Desktop.IsShown(window) && Desktop.Frame(window) is { Width: > 20, Height: > 20 }).ToList()).ConfigureAwait(false);
            List<TextLayer> layers = [];
            foreach (var window in windows)
                if (await LayerOf(window, layers, Limit - Stopwatch.GetElapsedTime(start)).ConfigureAwait(false) is { } layer) layers.Add(layer);
            Report(layers, Stopwatch.GetElapsedTime(start));
            return layers;
        }
        catch (Exception error)
        {
            Log.Sink?.Invoke("legenda", $"não li as janelas: {error.GetType().Name}");
            return [];
        }
    }

    /// <summary>null para uma janela que não cobre nada.</summary>
    private static async Task<TextLayer?> LayerOf(nint window, List<TextLayer> above, TimeSpan left)
    {
        var frame = Desktop.Frame(window);
        var area = ToArea(frame);
        TextLayer full = new(area, [area]);
        // A legenda, o cursor e os desenhos do próprio Rasante ficam por cima de tudo; uma janela comum dele conta inteira.
        if (Desktop.ProcessOf(window) == Environment.ProcessId) return IsFloating(window) ? null : full;
        var isHuge = IsHuge(frame);
        // Uma janela que o mouse atravessa e que tem o tamanho da tela é uma camada transparente, como a de quem desenha por cima de um jogo.
        if (Desktop.IsClickThrough(window)) return isHuge ? null : full;
        // Avisos, menus e a barra de tarefas. Uma grande presa por cima das outras é um app comum, e vale ler.
        if (Desktop.Has(window, Interop.Native.Topmost) && !isHuge || Desktop.ClassOf(window) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return full;
        if (above.Any(layer => layer.Frame.Contains(area))) return null;
        if (left <= TimeSpan.Zero) return full;
        var app = AppInUse.Identify(window);
        if (new SafetyPolicy().Blocks(app.Id) || AppInUse.IsAboveUs(app)) return full;
        try
        {
            var limit = left < WindowLimit ? left : WindowLimit;
            var isDesktop = Desktop.IsShell(window);
            var texts = await Thread.Run(automation =>
            {
                WindowReader reader = new(automation, limit: limit, maxListed: MaxListed);
                reader.Read(window, withPopups: false);
                var isKnown = !reader.IsCut && (reader.Areas.Count > 0 || isDesktop) && (reader.HasPage || !Desktop.HoldsPage(window));
                return isKnown ? reader.Areas : null;
            }, limit + Slack).ConfigureAwait(false);
            return texts is null ? full : new(area, [.. texts.Select(ToArea)]);
        }
        catch (Exception error) when (error is TimeoutException or HandsException) { return full; }
    }

    private static bool IsFloating(nint window) => Desktop.Has(window, Interop.Native.Topmost) || Desktop.IsClickThrough(window);

    private static bool IsHuge(Rectangle frame)
    {
        using Interop.PhysicalPixels pixels = new();
        // A tela principal serve de medida: uma camada que cobre mais da metade dela não é um aviso.
        return (long)frame.Width * frame.Height * 2 > (long)Interop.Native.GetSystemMetrics(0) * Interop.Native.GetSystemMetrics(1);
    }

    private static Area ToArea(Rectangle area) => new(area.X, area.Y, area.Width, area.Height);

    /// <summary>Só números, e só quando mudam.</summary>
    private static void Report(List<TextLayer> layers, TimeSpan took)
    {
        var full = layers.Count(layer => layer.Texts.Count == 1 && layer.Texts[0] == layer.Frame);
        var summary = $"{layers.Count} janelas, {full} contadas como cheias, {layers.Sum(layer => layer.Texts.Count)} textos";
        if (Interlocked.Exchange(ref reported, summary) != summary) Log.Sink?.Invoke("legenda", $"{summary}, {(long)took.TotalMilliseconds} ms");
    }
}
