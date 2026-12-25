using System.Runtime.InteropServices;

namespace Rasante.App;

[StructLayout(LayoutKind.Sequential)]
internal struct NativePoint { public int X, Y; }

[StructLayout(LayoutKind.Sequential)]
internal struct NativeRect { public int Left, Top, Right, Bottom; }

[StructLayout(LayoutKind.Sequential)]
internal struct MonitorInfo { public int Size; public NativeRect Bounds, WorkArea; public int Flags; }

/// <summary>Um evento do mouse para o SendInput. O INPUT do Windows é uma união; este é o caso do mouse, com o mesmo tamanho.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MouseInput { public uint Type, Padding; public int X, Y; public uint Data, Flags, Time; public nint Extra; }

/// <summary>Sem o Unicode aqui, só a primeira letra de cada texto chegaria ao Windows.</summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal unsafe struct NotifyIconData
{
    public int Size;
    public nint Window;
    public uint Id, Flags, CallbackMessage;
    public nint Icon;
    public fixed char Tip[128];
    public uint State, StateMask;
    public fixed char Info[256];
    public uint Version;
    public fixed char InfoTitle[64];
    public uint InfoFlags;
    public Guid Item;
    public nint BalloonIcon;
}

internal static unsafe class Native
{
    public const int ExStyle = -20;
    public const int ExTopmost = 0x8, ExTransparent = 0x20, ExToolWindow = 0x80, ExNoActivate = 0x8000000;
    public const nint Topmost = -1;
    public const uint NoActivate = 0x10, NoOwnerOrder = 0x200, KeepOrder = 0x4;
    public const int MouseActivate = 0x21, ContextMenu = 0x7B, FromTray = 0x8000;

