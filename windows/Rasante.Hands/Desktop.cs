using System.Drawing;
using System.Runtime.InteropServices;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>As janelas à vista e suas medidas, em pixels de verdade. Só perguntas que não esperam pelo app dono da janela.</summary>
internal static unsafe class Desktop
{
    /// <summary>A área que junta todas as telas. A que fica à esquerda da principal tem posição negativa.</summary>
    public static Rectangle Whole => new(
        Native.GetSystemMetrics(Native.VirtualScreenLeft), Native.GetSystemMetrics(Native.VirtualScreenTop),
        Native.GetSystemMetrics(Native.VirtualScreenWidth), Native.GetSystemMetrics(Native.VirtualScreenHeight));

    private const double UsualDpi = 96;

    public static double ScaleOf(nint monitor) => Native.GetDpiForMonitor(monitor, 0, out var dpi, out _) == Ole.Ok ? dpi / UsualDpi : 1;

    public static double ScaleAt(nint window)
    {
        using PhysicalPixels pixels = new();
        return ScaleOf(Native.MonitorFromWindow(window, Native.NearestMonitor));
    }

    /// <summary>As janelas de primeiro nível, da frente para trás.</summary>
    public static List<nint> Windows()
    {
        List<nint> found = [];
        Collect(found, visit: state => Native.EnumWindows(&Add, state));
        return found;
    }

    public static List<nint> Children(nint window)
    {
        List<nint> found = [];
        Collect(found, visit: state => Native.EnumChildWindows(window, &Add, state));
        return found;
    }

    private static void Collect(List<nint> found, Action<nint> visit)
    {
        var state = GCHandle.Alloc(found);
        try { visit(GCHandle.ToIntPtr(state)); }
        finally { state.Free(); }
    }

    [UnmanagedCallersOnly]
    private static int Add(nint window, nint state)
    {
        (GCHandle.FromIntPtr(state).Target as List<nint>)?.Add(window);
        return 1;
    }

    /// <summary>A janela como aparece. O Windows 10 em diante dá a cada uma uma borda invisível, que não conta.</summary>
    public static Rectangle Frame(nint window)
    {
        using PhysicalPixels pixels = new();
        RECT area;
        if (Native.DwmGetWindowAttribute(window, Native.VisibleFrame, &area, (uint)sizeof(RECT)) == Ole.Ok && area.Right > area.Left) return area;
        return Native.GetWindowRect(window, out area) != 0 ? area : Rectangle.Empty;
    }

    /// <summary>
    /// Se aparece de fato. Um app da Loja suspenso e uma janela em outra área de trabalho continuam "visíveis" para o Windows,
    /// só que cobertos por ele.
    /// </summary>
    public static bool IsShown(nint window)
    {
        if (Native.IsWindowVisible(window) == 0 || Native.IsIconic(window) != 0) return false;
        int cloak;
        if (Native.DwmGetWindowAttribute(window, Native.Cloaked, &cloak, sizeof(int)) == Ole.Ok && cloak != 0) return false;
        return !Has(window, Native.Layered) || Native.GetLayeredWindowAttributes(window, out _, out var alpha, out var flags) == 0
            || (flags & 2) == 0 || alpha > 0;
    }

    /// <summary>Se tem algum destes estilos.</summary>
    public static bool Has(nint window, long extendedStyle) => (Native.GetWindowLongPtrW(window, Native.ExtendedStyle) & extendedStyle) != 0;

    /// <summary>O mouse passa através dela, como no cursor e na legenda do próprio Rasante.</summary>
    public static bool IsClickThrough(nint window) => Has(window, Native.Transparent) && Has(window, Native.Layered);

    public static int ProcessOf(nint window) => Native.GetWindowThreadProcessId(window, out var process) != 0 ? (int)process : 0;

    public static uint ThreadOf(nint window) => Native.GetWindowThreadProcessId(window, out _);

    public static nint OwnerOf(nint window) => Native.GetWindow(window, Native.OwnerWindow);

