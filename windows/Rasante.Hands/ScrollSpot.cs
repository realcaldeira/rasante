using System.Drawing;
using Rasante.Core;

namespace Rasante.Hands;

internal sealed record ScrollPane(Rectangle Area, IReadOnlySet<ScrollDirection> GoesOn)
{
    public long Size => (long)Area.Width * Area.Height;

    public bool Rolls(ScrollDirection direction) => GoesOn.Count == 0 || GoesOn.Any(side => ScrollSpot.IsSideways(side) == ScrollSpot.IsSideways(direction));
}

internal readonly record struct ScrollSpot(Point? Place, double Distance)
{
    private const double Longest = 500, ShareOfThePane = 0.8;

    public static bool IsSideways(ScrollDirection direction) => direction is ScrollDirection.Left or ScrollDirection.Right;

    public static ScrollSpot Of(ScrollDirection direction, Rectangle? window, IReadOnlyList<ScrollPane> panes, Point? pointer, double scale = 1)
    {
        double DistanceOver(Rectangle? area) =>
            area is { Width: > 0, Height: > 0 } known ? Math.Min(Longest, (IsSideways(direction) ? known.Width : known.Height) / scale * ShareOfThePane) : Longest;

        var isInside = pointer is { } place && (window?.Contains(place) ?? true);
        ScrollPane[] under = [.. panes.Where(pane => isInside && pane.Area.Contains(pointer!.Value))], fitting = [.. under.Where(pane => pane.Rolls(direction))];
        if ((fitting.Length == 0 ? under : fitting).MinBy(pane => pane.Size) is { } around) return new(null, DistanceOver(around.Area));
        if (panes.MaxBy(pane => (pane.GoesOn.Contains(direction), pane.Size)) is { } best) return new(best.Area.Center(), DistanceOver(best.Area));
        return new(isInside ? null : window?.Center(), DistanceOver(window));
    }
}
