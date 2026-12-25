using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace Rasante.App;

/// <summary>O cartão da legenda dentro da área transparente da janela. A janela não muda de tamanho: quem se anima é só o cartão, sem trancos.</summary>
internal sealed class CaptionCard : Grid
{
    public const double StageWidth = 560, StageHeight = 420, Edge = 28;
    private const double TextWidth = 400, SideSpace = 20, TopSpace = 16;

    private readonly VoiceLevel level;
    private readonly Grid box = new() { Margin = new(Edge), Opacity = 0 };
    private readonly Border back = new() { CornerRadius = new(24) }, edge = new() { CornerRadius = new(24), BorderThickness = new(1), IsHitTestVisible = false };
    private readonly Tide tide;
    private readonly ScaleTransform zoom = new(0.9, 0.9);
    private readonly StackPanel row = new() { Orientation = Orientation.Horizontal, Margin = new(SideSpace, TopSpace, SideSpace, TopSpace) };
    private readonly Border slot = new() { Width = 26, Height = 26, Margin = new(0, 0, 13, 0), VerticalAlignment = VerticalAlignment.Top };
    private readonly StackPanel column = new();
    private readonly List<WordFlow> lines = [];
    private readonly TextBlock step = new()
    {
        FontSize = 14, FontWeight = FontWeights.Medium, MaxWidth = TextWidth, MaxHeight = 40, Margin = new(0, 7, 0, 0),
        TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Left,
    };
    private readonly StackPanel buttons = new() { Orientation = Orientation.Horizontal, Margin = new(0, 12, 0, 0) };
    private readonly Border fieldBox = new() { CornerRadius = new(12), Padding = new(12, 8, 12, 8), Margin = new(0, 10, 0, 0), Width = TextWidth };
    private readonly TextBlock hint = new() { FontSize = 17, Opacity = 0.45, IsHitTestVisible = false, Margin = new(2, 0, 0, 0) };
    private Look? look;
    private Message? said, written;
    private bool? isPlain;
    private Core.Language language;

    /// <summary>true é "Fazer".</summary>
    public event Action<bool>? Answered;
    /// <summary>null quando a pessoa desiste com Esc.</summary>
    public event Action<string?>? Written;

    public TextBox Field { get; } = new()
    {
        FontSize = 17, BorderThickness = new(0), Padding = new(0), Background = Ink.Gone, SelectionBrush = Ink.Orange, VerticalContentAlignment = VerticalAlignment.Center,
    };

    /// <summary>Onde o cartão está desenhado neste instante, com a sombra, em pixels da tela.</summary>
    public PixelRect Place
    {
        get
        {
            if (PresentationSource.FromVisual(box) is null) return default;
            Point start = box.PointToScreen(new(-Edge, -Edge)), end = box.PointToScreen(new(box.ActualWidth + Edge, box.ActualHeight + Edge));
            return new((int)start.X, (int)start.Y, (int)(end.X - start.X), (int)(end.Y - start.Y));
        }
    }

    public Button? Refusal { get; private set; }
    public bool IsRevealed { get; private set; }

    public CaptionCard(VoiceLevel level)
    {
        this.level = level;
        tide = new(level);
        box.RenderTransform = zoom;
        Grid inside = new();
        inside.Children.Add(hint);
        inside.Children.Add(Field);
        fieldBox.Child = inside;
        Field.TextChanged += (_, _) => hint.Visibility = Field.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        Field.PreviewKeyDown += (_, key) =>
        {
            if (key.Key is not (Key.Enter or Key.Escape)) return;
            key.Handled = true;
            Written?.Invoke(key.Key == Key.Enter ? Field.Text : null);
        };
        row.Children.Add(slot);
        row.Children.Add(column);
        foreach (var part in new UIElement[] { step, buttons, fieldBox }) column.Children.Add(part);
        foreach (var layer in new UIElement[] { back, tide, new Loose { Child = row, ClipToBounds = true }, edge }) box.Children.Add(layer);
        Children.Add(box);
        Corner = Corner.TopRight;
    }

