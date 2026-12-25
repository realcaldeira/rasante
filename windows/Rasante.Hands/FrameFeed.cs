using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Rasante.Core;

namespace Rasante.Hands;

internal sealed record ScreenFrame(Picture Picture, long Time);

internal interface IScreenCopier : IDisposable
{
    ScreenFrame? Copy(TimeSpan patience);
}

internal sealed class FrameFeed(Rectangle area, IScreenCopier? fast, IScreenCopier slow, Action refusePasswords, TimeSpan? checkEvery = null) : IDisposable
{
    private readonly TimeSpan checkEvery = checkEvery ?? TimeSpan.FromSeconds(1);
    private IScreenCopier? fast = fast;
    private long? checkedAt;
    private bool hasBegun;

    public Area Area { get; } = new(area.X, area.Y, area.Width, area.Height);

    public ScreenFrame? Next(TimeSpan patience)
    {
        if (checkedAt is not { } last || Stopwatch.GetElapsedTime(last) > checkEvery)
        {
            refusePasswords();
            checkedAt = Stopwatch.GetTimestamp();
        }
        if (hasBegun && fast is not null)
        {
            try { return fast.Copy(patience); }
            catch (COMException error)
            {
                Log.Sink?.Invoke("visão", $"a cópia rápida da tela parou: 0x{error.HResult:X8}");
                fast.Dispose();
                fast = null;
            }
        }
        hasBegun = true;
        return slow.Copy(patience);
    }

    public void Dispose()
    {
        fast?.Dispose();
        slow.Dispose();
    }
}

internal sealed class ScreenCopy(Rectangle area, Size size) : IScreenCopier
{
    public ScreenFrame? Copy(TimeSpan patience)
    {
        Thread.Sleep(patience);
        var time = Stopwatch.GetTimestamp();
        return new(ScreenEyes.Grab(area, size.Width, size.Height), time);
    }

    public void Dispose() { }
}
