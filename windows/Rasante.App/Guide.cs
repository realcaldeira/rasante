using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Rasante.Core;

namespace Rasante.App;

/// <summary>
/// O cursor do Rasante: vai até o ponto antes de cada clique, para dar para ver onde ele vai mexer. É só desenho, não recebe
/// cliques. As posições são em pixels físicos do desktop virtual, com o Y para baixo.
/// </summary>
public sealed class Guide
{
    private const double Side = 96, FlashWidth = 5;
    private static readonly TimeSpan ClickTime = TimeSpan.FromSeconds(1.5), BriefTime = TimeSpan.FromSeconds(0.2);
    private static readonly TimeSpan Fading = TimeSpan.FromMilliseconds(300), FlashTime = TimeSpan.FromSeconds(0.9), TrailTime = TimeSpan.FromSeconds(0.5);

    private readonly ScaleTransform press = new();
    private readonly (Ellipse Shape, ScaleTransform Spread)[] rings = [Ring(0.25), Ring(0)];
    private readonly Ellipse glow = new() { Width = Side, Height = Side, Fill = Shine() };
    private readonly Splash splash = new();
    private readonly Canvas arrowView = new();
    private readonly Overlay arrow;
    private readonly List<(Overlay Window, Edge Paint)> edges = [];
    /// <summary>O rastro de luz do último voo, em pedaços: uma janela transparente do tamanho do voo deixaria o computador lento.</summary>
    private readonly List<(Overlay Window, TrailPiece Paint)> trail = [];
    private readonly Later pulsing = new(), hiding = new(), leaving = new(), flashing = new(), clearing = new();
    private Place at;
    private Place[] path = [];
    private long startedAt;
    private TimeSpan glide;
    private bool isGliding;

    public Guide()
    {
        arrowView.Children.Add(glow);
        foreach (var (ring, _) in rings)
        {
            Canvas.SetLeft(ring, Side / 2 - 26);
            Canvas.SetTop(ring, Side / 2 - 26);
            arrowView.Children.Add(ring);
        }
        arrowView.Children.Add(splash);
        System.Windows.Shapes.Path paint = new() { Data = Draw.Polygon(Motion.Arrow), Fill = Sea.Warmth, RenderTransform = press };
        System.Windows.Shapes.Path body = new()
        {
            Data = paint.Data, Fill = Brushes.White, Stroke = Brushes.White, StrokeThickness = 4.5, StrokeLineJoin = PenLineJoin.Round, RenderTransform = press,
            Effect = new DropShadowEffect { BlurRadius = 8, ShadowDepth = 2, Direction = 270, Opacity = 0.45, Color = Colors.Black },
        };
        // A ponta da seta, que é a origem dela, fica no meio da janela.
        foreach (var part in new[] { body, paint })
        {
            Canvas.SetLeft(part, Side / 2);
            Canvas.SetTop(part, Side / 2);
            arrowView.Children.Add(part);
        }
        arrowView.Opacity = 0;
        arrow = new(() => Tr("Cursor do Rasante", "Rasante cursor"), arrowView);
    }

    /// <summary>
    /// Leva o cursor até o ponto e marca o clique. Na primeira vez, ele sai de onde está o mouse. A espera termina pelo tempo
    /// combinado, de 0,1 a 0,2 s, e não pelo desenho: com o computador ocupado, o clique não pode ficar preso na animação.
    /// </summary>
    /// <param name="isBrief">Some logo depois do clique, e não deixa rastro: a foto que confere se ele deu certo precisa mostrar o que estava embaixo.</param>
    public Task Point(double x, double y, bool isBrief = false) => OnInterface(() => FlyTo(new(x, y), isBrief ? BriefTime : ClickTime, hasTrail: !isBrief, Pulse));

    /// <summary>Vai até o começo do traço, como quem pousa a caneta.</summary>
    public Task Reach(Place start) => OnInterface(() => FlyTo(start, ClickTime, hasTrail: true, () => { }));

    /// <summary>Acompanha o traço enquanto ele aparece. Ninguém espera por isto.</summary>
    public void Trace(Place[] line, TimeSpan time)
    {
        Fly(Animate.IsOn ? line : [line[^1]], time, () => { });
        LeaveAfter(time + TimeSpan.FromSeconds(0.8));
    }

    /// <summary>Para embaixo do item, sem cobrir o que está escrito nele.</summary>
    public Task Show(Area area)
    {
        var scale = Native.ScreenAt(area.X + area.Width / 2, area.Y + area.Height / 2).Scale;
        return Point(Math.Max(area.X + area.Width / 2, area.MaxX - 24 * scale), area.MaxY + 8 * scale);
    }

