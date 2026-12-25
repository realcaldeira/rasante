using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Rasante.Core;

namespace Rasante.App;

/// <summary>
/// Pinta por cima da tela o que as regras de Board mandam. Cada desenho tem a janela dele, do tamanho dele, e não uma do tamanho da
/// tela: uma transparente tão grande deixaria o computador lento, e assim acompanhar a página é só mudar a janela de lugar, sem
/// pintar de novo. O mouse passa por todas, menos pelo botão "Limpar".
/// </summary>
internal sealed class BoardWindows : ICanvas
{
    /// <summary>Pedir menos que o passo do relógio do Windows, de 15 ms, dá um passo; pedir 16 daria dois.</summary>
    private static readonly TimeSpan Calm = TimeSpan.FromMilliseconds(50), Quick = TimeSpan.FromMilliseconds(8);
    private const double ButtonHeight = 32;

    private readonly Board board;
    private readonly Dictionary<BoardItem, (Overlay Window, ItemView View)> shown = [];
    /// <summary>Uma janela fechada não abre de novo, e criar uma demora: as que saem esperam o próximo desenho.</summary>
    private readonly Stack<(Overlay Window, ItemView View)> spare = [];
    private readonly TextButton button;
    private readonly Overlay buttonWindow;
    private IReadOnlyList<ScreenInfo> screens = Native.Screens;
    private bool isFollowing;

    public BoardWindows()
    {
        ButtonLook look = Ink.IsHighContrast ? new(SystemColors.ControlBrush, SystemColors.ControlTextBrush, SystemColors.WindowTextBrush, SystemColors.WindowTextBrush)
            : new(Ink.Solid(9, 41, 51), Brushes.White, Ink.Solid(255, 255, 255, 0.35), Brushes.White);
        button = new("", look with { Height = ButtonHeight, Radius = ButtonHeight / 2, FontSize = 14, Side = 15 }, () => board!.Clear()) { Focusable = false };
        Name();
        buttonWindow = new(() => Tr("Limpar os desenhos do Rasante", "Clear Rasante's drawings"), button) { TakesClicks = true };
        var start = Stopwatch.GetTimestamp();
        board = new(() => screens, NoteLook.Measure, () => Stopwatch.GetElapsedTime(start), (button.DesiredSize.Width, ButtonHeight));
        board.Changed += Paint;
        Surroundings.Changed += () =>
        {
            screens = Native.Screens;
            Name();
            board.Button = (button.DesiredSize.Width, ButtonHeight);
        };
    }

    private void Name()
    {
        button.Title = Tr("×  Limpar", "×  Clear");
        System.Windows.Automation.AutomationProperties.SetName(button, Tr("Limpar os desenhos da tela", "Clear the drawings on the screen"));
        button.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
    }

    /// <summary>Onde há texto na tela, para a nota não ficar em cima.</summary>
    public Func<Task<IReadOnlyList<TextLayer>>> ReadTexts { set => board.ReadTexts = () => Task.Run(value); }
    /// <summary>Uma marca nova apareceu aqui.</summary>
    public Func<Area, Task> WillMark { get; set; } = _ => Task.CompletedTask;
    /// <summary>O cursor pousa no começo do traço e depois o acompanha, como uma caneta.</summary>
    public Func<Place, Task> WillDraw { get; set; } = _ => Task.CompletedTask;
    public Action<Place[], TimeSpan> OnDraw { get; set; } = (_, _) => { };
    /// <summary>O que está desenhado mudou de lugar ou de tamanho.</summary>
    public event Action? Changed;

    public IReadOnlyList<Area> Occupied => board.Occupied;
    public void TurnPage() => board.TurnPage();
    public void ClearMarks() => board.ClearMarks();
    public void Clicked(double x, double y) => board.Clicked(new(x, y));

    // Quem pede são as mãos, fora da thread da interface.

    public Task Mark(Area area, Core.Mark mark, Anchor? anchor) => OnInterface(async () =>
    {
        await board.Mark(area, mark, anchor);
        await WillMark(area);
        return true;
    });