    /// <summary>O canto em que o cartão se apoia. Ele cresce a partir dali.</summary>
    public Corner Corner
    {
        get;
        set
        {
            field = value;
            bool isRight = value is Corner.TopRight or Corner.BottomRight, isTop = value is Corner.TopRight or Corner.TopLeft;
            box.HorizontalAlignment = isRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            box.VerticalAlignment = isTop ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            box.RenderTransformOrigin = new(isRight ? 1 : 0, isTop ? 0 : 1);
        }
    }

    private Brush TextInk => isPlain == true ? SystemColors.WindowTextBrush : Brushes.White;

    /// <summary>Troca o que está escrito e diz de que tamanho o cartão precisa ser.</summary>
    public Size Say(Message message)
    {
        Dress();
        if (look != message.Look)
        {
            look = message.Look;
            tide.Look = message.Look;
            slot.Child = Picture(message.Look) is { } picture ? Animate.Enter(picture, IsRevealed ? 200 : 0) : null;
            slot.Visibility = slot.Child is null ? Visibility.Collapsed : Visibility.Visible;
            buttons.Visibility = message.Look == Look.Question ? Visibility.Visible : Visibility.Collapsed;
            fieldBox.Visibility = message.Look == Look.Writing ? Visibility.Visible : Visibility.Collapsed;
        }
        if (!ReferenceEquals(written, message)) tide.Stir();
        written = message;
        var texts = Message.Lines(message.Text);
        while (lines.Count > texts.Length)
        {
            column.Children.Remove(lines[^1]);
            lines.RemoveAt(lines.Count - 1);
        }
        while (lines.Count < texts.Length)
        {
            WordFlow line = new() { Margin = new(0, lines.Count == 0 ? 0 : 7, 0, 0) };
            column.Children.Insert(lines.Count, line);
            lines.Add(line);
        }
        for (var at = 0; at < texts.Length; at++) lines[at].Say(texts[at], TextInk, IsRevealed);
        var hadStep = step.Visibility == Visibility.Visible;
        step.Text = message.Step ?? "";
        step.Visibility = message.Step is null ? Visibility.Collapsed : Visibility.Visible;
        if (message.Step is not null && !hadStep && IsRevealed) Animate.Enter(step);
        AutomationProperties.SetName(Field, message.Text);
        return Measured();
    }

    /// <summary>Para o leitor de tela, com a janela já à vista. O mesmo recado passa por aqui a cada leitura da tela, e só vale uma vez.</summary>
    public void Announce(Message message)
    {
        if (ReferenceEquals(said, message)) return;
        said = message;
        if (message.Look is Look.Notice or Look.Question && lines.Count > 0) lines[0].Announce();
    }

    /// <summary>O tamanho natural. Uma mudança lá dentro só sobe até aqui no próximo desenho, e a conta é para agora: por isso o aviso em cada andar.</summary>
    private Size Measured()
    {
        foreach (UIElement part in column.Children) part.InvalidateMeasure();
        column.InvalidateMeasure();
        row.InvalidateMeasure();
        row.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        return new(Math.Min(Math.Ceiling(row.DesiredSize.Width), StageWidth - 2 * Edge), Math.Min(Math.Ceiling(row.DesiredSize.Height), StageHeight - 2 * Edge));
    }

    /// <summary>Leva o cartão a este tamanho. O canto fica parado.</summary>
    public void Fit(Size size)
    {
        var time = IsRevealed ? 260 : 0;
        Animate.To(box, WidthProperty, size.Width, time);
        Animate.To(box, HeightProperty, size.Height, time);
    }

