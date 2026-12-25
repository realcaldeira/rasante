using System.Windows;
using System.Windows.Media;

namespace Rasante.App;

/// <summary>Um voo rasante: a água sobe e desce com a sua voz, e a seta que clica na tela voa rente a ela. Parada, o app não está ouvindo.</summary>
internal sealed class Horizon : LiveDrawing
{
    private const double FadeTime = 0.35;

    private readonly VoiceLevel level;
    private readonly bool isDark;
    private bool isHearing;
    /// <summary>0 é cinza e parado, 1 é colorido.</summary>
    private double share;

    public Horizon(VoiceLevel level, bool isDark)
    {
        (this.level, this.isDark) = (level, isDark);
        ClipToBounds = true;
    }

    public bool IsHearing
    {
        get => isHearing;
        set
        {
            isHearing = value;
            if (!Animate.IsOn || !IsVisible) share = value ? 1 : 0;
            InvalidateVisual();
            Recheck();
        }
    }

    protected override bool Moves => isHearing || share > 0;

    /// <summary>A cor do que é escrito por cima.</summary>
    public static Brush TextOver(bool isDark) => Ink.IsHighContrast ? SystemColors.WindowTextBrush : isDark ? Brushes.White : Ink.Solid(8, 43, 54);

    protected override void OnRender(DrawingContext context)
    {
        share = Math.Clamp(share + (isHearing ? Step : -Step) / FadeTime, 0, 1);
        double width = ActualWidth, height = ActualHeight, time = Animate.IsOn ? Time : 0;
        Rect all = new(0, 0, width, height);
        var isPlain = Ink.IsHighContrast;
        Brush sky = isPlain ? SystemColors.WindowBrush : isDark ? Between(0x2B2B2B, 0x0D2933) : Between(0xE4E4E4, 0xCCE8ED);
        Brush water = isPlain ? SystemColors.HighlightBrush : isDark ? Between(0x454545, 0x1A6B80) : Between(0xC2C2C2, 0x0D5C70);
        context.DrawRectangle(sky, null, all);
        var swell = Motion.Swell(isHearing, level.Current) * share;
        List<(double, double)> line = [(0, height)];
        for (var x = 0.0; x < width; x += 3) line.Add((x, Motion.Water(x, time, swell, height)));
        line.Add((width, Motion.Water(width, time, swell, height)));
        line.Add((width, height));
        var sea = Draw.Polygon(line);
        context.DrawGeometry(water, null, sea);

        var (arrow, reflection) = Motion.LowFlight(width, height, time, swell, 17 + 9 * share);
        context.PushClip(sea);
        context.DrawGeometry(Mirror, null, Draw.Polygon(reflection));
        context.Pop();
        var body = Draw.Polygon(arrow);
        context.DrawGeometry(null, Outline, body);
        context.DrawGeometry(isPlain ? SystemColors.HighlightBrush : Between(0x8C8C8C, 0xFF8D28), null, body);
    }

    private static readonly Brush Mirror = Ink.Solid(255, 255, 255, 0.14);
    private static readonly Pen Outline = Draw.Round(Brushes.White, 5);

    private SolidColorBrush Between(uint still, uint alive)
    {
        byte Mix(int shift) => (byte)Math.Round((still >> shift & 0xFF) * (1 - share) + (alive >> shift & 0xFF) * share);
        return Ink.Solid(Mix(16), Mix(8), Mix(0));
    }
}
