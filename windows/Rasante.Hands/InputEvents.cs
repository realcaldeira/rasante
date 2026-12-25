using System.Drawing;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>Mouse e teclado de verdade.</summary>
internal static class InputEvents
{
    /// <summary>Quantas letras por leva, e a folga entre uma e outra: há apps que perdem letras quando chega tudo de uma vez.</summary>
    private const int LettersAtOnce = 20;
    private static readonly TimeSpan Breath = TimeSpan.FromMilliseconds(4);

    /// <summary>O relógio do Windows anda de 15 em 15 ms: mais passos que isto só deixariam o arrasto mais demorado.</summary>
    private const int DragMoves = 16;

    public static void Click(Point point, MouseClick click = MouseClick.Single) => Mouse((desktop, isSwapped) => InputPlan.Click(point, desktop, isSwapped, click));

    /// <summary>Interrompido, solta onde pegou.</summary>
    public static async Task Drag(Point start, Point end, CancellationToken cancel)
    {
        Mouse((desktop, isSwapped) => InputPlan.Grab(start, desktop, isSwapped));
        var place = start;
        try
        {
            await Task.Delay(80, cancel).ConfigureAwait(false);
            foreach (var next in InputPlan.Way(start, end, DragMoves))
            {
                Mouse((desktop, _) => [InputPlan.MoveTo(next, desktop)]);
                await Task.Delay(10, cancel).ConfigureAwait(false);
            }
            // A pasta precisa de um instante para notar o que está em cima dela.
            await Task.Delay(120, cancel).ConfigureAwait(false);
            place = end;
        }
        finally { Mouse((desktop, isSwapped) => InputPlan.Drop(place, desktop, isSwapped)); }
    }

    private static void Mouse(Func<Rectangle, bool, INPUT[]> plan)
    {
        using var pixels = new PhysicalPixels();
        Send(plan(Desktop.Whole, Native.GetSystemMetrics(Native.SwappedButtons) != 0));
    }

    public static void Press(KeyCombo combo)
    {
        ReleaseModifiers();
        Send(InputPlan.Press(combo, ScanCode));
    }

    /// <summary>Quem aperta Esc no meio de um texto longo para ali mesmo.</summary>
    public static async Task Type(string text, CancellationToken cancel)
    {
        ReleaseModifiers();
        foreach (var events in InputPlan.Type(text, LettersAtOnce, ScanCode))
        {
            cancel.ThrowIfCancellationRequested();
            Send(events);
            await Task.Delay(Breath, cancel).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// O Windows rola a janela que está embaixo do ponteiro, que pode ser outra, até em outra tela. Então o ponteiro vai até a
    /// janela certa e volta. Vai tudo junto, para nenhum movimento da pessoa entrar no meio.
    /// </summary>
    public static void Scroll(ScrollDirection direction, ScrollSpot spot)
    {
        using var pixels = new PhysicalPixels();
        var turn = InputPlan.Scroll(direction, InputPlan.Notches(spot.Distance, LinesPerNotch(direction)));
        if (spot.Place is not { } place || Native.GetCursorPos(out var pointer) == 0)
        {
            Send(turn);
            return;
        }
        var whole = Desktop.Whole;
        Send([InputPlan.MoveTo(place, whole), .. turn, InputPlan.MoveTo(pointer, whole)]);
    }

    private static unsafe uint LinesPerNotch(ScrollDirection direction)
    {
        uint lines;
        return Native.SystemParametersInfoW(ScrollSpot.IsSideways(direction) ? Native.WheelLetters : Native.WheelLines, 0, &lines, 0) != 0 ? lines : 0;
    }

    /// <summary>Sem efeito nenhum. Ver InputPlan.Nothing.</summary>
    public static void Nudge() => TrySend([InputPlan.Nothing]);

    /// <summary>Alt apertado faz o Windows deixar outra janela vir para a frente. A tecla vazia no meio impede que o menu do app abra.</summary>
    public static void WhileHoldingAlt(Action work)
    {
        TrySend([InputPlan.Key(InputPlan.Alt, true, ScanCode), InputPlan.Key(InputPlan.NoKey, true, ScanCode), InputPlan.Key(InputPlan.NoKey, false, ScanCode)]);
        try { work(); }
        finally { TrySend([InputPlan.Key(InputPlan.Alt, false, ScanCode)]); }
    }

    private static void ReleaseModifiers()
    {
        ushort[] held = [.. InputPlan.AllModifiers.Where(key => Native.GetAsyncKeyState(key) < 0)];
        Send(InputPlan.Release(held, ScanCode));
    }

    private static ushort ScanCode(ushort key) => (ushort)Native.MapVirtualKeyW(key, 0);

    private static void Send(ReadOnlySpan<INPUT> events)
    {
        if (!TrySend(events)) throw new HandsException(Tr("O Windows não deixou usar o teclado e o mouse agora.", "Windows didn't let me use the keyboard and mouse just now."));
    }

    private static unsafe bool TrySend(ReadOnlySpan<INPUT> events)
    {
        if (events.IsEmpty) return true;
        fixed (INPUT* first = events) return Native.SendInput((uint)events.Length, first, sizeof(INPUT)) == events.Length;
    }
}