    /// <summary>
    /// Um fio laranja na borda de todas as telas, com uma luz que corre por ele: o sinal de que a IA recebeu uma foto delas. Com várias
    /// fotos seguidas, a mesma luz continua. São tiras finas, e não uma janela por tela, porque uma transparente desse tamanho
    /// deixaria o computador lento.
    /// </summary>
    public void Flash()
    {
        var places = Native.Screens.SelectMany(screen => screen.Bounds.Edges(screen.Pixels(FlashWidth)).Select(edge => (Edge: edge, Screen: screen.Bounds))).ToList();
        while (edges.Count < places.Count)
        {
            Edge paint = new();
            edges.Add((new(() => Tr("Borda do Rasante", "Rasante border"), paint), paint));
        }
        foreach (var ((window, paint), (place, screen)) in edges.Zip(places))
        {
            window.ShowAt(place);
            if (!flashing.IsPending) paint.Run(isWide: place.Width > place.Height, isBack: place.Width > place.Height ? place.Y > screen.Y : place.X == screen.X);
            paint.Fade(FlashTime);
        }
        flashing.Start(FlashTime, () => edges.ForEach(edge =>
        {
            edge.Window.Hide();
            edge.Paint.Stop();
        }));
    }

    private Task OnInterface(Func<Task> work) => arrow.Dispatcher.CheckAccess() ? work() : arrow.Dispatcher.InvokeAsync(work).Task.Unwrap();

    private Task FlyTo(Place end, TimeSpan staying, bool hasTrail, Action onArrival)
    {
        if (!arrow.IsVisible) Put(new(Native.Mouse.X, Native.Mouse.Y));
        var scale = Native.ScreenAt(end.X, end.Y).Scale;
        var time = Motion.Glide(double.Hypot(end.X - at.X, end.Y - at.Y) / scale);
        var curve = Core.Glide.Curve(at, end, scale: scale);
        Fly(time == TimeSpan.Zero || !Animate.IsOn ? [end] : curve, time, onArrival);
        if (hasTrail && time > TimeSpan.Zero && Animate.IsOn) LeaveTrail(curve, time, scale); else ClearTrail();
        LeaveAfter(time + staying);
        return Task.Delay(time);
    }

    private void Fly(Place[] way, TimeSpan time, Action onArrival)
    {
        hiding.Cancel();
        leaving.Cancel();
        Animate.To(arrowView, UIElement.OpacityProperty, 1, 100);
        if (Animate.IsOn && !glow.HasAnimatedProperties)
            glow.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.55, 1, TimeSpan.FromSeconds(0.7)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        (path, glide, startedAt) = (way, time, Stopwatch.GetTimestamp());
        if (way.Length < 2) Put(way[^1]); else StartGliding();
        pulsing.Start(time, () =>
        {
            StopGliding();
            Put(way[^1]);
            onArrival();
        });
    }

    private void LeaveAfter(TimeSpan time) => hiding.Start(time, () =>
    {
        Animate.To(arrowView, UIElement.OpacityProperty, 0, Fading.TotalMilliseconds);
        leaving.Start(Fading, () =>
        {
            arrow.Hide();
            glow.BeginAnimation(UIElement.OpacityProperty, null);
        });
    });

    /// <summary>O voo dura poucos quadros. É o rastro, que se apaga da cauda para a ponta depois da chegada, que deixa ver o caminho.</summary>
    private void LeaveTrail(Place[] curve, TimeSpan time, double scale)
    {
        ClearTrail();
        const int each = 2;
        var count = (curve.Length - 1) / each;
        while (trail.Count < count)
        {
            TrailPiece paint = new();
            trail.Add((new(() => Tr("Rastro do Rasante", "Rasante trail"), paint), paint));
        }
        for (var index = 0; index < count; index++)
        {
            var (window, paint) = trail[index];
            var share = (index + 1.0) / count;
            // O cursor passa aqui quando Glide.Pace chega nesta parte do caminho. Um quadro a mais, para a luz não sair na frente.
            var start = time * (1 - Math.Cbrt(1 - share)) + TimeSpan.FromMilliseconds(16);
            window.ShowAt(paint.Shine(curve[(index * each)..((index + 1) * each + 1)], share, scale, start, TrailTime * (0.55 + 0.45 * share)));
        }
        clearing.Start(time + TrailTime + TimeSpan.FromMilliseconds(50), ClearTrail);
    }

