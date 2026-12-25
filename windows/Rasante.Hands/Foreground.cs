using System.Diagnostics;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>Traz uma janela para a frente. O Windows recusa isso a quem não foi o último a receber uma tecla ou um clique.</summary>
internal static class Foreground
{
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(90);

    /// <summary>Do jeito mais simples ao mais insistente, conferindo depois de cada um.</summary>
    public static async Task<bool> Bring(nint window, CancellationToken cancel)
    {
        if (Native.IsIconic(window) != 0) Native.ShowWindowAsync(window, Native.Restore);
        // Com uma pergunta aberta, a janela de trás não aceita o foco: quem vem é a pergunta.
        var target = Native.GetLastActivePopup(window) is not 0 and var popup && Native.IsWindowVisible(popup) != 0 ? popup : window;
        Action[] ways =
        [
            () => Native.SetForegroundWindow(target),
            () => { InputEvents.Nudge(); Native.SetForegroundWindow(target); },
            () => InputEvents.WhileHoldingAlt(() => Native.SetForegroundWindow(target)),
            () => BringAttached(target),
        ];
        foreach (var way in ways)
        {
            way();
            for (var start = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(start) < Patience;)
            {
                if (IsFront(window)) return true;
                await Task.Delay(10, cancel).ConfigureAwait(false);
            }
        }
        Log.Sink?.Invoke("apps", "o Windows não deixou trocar de janela");
        return IsFront(window);
    }

    public static bool IsFront(nint window)
    {
        var front = Native.GetForegroundWindow();
        return front != 0 && (front == window || Native.GetAncestor(front, Native.RootOwner) == window);
    }

    /// <summary>Entra na fila de entrada de quem está na frente. Fica por último porque uma janela travada prenderia as duas.</summary>
    private static void BringAttached(nint window)
    {
        var front = Native.GetForegroundWindow();
        if (front == 0 || Native.IsHungAppWindow(front) != 0 || Native.IsHungAppWindow(window) != 0) return;
        uint own = Native.GetCurrentThreadId(), other = Desktop.ThreadOf(front);
        if (other == 0 || other == own || Native.AttachThreadInput(own, other, 1) == 0) return;
        try
        {
            Native.BringWindowToTop(window);
            Native.SetForegroundWindow(window);
        }
        finally { Native.AttachThreadInput(own, other, 0); }
    }
}