    [DllImport("user32.dll")] public static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] public static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll")] public static extern int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern int GetWindowRect(nint window, out NativeRect rect);

    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern int SetForegroundWindow(nint window);
    [DllImport("user32.dll")] public static extern uint SendInput(uint count, MouseInput* inputs, int size);
    [DllImport("user32.dll")] public static extern nint GetTopWindow(nint parent);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint window, uint relation);
    [DllImport("user32.dll")] public static extern int IsWindow(nint window);
    [DllImport("user32.dll")] public static extern int IsWindowVisible(nint window);
    [DllImport("user32.dll")] public static extern int IsIconic(nint window);
    [DllImport("user32.dll")] public static extern int GetClassNameW(nint window, char* name, int count);

    /// <summary>O som de aviso que a pessoa escolheu no Windows.</summary>
    public static void Ring() => _ = MessageBeep(0x40);
    [DllImport("user32.dll")] private static extern int MessageBeep(uint kind);

    [DllImport("user32.dll")] public static extern int GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")] public static extern nint MonitorFromPoint(NativePoint point, uint otherwise);
    [DllImport("user32.dll")] public static extern nint MonitorFromWindow(nint window, uint otherwise);
    [DllImport("user32.dll")] public static extern int EnumDisplayMonitors(nint context, nint clip, delegate* unmanaged<nint, nint, NativeRect*, nint, int> visit, nint state);
    [DllImport("user32.dll")] public static extern int GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);

    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);

    [DllImport("shell32.dll")] public static extern int Shell_NotifyIconW(uint what, ref NotifyIconData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] public static extern int ChangeWindowMessageFilterEx(nint window, uint message, uint action, nint result);
    [DllImport("user32.dll")] public static extern uint GetDoubleClickTime();
    [DllImport("user32.dll")] public static extern nint CreateIconFromResourceEx(byte* bits, uint size, int isIcon, uint version, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern int DestroyIcon(nint icon);

    [DllImport("user32.dll")] public static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int AppendMenuW(nint menu, uint flags, nuint id, string? text);
    [DllImport("user32.dll")] public static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint area);
    [DllImport("user32.dll")] public static extern int DestroyMenu(nint menu);
    [DllImport("user32.dll")] public static extern int PostMessageW(nint window, uint message, nint wide, nint @long);

    // Sem nome público: é por estes dois que o Explorer e o Bloco de Notas deixam os menus escuros.
    [DllImport("uxtheme.dll", EntryPoint = "#135")] public static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] public static extern void FlushMenuThemes();

    private const int DarkFrame = 20, CornerStyle = 33, RoundCorners = 2;

    /// <summary>Moldura escura e cantos redondos. O Windows 10 não tem os cantos e ignora o pedido.</summary>
    public static void DressFrame(nint window, bool isDark)
    {
        _ = DwmSetWindowAttribute(window, DarkFrame, isDark ? 1 : 0, sizeof(int));
        _ = DwmSetWindowAttribute(window, CornerStyle, RoundCorners, sizeof(int));
    }

    private const uint Nearest = 2, Primary = 1, Next = 2;
    private const int Cloaked = 14;

    private static ScreenInfo Read(nint monitor)
    {
        MonitorInfo info = new() { Size = sizeof(MonitorInfo) };
        // Um monitor pode ser desligado entre a pergunta e a resposta.
        if (GetMonitorInfoW(monitor, ref info) == 0) return new(new(0, 0, 1280, 720), new(0, 0, 1280, 680), 1);
        var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
        return new(Rect(info.Bounds), Rect(info.WorkArea), scale);
    }

    private static PixelRect Rect(NativeRect rect) => new(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);

    public static IReadOnlyList<ScreenInfo> Screens
    {
        get
        {
            List<nint> found = [];
            var state = GCHandle.Alloc(found);
            try { _ = EnumDisplayMonitors(0, 0, &Add, GCHandle.ToIntPtr(state)); }
            finally { state.Free(); }
            return [.. found.Select(Read).Distinct()];
        }
    }

    [UnmanagedCallersOnly]
    private static int Add(nint monitor, nint context, NativeRect* area, nint state)
    {
        (GCHandle.FromIntPtr(state).Target as List<nint>)?.Add(monitor);
        return 1;
    }

    public static ScreenInfo PrimaryScreen => Read(MonitorFromPoint(default, Primary));
    public static ScreenInfo ScreenAt(double x, double y) => Read(MonitorFromPoint(new() { X = (int)x, Y = (int)y }, Nearest));
    /// <summary>A tela em uso, a que tem o teclado. Muda sozinha quando você passa para a outra.</summary>
    public static ScreenInfo ScreenInUse => ScreenOf(WindowInUse);

    public static ScreenInfo ScreenOf(nint window) => Read(MonitorFromWindow(window, Nearest));

    public static (double X, double Y) Mouse => GetCursorPos(out var point) == 0 ? (0, 0) : (point.X, point.Y);

    /// <summary>A janela em que a pessoa está trabalhando. Depois de um clique na bandeja, a da frente é a barra de tarefas, e vale a de baixo.</summary>
    public static nint WindowInUse
    {
        get
        {
            var front = GetForegroundWindow();
            if (IsApp(front)) return front;
            for (var window = GetTopWindow(0); window != 0; window = GetWindow(window, Next))
                if (IsApp(window) && !HasStyle(window, ExTopmost)) return window;
            return front;
        }
    }

    private static bool IsApp(nint window)
    {
        if (window == 0 || IsWindowVisible(window) == 0 || IsIconic(window) != 0 || HasStyle(window, ExToolWindow | ExNoActivate)) return false;
        // Um app da loja suspenso continua "visível", só que encoberto.
        if (DwmGetWindowAttribute(window, Cloaked, out var isCloaked, sizeof(int)) == 0 && isCloaked != 0) return false;
        var name = stackalloc char[64];
        var kind = new string(name, 0, GetClassNameW(window, name, 64));
        return kind is not ("Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForXamlIslands" or "XamlExplorerHostIslandWindow");
    }

    private static bool HasStyle(nint window, int style) => (GetWindowLongPtrW(window, ExStyle) & style) != 0;

    /// <summary>Passa o teclado para esta janela. O Windows só atende quem acabou de receber algo do teclado ou do mouse, e um movimento nulo do mouse basta.</summary>
    public static bool BringToFront(nint window)
    {
        if (window == 0 || IsWindow(window) == 0) return false;
        if (SetForegroundWindow(window) != 0 && GetForegroundWindow() == window) return true;
        MouseInput nothing = default;
        _ = SendInput(1, &nothing, sizeof(MouseInput));
        _ = SetForegroundWindow(window);
        return GetForegroundWindow() == window;
    }
}
