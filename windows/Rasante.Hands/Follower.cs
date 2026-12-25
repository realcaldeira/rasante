using System.Diagnostics;
using System.Drawing;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>Diz onde um item da tela está agora, quantas vezes perguntarem. As perguntas têm uma thread só delas, para nunca segurar um clique.</summary>
internal sealed class Follower(IUIAutomationElement element, nint window)
{
    private static readonly AutomationThread Thread = new();
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1), CheckTime = TimeSpan.FromMilliseconds(300);
    private const int MostParents = 40;

    /// <summary>As áreas de rolagem em volta dele.</summary>
    private List<IUIAutomationElement>? holders;
    private bool isCovered;
    private long? checkedAt;
    private AnchorPlace? last;

    public Anchor Anchor => new(Find);

    /// <summary>O que está neste ponto da tela. null se não der para saber, ou se for do próprio Rasante.</summary>
    public static async Task<Follower?> At(Point point, nint window)
    {
        try
        {
            var isPage = Desktop.HoldsPage(window);
            // A primeira resposta do Chrome sobre um ponto é um palpite; a certa chega um instante depois.
            if (isPage)
            {
                await Thread.Run(automation => automation.ElementAt(point), Limit).ConfigureAwait(false);
                await Task.Delay(40).ConfigureAwait(false);
            }
            var hit = await Thread.Run(automation => automation.ElementAt(point), Limit).ConfigureAwait(false);
            return hit is null || Automation.IsOurs(hit) ? null : new(hit, window);
        }
        catch (Exception error)
        {
            Log.Sink?.Invoke("mãos", $"o desenho não vai acompanhar a página: {error.GetType().Name}");
            return null;
        }
    }

    private async Task<AnchorPlace?> Find()
    {
        // Um app que não respondeu não disse que o item sumiu.
        try { return last = await Thread.Run(Place, Limit).ConfigureAwait(false); }
        catch (Exception) { return last; }
    }

    private AnchorPlace? Place(Automation automation)
    {
        var result = element.CurrentBoundingRectangle(out var found);
        if (result == Automation.TimedOut) return last;
        if (result != Ole.Ok) return null;
        Rectangle area = found;
        holders ??= automation.ScrollersAround(element, MostParents);
        var center = area.Center();
        // Minimizada, a janela continua existindo, só que longe da tela.
        var isInside = Desktop.IsShown(window) && Sees(area, center, element.CurrentIsOffscreen(out var isOff) == Ole.Ok && isOff != 0,
            holders.Select(Automation.AreaOf).Prepend(Desktop.Frame(window)));
        if (isInside && (checkedAt is not { } at || Stopwatch.GetElapsedTime(at) > CheckTime))
        {
            isCovered = Desktop.IsCovered(window, center);
            checkedAt = Stopwatch.GetTimestamp();
        }
        return new(new(area.X, area.Y, area.Width, area.Height), isInside && !isCovered);
    }

    /// <summary>Se o meio do item aparece dentro de tudo que o recorta.</summary>
    /// <param name="holders">Uma área vazia é a de quem não respondeu, e não esconde ninguém.</param>
    internal static bool Sees(Rectangle area, Point center, bool isOffscreen, IEnumerable<Rectangle> holders) =>
        area is { Width: > 0, Height: > 0 } && !isOffscreen && holders.All(holder => holder.IsEmpty || holder.Contains(center));
}
