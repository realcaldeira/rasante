using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Rasante.App;

// Controles desenhados à mão, sem modelo em XAML: o que cada um faz com o teclado e com o leitor de tela vem da classe do WPF.

/// <summary>O contorno do foco, só para quem está usando o teclado.</summary>
internal static class FocusRing
{
    private static bool IsWanted(UIElement control) => control.IsKeyboardFocused && InputManager.Current.MostRecentInputDevice is KeyboardDevice;

    public static void Draw(DrawingContext context, UIElement control, Size size, double radius, Brush brush)
    {
        if (!IsWanted(control)) return;
        Rect around = new(-3, -3, size.Width + 6, size.Height + 6);
        context.DrawRoundedRectangle(null, App.Draw.Line(brush, 2), around, radius + 3, radius + 3);
    }

    /// <summary>Tira a aparência do sistema, que aqui não vale, e redesenha quando o foco ou o mouse mudam.</summary>
    public static void Adopt(Control control)
    {
        control.OverridesDefaultStyle = true;
        control.FocusVisualStyle = null;
        control.Cursor = Cursors.Hand;
        control.IsKeyboardFocusedChanged += (_, _) => control.InvalidateVisual();
        control.MouseEnter += (_, _) => control.InvalidateVisual();
        control.MouseLeave += (_, _) => control.InvalidateVisual();
        control.IsEnabledChanged += (_, _) => control.InvalidateVisual();
    }
}

/// <summary>A cara de um botão com texto.</summary>
internal sealed record ButtonLook(Brush Fill, Brush Text, Brush? Edge, Brush Ring, double Height = 30, double Radius = 15, double FontSize = 13, double Side = 15, Glyph? Mark = null);

internal sealed class TextButton : Button
{
    private const double MarkSide = 14, MarkSpace = 5;
    private readonly ButtonLook look;
    private readonly ScaleTransform press = new();
    private string title;

