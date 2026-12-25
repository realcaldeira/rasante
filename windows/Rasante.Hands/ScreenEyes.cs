using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>Se a pessoa deixou ver a tela, e o que o app faz por quem olha.</summary>
/// <param name="IsOn">Se ela deixou.</param>
/// <param name="TurnOn">Ela acabou de deixar.</param>
/// <param name="Compress">Transforma a foto em JPEG.</param>
/// <param name="Drawn">Onde o próprio Rasante está desenhando por cima da tela neste instante, em pixels de verdade.</param>
/// <remarks>Tudo aqui é chamado fora da thread da interface.</remarks>
public sealed record Sight(Func<bool> IsOn, Func<Task> TurnOn, Func<Picture, Task<byte[]>> Compress, Func<Task<IReadOnlyList<Rectangle>>> Drawn);

/// <summary>Tira a foto das telas. Ela fica só na memória: nada é gravado no computador.</summary>
internal static class ScreenEyes
{
    /// <summary>Menor que isto é um aviso num canto, e não a janela com as senhas.</summary>
    private const int SmallestWindow = 100;
    private const int InspectedReach = 82;
    private const double LongestFollowed = 720, LongestOutline = 1280;

    /// <param name="Scale">O zoom do Windows: 1,5 a 150%.</param>
    internal sealed record Monitor(Rectangle Frame, double Scale);

    internal sealed record Shot(ScreenPhoto Photo, Picture Picture, double Scale);

    /// <summary>Uma foto de cada tela, a primeira a que tem mais desta janela.</summary>
    public static async Task<IReadOnlyList<ScreenPhoto>> Look(nint window, Sight sight, CancellationToken cancel) => [.. (await Shoot(monitors =>
        [.. Order([.. monitors.Select(monitor => monitor.Frame)], window == 0 ? Rectangle.Empty : Desktop.Frame(window)).Select(index => (index, (Rectangle?)null))], null, sight, cancel).ConfigureAwait(false)).Select(shot => shot.Photo)];

    /// <summary>Só um pedaço da tela, com todos os pontos que ela tem ali.</summary>
    public static async Task<ScreenPhoto> LookAt(Area area, Sight sight, CancellationToken cancel) =>
        (await Shoot(monitors => PieceOf([.. monitors.Select(monitor => monitor.Frame)], area), null, sight, cancel).ConfigureAwait(false))[0].Photo;

    /// <summary>O que está em volta do mouse, com um anel onde ele está.</summary>
    public static async Task<ScreenPhoto> LookAround(Place mouse, Sight sight, CancellationToken cancel)
    {
        Point point = new((int)Math.Floor(mouse.X), (int)Math.Floor(mouse.Y));
        return (await Shoot(monitors => Near(monitors, point), point, sight, cancel).ConfigureAwait(false))[0].Photo;
    }

    public static async Task<Shot> Inspect(Point point, Sight sight, CancellationToken cancel) =>
        (await Shoot(monitors => Near(monitors, point, InspectedReach, InspectedReach), null, sight, cancel).ConfigureAwait(false))[0];

    /// <summary>A tela do mouse e o que se vê em volta dele. Com o Windows ampliado são mais pontos, para caber o mesmo.</summary>
    internal static (int Screen, Rectangle? Piece)[] Near(IReadOnlyList<Monitor> monitors, Point mouse, int width = 160, int height = 110)
    {
        for (var index = 0; index < monitors.Count; index++)
        {
            var (frame, scale) = monitors[index];
            if (!frame.Contains(mouse)) continue;
            int across = (int)Math.Round(width * scale), down = (int)Math.Round(height * scale);
            return [(index, Rectangle.Intersect(frame, new(mouse.X - across, mouse.Y - down, 2 * across, 2 * down)))];
        }
        return [];
    }

    public static async Task<PhotoPixels> Outline(nint window, Sight sight)
    {
        var start = Stopwatch.GetTimestamp();
        RefusePasswords();
        var area = AreaOf(window);
        var size = Reduced(area, LongestOutline);
        var drawn = sight.Drawn();
        var picture = Grab(area, size.Width, size.Height);
        RefusePasswords();
        PhotoPixels pixels = new(picture, new(area.X, area.Y, area.Width, area.Height), await drawn.ConfigureAwait(false));
        Log.Sink?.Invoke("visão", $"cores da janela em {(long)Stopwatch.GetElapsedTime(start).TotalMilliseconds} ms");
        return pixels;
    }

