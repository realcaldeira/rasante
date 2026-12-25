using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Rasante.App;

internal static class Draw
{
    private static readonly Dictionary<string, Geometry> Shapes = [];

    /// <summary>O desenho pequeno dentro de um quadrado. back é a cor do que está atrás, para os riscos por cima.</summary>
    public static void Glyph(DrawingContext context, Glyph glyph, double x, double y, double side, Brush brush, Brush? back = null)
    {
        context.PushTransform(new MatrixTransform(side / 24, 0, 0, side / 24, x, y));
        if (glyph.Fill.Length > 0) context.DrawGeometry(brush, null, Shape(glyph.Fill));
        if (glyph.Line.Length > 0) context.DrawGeometry(null, Round(brush, glyph.Weight), Shape(glyph.Line));
        if (glyph.Cut.Length > 0) context.DrawGeometry(null, Round(back ?? Brushes.White, glyph.CutWeight), Shape(glyph.Cut));
        context.Pop();
    }

    private static Geometry Shape(string path)
    {
        if (Shapes.TryGetValue(path, out var known)) return known;
        var shape = Geometry.Parse(path);
        shape.Freeze();
        return Shapes[path] = shape;
    }

    public static Pen Round(Brush brush, double weight)
    {
        Pen pen = new(brush, weight) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    public static Pen Line(Brush brush, double weight)
    {
        Pen pen = new(brush, weight);
        pen.Freeze();
        return pen;
    }

    public static StreamGeometry Polygon(IReadOnlyList<(double X, double Y)> points)
    {
        StreamGeometry shape = new();
        using (var pen = shape.Open())
        {
            pen.BeginFigure(new(points[0].X, points[0].Y), isFilled: true, isClosed: true);
            for (var at = 1; at < points.Count; at++) pen.LineTo(new(points[at].X, points[at].Y), isStroked: true, isSmoothJoin: true);
        }
        shape.Freeze();
        return shape;
    }

    public static FormattedText Words(Visual on, string text, FontFamily font, double size, FontWeight weight, Brush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(font, FontStyles.Normal, weight, FontStretches.Normal), size, brush,
            VisualTreeHelper.GetDpi(on).PixelsPerDip);
}

/// <summary>Um desenho parado, num quadrado.</summary>
internal sealed class GlyphView : FrameworkElement
{
    private readonly Glyph glyph;
    private readonly Brush brush;
    private readonly Brush? back;

    public GlyphView(Glyph glyph, double side, Brush brush, Brush? back = null)
    {
        (this.glyph, this.brush, this.back) = (glyph, brush, back);
        Width = Height = side;
        VerticalAlignment = VerticalAlignment.Center;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext context) => Draw.Glyph(context, glyph, 0, 0, Width, brush, back);
}

/// <summary>Um desenho que se mexe. Só pede quadros enquanto está à vista e tem o que mexer: pedir sempre gastaria bateria à toa.</summary>
internal abstract class LiveDrawing : FrameworkElement
{
    private bool isTicking;
    private TimeSpan last;

    /// <summary>Em segundos.</summary>
    protected double Time { get; private set; }
    /// <summary>Desde o quadro anterior, em segundos.</summary>
    protected double Step { get; private set; }

    protected LiveDrawing()
    {
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => Recheck();
    }

    protected abstract bool Moves { get; }

    /// <summary>Para chamar quando Moves pode ter mudado.</summary>
    protected void Recheck()
    {
        var shouldTick = IsVisible && Moves;
        if (shouldTick == isTicking) return;
        isTicking = shouldTick;
        if (shouldTick) CompositionTarget.Rendering += Tick; else CompositionTarget.Rendering -= Tick;
    }

    private void Tick(object? sender, EventArgs frame)
    {
        // O WPF às vezes avisa duas vezes do mesmo quadro.
        var now = ((RenderingEventArgs)frame).RenderingTime;
        if (now == last) return;
        Step = Math.Clamp((now - last).TotalSeconds, 0, 0.1);
        last = now;
        Time = now.TotalSeconds;
        InvalidateVisual();
        Recheck();
    }
}