    public Task Draw(Sketch sketch, Anchor? anchor) => OnInterface(async () =>
    {
        var line = Figures.Route(sketch);
        if (line.Length > 0) await WillDraw(line[0]);
        await board.Draw(sketch, anchor);
        if (line.Length > 0) OnDraw(line, TimeSpan.FromSeconds(ItemView.TraceTime));
        return true;
    });

    public Task<bool> Clear() => OnInterface(() => Task.FromResult(board.Clear()));

    public Task Unmark() => OnInterface(() =>
    {
        board.ClearMarks();
        return Task.FromResult(true);
    });

    public Task<IReadOnlyList<Sketch>> Drawings() => OnInterface(() => Task.FromResult(board.Drawings));

    private Task<T> OnInterface<T>(Func<Task<T>> work) => buttonWindow.Dispatcher.InvokeAsync(work).Task.Unwrap();

    private void Paint()
    {
        foreach (var gone in shown.Keys.Except(board.Items).ToArray())
        {
            shown.Remove(gone, out var old);
            // Já saiu das regras. Aqui, o traço ainda se apaga pelo caminho.
            if (old.Window.IsVisible && Animate.IsOn) new Later().Start(old.View.Leave(), () => Retire(old)); else Retire(old);
        }
        foreach (var item in board.Items.ToArray())
        {
            if (!shown.TryGetValue(item, out var own)) shown[item] = own = spare.TryPop(out var ready) ? ready : Create();
            if (item.IsHidden)
            {
                own.Window.Hide();
                continue;
            }
            // Só depois de o traço ou a nota ter onde aparecer.
            if (item.Outline is null && item.Note is null) continue;
            var place = own.View.Show(item);
            if (own.Window.IsVisible) own.Window.MoveTo(place); else own.Window.ShowAt(place);
        }
        if (board.ClearButton is { } spot) buttonWindow.ShowAt(Rounded(spot)); else buttonWindow.Hide();
        Changed?.Invoke();
        Follow();
    }

    private void Retire((Overlay Window, ItemView View) old)
    {
        old.Window.Hide();
        old.View.Forget();
        spare.Push(old);
    }

    private static (Overlay, ItemView) Create()
    {
        ItemView view = new();
        return (new(() => Tr("Desenho do Rasante", "Rasante drawing"), view) { Painted = view.Painted }, view);
    }

    private static PixelRect Rounded(Area area)
    {
        int left = (int)Math.Floor(area.X), top = (int)Math.Floor(area.Y);
        return new(left, top, (int)Math.Ceiling(area.MaxX) - left, (int)Math.Ceiling(area.MaxY) - top);
    }

    private async void Follow()
    {
        if (isFollowing || board.Items.Count == 0) return;
        isFollowing = true;
        try
        {
            while (await board.Step(Mouse) is { } hasMoved) await Task.Delay(hasMoved ? Quick : Calm);
        }
        finally { isFollowing = false; }
        // Algo pode ter chegado enquanto a última volta terminava.
        Follow();
    }

    private static Place Mouse => Native.Mouse is var (x, y) ? new(x, y) : default;

    /// <summary>As medidas e as letras de uma nota, sem o zoom.</summary>
    private static class NoteLook
    {
        public const double Widest = 280, SideSpace = 11, TopSpace = 7, Corner = 9, Edge = 1.5;

        public static FormattedText Words(string text, Brush brush, double pixelsPerDip) =>
            new(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Ink.Text, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 15, brush, pixelsPerDip)
            {
                MaxTextWidth = Widest,
            };

        public static (double Width, double Height) Measure(string text, double scale)
        {
            var words = Words(text, Brushes.Black, scale);
            // Um ponto de folga: uma palavra que cabe justa não pode passar para a outra linha na hora de pintar.
            return ((Math.Ceiling(words.WidthIncludingTrailingWhitespace) + 2 * SideSpace + 1) * scale, (Math.Ceiling(words.Height) + 2 * TopSpace) * scale);
        }
    }