    private static Rectangle AreaOf(nint window)
    {
        var frame = Desktop.Frame(window);
        return PieceOf([.. Monitors().Select(monitor => monitor.Frame)], new(frame.X, frame.Y, frame.Width, frame.Height)) is [(_, { } area)] ? area : throw new SightRefusedException(SightRefusal.Failed);
    }

    internal static Size Reduced(Rectangle area, double longest)
    {
        var scale = Math.Min(1, longest / Math.Max(area.Width, area.Height));
        return new(Math.Max(1, (int)(area.Width * scale)), Math.Max(1, (int)(area.Height * scale)));
    }

    public static FrameFeed Follow(nint window)
    {
        var area = AreaOf(window);
        var size = Reduced(area, LongestFollowed);
        var fast = DesktopCopy.Of(area, size);
        Log.Sink?.Invoke("visão", fast is null ? "acompanho a janela pela cópia comum" : "acompanho a janela pela cópia rápida");
        return new(area, fast, new ScreenCopy(area, size), RefusePasswords);
    }

    /// <summary>De qual tela é o pedaço, e a parte dele que cabe nela. Vazio se está fora de todas.</summary>
    internal static (int Screen, Rectangle? Piece)[] PieceOf(Rectangle[] screens, Area area)
    {
        var whole = Rectangle.FromLTRB((int)Math.Floor(area.X), (int)Math.Floor(area.Y), (int)Math.Ceiling(area.MaxX), (int)Math.Ceiling(area.MaxY));
        if (screens.Length == 0) return [];
        var screen = Order(screens, whole)[0];
        var piece = Rectangle.Intersect(screens[screen], whole);
        return piece.IsEmpty ? [] : [(screen, piece)];
    }