    public void Reveal(bool isShown)
    {
        if (IsRevealed == isShown) return;
        IsRevealed = tide.IsAwake = isShown;
        Animate.To(box, OpacityProperty, isShown ? 1 : 0, isShown ? 200 : 160);
        foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            if (isShown) Animate.Spring(zoom, side, 1, 340); else Animate.To(zoom, side, Animate.IsOn ? 0.9 : 1, 160);
        }
    }

    /// <summary>As cores do cartão, sempre escuro, ou as do alto contraste. Refeito só quando isso muda.</summary>
    private void Dress()
    {
        if (isPlain == Ink.IsHighContrast && language == Current) return;
        (isPlain, language, hint.Text) = (Ink.IsHighContrast, Current, Tr("abre o Edge", "open Edge"));
        look = null;
        back.Background = isPlain == true ? SystemColors.WindowBrush : Deep;
        edge.BorderBrush = isPlain == true ? SystemColors.WindowTextBrush : Ink.Solid(255, 255, 255, 0.16);
        tide.Visibility = isPlain == true ? Visibility.Collapsed : Visibility.Visible;
        back.Effect = isPlain == true ? null : new DropShadowEffect { BlurRadius = 26, ShadowDepth = 5, Direction = 270, Opacity = 0.28, Color = Colors.Black };
        step.Foreground = isPlain == true ? SystemColors.WindowTextBrush : Ink.Solid(184, 227, 235);
        Field.Foreground = Field.CaretBrush = hint.Foreground = TextInk;
        fieldBox.Background = isPlain == true ? SystemColors.WindowBrush : Ink.Solid(255, 255, 255, 0.1);
        fieldBox.BorderBrush = isPlain == true ? SystemColors.HighlightBrush : null;
        fieldBox.BorderThickness = new(isPlain == true ? 1 : 0);
        ButtonLook main = isPlain == true ? new(SystemColors.HighlightBrush, SystemColors.HighlightTextBrush, SystemColors.WindowTextBrush, SystemColors.WindowTextBrush)
            : new(Sea.Warmth, Ink.OnOrange, null, Brushes.White);
        ButtonLook other = isPlain == true ? new(SystemColors.ControlBrush, SystemColors.ControlTextBrush, SystemColors.WindowTextBrush, SystemColors.WindowTextBrush)
            : new(Ink.Solid(255, 255, 255, 0.16), Brushes.White, null, Brushes.White);
        TextButton Answer(string title, ButtonLook look, bool isAccepted) =>
            new(title, look with { Height = 32, Radius = 16, FontSize = 14, Side = 17 }, () => Answered?.Invoke(isAccepted));
        var accept = Answer(Tr("Fazer", "Do it"), main, true);
        accept.Margin = new(0, 0, 9, 0);
        buttons.Children.Clear();
        buttons.Children.Add(accept);
        buttons.Children.Add(Refusal = Answer(Tr("Não fazer", "Don't do it"), other, false));
        AllowFocus(false);
    }

    /// <summary>Sem poder receber foco, um botão clicado não puxa o teclado para cá.</summary>
    public void AllowFocus(bool isAllowed)
    {
        foreach (UIElement button in buttons.Children) button.Focusable = isAllowed;
    }

    private UIElement? Picture(Look look) => look switch
    {
        Look.Heard => new VoiceBars(level),
        Look.Working => new FlyingArrow(),
        Look.Done => isPlain == true ? new GlyphView(Glyph.Done, 24, TextInk, SystemColors.WindowBrush) : new DrawnTick(),
        Look.Question => Waving(new(Glyph.Hand, 24, WarmInk)),
        Look.Writing => Waving(new(Glyph.Pencil, 22, WarmInk)),
        _ => null,
    };

    private Brush WarmInk => isPlain == true ? TextInk : Sea.Warmth;

    private static readonly Brush Deep = Sea.Down(Color.FromArgb(0xF5, 0x0A, 0x3B, 0x4A), Color.FromArgb(0xF7, 0x05, 0x23, 0x2E));

    private static GlyphView Waving(GlyphView picture)
    {
        if (!Animate.IsOn) return picture;
        RotateTransform turn = new();
        (picture.RenderTransform, picture.RenderTransformOrigin) = (turn, new(0.5, 0.8));
        DoubleAnimationUsingKeyFrames wave = new() { Duration = TimeSpan.FromSeconds(0.7), BeginTime = TimeSpan.FromSeconds(0.12) };
        foreach (var (angle, share) in new[] { (0, 0), (-16, 0.2), (13, 0.42), (-8, 0.62), (4, 0.82), (0, 1.0) }) wave.KeyFrames.Add(new LinearDoubleKeyFrame(angle, KeyTime.FromPercent(share)));
        turn.BeginAnimation(RotateTransform.AngleProperty, wave);
        return picture;
    }

    private sealed class Tide(VoiceLevel level) : LiveDrawing
    {
        private const long LongestShow = 3000;
        private static readonly Color Teal = Color.FromRgb(0x29, 0x8F, 0xA6), Mint = Color.FromRgb(0x80, 0xED, 0xAB);
        private long since;

        public Look Look
        {
            get;
            set
            {
                field = value;
                InvalidateVisual();
                Stir();
            }
        }

        public bool IsAwake
        {
            get;
            set
            {
                field = value;
                Recheck();
            }
        }

        public void Stir()
        {
            since = Environment.TickCount64;
            Recheck();
        }

        protected override bool Moves => IsAwake && Animate.IsOn && (Look is Look.Heard or Look.Working || Environment.TickCount64 - since < LongestShow);

        protected override void OnRender(DrawingContext context)
        {
            if (ActualWidth < 1 || ActualHeight < 1) return;
            Rect all = new(RenderSize);
            var color = Look switch { Look.Question or Look.Writing => Sea.EmberColor, Look.Done => Mint, _ => Teal };
            double time = Animate.IsOn ? Time * (Look == Look.Working ? 2.1 : 1) : 0, voice = Look == Look.Heard ? level.Current : 0;
            context.PushClip(new RectangleGeometry(all, 24, 24));
            foreach (var isBack in new[] { true, false })
            {
                List<(double, double)> water = [(0, all.Height)];
                for (var x = 0.0; x <= all.Width + 4; x += 4) water.Add((x, all.Height - Motion.Tide(x, time, voice, isBack)));
                water.Add((all.Width + 4, all.Height));
                context.DrawGeometry(Ink.Solid(Sea.Faded(color, isBack ? 0.26 : 0.34)), null, Draw.Polygon(water));
            }
            context.Pop();
        }
    }

    private sealed class DrawnTick : FrameworkElement
    {
        private static readonly DependencyProperty SizeProperty = Drawn("Size"), ShareProperty = Drawn("Share");
        private static readonly (double, double)[] Line = [(7.5, 13.5), (11.4, 17.4), (18.4, 9.2)];
        private static readonly Pen Stroke = Draw.Round(Ink.Solid(0x05, 0x2B, 0x33), 2.8);

        private static DependencyProperty Drawn(string name) => DependencyProperty.Register(name, typeof(double), typeof(DrawnTick), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public DrawnTick()
        {
            Width = Height = 26;
            Loaded += (_, _) =>
            {
                Animate.Spring(this, SizeProperty, 1, 320);
                Animate.To(this, ShareProperty, 1, 420);
            };
        }

        protected override void OnRender(DrawingContext context)
        {
            var radius = 13 * Math.Max(0.3, (double)GetValue(SizeProperty));
            context.DrawEllipse(Sea.Mint, null, new(13, 13), radius, radius);
            var part = Motion.Part(Line, (double)GetValue(ShareProperty));
            for (var at = 1; at < part.Length; at++) context.DrawLine(Stroke, new(part[at - 1].X, part[at - 1].Y), new(part[at].X, part[at].Y));
        }
    }

    /// <summary>Deixa o que está dentro do tamanho que ele precisa, mesmo que por um instante o cartão ainda seja menor.</summary>
    private sealed class Loose : Decorator
    {
        protected override Size MeasureOverride(Size room)
        {
            Child.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
            return default;
        }

        protected override Size ArrangeOverride(Size size)
        {
            Child.Arrange(new(Child.DesiredSize));
            return size;
        }
    }

    /// <summary>Palavras lado a lado, quebrando a linha. As que já estavam ficam paradas, e só a nova entra.</summary>
    private sealed class WordFlow : Panel
    {
        private const double Gap = 5, Leading = 1;
        private readonly TextBlock dots = Word("…");
        private readonly List<TextBlock> words = [];
        private string line = "";
        private int skipped;

        public WordFlow()
        {
            Children.Add(dots);
            AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        }

        private static TextBlock Word(string text) =>
            new() { Text = text, FontSize = 19, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis };

        public void Say(string text, Brush ink, bool isAnimated)
        {
            line = text;
            var (first, all) = Message.Words(text);
            var gone = first >= skipped ? Math.Min(first - skipped, words.Count) : words.Count;
            Remove(0, gone);
            skipped = first;
            if (words.Count > all.Length) Remove(all.Length, words.Count - all.Length);
            for (var at = 0; at < all.Length; at++)
            {
                if (at == words.Count)
                {
                    var word = Word(all[at]);
                    if (isAnimated) Animate.Enter(word);
                    words.Add(word);
                    Children.Add(word);
                }
                else if (words[at].Text != all[at]) words[at].Text = all[at];
                words[at].Foreground = ink;
            }
            dots.Foreground = ink;
            dots.Visibility = skipped > 0 ? Visibility.Visible : Visibility.Collapsed;
            InvalidateMeasure();
        }

        private void Remove(int from, int count)
        {
            // O primeiro filho são as reticências.
            Children.RemoveRange(from + 1, count);
            words.RemoveRange(from, count);
        }

        /// <summary>Um leitor de tela lê os avisos e as perguntas em voz alta.</summary>
        public void Announce()
        {
            if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        private Size Arrange(Action<UIElement, Rect>? put)
        {
            double x = 0, y = 0, tall = 0, wide = 0;
            foreach (UIElement word in Children)
            {
                if (word.Visibility == Visibility.Collapsed) continue;
                var size = word.DesiredSize;
                if (x > 0 && x + size.Width > TextWidth) (x, y, tall) = (0, y + tall + Leading, 0);
                put?.Invoke(word, new(new Point(x, y), size));
                x += size.Width + Gap;
                wide = Math.Max(wide, x - Gap);
                tall = Math.Max(tall, size.Height);
            }
            return new(wide, y + tall);
        }

        protected override Size MeasureOverride(Size room)
        {
            foreach (UIElement word in Children) word.Measure(new(TextWidth, double.PositiveInfinity));
            return Arrange(null);
        }

        protected override Size ArrangeOverride(Size size)
        {
            Arrange((word, area) => word.Arrange(area));
            return size;
        }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        /// <summary>Para o leitor de tela, uma frase inteira, e não palavras soltas.</summary>
        private sealed class Peer(WordFlow flow) : FrameworkElementAutomationPeer(flow)
        {
            protected override string GetNameCore() => flow.line;
            protected override string GetClassNameCore() => nameof(WordFlow);
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
            protected override List<AutomationPeer> GetChildrenCore() => [];
        }
    }

    /// <summary>As barrinhas acompanham a sua voz.</summary>
    private sealed class VoiceBars(VoiceLevel level) : LiveDrawing
    {
        protected override bool Moves => true;

        protected override void OnRender(DrawingContext context)
        {
            var voice = level.Current;
            for (var at = 0; at < 4; at++)
            {
                var tall = Motion.VoiceBar(at, Animate.IsOn ? Time : 0, voice);
                context.DrawRoundedRectangle(Sea.Warmth, null, new(0.75 + at * 6.5, 13 - tall / 2, 4, tall), 2, 2);
            }
        }
    }

    /// <summary>A seta do cursor, em voo, enquanto ele trabalha.</summary>
    private sealed class FlyingArrow : LiveDrawing
    {
        protected override bool Moves => Animate.IsOn;

        protected override void OnRender(DrawingContext context) => context.DrawGeometry(Sea.Warmth, null, Draw.Polygon(Motion.FlyingArrow(Time)));
    }
}
