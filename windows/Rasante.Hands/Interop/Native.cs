using System.Drawing;
using System.Runtime.InteropServices;

namespace Rasante.Hands.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct POINT
{
    public int X, Y;

    public static implicit operator POINT(Point point) => new() { X = point.X, Y = point.Y };
    public static implicit operator Point(POINT point) => new(point.X, point.Y);
}

[StructLayout(LayoutKind.Sequential)]
internal struct RECT
{
    public int Left, Top, Right, Bottom;

    public static implicit operator Rectangle(RECT area) => Rectangle.FromLTRB(area.Left, area.Top, area.Right, area.Bottom);
}

[StructLayout(LayoutKind.Sequential)]
internal struct MSG
{
    public nint Window;
    public uint Message;
    public nuint WParam;
    public nint LParam;
    public uint Time;
    public POINT Point;
}

[StructLayout(LayoutKind.Sequential)]
internal struct KBDLLHOOKSTRUCT
{
    public uint Key, ScanCode, Flags, Time;
    public nuint ExtraInfo;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MSLLHOOKSTRUCT
{
    public POINT Point;
    public uint MouseData, Flags, Time;
    public nuint ExtraInfo;
}

[StructLayout(LayoutKind.Sequential)]
internal struct LASTINPUTINFO
{
    public uint Size, Time;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GUITHREADINFO
{
    public uint Size, Flags;
    public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
    public RECT CaretArea;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MONITORINFO
{
    public uint Size;
    public RECT Frame, WorkArea;
    public uint Flags;
}

[StructLayout(LayoutKind.Sequential)]
internal struct BITMAPINFOHEADER
{
    public uint Size;
    public int Width, Height;
    public ushort Planes, BitCount;
    public uint Compression, ImageSize;
    public int XPerMeter, YPerMeter;
    public uint ColorsUsed, ColorsImportant;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct CREDENTIALW
{
    public uint Flags, Type;
    public char* TargetName;
    public char* Comment;
    public long LastWritten;
    public uint BlobSize;
    public byte* Blob;
    public uint Persist, AttributeCount;
    public void* Attributes;
    public char* TargetAlias;
    public char* UserName;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct DATA_BLOB
{
    public uint Size;
    public byte* Data;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct USER_INFO_10
{
    public char* Name;
    public char* Comment;
    public char* UserComment;
    public char* FullName;
}

/// <summary>As funções do Windows. Conferidas com os metadados oficiais (win32metadata).</summary>
internal static unsafe partial class Native
{
    public const int VirtualScreenLeft = 76, VirtualScreenTop = 77, VirtualScreenWidth = 78, VirtualScreenHeight = 79, SwappedButtons = 23;
    public const int KeyboardHook = 13, MouseHook = 14;
    public const uint QuitMessage = 0x12, TimerMessage = 0x113;
    public const int Style = -16, ExtendedStyle = -20;
    public const long Transparent = 0x20, ToolWindow = 0x80, Topmost = 0x8, AppWindow = 0x40000, Layered = 0x80000, NoActivate = 0x08000000;
    public const uint RootWindow = 2, RootOwner = 3, OwnerWindow = 4;
    public const uint Cloaked = 14, VisibleFrame = 9;
    public const int Maximize = 3, Restore = 9;
    public const long SizingBorder = 0x40000;
    public const uint MoveOnly = 0x4 | 0x10 | 0x200 | 0x4000;
    public const uint AnyProcess = uint.MaxValue;
    public const uint QueryLimited = 0x1000, TokenQuery = 0x8;
    public const int IntegrityLevel = 25;
    public const uint CopyPixels = 0x00CC0020;
    public const uint NearestMonitor = 2, WheelLines = 0x68, WheelLetters = 0x6C;
    public const int DisplayName = 3;

    // Janelas
    [LibraryImport("user32.dll")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] public static partial int SetForegroundWindow(nint window);
    [LibraryImport("user32.dll")] public static partial int BringWindowToTop(nint window);
    [LibraryImport("user32.dll")] public static partial int AllowSetForegroundWindow(uint process);
    [LibraryImport("user32.dll")] public static partial int ShowWindowAsync(nint window, int command);
    [LibraryImport("user32.dll")] public static partial int EnumWindows(delegate* unmanaged<nint, nint, int> visit, nint state);
    [LibraryImport("user32.dll")] public static partial int EnumChildWindows(nint parent, delegate* unmanaged<nint, nint, int> visit, nint state);
    [LibraryImport("user32.dll")] public static partial uint GetWindowThreadProcessId(nint window, out uint process);
    [LibraryImport("user32.dll")] public static partial int IsWindowVisible(nint window);
    [LibraryImport("user32.dll")] public static partial int IsWindowEnabled(nint window);
    [LibraryImport("user32.dll")] public static partial int IsIconic(nint window);
    [LibraryImport("user32.dll")] public static partial int IsZoomed(nint window);
    [LibraryImport("user32.dll")] public static partial int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint options);
    [LibraryImport("user32.dll")] public static partial int IsHungAppWindow(nint window);
    [LibraryImport("user32.dll")] public static partial int GetWindowRect(nint window, out RECT area);
    [LibraryImport("user32.dll")] public static partial int GetClassNameW(nint window, char* name, int length);
    [LibraryImport("user32.dll")] public static partial int GetWindowTextW(nint window, char* text, int length);
    [LibraryImport("user32.dll")] public static partial nint GetWindowLongPtrW(nint window, int index);
    [LibraryImport("user32.dll")] public static partial nint GetWindow(nint window, uint relation);
    /// <summary>A pergunta que a janela abriu por último, ou ela mesma.</summary>
    [LibraryImport("user32.dll")] public static partial nint GetLastActivePopup(nint window);
    [LibraryImport("user32.dll")] public static partial nint GetAncestor(nint window, uint kind);
    [LibraryImport("user32.dll")] public static partial nint WindowFromPoint(POINT point);
    [LibraryImport("user32.dll")] public static partial int GetLayeredWindowAttributes(nint window, out uint color, out byte alpha, out uint flags);
    [LibraryImport("user32.dll")] public static partial int GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [LibraryImport("user32.dll")] public static partial int GetSystemMetrics(int index);
    [LibraryImport("user32.dll")] public static partial nint SetThreadDpiAwarenessContext(nint context);
    [LibraryImport("dwmapi.dll")] public static partial int DwmGetWindowAttribute(nint window, uint attribute, void* value, uint size);

    // Teclado e mouse
    [LibraryImport("user32.dll", SetLastError = true)] public static partial uint SendInput(uint count, INPUT* inputs, int size);
    [LibraryImport("user32.dll")] public static partial short GetAsyncKeyState(int key);
    [LibraryImport("user32.dll")] public static partial uint MapVirtualKeyW(uint code, uint kind);
    [LibraryImport("user32.dll")] public static partial int GetCursorPos(out POINT point);
    [LibraryImport("user32.dll")] public static partial int GetLastInputInfo(ref LASTINPUTINFO info);
    [LibraryImport("user32.dll")] public static partial int SystemParametersInfoW(uint action, uint parameter, void* value, uint update);
    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial nint SetWindowsHookExW(int kind, delegate* unmanaged<int, nuint, nint, nint> hook, nint module, uint thread);
    [LibraryImport("user32.dll")] public static partial int UnhookWindowsHookEx(nint hook);
    [LibraryImport("user32.dll")] public static partial nint CallNextHookEx(nint hook, int code, nuint wParam, nint lParam);
    [LibraryImport("user32.dll")] public static partial int GetMessageW(out MSG message, nint window, uint first, uint last);
    [LibraryImport("user32.dll")] public static partial int PostThreadMessageW(uint thread, uint message, nuint wParam, nint lParam);
    [LibraryImport("user32.dll")] public static partial nuint SetTimer(nint window, nuint id, uint milliseconds, nint callback);
    [LibraryImport("user32.dll")] public static partial int AttachThreadInput(uint thread, uint to, int attach);

    // Fotos da tela
    [LibraryImport("user32.dll")] public static partial int EnumDisplayMonitors(nint context, nint clip, delegate* unmanaged<nint, nint, RECT*, nint, int> visit, nint state);
    [LibraryImport("user32.dll")] public static partial int GetMonitorInfoW(nint monitor, ref MONITORINFO info);
    [LibraryImport("shcore.dll")] public static partial int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);
    [LibraryImport("user32.dll")] public static partial nint MonitorFromWindow(nint window, uint fallback);
    [LibraryImport("user32.dll")] public static partial nint GetDC(nint window);
    [LibraryImport("user32.dll")] public static partial int ReleaseDC(nint window, nint context);
    [LibraryImport("gdi32.dll")] public static partial nint CreateCompatibleDC(nint context);
    [LibraryImport("gdi32.dll")] public static partial int DeleteDC(nint context);
    [LibraryImport("gdi32.dll")] public static partial nint CreateDIBSection(nint context, in BITMAPINFOHEADER info, uint usage, out nint pixels, nint section, uint offset);
    [LibraryImport("gdi32.dll")] public static partial nint SelectObject(nint context, nint item);
    [LibraryImport("gdi32.dll")] public static partial int DeleteObject(nint item);
    [LibraryImport("gdi32.dll", SetLastError = true)]
    public static partial int BitBlt(nint to, int x, int y, int width, int height, nint from, int fromX, int fromY, uint operation);
    [LibraryImport("gdi32.dll")] public static partial int GdiFlush();

    // Processos
    [LibraryImport("kernel32.dll")] public static partial uint GetCurrentThreadId();
    [LibraryImport("kernel32.dll")] public static partial nint GetCurrentProcess();
    [LibraryImport("kernel32.dll")] public static partial nint GetModuleHandleW(nint name);
    [LibraryImport("kernel32.dll")] public static partial nint OpenProcess(uint access, int inherits, uint process);
    [LibraryImport("kernel32.dll")] public static partial int CloseHandle(nint handle);
    [LibraryImport("kernel32.dll")] public static partial int QueryFullProcessImageNameW(nint process, uint flags, char* name, ref uint length);
    [LibraryImport("kernel32.dll")] public static partial int GetApplicationUserModelId(nint process, ref uint length, char* id);
    [LibraryImport("advapi32.dll")] public static partial int OpenProcessToken(nint process, uint access, out nint token);
    [LibraryImport("advapi32.dll")] public static partial int GetTokenInformation(nint token, int kind, void* value, uint length, out uint needed);
    [LibraryImport("advapi32.dll")] public static partial byte* GetSidSubAuthorityCount(nint sid);
    [LibraryImport("advapi32.dll")] public static partial uint* GetSidSubAuthority(nint sid, uint index);

    // Credenciais
    [LibraryImport("advapi32.dll")] public static partial int CredWriteW(in CREDENTIALW credential, uint flags);
    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CredReadW(string target, uint type, uint flags, out CREDENTIALW* credential);
    [LibraryImport("advapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CredDeleteW(string target, uint type, uint flags);
    [LibraryImport("advapi32.dll")] public static partial void CredFree(void* buffer);
    [LibraryImport("crypt32.dll")]
    public static partial int CryptProtectData(in DATA_BLOB open, char* description, DATA_BLOB* extra, void* reserved, void* prompt, uint flags, out DATA_BLOB secret);
    [LibraryImport("crypt32.dll")]
    public static partial int CryptUnprotectData(in DATA_BLOB secret, char** description, DATA_BLOB* extra, void* reserved, void* prompt, uint flags, out DATA_BLOB open);
    [LibraryImport("kernel32.dll")] public static partial void* LocalFree(void* memory);
    [LibraryImport("secur32.dll")] public static partial byte GetUserNameExW(int format, char* name, ref uint length);
    [LibraryImport("netapi32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint NetUserGetInfo(string? server, string user, uint level, out USER_INFO_10* info);
    [LibraryImport("netapi32.dll")] public static partial uint NetApiBufferFree(void* buffer);
}

/// <summary>
/// Enquanto dura, esta thread mede tudo em pixels de verdade, em todas as telas. Sem isso, com telas em escalas diferentes, o
/// Windows devolveria medidas ajustadas e o clique cairia ao lado.
/// </summary>
internal readonly ref struct PhysicalPixels : IDisposable
{
    private const nint PerMonitorV2 = -4;
    private readonly nint before;

    public PhysicalPixels() => before = Native.SetThreadDpiAwarenessContext(PerMonitorV2);

    public void Dispose()
    {
        if (before != 0) Native.SetThreadDpiAwarenessContext(before);
    }
}