    public string Title
    {
        get => title;
        set
        {
            if (title == value) return;
            title = value;
            AutomationProperties.SetName(this, value);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public TextButton(string title, ButtonLook look, Action press)
    {
        (this.title, this.look) = (title, look);
        FocusRing.Adopt(this);
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(this, title);
        RenderTransform = this.press;
        RenderTransformOrigin = new(0.5, 0.5);
        Click += (_, _) => press();
    }

    private FormattedText Words => Draw.Words(this, title, Ink.Text, look.FontSize, FontWeights.SemiBold, look.Text);

    private double MarkWidth => look.Mark is null ? 0 : MarkSide + (title == "" ? 0 : MarkSpace);

    protected override Size MeasureOverride(Size room) => new(Math.Max(look.Height, Math.Ceiling(Words.WidthIncludingTrailingWhitespace) + MarkWidth + 2 * look.Side), look.Height);

    protected override void OnRender(DrawingContext context)
    {
        Rect area = new(RenderSize);
        if (!IsEnabled) context.PushOpacity(0.45);
        context.DrawRoundedRectangle(look.Fill, look.Edge is { } edge ? Draw.Line(edge, 1) : null, look.Edge is null ? area : Rect.Inflate(area, -0.5, -0.5), look.Radius, look.Radius);
        // Um véu diz que o mouse está em cima, ou que o botão está afundado, com qualquer cor de fundo.
        if (IsMouseOver && !Ink.IsHighContrast) context.DrawRoundedRectangle(IsPressed ? Press : Hover, null, area, look.Radius, look.Radius);
        var words = Words;
        var start = (area.Width - words.Width - MarkWidth) / 2;
        context.DrawText(words, new(start, (area.Height - words.Height) / 2));
        if (look.Mark is { } mark) Draw.Glyph(context, mark, start + words.Width + MarkWidth - MarkSide, (area.Height - MarkSide) / 2, MarkSide, look.Text);
        if (!IsEnabled) context.Pop();
        FocusRing.Draw(context, this, RenderSize, look.Radius, look.Ring);
    }

    private static readonly Brush Hover = Ink.Solid(255, 255, 255, 0.14), Press = Ink.Solid(0, 0, 0, 0.12);

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        var size = IsPressed && Animate.IsOn ? 0.95 : 1;
        Animate.To(press, ScaleTransform.ScaleXProperty, size, 160);
        Animate.To(press, ScaleTransform.ScaleYProperty, size, 160);
        InvalidateVisual();
    }
}

/// <summary>Um interruptor. O grande, da escuta, tem o microfone dentro.</summary>
internal sealed class Switch : ToggleButton
{
    private static readonly DependencyProperty PositionProperty = DependencyProperty.Register(nameof(Position), typeof(double), typeof(Switch),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly Palette palette;
    private readonly bool isBig;

    public Switch(string name, string? help, Palette palette, bool isBig = false)
    {
        (this.palette, this.isBig) = (palette, isBig);
        FocusRing.Adopt(this);
        (Width, Height) = isBig ? (80, 44) : (40, 24);
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(this, name);
        if (help is not null) AutomationProperties.SetHelpText(this, help);
    }

    /// <summary>0 é desligado, 1 é ligado; no meio, a bolinha está a caminho.</summary>
    private double Position => (double)GetValue(PositionProperty);

    /// <summary>Mostra o que vale agora, sem contar como um toque da pessoa.</summary>
    public void Set(bool isOn)
    {
        if (IsChecked == isOn && Position == (isOn ? 1 : 0)) return;
        IsChecked = isOn;
        Slide(isOn);
    }

    protected override void OnToggle()
    {
        base.OnToggle();
        Slide(IsChecked == true);
    }

    private void Slide(bool isOn)
    {
        Animate.Spring(this, PositionProperty, isOn ? 1 : 0, IsLoaded ? 320 : 0);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        var isOn = IsChecked == true;
        Rect area = new(RenderSize);
        double radius = area.Height / 2, x = radius + (area.Width - area.Height) * Position, warm = Math.Clamp(Position, 0, 1), inset = isBig ? 5 : 3;
        if (palette.IsPlain)
        {
            context.DrawRoundedRectangle(isOn ? palette.On : palette.Off, Draw.Line(palette.Text, 1), Rect.Inflate(area, -0.5, -0.5), radius, radius);
            context.DrawEllipse(isOn ? palette.OnText : palette.Knob, null, new(x, radius), radius - inset, radius - inset);
            if (isBig) Draw.Glyph(context, isOn ? Glyph.Microphone : Glyph.MicrophoneOff, x - 10, radius - 10, 20, isOn ? palette.On : palette.Page);
        }
        else
        {
            if (isBig)
            {
                for (var at = 4; at > 0 && warm > 0; at--) context.DrawRoundedRectangle(Ink.Solid(Sea.Faded(Sea.EmberColor, 0.09 * warm)), null, Rect.Inflate(Rect.Offset(area, 0, 2), at * 2.5, at * 2.5), radius + at * 2.5, radius + at * 2.5);
                context.DrawRoundedRectangle(Rim, null, Rect.Inflate(area, 1.5, 1.5), radius + 1.5, radius + 1.5);
            }
            context.DrawRoundedRectangle(isBig ? BigOff : palette.Off, null, area, radius, radius);
            context.PushOpacity(warm);
            context.DrawRoundedRectangle(palette.On, null, area, radius, radius);
            context.Pop();
            context.DrawEllipse(Shade, null, new(x, radius + 1), radius - inset + 0.5, radius - inset + 0.5);
            context.DrawEllipse(palette.Knob, null, new(x, radius), radius - inset, radius - inset);
            if (isBig) Draw.Glyph(context, isOn ? Glyph.Microphone : Glyph.MicrophoneOff, x - 10, radius - 10, 20, isOn ? OnGlyph : OffGlyph);
        }
        FocusRing.Draw(context, this, RenderSize, radius, isBig && !palette.IsDark && !palette.IsPlain ? OffGlyph : palette.Text);
    }

    private static readonly Brush BigOff = Ink.Solid(0x6B, 0x7A, 0x82), Shade = Ink.Solid(0, 0, 0, 0.2), Rim = Ink.Solid(255, 255, 255, 0.6);
    private static readonly Brush OnGlyph = Ink.Solid(0xD9, 0x5C, 0x05), OffGlyph = Ink.Solid(0x40, 0x40, 0x40);
}

/// <summary>Uma das opções lado a lado, das quais só uma vale.</summary>
internal sealed class Segment : RadioButton
{
    private const double Tall = 30, Side = 14, MarkSide = 13, MarkSpace = 5;
    private readonly Palette palette;
    private readonly string title;
    private readonly bool isAlone;