    /// <summary>Um desenho e a nota dele.</summary>
    private sealed class ItemView : LiveDrawing
    {
        public const double TraceTime = 0.45;
        private const double PopTime = 0.3, LeaveTime = 0.22, Breath = 1.5, Space = 13;
        /// <summary>Numa janela maior que isto, em pontos quadrados, repintar o brilho a cada quadro pesaria.</summary>
        private const double MostShining = 400_000;

        /// <summary>O que está pintado, contado do canto da janela. Se é o mesmo, basta mudar a janela de lugar.</summary>
        private readonly record struct Picture(Core.Ink Ink, string Text, double Scale, double Width, double Height, Area? Outline, Area? Note);

        private BoardItem? item;
        private Picture picture;
        private PixelRect place;
        private long shownAt, writtenAt;
        private long? leftAt;
        private TimeSpan written;

        private static double Share(long since, double time) => Animate.IsOn ? Math.Clamp(Stopwatch.GetElapsedTime(since).TotalSeconds / time, 0, 1) : 1;
        /// <summary>Passa um pouco da conta e assenta.</summary>
        private static double Settled(double share) => 1 + 2.7 * Math.Pow(share - 1, 3) + 1.7 * Math.Pow(share - 1, 2);

        /// <summary>Quanto tempo o traço brilha na própria cor, para o olho achar: uma marca mais, um desenho menos.</summary>
        private double ShineTime => item is null || place.Width * (double)place.Height > MostShining * item.Scale * item.Scale ? 0 : Breath * (item.Mark is null ? 2 : 4);

        /// <summary>De 0 a 1, algumas vezes, e depois fica quieto.</summary>
        private double Shine => Animate.IsOn && Stopwatch.GetElapsedTime(shownAt).TotalSeconds is var time && time < ShineTime ? Math.Pow(Math.Sin(Math.PI * time / Breath), 2) : 0;

        protected override bool Moves => item is not null
            && (leftAt is not null || Share(shownAt, TraceTime) < 1 || Share(writtenAt, PopTime) < 1 || Share(shownAt, Math.Max(ShineTime, 0.01)) < 1);

        public void Forget() => (item, picture, leftAt) = (null, default, null);

        /// <summary>Começa a se apagar. Devolve quanto isso demora.</summary>
        public TimeSpan Leave()
        {
            leftAt = Stopwatch.GetTimestamp();
            Recheck();
            return TimeSpan.FromSeconds(LeaveTime);
        }

        /// <summary>Onde a janela tem de ficar.</summary>
        public PixelRect Show(BoardItem next)
        {
            if (item != next) shownAt = Stopwatch.GetTimestamp();
            if (item != next || written != next.WrittenAt) (written, writtenAt) = (next.WrittenAt, Stopwatch.GetTimestamp());
            item = next;
            // Espaço para a sombra e o brilho em volta.
            place = Rounded(next.Frame.Inset(-Space * next.Scale));
            Area? Here(Area? area) => area is { } there ? there with { X = there.X - place.X, Y = there.Y - place.Y } : null;
            Picture now = new(next.Ink, next.Text, next.Scale, place.Width, place.Height, Here(next.Outline), Here(next.Note));
            if (now != picture)
            {
                picture = now;
                InvalidateVisual();
            }
            Recheck();
            return place;
        }

        /// <summary>Só o traço e a nota: o que está no meio de um círculo é a tela da pessoa.</summary>
        public IEnumerable<PixelRect> Painted(PixelRect window)
        {
            if (item is null) return [];
            var pieces = Figures.Pieces(item.Lines, (Figures.Stroke / 2 + Space) * item.Scale, 32 * item.Scale);
            return (item.Note is { } note ? pieces.Append(note.Inset(-Space * item.Scale)) : pieces).Select(Rounded);
        }

