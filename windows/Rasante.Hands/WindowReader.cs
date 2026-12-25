using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>Um item da última leitura.</summary>
/// <param name="Window">A janela em que ele está.</param>
internal sealed record Handle(IUIAutomationElement Element, nint Window, int Kind, Rectangle Visible, bool IsInPage);

/// <summary>Lê uma janela pela Automação de Interface. Só roda na thread de AutomationThread.</summary>
internal sealed class WindowReader(Automation automation, int firstRef = 1, bool keepsLinks = false, TimeSpan? limit = null, int maxListed = TreeReader.MaxListed)
{
    private static readonly TimeSpan UsualLimit = TimeSpan.FromMilliseconds(600), PartsLimit = TimeSpan.FromMilliseconds(400);
    private const long SlowFor = 30_000;
    /// <summary>As janelas grandes demais para vir numa ida só, e até quando lembrar disso.</summary>
    private static readonly ConcurrentDictionary<nint, long> Slow = new();

    private readonly List<object> created = [];
    private TreeReader reader = new(firstRef, maxListed, () => false);

    public bool HasPage => reader.HasPage;
    public bool IsCut { get; private set; }
    public IReadOnlyList<ScreenElement> Elements => reader.Elements;
    public IReadOnlyList<Rectangle> Areas => reader.Areas;
    public IReadOnlyList<ScrollPane> Panes => reader.Panes;
    public IEnumerable<ScrollDirection> GoesOn => reader.GoesOn;
    public Dictionary<int, Handle> Handles { get; } = [];

    /// <summary>A janela e, antes dela, os menus e listas que ela abriu, que para o Windows são outras janelas.</summary>
    public void Read(nint window, bool withPopups = true)
    {
        var start = Stopwatch.GetTimestamp();
        var deadline = limit ?? UsualLimit;
        reader = new(firstRef, maxListed, () => Stopwatch.GetElapsedTime(start) > deadline);
        if (withPopups) foreach (var popup in PopupsOver(window)) ReadOne(popup, ref deadline);
        ReadOne(window, ref deadline);
        IsCut |= reader.IsCut;
        ReleaseUnused();
    }

    private void ReadOne(nint window, ref TimeSpan deadline)
    {
        var frame = Desktop.Frame(window);
        if (frame.IsEmpty) return;
        var known = Handles.Count;
        var isWhole = !Slow.TryGetValue(window, out var until) || until < Environment.TickCount64;
        var result = isWhole ? automation.ReadWhole(window, keepsLinks, out var root) : automation.ReadPart(window, out root);
        if (isWhole && result == Automation.TimedOut)
        {
            // Uma página enorme não cabe numa ida só. Aos pedaços, vem ao menos o começo, e o que está fora da tela nem é pedido.
            Slow[window] = Environment.TickCount64 + SlowFor;
            isWhole = false;
            if (limit is null) deadline += PartsLimit;
            result = automation.ReadPart(window, out root);
        }
        if (result != Ole.Ok || root is null)
        {
            Log.Sink?.Invoke("leitura", $"janela sem resposta: 0x{result:X8}");
            IsCut = true;
            return;
        }
        created.Add(root);
        reader.Read(new AutomationNode(automation, root, isWhole, keepsLinks || !isWhole, created.Add), frame);
        if (!keepsLinks) return;
        foreach (var (reference, item) in reader.Found.Skip(known))
            Handles[reference] = new(((AutomationNode)item.Node).Element, window, item.Node.Kind, item.Visible, item.IsInPage);
    }

    public void Release()
    {
        foreach (var handle in Handles.Values) Ole.Release(handle.Element);
        Handles.Clear();
    }

    /// <summary>Uma janela cheia cria milhares de objetos. Esperar o coletor deixaria a memória do outro lado crescer.</summary>
    private void ReleaseUnused()
    {
        HashSet<object> kept = [.. Handles.Values.Select(handle => handle.Element)];
        foreach (var item in created) if (!kept.Contains(item)) Ole.Release(item);
        created.Clear();
        reader.Found.Clear();
    }

    private static readonly HashSet<string> PopupClasses = ["#32768", "ComboLBox"];

    /// <summary>As janelinhas que a janela abriu e que estão por cima dela, sem as dicas que aparecem ao parar o mouse.</summary>
    private static List<nint> PopupsOver(nint window)
    {
        var thread = Desktop.ThreadOf(window);
        return [.. Desktop.Windows().TakeWhile(other => other != window).Where(other =>
            Desktop.IsShown(other) && !Desktop.IsClickThrough(other) && Desktop.Frame(other) is { Width: > 8, Height: > 8 }
            && Desktop.ClassOf(other) is var name && !name.StartsWith("tooltips_", StringComparison.Ordinal)
            && (IsOwnedBy(other, window) || PopupClasses.Contains(name) && Desktop.ThreadOf(other) == thread))];
    }

    private static bool IsOwnedBy(nint window, nint owner)
    {
        const int mostOwners = 8;
        for (var step = 0; step < mostOwners && window != 0; step++)
        {
            window = Desktop.OwnerOf(window);
            if (window == owner) return true;
        }
        return false;
    }
}
