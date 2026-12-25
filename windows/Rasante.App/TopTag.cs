using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using Rasante.Core;

namespace Rasante.App;

/// <summary>
/// A etiqueta pendurada no alto da tela, no lugar da barra de menus do Mac: "Ouvindo" com barrinhas que seguem a voz, o que falta
/// para ouvir, ou a legenda que não coube em lugar nenhum. O mouse passa por ela.
/// </summary>
public sealed class TopTag
{
    private const double StageWidth = 560, StageHeight = 30;

    private readonly VoiceLevel level;
    private readonly TagView view = new();
    private readonly Overlay window;
    private readonly DispatcherTimer watch = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
    private readonly Later hiding = new();
    private Message? message;
    private long since;
    private IReadOnlyList<Area> texts = [];
    private TagLook[] looks = [];
    private double? left;
    private double placedWidth;
    private ScreenInfo? screen;

    public TopTag(VoiceLevel level)
    {
        this.level = level;
        window = new(() => Tr("Estado do Rasante", "Rasante status"), view);
        watch.Tick += (_, _) => Follow();
        Surroundings.Changed += Refresh;
    }

    /// <summary>O ajuste. Desligado, só aparece a legenda que não coube na tela.</summary>
    public bool ShowsListening { get; set { field = value; Refresh(); } } = true;

    public ListeningState State { get; set { if (field == value) return; field = value; Refresh(); } }

    /// <summary>Se algo está sendo vigiado na tela: um olho aparece ao lado.</summary>
    public bool IsWatching { get; set { if (field == value) return; field = value; Refresh(); } }

    /// <summary>O que está desenhado por cima da tela, em pixels, para também não ficar em cima.</summary>
    public Func<IReadOnlyList<Area>> Drawn { get; set; } = () => [];

    /// <summary>A legenda sem espaço na tela, ou null. Para ligar no OnTag da legenda.</summary>
    public void Say(Message? next)
    {
        if (message == next) return;
        (message, since) = (next, Stopwatch.GetTimestamp());
        Refresh();
    }

    /// <summary>Onde há texto, em pixels do desktop virtual, para não ficar em cima. Para ligar no OnTexts da legenda.</summary>
    public void Avoid(IReadOnlyList<Area> found)
    {
        texts = found;
        if (window.IsVisible) Place();
    }

    private int Bars => State.IsHearing ? TagText.Bars(level.Current) : 0;

    /// <summary>O que mostrar, em partes que se revezam. Vazio para sumir.</summary>
    private TagLook[] Looks()
    {
        // Enquanto você fala a largura não muda, para a etiqueta não dançar a cada palavra.
        if (message is { Look: Look.Heard }) return [new(TagText.Ending(message.Line, TagText.HeardWidth, view.Measure), IsReady: true, TagText.HeardWidth, IsWatching)];
        if (message is not null) return [.. TagText.Parts(message.Line, TagText.PartWidth, view.Measure).Select(part => new TagLook(part, IsReady: true, IsWatching: IsWatching))];
        return ShowsListening && State.IsOn ? [new(State.Headline, State.IsHearing, IsWatching: IsWatching)] : [];
    }

    private TagLook Now => looks[TagText.PartAt(Stopwatch.GetElapsedTime(since), looks.Length)];

    private void Refresh()
    {
        looks = Looks();
        if (looks.Length == 0)
        {
            watch.Stop();
            Animate.To(view, UIElement.OpacityProperty, 0, 160);
            hiding.Start(TimeSpan.FromMilliseconds(200), window.Hide);
            return;
        }
        hiding.Cancel();
        if (!window.IsVisible) Animate.To(view, UIElement.OpacityProperty, 0, 0);
        view.Show(Now, Bars);
        Place();
        Animate.To(view, UIElement.OpacityProperty, 1, 200);
        AutomationProperties.SetName(window, $"Rasante: {message?.Line ?? State.Headline}");
        watch.IsEnabled = State.IsHearing || looks.Length > 1;
    }

    /// <summary>Só redesenha quando a altura das barrinhas ou a parte do recado mudam: isto fica ligado o dia todo.</summary>
    private void Follow()
    {
        if (view.Show(Now, Bars)) Place();
    }

