using System.Diagnostics;
using System.Drawing;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

internal static class WindowSpot
{
    private const int WidestBorder = 40;
    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(500);

    public static Rectangle Of(WindowPlacement placement, Rectangle work)
    {
        var width = placement == WindowPlacement.Full ? work.Width : work.Width / 2;
        return new(placement == WindowPlacement.Right ? work.Right - width : work.X, work.Y, width, work.Height);
    }

    public static Rectangle WithBorder(Rectangle shown, Rectangle frame, Rectangle whole)
    {
        static int Border(int size) => size is > 0 and <= WidestBorder ? size : 0;
        return Rectangle.FromLTRB(shown.Left - Border(frame.Left - whole.Left), shown.Top - Border(frame.Top - whole.Top),
            shown.Right + Border(whole.Right - frame.Right), shown.Bottom + Border(whole.Bottom - frame.Bottom));
    }

    public static async Task<bool> Place(nint window, WindowPlacement placement, CancellationToken cancel)
    {
        if ((Native.GetWindowLongPtrW(window, Native.Style) & Native.SizingBorder) == 0) return false;
        if (placement == WindowPlacement.Full)
        {
            Native.ShowWindowAsync(window, Native.Maximize);
            return await Until(() => Native.IsZoomed(window) != 0, cancel).ConfigureAwait(false);
        }
        if (Native.IsZoomed(window) != 0)
        {
            Native.ShowWindowAsync(window, Native.Restore);
            if (!await Until(() => Native.IsZoomed(window) == 0, cancel).ConfigureAwait(false)) return false;
        }
        var before = Desktop.Frame(window);
        var target = Of(placement, WorkAreaOf(window));
        if (target.IsEmpty || !Move(window, WithBorder(target, before, Whole(window)))) return false;
        return await Until(() => Desktop.Frame(window) is var now && (now != before || now.Contains(target.Center())), cancel).ConfigureAwait(false);
    }

    private static async Task<bool> Until(Func<bool> isDone, CancellationToken cancel)
    {
        for (var start = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(start) < Limit;)
        {
            await Task.Delay(30, cancel).ConfigureAwait(false);
            if (isDone()) return true;
        }
        return false;
    }

    private static unsafe Rectangle WorkAreaOf(nint window)
    {
        using PhysicalPixels pixels = new();
        MONITORINFO info = new() { Size = (uint)sizeof(MONITORINFO) };
        return Native.GetMonitorInfoW(Native.MonitorFromWindow(window, Native.NearestMonitor), ref info) != 0 ? info.WorkArea : Rectangle.Empty;
    }

    private static Rectangle Whole(nint window)
    {
        using PhysicalPixels pixels = new();
        return Native.GetWindowRect(window, out var area) != 0 ? area : Rectangle.Empty;
    }

    private static bool Move(nint window, Rectangle area)
    {
        using PhysicalPixels pixels = new();
        return Native.SetWindowPos(window, 0, area.X, area.Y, area.Width, area.Height, Native.MoveOnly) != 0;
    }
}
