namespace Rasante.App;

public sealed record Wave(double Offset, double Length, double Speed, double Reach, double Shift)
{
    public static readonly Wave Far = new(-9, 66, 1.1, 6, 0.4), Middle = new(2, 52, 1.9, 10, 1.3), Near = new(15, 44, 2.7, 13, 2.4);

    public double At(double x, double phase, double swell)
    {
        double slow = Math.Sin(x / Length - phase * Speed), quick = Math.Sin(x / (Length * 0.46) - phase * Speed * 1.6 + Shift);
        return Flight.Waterline + Offset - (1.4 + swell * Reach) * (0.68 * slow + 0.32 * quick);
    }
}

public sealed class Flight
{
    public const double Height = 232, Waterline = 154, Home = 0.5;
    private const double Size = 1.35, Turn = 108 * Math.PI / 180;

    private double? last;
    private double? awake;

    public double Awake => awake ?? 0;
    public double Phase { get; private set; }
    public double Swell { get; private set; }
    public double Place { get; private set; } = Home;
    public double? Pointer { get; set => field = value is { } share ? Math.Clamp(share, 0.14, 0.86) : null; }

    public bool IsSettled(bool isAwake) => awake is { } share && Math.Abs(share - (isAwake ? 1 : 0)) < 0.004;

    public void Sink() => awake = 0;

    public void Step(double now, bool isAwake, double voice, bool isInstant)
    {
        double time = Math.Clamp(now - (last ?? now), 0, 0.05), goal = isAwake ? 1 : 0, from = awake ?? goal;
        last = now;
        awake = isInstant ? goal : from + (goal - from) * (1 - Math.Exp(-time * 2.6));
        if (isInstant) return;
        Phase += time * (0.12 + 0.88 * Awake);
        Swell += (voice - Swell) * (1 - Math.Exp(-time * 12));
        Place += ((Pointer ?? Home) - Place) * (1 - Math.Exp(-time * 3.2));
    }

    public (double X, double Y) Sun(double width) => (width * 0.74, Waterline + 46 - 66 * Awake);

    public (double X, double Y)[] Water(Wave wave, double width)
    {
        List<(double, double)> line = [(0, Height)];
        for (var x = 0.0; x <= width + 4; x += 4) line.Add((x, wave.At(x, Phase, Swell)));
        line.Add((width + 4, Height));
        return [.. line];
    }

    private double Altitude(double phase) => 12 + Awake * (24 + 14 * Swell + 4 * Math.Sin(phase * 1.9));

    private (double X, double Level, double Slope) Below(double width)
    {
        double x = width * Place, before = Wave.Near.At(x - 26, Phase, Swell), after = Wave.Near.At(x + 26, Phase, Swell);
        return (x, (before + after) / 2, Math.Atan2(after - before, 52) * 0.6);
    }

    public ((double X, double Y)[] Arrow, (double X, double Y)[] Reflection) Arrow(double width)
    {
        var (x, level, slope) = Below(width);
        var flying = level - Altitude(Phase);
        return (Motion.ArrowAt(x + 26, flying, Size, Size, slope + Turn), Motion.ArrowAt(x + 26, level + 6 + 0.08 * (level - flying), Size, -0.5, Turn - slope));
    }

    public (double X, double Y, double Strength, double Weight)[] Trail(double width)
    {
        var (x, level, _) = Below(width);
        return [.. Enumerable.Range(0, 19).Select(at =>
        {
            var share = at / 18.0;
            return (x - 12 - 7.5 * at, level - Altitude(Phase - 0.09 * at) + 5 + 3 * share, 0.62 * Awake * Math.Pow(1 - share, 1.4), 5.5 * (1 - share) + 0.6);
        })];
    }
}