        protected override void OnDpiChanged(DpiScale before, DpiScale after)
        {
            base.OnDpiChanged(before, after);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            if (item is null) return;
            // As medidas são pixels da tela, e o WPF pinta nas unidades dele.
            var unit = VisualTreeHelper.GetDpi(this).DpiScaleX;
            context.PushTransform(new MatrixTransform(1 / unit, 0, 0, 1 / unit, -place.X / unit, -place.Y / unit));
            Brush color = Solid(item.Ink.Color()), halo = Solid(item.Ink.Halo());
            var gone = leftAt is { } since ? Math.Pow(Share(since, LeaveTime), 2) : 0;
            context.PushOpacity(1 - gone);
            if (item.Lines.Count > 0)
            {
                // A mesma cadência do cursor que o acompanha.
                var path = Path(gone > 0 ? Figures.After(item.Lines, gone) : Figures.Upto(item.Lines, Glide.Pace(Share(shownAt, TraceTime))));
                if (Shine is > 0 and var shine)
                {
                    var light = item.Ink == Core.Ink.Black ? new(255, 255, 255) : item.Ink.Color();
                    foreach (var (weight, alpha) in new[] { (26.0, 0.1), (20, 0.14), (14, 0.2) }) context.DrawGeometry(null, Pen(Solid(light with { Alpha = alpha * shine }), weight), path);
                }
                foreach (var (weight, alpha) in new[] { (12.5, 0.07), (10, 0.1) }) context.DrawGeometry(null, Pen(Ink.Solid(0, 0, 0, alpha), weight), path);
                context.DrawGeometry(null, Pen(halo, Figures.Stroke + 3.5), path);
                context.DrawGeometry(null, Pen(color, Figures.Stroke), path);
            }
            if (item.Note is { } note)
            {
                var entered = Share(writtenAt, PopTime);
                var size = gone > 0 ? 1 - 0.15 * gone : 0.6 + 0.4 * Settled(entered);
                context.PushOpacity(Math.Min(1, 2 * entered));
                context.PushTransform(new ScaleTransform(size, size, note.X + note.Width / 2, note.Y + note.Height / 2));
                context.PushTransform(new MatrixTransform(item.Scale, 0, 0, item.Scale, note.X, note.Y));
                Rect card = new(0, 0, note.Width / item.Scale, note.Height / item.Scale);
                foreach (var (reach, alpha) in new[] { (3.0, 0.07), (1.5, 0.1) }) context.DrawRoundedRectangle(Ink.Solid(0, 0, 0, alpha), null, Rect.Inflate(card, reach, reach), NoteLook.Corner + reach, NoteLook.Corner + reach);
                var edge = Rect.Inflate(card, -NoteLook.Edge / 2, -NoteLook.Edge / 2);
                context.DrawRoundedRectangle(color, App.Draw.Line(halo, NoteLook.Edge), edge, NoteLook.Corner - NoteLook.Edge / 2, NoteLook.Corner - NoteLook.Edge / 2);
                context.DrawText(NoteLook.Words(item.Text, Solid(item.Ink.Text()), item.Scale), new(NoteLook.SideSpace, NoteLook.TopSpace));
                context.Pop();
                context.Pop();
                context.Pop();
            }
            context.Pop();
            context.Pop();
        }

        private Pen Pen(Brush brush, double weight) => App.Draw.Round(brush, weight * item!.Scale);
        private static Brush Solid(Tone tone) => Ink.Solid(tone.Red, tone.Green, tone.Blue, tone.Alpha);

        private static StreamGeometry Path(IReadOnlyList<Place[]> lines)
        {
            StreamGeometry shape = new();
            using (var pen = shape.Open())
                foreach (var line in lines)
                {
                    pen.BeginFigure(new(line[0].X, line[0].Y), isFilled: false, isClosed: false);
                    pen.PolyLineTo([.. line.Skip(1).Select(point => new Point(point.X, point.Y))], isStroked: true, isSmoothJoin: true);
                }
            shape.Freeze();
            return shape;
        }
    }
}