    /// <param name="choose">Recebe as telas e diz de quais tirar foto, e de que pedaço. null é a tela inteira.</param>
    /// <param name="mouse">Onde desenhar o anel, se for para desenhar.</param>
    private static async Task<IReadOnlyList<Shot>> Shoot(Func<IReadOnlyList<Monitor>, (int Screen, Rectangle? Piece)[]> choose, Point? mouse, Sight sight, CancellationToken cancel)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            RefusePasswords();
            var monitors = Monitors();
            var shots = choose(monitors);
            var drawn = sight.Drawn();
            var photos = await Task.WhenAll(shots.Select(shot => Task.Run(() => Take(monitors[shot.Screen], shot.Piece, mouse, drawn, sight.Compress), cancel))).ConfigureAwait(false);
            // Um app de senhas que abriu neste instante também não pode ir junto.
            RefusePasswords();
            Log.Sink?.Invoke("visão", $"{photos.Length} fotos em {(long)Stopwatch.GetElapsedTime(start).TotalMilliseconds} ms");
            return photos.Length > 0 ? photos : throw new SightRefusedException(SightRefusal.Failed);
        }
        catch (Exception error) when (error is not (SightRefusedException or OperationCanceledException))
        {
            Log.Sink?.Invoke("visão", $"sem foto: {error.GetType().Name} 0x{error.HResult:X8}");
            throw new SightRefusedException(SightRefusal.Failed);
        }
    }

    private static void RefusePasswords()
    {
        var windows = Desktop.Windows().Where(Desktop.IsShown).Select(window => (AppInUse.Identify(window).Id, Desktop.Frame(window)));
        if (ShowsPasswords(windows)) throw new SightRefusedException(SightRefusal.Passwords);
    }

    internal static bool ShowsPasswords(IEnumerable<(string App, Rectangle Frame)> windows)
    {
        SafetyPolicy policy = new();
        return windows.Any(window => Math.Min(window.Frame.Width, window.Frame.Height) >= SmallestWindow && policy.Blocks(window.App));
    }

    /// <summary>A ordem das telas, começando pela que tem mais da janela.</summary>
    internal static int[] Order(Rectangle[] screens, Rectangle window)
    {
        long[] shares = [.. screens.Select(screen => Rectangle.Intersect(screen, window)).Select(common => (long)common.Width * common.Height)];
        var first = Array.IndexOf(shares, shares.DefaultIfEmpty().Max());
        // As outras ficam na ordem em que vieram.
        return [.. Enumerable.Range(0, screens.Length).OrderBy(index => index != first)];
    }

    private static unsafe List<Monitor> Monitors()
    {
        using PhysicalPixels pixels = new();
        List<nint> found = [];
        var state = GCHandle.Alloc(found);
        try { Native.EnumDisplayMonitors(0, 0, &Add, GCHandle.ToIntPtr(state)); }
        finally { state.Free(); }
        List<Monitor> monitors = [];
        foreach (var monitor in found)
        {
            MONITORINFO info = new() { Size = (uint)sizeof(MONITORINFO) };
            // Um monitor pode ser desligado entre uma pergunta e outra.
            if (Native.GetMonitorInfoW(monitor, ref info) == 0) continue;
            monitors.Add(new(info.Frame, Desktop.ScaleOf(monitor)));
        }
        return [.. monitors.Distinct()];
    }

    [UnmanagedCallersOnly]
    private static unsafe int Add(nint monitor, nint context, RECT* area, nint state)
    {
        (GCHandle.FromIntPtr(state).Target as List<nint>)?.Add(monitor);
        return 1;
    }

    private static async Task<Shot> Take(Monitor monitor, Rectangle? piece, Point? mouse, Task<IReadOnlyList<Rectangle>> drawn, Func<Picture, Task<byte[]>> compress)
    {
        var frame = piece ?? monitor.Frame;
        // De perto, um ponto da foto é um ponto da tela.
        var (width, height) = piece is null ? ScreenPhoto.SizeFor(frame.Width / monitor.Scale, frame.Height / monitor.Scale) : ScreenPhoto.CloseUpSize(frame.Width, frame.Height, 1);
        var picture = Grab(frame, width, height);
        var grays = picture.Grays(ScreenPhoto.Cell);
        Picture.Exclude(grays, width, height, ScreenPhoto.Cell, frame, await drawn.ConfigureAwait(false));
        // O centro do ponto, e não o canto dele.
        if (mouse is { } point) picture.Ring((point.X - frame.X + 0.5) * width / frame.Width, (point.Y - frame.Y + 0.5) * height / frame.Height, monitor.Scale * width / frame.Width);
        return new(new(await compress(picture).ConfigureAwait(false), width, height, new(frame.X, frame.Y, frame.Width, frame.Height), grays, isCloseUp: piece is not null, showsMouse: mouse is not null), picture, monitor.Scale);
    }

    /// <summary>Copia um pedaço da tela para a memória, já encolhido.</summary>
    internal static unsafe Picture Grab(Rectangle frame, int width, int height)
    {
        using PhysicalPixels pixels = new();
        nint screen = 0, memory = 0, bitmap = 0;
        try
        {
            screen = Need(Native.GetDC(0));
            memory = Need(Native.CreateCompatibleDC(screen));
            // Altura negativa: a primeira linha é a de cima.
            BITMAPINFOHEADER info = new() { Size = (uint)sizeof(BITMAPINFOHEADER), Width = frame.Width, Height = -frame.Height, Planes = 1, BitCount = 32 };
            bitmap = Need(Native.CreateDIBSection(memory, info, 0, out var bits, 0, 0));
            var before = Native.SelectObject(memory, bitmap);
            try
            {
                if (Native.BitBlt(memory, 0, 0, frame.Width, frame.Height, screen, frame.X, frame.Y, Native.CopyPixels) == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
                // O Windows junta os desenhos e faz depois: sem isto, a memória ainda pode estar pela metade.
                Native.GdiFlush();
                return Picture.Shrink(bits, frame.Width, frame.Height, width, height);
            }
            finally { Native.SelectObject(memory, before); }
        }
        finally
        {
            if (bitmap != 0) Native.DeleteObject(bitmap);
            if (memory != 0) Native.DeleteDC(memory);
            if (screen != 0) Native.ReleaseDC(0, screen);
        }
    }

    private static nint Need(nint handle) => handle != 0 ? handle : throw new Win32Exception(Tr("O Windows não deu acesso à imagem da tela.", "Windows didn't give access to the screen image."));
}
