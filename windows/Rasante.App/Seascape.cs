using System.Windows;
using System.Windows.Media;

namespace Rasante.App;

internal sealed class Seascape : LiveDrawing
{
    private static readonly double[] SkyStops = [0, 0.55, 1];
    private readonly Flight flight = new();
    private readonly VoiceLevel level;
    private readonly bool isDark;
    private bool isAwake;

    public Seascape(VoiceLevel level, bool isDark)
    {
        (this.level, this.isDark) = (level, isDark);
        ClipToBounds = true;
        Height = Flight.Height;
    }

    public bool IsAwake
    {
        get => isAwake;
        set
        {
            if (isAwake == value) return;
            isAwake = value;
            InvalidateVisual();
            Recheck();
        }
    }

    public void Arrive()
    {
        if (!isAwake || !Animate.IsOn) return;
        flight.Sink();
        Recheck();
    }

    public void Follow(double? x) => flight.Pointer = x is { } place && ActualWidth > 0 ? place / ActualWidth : null;

    protected override bool Moves => Animate.IsOn && (isAwake || !flight.IsSettled(false));

    public static Brush TextOver(bool isDark) => Ink.IsHighContrast ? SystemColors.WindowTextBrush : isDark ? Brushes.White : Ink.Solid(8, 43, 54);

    protected override void OnRender(DrawingContext context)
    {
        flight.Step(Time, isAwake, isAwake ? level.Current : 0, isInstant: !Animate.IsOn);
        double width = ActualWidth, awake = flight.Awake;
        Rect all = new(0, 0, width, ActualHeight);
        if (Ink.IsHighContrast)
        {
            context.DrawRectangle(SystemColors.WindowBrush, null, all);
            context.DrawGeometry(SystemColors.HighlightBrush, null, Draw.Polygon(flight.Water(Wave.Near, width)));
            var plain = Draw.Polygon(flight.Arrow(width).Arrow);
            context.DrawGeometry(null, PlainOutline, plain);
            context.DrawGeometry(SystemColors.HighlightBrush, null, plain);
            return;
        }

        Color Shade(uint asleep, uint up) => Sea.Mix(Sea.Of(asleep), Sea.Of(up), awake);
        Color[] sky = isDark
            ? [Shade(0x0D141A, 0x051729), Shade(0x141F26, 0x143D54), Shade(0x212E36, 0xB86642)]
            : [Shade(0xC2CFD6, 0x8FCFE0), Shade(0xD9E0E3, 0xD4EDEB), Shade(0xE6EBEB, 0xFFD9A3)];
        LinearGradientBrush air = new([.. sky.Zip(SkyStops, (color, stop) => new GradientStop(color, stop))], new(0, 0), new Point(0, Flight.Waterline)) { MappingMode = BrushMappingMode.Absolute };
        context.DrawRectangle(air, null, all);

        var (x, y) = flight.Sun(width);
        double radius = 31 + 4 * flight.Swell, halo = 130 + 70 * flight.Swell;
        var glow = (isDark ? 0.5 : 0.62) * awake;
        context.DrawEllipse(new RadialGradientBrush([.. Enumerable.Range(0, 7).Select(at => new GradientStop(Sea.Faded(Sea.SunColor, glow * Math.Pow(1 - at / 6.0, 1.7)), at / 6.0))]), null, new(x, y), halo, halo);
        context.DrawEllipse(SunFace, null, new(x, y), radius, radius);

        uint shallow = isDark ? 0x1C4F61u : 0x66ADBAu, deeper = isDark ? 0x0F3D4Du : 0x247D91u;
        context.DrawGeometry(Flat(Sea.Mix(Sea.Mix(Sea.Of(shallow), Colors.Gray, 0.35), Sea.Of(shallow), awake)), null, Draw.Polygon(flight.Water(Wave.Far, width)));
        context.DrawGeometry(Flat(Sea.Mix(Sea.Mix(Sea.Of(deeper), Colors.Gray, 0.25), Sea.Of(deeper), awake)), null, Draw.Polygon(flight.Water(Wave.Middle, width)));
        for (var at = 0; at < 4; at++)
        {
            double length = (44 - 8 * at) * (1 + 0.25 * Math.Sin(flight.Phase * 2.6 + at * 1.9)), top = Wave.Far.At(x, flight.Phase, flight.Swell) + 5 + 5.5 * at;
            context.DrawRoundedRectangle(Flat(Sea.Faded(Color.FromRgb(0xFF, 0xDB, 0x99), (0.75 - 0.13 * at) * awake)), null, new(x - length / 2 + 3 * Math.Sin(flight.Phase * 1.7 + at), top, length, 2.4), 1.2, 1.2);
        }
        var sea = Draw.Polygon(flight.Water(Wave.Near, width));
        context.DrawGeometry(Flat(Sea.Surface(isDark)), null, sea);

        var (arrow, reflection) = flight.Arrow(width);
        context.PushClip(sea);
        context.DrawGeometry(Flat(Sea.Faded(Colors.White, 0.2 - 0.08 * awake)), null, Draw.Polygon(reflection));
        context.Pop();
        var trail = flight.Trail(width);
        for (var at = 1; at < trail.Length; at++)
        {
            var (from, to) = (trail[at - 1], trail[at]);
            if (to.Strength > 0.005) context.DrawLine(new(Flat(Sea.Faded(Sea.EmberColor, to.Strength)), to.Weight), new(from.X, from.Y), new(to.X, to.Y));
        }
        var body = Draw.Polygon(arrow);
        context.DrawGeometry(null, Outline, body);
        context.DrawGeometry(new LinearGradientBrush(Sea.Mix(Colors.Gray, Sea.SunColor, awake), Sea.Mix(Colors.Gray, Sea.EmberColor, awake), 90), null, body);
    }

    private static SolidColorBrush Flat(Color color) => Ink.Solid(color);

    private static readonly Pen Outline = Draw.Round(Brushes.White, 5);
    private static Pen PlainOutline => Draw.Round(SystemColors.WindowTextBrush, 5);
    private static readonly Brush SunFace = Sea.Down(Color.FromRgb(0xFF, 0xD4, 0x73), Sea.EmberColor);
}