    /// <summary>"Ouvindo" fica na tela principal; a legenda, na tela em uso.</summary>
    private void Place()
    {
        var now = message is null ? Native.PrimaryScreen : Native.ScreenInUse;
        var width = view.TagWidth;
        // Com outra largura ou em outra tela, começa de novo do meio.
        if (now != screen || width != placedWidth) (screen, placedWidth, left) = (now, width, null);
        var room = now.Room;
        left = TagText.Left(room, width, TagView.Tall, texts.Concat(Drawn()).Select(now.ToRoom), left);
        window.ShowAt(now.ToPixels(new(left.Value + width / 2 - StageWidth / 2, room.MaxY - StageHeight, StageWidth, StageHeight)));
    }

    /// <param name="IsReady">Laranja, com barrinhas. Senão, cinza e com o aviso.</param>
    private sealed record TagLook(string Text, bool IsReady, double Room = 0, bool IsWatching = false);

    private sealed class TagView : FrameworkElement
    {
        public const double Tall = 23;
        private const double Side = 9, Picture = 13, Space = 5, BarsWidth = 13, Radius = 10;
        private TagLook look = new("", false);
        private int bars;

        public TagView() => IsHitTestVisible = false;

        private FormattedText Words(string text, Brush brush) => Draw.Words(this, text, Ink.Text, 12, FontWeights.SemiBold, brush);

        public double Measure(string text) => Words(text, Brushes.Black).WidthIncludingTrailingWhitespace;

        /// <summary>true quando o texto mudou, e com ele a largura.</summary>
        public bool Show(TagLook next, int height)
        {
            if (next == look && height == bars) return false;
            var isNew = next != look;
            (look, bars) = (next, height);
            if (isNew) TagWidth = Side + Pictures + Math.Max(Math.Ceiling(Measure(next.Text)), next.Room) + (next.IsReady ? Space + 1 + BarsWidth : 0) + Side;
            InvalidateVisual();
            return isNew;
        }

        public double TagWidth { get; private set; }
        private double Pictures => (Picture + Space) * (look.IsWatching ? 2 : 1);

        protected override void OnRender(DrawingContext context)
        {
            var isPlain = Ink.IsHighContrast;
            Brush back = isPlain ? SystemColors.HighlightBrush : look.IsReady ? Sea.Warmth : Ink.Gray;
            Brush ink = isPlain ? SystemColors.HighlightTextBrush : look.IsReady ? Ink.OnOrange : Brushes.White;
            var start = Math.Round((ActualWidth - TagWidth) / 2);
            context.DrawGeometry(back, isPlain ? null : Edge, Hanging(start, TagWidth));
            Draw.Glyph(context, look.IsReady ? Glyph.Microphone : Glyph.Warning, start + Side, (Tall - Picture) / 2, Picture, ink, back);
            if (look.IsWatching) Draw.Glyph(context, Glyph.Eye, start + Side + Picture + Space, (Tall - Picture) / 2, Picture, ink);
            var words = Words(look.Text, ink);
            var textStart = start + Side + Pictures;
            context.DrawText(words, new(textStart, (Tall - words.Height) / 2));
            if (!look.IsReady) return;
            var barsStart = start + TagWidth - Side - BarsWidth;
            for (var at = 0; at < TagText.BarCount; at++)
            {
                var tall = TagText.BarHeight(at, bars);
                context.DrawRoundedRectangle(ink, null, new(barsStart + at * 5, (Tall - tall) / 2, 3, tall), 1.5, 1.5);
            }
        }

        private static readonly Pen Edge = Draw.Line(Ink.Solid(0, 0, 0, 0.18), 1);

        /// <summary>Reta em cima, colada na borda da tela, e redonda embaixo.</summary>
        private static StreamGeometry Hanging(double start, double width)
        {
            StreamGeometry shape = new();
            using (var pen = shape.Open())
            {
                Size round = new(Radius, Radius);
                pen.BeginFigure(new(start, -1), isFilled: true, isClosed: true);
                pen.LineTo(new(start + width, -1), true, false);
                pen.LineTo(new(start + width, Tall - Radius), true, false);
                pen.ArcTo(new(start + width - Radius, Tall), round, 0, false, SweepDirection.Clockwise, true, false);
                pen.LineTo(new(start + Radius, Tall), true, false);
                pen.ArcTo(new(start, Tall - Radius), round, 0, false, SweepDirection.Clockwise, true, false);
            }
            shape.Freeze();
            return shape;
        }
    }
}