    public bool IsMarked
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public Segment(string title, string group, Palette palette, Action choose, bool isAlone = false)
    {
        (this.title, this.palette, this.isAlone) = (title, palette, isAlone);
        FocusRing.Adopt(this);
        GroupName = group;
        AutomationProperties.SetName(this, title);
        Click += (_, _) => choose();
        Checked += (_, _) => InvalidateVisual();
        Unchecked += (_, _) => InvalidateVisual();
    }

    private FormattedText Words(Brush brush) => Draw.Words(this, title, Ink.Text, 13, FontWeights.SemiBold, brush);

    private double MarkWidth => IsMarked ? MarkSpace + MarkSide : 0;

    protected override Size MeasureOverride(Size room) => new(Math.Ceiling(Words(palette.Text).WidthIncludingTrailingWhitespace) + MarkWidth + 2 * Side, Tall);

    protected override void OnRender(DrawingContext context)
    {
        var isChosen = IsChecked == true;
        Rect area = new(RenderSize);
        context.DrawRoundedRectangle(isChosen && isAlone ? palette.Chosen : IsMouseOver && !isChosen && !palette.IsPlain ? Veil : Ink.Gone, null, area, Tall / 2, Tall / 2);
        var ink = isChosen ? palette.ChosenText : palette.Text;
        var words = Words(ink);
        var start = (area.Width - words.Width - MarkWidth) / 2;
        context.DrawText(words, new(start, (area.Height - words.Height) / 2));
        if (IsMarked) Draw.Glyph(context, Glyph.Tick, start + words.Width + MarkSpace, (area.Height - MarkSide) / 2, MarkSide, ink);
        FocusRing.Draw(context, this, RenderSize, Tall / 2, palette.Text);
    }

    private static readonly Brush Veil = Ink.Solid(255, 255, 255, 0.08);
}

internal sealed class Choice : Border
{
    private readonly Pill pill;
    private readonly Panel row;

    public Choice(string name, IEnumerable<Segment> options, Palette palette, bool isWide = false)
    {
        row = isWide ? new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 } : new StackPanel { Orientation = Orientation.Horizontal };
        pill = new(palette.Chosen);
        foreach (var option in options)
        {
            row.Children.Add(option);
            option.Checked += (_, _) => Follow(option, isAnimated: true);
            option.SizeChanged += (_, _) => Settle();
        }
        row.SizeChanged += (_, _) => Settle();
        (Background, CornerRadius, Padding, VerticalAlignment) = (palette.Track, new(18), new(3), VerticalAlignment.Center);
        if (palette.IsPlain) (BorderBrush, BorderThickness) = (palette.Text, new(1));
        Child = new Grid { Children = { pill, row } };
        AutomationProperties.SetName(this, name);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GroupPeer(this);

    private sealed class GroupPeer(Choice owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(Choice);
    }

    private void Settle() => Dispatcher.BeginInvoke(() =>
    {
        if (row.Children.OfType<Segment>().FirstOrDefault(option => option.IsChecked == true) is { } chosen) Follow(chosen, isAnimated: false);
    }, System.Windows.Threading.DispatcherPriority.Loaded);

    private void Follow(Segment option, bool isAnimated)
    {
        if (option.ActualWidth == 0) return;
        pill.Go(option.TranslatePoint(new(), row).X, option.ActualWidth, isAnimated && IsVisible);
    }

