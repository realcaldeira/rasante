using System.Drawing;
using Rasante.Core;

namespace Rasante.Hands;

internal sealed class PhotoPixels(Picture picture, Area frame, IReadOnlyList<Rectangle> drawn)
{
    private const double MostSamples = 900, SmallestShare = 0.45, SmallestPart = 0.5;

    private readonly double across = picture.Width / frame.Width, down = picture.Height / frame.Height;

    public IReadOnlyList<PaintedItem> Painted(IEnumerable<(int Ref, Rectangle Area, Rectangle Visible)> items)
    {
        static Area Of(Rectangle place) => new(place.X, place.Y, place.Width, place.Height);
        List<PaintedItem> painted = [];
        foreach (var (reference, place, visible) in items)
        {
            Area area = Of(place), seen = area.Intersection(Of(visible)).Intersection(frame);
            if (seen.IsEmpty) continue;
            var (tones, uncovered) = TonesIn(seen);
            if (seen.Width * seen.Height * uncovered >= area.Width * area.Height * SmallestPart) painted.Add(new(reference, area, tones));
        }
        return painted;
    }

    public IReadOnlyList<Area> Shapes(ShapeName name) =>
        [.. new ColorTarget(name).Areas(picture, frame).Where(area => !drawn.Any(place => place.Contains(area.Center())))];

    private (Tones Tones, double Uncovered) TonesIn(Area area)
    {
        int left = (int)((area.X - frame.X) * across), right = Math.Min(picture.Width, (int)Math.Ceiling((area.MaxX - frame.X) * across));
        int top = (int)((area.Y - frame.Y) * down), bottom = Math.Min(picture.Height, (int)Math.Ceiling((area.MaxY - frame.Y) * down));
        var step = Math.Max(1, (int)Math.Sqrt((right - left) * (bottom - top) / MostSamples));
        var counts = new int[Paint.Each.Count];
        int samples = 0, counted = 0;
        for (var y = top; y < bottom; y += step)
            for (var x = left; x < right; x += step)
            {
                samples++;
                if (IsOurs(x, y)) continue;
                counted++;
                var at = (y * picture.Width + x) * 4;
                var tones = Paint.TonesOf(picture.Pixels[at + 2], picture.Pixels[at + 1], picture.Pixels[at]);
                for (var index = 0; index < counts.Length; index++) if ((tones & Paint.Each[index]) != 0) counts[index]++;
            }
        return (Paint.Each.Where((_, index) => counts[index] >= counted * SmallestShare).Aggregate(Tones.None, (all, tone) => all | tone), (double)counted / samples);
    }

    private bool IsOurs(int x, int y)
    {
        double across = frame.X + (x + 0.5) / this.across, down = frame.Y + (y + 0.5) / this.down;
        foreach (var place in drawn) if (across >= place.Left && across < place.Right && down >= place.Top && down < place.Bottom) return true;
        return false;
    }
}