    public static string ClassOf(nint window)
    {
        const int longest = 256;
        var name = stackalloc char[longest];
        return new(name, 0, Native.GetClassNameW(window, name, longest));
    }

    public static string TitleOf(nint window)
    {
        const int longest = 512;
        var title = stackalloc char[longest];
        return new(title, 0, Native.GetWindowTextW(window, title, longest));
    }

    /// <summary>Onde o mouse está.</summary>
    public static Point? Mouse
    {
        get
        {
            using PhysicalPixels pixels = new();
            return Native.GetCursorPos(out var point) != 0 ? new(point.X, point.Y) : null;
        }
    }

    private const long PasswordStyle = 0x20;

    /// <summary>Se o cursor de texto está num campo de senha clássico. Vale mesmo quando o app não responde à Automação.</summary>
    public static bool IsPasswordFocused
    {
        get
        {
            GUITHREADINFO info = new() { Size = (uint)sizeof(GUITHREADINFO) };
            return Native.GetGUIThreadInfo(0, ref info) != 0 && info.Focus != 0 && ClassOf(info.Focus).Contains("Edit", StringComparison.OrdinalIgnoreCase)
                && (Native.GetWindowLongPtrW(info.Focus, Native.Style) & PasswordStyle) != 0;
        }
    }

    /// <summary>A janela em que o mouse bateria neste ponto. As do próprio Rasante não contam. 0 se não houver nenhuma.</summary>
    public static nint TopAt(Point point)
    {
        using PhysicalPixels pixels = new();
        var hit = Native.GetAncestor(Native.WindowFromPoint(point), Native.RootWindow);
        if (hit != 0 && ProcessOf(hit) != Environment.ProcessId) return hit;
        return Windows().FirstOrDefault(window =>
            ProcessOf(window) != Environment.ProcessId && IsShown(window) && !Has(window, Native.Transparent) && Frame(window).Contains(point));
    }

    /// <summary>Se a janela mais à frente neste ponto é de outro app. Avisos, menus e os desenhos do próprio Rasante não contam: passam logo.</summary>
    public static bool IsCovered(nint window, Point point)
    {
        var process = ProcessOf(window);
        return IsCovered(process, Windows().Where(IsShown).Select(other => (ProcessOf(other), Has(other, Native.Topmost | Native.Transparent), Frame(other))), point);
    }

    /// <param name="windows">Da frente para trás.</param>
    internal static bool IsCovered(int process, IEnumerable<(int Process, bool IsPassing, Rectangle Frame)> windows, Point point)
    {
        foreach (var other in windows)
            if (other.Frame.Contains(point) && (other.Process == process || !other.IsPassing)) return other.Process != process;
        return false;
    }

    private static readonly HashSet<string> ShellClasses = ["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"];

    public static bool IsShell(nint window) => ShellClasses.Contains(ClassOf(window));

    /// <summary>Uma janela comum de app, das que aparecem no Alt+Tab.</summary>
    public static bool IsOrdinary(nint window)
    {
        if (!IsShown(window) || IsShell(window)) return false;
        if (Has(window, Native.AppWindow)) return true;
        return !Has(window, Native.ToolWindow | Native.NoActivate) && OwnerOf(window) == 0 && Frame(window) is { Width: > 20, Height: > 20 };
    }

    private const string ChromiumWindow = "Chrome_WidgetWin_";
    private static readonly HashSet<string> PageHosts = ["Chrome_RenderWidgetHostHWND", "Chrome_WidgetWin_1", "MozillaWindowClass"];

    /// <summary>Chrome, Edge, Firefox, os apps em Electron e os que embutem uma página: todos só a montam quando alguém pergunta.</summary>
    public static bool HoldsPage(nint window)
    {
        var name = ClassOf(window);
        return name.StartsWith(ChromiumWindow, StringComparison.Ordinal) || PageHosts.Contains(name) || Children(window).Any(child => PageHosts.Contains(ClassOf(child)));
    }
}