    private sealed class Pill : FrameworkElement
    {
        private static readonly DependencyProperty StartProperty = Moving("Start"), WideProperty = Moving("Wide");
        private readonly Brush brush;
        private double start = -1, wide = -1;

        private static DependencyProperty Moving(string name) => DependencyProperty.Register(name, typeof(double), typeof(Pill), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public Pill(Brush brush)
        {
            this.brush = brush;
            IsHitTestVisible = false;
        }

        public void Go(double start, double wide, bool isAnimated)
        {
            if (this.start == start && this.wide == wide) return;
            var time = isAnimated && this.wide > 0 ? 340 : 0;
            (this.start, this.wide) = (start, wide);
            Animate.Spring(this, StartProperty, start, time);
            Animate.To(this, WideProperty, wide, time);
        }

        protected override void OnRender(DrawingContext context)
        {
            var width = (double)GetValue(WideProperty);
            if (width > 0) context.DrawRoundedRectangle(brush, null, new((double)GetValue(StartProperty), 0, width, ActualHeight), ActualHeight / 2, ActualHeight / 2);
        }
    }
}

internal sealed class InputBox : Border
{
    public InputBox(UIElement inside, Control field, Palette palette)
    {
        (Child, Background, CornerRadius) = (inside, palette.Field, new(9));
        void Dress(bool isFocused)
        {
            BorderBrush = isFocused ? palette.Focus : palette.FieldEdge;
            (BorderThickness, Padding) = isFocused ? (new(2), new Thickness(9, 5, 9, 5)) : (new Thickness(1), new Thickness(10, 6, 10, 6));
        }
        Dress(false);
        field.IsKeyboardFocusedChanged += (_, _) => Dress(field.IsKeyboardFocused);
    }
}

/// <summary>Fechar e minimizar, no alto da janela.</summary>
internal sealed class CaptionButton : Button
{
    private readonly Glyph glyph;
    private readonly bool isClose;
    private readonly Brush ink;

    public CaptionButton(string name, Glyph glyph, bool isClose, Brush ink, Action press)
    {
        (this.glyph, this.isClose, this.ink) = (glyph, isClose, ink);
        FocusRing.Adopt(this);
        Cursor = null;
        // Como nas outras janelas do Windows, o Tab não passa por aqui: quem usa o teclado fecha com Alt+F4.
        Focusable = false;
        (Width, Height) = (46, 32);
        AutomationProperties.SetName(this, name);
        Click += (_, _) => press();
    }

    protected override void OnRender(DrawingContext context)
    {
        Rect area = new(RenderSize);
        var isRed = isClose && IsMouseOver && !Ink.IsHighContrast;
        context.DrawRectangle(isRed ? Red : IsMouseOver ? Veil : Ink.Gone, null, area);
        Draw.Glyph(context, glyph, area.Width / 2 - 12, area.Height / 2 - 12, 24, isRed ? Brushes.White : ink);
    }

    private static readonly Brush Red = Ink.Solid(0xC4, 0x2B, 0x1C), Veil = Ink.Solid(0x80, 0x80, 0x80, 0.2);
}

/// <summary>Quanto já baixou.</summary>
internal sealed class Meter : ProgressBar
{
    private readonly Palette palette;

    public Meter(string name, Palette palette)
    {
        this.palette = palette;
        OverridesDefaultStyle = true;
        Focusable = false;
        (Maximum, Height) = (1, 4);
        AutomationProperties.SetName(this, name);
        ValueChanged += (_, _) => InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        context.DrawRoundedRectangle(palette.IsPlain ? palette.Page : palette.Off, palette.IsPlain ? Draw.Line(palette.Text, 1) : null, new(RenderSize), 2, 2);
        context.DrawRoundedRectangle(palette.On, null, new(0, 0, Math.Max(4, ActualWidth * Value), ActualHeight), 2, 2);
    }
}