    private void ClearTrail()
    {
        clearing.Cancel();
        foreach (var (window, _) in trail) window.Hide();
    }

    private void Put(Place place)
    {
        at = place;
        arrow.ShowAt(Native.ScreenAt(place.X, place.Y).Around(place.X, place.Y, Side));
    }

    private void StartGliding()
    {
        if (!isGliding) CompositionTarget.Rendering += Step;
        isGliding = true;
    }

    private void StopGliding()
    {
        if (isGliding) CompositionTarget.Rendering -= Step;
        isGliding = false;
    }

    private void Step(object? sender, EventArgs e) => Put(Core.Glide.Along(path, Core.Glide.Pace(Stopwatch.GetElapsedTime(startedAt) / glide)));

    /// <summary>A seta afunda e volta, como um clique, e dois anéis se abrem em volta, um atrás do outro.</summary>
    private void Pulse()
    {
        if (!Animate.IsOn) return;
        DoubleAnimationUsingKeyFrames sink = new() { Duration = TimeSpan.FromSeconds(0.32), FillBehavior = FillBehavior.Stop };
        foreach (var (value, share) in new[] { (1, 0), (0.78, 0.3), (1.06, 0.7), (1.0, 1.0) }) sink.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromPercent(share)));
        press.BeginAnimation(ScaleTransform.ScaleXProperty, sink);
        press.BeginAnimation(ScaleTransform.ScaleYProperty, sink);
        splash.Burst();
        for (var index = 0; index < rings.Length; index++)
        {
            var (ring, spread) = rings[index];
            var delay = TimeSpan.FromSeconds(0.1 * index);
            DoubleAnimation Open(double start, double end) =>
                new(start, end, TimeSpan.FromSeconds(0.55)) { BeginTime = delay, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop };
            // O de fora não passa da janela.
            spread.BeginAnimation(ScaleTransform.ScaleXProperty, Open(0.3, 1 + 0.5 * index));
            spread.BeginAnimation(ScaleTransform.ScaleYProperty, Open(0.3, 1 + 0.5 * index));
            ring.BeginAnimation(UIElement.OpacityProperty, Open(1 - 0.4 * index, 0));
        }
    }

    private sealed class Splash : FrameworkElement
    {
        private static readonly DependencyProperty ShareProperty = DependencyProperty.Register("Share", typeof(double), typeof(Splash), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public Splash() => Width = Height = Side;

        public void Burst() => BeginAnimation(ShareProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.42)) { FillBehavior = FillBehavior.Stop });

        protected override void OnRender(DrawingContext context)
        {
            var share = (double)GetValue(ShareProperty);
            if (share >= 1) return;
            var (from, to, strength) = Motion.Splash(share);
            if (to - from < 0.1) return;
            var pen = Draw.Round(Ink.Solid(Sea.Faded(Sea.EmberColor, strength)), 3);
            for (var ray = 0; ray < Motion.SplashRays; ray++)
            {
                var (sin, cos) = Math.SinCos(2 * Math.PI * ray / Motion.SplashRays);
                context.DrawLine(pen, new(Side / 2 + from * sin, Side / 2 - from * cos), new(Side / 2 + to * sin, Side / 2 - to * cos));
            }
        }
    }

    private static (Ellipse, ScaleTransform) Ring(double fill)
    {
        ScaleTransform spread = new(0.3, 0.3);
        return (new() { Width = 52, Height = 52, Fill = Ink.Solid(0xFF, 0x8D, 0x28, fill), Stroke = Ink.Orange, StrokeThickness = 3, Opacity = 0, RenderTransform = spread, RenderTransformOrigin = new(0.5, 0.5) }, spread);
    }

    private static RadialGradientBrush Shine()
    {
        static Color Orange(byte alpha) => Color.FromArgb(alpha, 0xFF, 0x8D, 0x28);
        RadialGradientBrush brush = new([new(Orange(153), 0), new(Orange(56), 0.5), new(Orange(0), 1)]);
        brush.Freeze();
        return brush;
    }

    /// <summary>Uma tira da borda. A luz corre por ela, e as quatro juntas dão a volta na tela.</summary>
    private sealed class Edge : Border
    {
        private readonly TranslateTransform light = new();

        public void Run(bool isWide, bool isBack)
        {
            var orange = ((SolidColorBrush)Ink.Orange).Color;
            var axis = isWide ? TranslateTransform.XProperty : TranslateTransform.YProperty;
            Stop();
            Background = new LinearGradientBrush([new(orange, 0.25), new(Color.FromRgb(255, 242, 204), 0.5), new(orange, 0.75)], new(0, 0), isWide ? new(1, 0) : new(0, 1)) { RelativeTransform = light };
            if (!Animate.IsOn) Background = Ink.Orange;
            else light.BeginAnimation(axis, new DoubleAnimation(isBack ? 1 : -1, isBack ? -1 : 1, TimeSpan.FromSeconds(0.8)) { RepeatBehavior = RepeatBehavior.Forever });
        }

        public void Fade(TimeSpan time)
        {
            DoubleAnimationUsingKeyFrames fade = new() { Duration = time };
            foreach (var (value, share) in new[] { (1, 0), (1, 0.45), (0, 1.0) }) fade.KeyFrames.Add(new LinearDoubleKeyFrame(value, KeyTime.FromPercent(share)));
            BeginAnimation(OpacityProperty, Animate.IsOn ? fade : null);
        }

        public void Stop()
        {
            light.BeginAnimation(TranslateTransform.XProperty, null);
            light.BeginAnimation(TranslateTransform.YProperty, null);
        }
    }

    /// <summary>Um pedaço do rastro: mais grosso e mais claro perto da ponta.</summary>
    private sealed class TrailPiece : FrameworkElement
    {
        private const double Reach = 14;
        private Place[] line = [];
        private PixelRect place;
        private double share, scale = 1;

        /// <summary>Marca a hora de acender e apagar. Devolve onde a janela tem de ficar.</summary>
        public PixelRect Shine(Place[] line, double share, double scale, TimeSpan start, TimeSpan time)
        {
            (this.line, this.share, this.scale) = (line, share, scale);
            int left = (int)Math.Floor(line.Min(point => point.X) - Reach * scale), top = (int)Math.Floor(line.Min(point => point.Y) - Reach * scale);
            int right = (int)Math.Ceiling(line.Max(point => point.X) + Reach * scale), bottom = (int)Math.Ceiling(line.Max(point => point.Y) + Reach * scale);
            place = new(left, top, right - left, bottom - top);
            InvalidateVisual();
            var most = 0.25 + 0.65 * share;
            DoubleAnimationUsingKeyFrames shine = new() { Duration = start + time };
            shine.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            shine.KeyFrames.Add(new DiscreteDoubleKeyFrame(most, KeyTime.FromTimeSpan(start)));
            shine.KeyFrames.Add(new LinearDoubleKeyFrame(most, KeyTime.FromTimeSpan(start + time * 0.25)));
            shine.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(start + time)));
            BeginAnimation(OpacityProperty, shine);
            return place;
        }

        protected override void OnDpiChanged(DpiScale before, DpiScale after)
        {
            base.OnDpiChanged(before, after);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            if (line.Length < 2) return;
            // As medidas são pixels da tela, e o WPF pinta nas unidades dele.
            var unit = VisualTreeHelper.GetDpi(this).DpiScaleX;
            context.PushTransform(new MatrixTransform(1 / unit, 0, 0, 1 / unit, -place.X / unit, -place.Y / unit));
            StreamGeometry shape = new();
            using (var pen = shape.Open())
            {
                pen.BeginFigure(new(line[0].X, line[0].Y), isFilled: false, isClosed: false);
                pen.PolyLineTo([.. line.Skip(1).Select(point => new Point(point.X, point.Y))], isStroked: true, isSmoothJoin: true);
            }
            shape.Freeze();
            var weight = 1.5 + 7.5 * share;
            var pale = (byte)(0x28 + (0xFF - 0x28) * 0.45 * share);
            // Pontas retas: redondas, se somariam nas emendas e deixariam pontinhos.
            foreach (var (extra, alpha) in new[] { (16.0, 0.08), (10, 0.12), (5, 0.2) }) context.DrawGeometry(null, Flat(Ink.Solid(0xFF, 0x8D, 0x28, alpha), weight + extra), shape);
            context.DrawGeometry(null, Flat(Ink.Solid(0xFF, (byte)(0x8D + (0xFF - 0x8D) * 0.45 * share), pale), weight), shape);
            context.Pop();
        }

        private Pen Flat(Brush brush, double weight)
        {
            Pen pen = new(brush, weight * scale) { LineJoin = PenLineJoin.Round };
            pen.Freeze();
            return pen;
        }
    }
}
