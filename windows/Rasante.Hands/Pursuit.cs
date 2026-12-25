using System.Diagnostics;
using System.Drawing;
using Rasante.Core;

namespace Rasante.Hands;

internal sealed class Pursuit
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(8), SameTargetWait = TimeSpan.FromMilliseconds(350);

    private readonly ColorTarget target;
    private readonly Chase chase;

    private Pursuit(ColorTarget target, Chase chase) => (this.target, this.chase) = (target, chase);

    public static Pursuit? Of(Chase chase) => chase.Target is ChaseTarget.Shape(var name) && ColorTarget.Of(name) is { } target ? new(target, chase) : null;

    public async Task<int> Run(FrameFeed feed, Func<ChaseSignal> signal, Func<Point, Task<bool>> click, CancellationToken cancel)
    {
        var start = Stopwatch.GetTimestamp();
        var count = 0;
        List<Area> shown = [];
        long shownAt = 0;
        List<(Area Area, long At)> recent = [];
        while (Stopwatch.GetElapsedTime(start) < chase.Limit && !(count >= chase.Times))
        {
            cancel.ThrowIfCancellationRequested();
            var order = signal();
            if (order == ChaseSignal.Stop) break;
            if (order == ChaseSignal.Hold)
            {
                await Task.Delay(Pause, cancel).ConfigureAwait(false);
                continue;
            }
            if (feed.Next(Pause) is { } frame) (shown, shownAt) = (target.Areas(frame.Picture, feed.Area), frame.Time);
            recent.RemoveAll(old => Stopwatch.GetElapsedTime(old.At) > SameTargetWait || shownAt > old.At && !shown.Any(old.Area.Intersects));
            foreach (var area in shown.Where(area => !recent.Any(old => old.Area.Intersects(area))))
            {
                if (signal() != ChaseSignal.Go) break;
                if (!await click(area.Center()).ConfigureAwait(false)) continue;
                recent.Add((area, Stopwatch.GetTimestamp()));
                count++;
                break;
            }
        }
        return count;
    }
}
