using System.Windows;
using System.Windows.Automation;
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
internal sealed record ButtonLook(Brush Fill, Brush Text, Brush? Edge, Brush Ring, double Height = 30, double Radius = 5, double FontSize = 13, double Side = 12);

internal sealed class TextButton : Button
{
    private readonly ButtonLook look;
    private readonly string title;

    public TextButton(string title, ButtonLook look, Action press)
    {
        (this.title, this.look) = (title, look);
        FocusRing.Adopt(this);
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(this, title);
        Click += (_, _) => press();
    }

    private FormattedText Words => Draw.Words(this, title, Ink.Text, look.FontSize, FontWeights.SemiBold, look.Text);

    protected override Size MeasureOverride(Size room) => new(Math.Ceiling(Words.WidthIncludingTrailingWhitespace) + 2 * look.Side, look.Height);

    protected override void OnRender(DrawingContext context)
    {
        Rect area = new(RenderSize);
        if (!IsEnabled) context.PushOpacity(0.45);
        context.DrawRoundedRectangle(look.Fill, look.Edge is { } edge ? Draw.Line(edge, 1) : null, look.Edge is null ? area : Rect.Inflate(area, -0.5, -0.5), look.Radius, look.Radius);
        // Um véu diz que o mouse está em cima, ou que o botão está afundado, com qualquer cor de fundo.
        if (IsMouseOver && !Ink.IsHighContrast) context.DrawRoundedRectangle(IsPressed ? Press : Hover, null, area, look.Radius, look.Radius);
        var words = Words;
        context.DrawText(words, new((area.Width - words.Width) / 2, (area.Height - words.Height) / 2));
        if (!IsEnabled) context.Pop();
        FocusRing.Draw(context, this, RenderSize, look.Radius, look.Ring);
    }

    private static readonly Brush Hover = Ink.Solid(0x80, 0x80, 0x80, 0.12), Press = Ink.Solid(0x80, 0x80, 0x80, 0.28);

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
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
        (Width, Height) = isBig ? (76, 42) : (40, 20);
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
        Animate.To(this, PositionProperty, isOn ? 1 : 0, IsLoaded ? 160 : 0);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        var isOn = IsChecked == true;
        Rect area = new(RenderSize);
        double radius = area.Height / 2, x = radius + (area.Width - area.Height) * Position;
        if (isBig)
        {
            var isPlain = Ink.IsHighContrast;
            context.DrawRoundedRectangle(isOn ? palette.On : isPlain ? palette.Page : BigOff, isPlain ? Draw.Line(palette.Text, 1) : null, area, radius, radius);
            if (!isPlain) context.DrawEllipse(BigShade, null, new(x, radius + 1), radius - 3.5, radius - 3.5);
            context.DrawEllipse(isPlain ? palette.Text : Brushes.White, null, new(x, radius), radius - 4, radius - 4);
            Draw.Glyph(context, isOn ? Glyph.Microphone : Glyph.MicrophoneOff, x - 10, radius - 10, 20, isPlain ? palette.Page : BigInk);
        }
        else
        {
            context.DrawRoundedRectangle(isOn ? palette.On : Ink.Gone, Draw.Line(isOn ? palette.OnEdge : palette.OffEdge, 1), Rect.Inflate(area, -0.5, -0.5), radius, radius);
            var knob = IsMouseOver ? 7 : 6;
            context.DrawEllipse(isOn ? palette.KnobOn : palette.Knob, null, new(x, radius), knob, knob);
        }
        FocusRing.Draw(context, this, RenderSize, radius, palette.Text);
    }

    private static readonly Brush BigOff = Ink.Solid(0x8E, 0x8E, 0x93, 0.7), BigShade = Ink.Solid(0, 0, 0, 0.16), BigInk = Ink.Solid(0x40, 0x40, 0x40);
}

/// <summary>Uma das opções lado a lado, das quais só uma vale.</summary>
internal sealed class Segment : RadioButton
{
    private const double Tall = 26, Side = 10;
    private readonly Palette palette;
    private readonly string title;

    public Segment(string title, string group, Palette palette, Action choose)
    {
        (this.title, this.palette) = (title, palette);
        FocusRing.Adopt(this);
        GroupName = group;
        AutomationProperties.SetName(this, title);
        Click += (_, _) => choose();
        Checked += (_, _) => InvalidateVisual();
        Unchecked += (_, _) => InvalidateVisual();
    }

    private FormattedText Words(Brush brush) => Draw.Words(this, title, Ink.Text, 12.5, FontWeights.Medium, brush);

    protected override Size MeasureOverride(Size room) => new(Math.Ceiling(Words(palette.Text).WidthIncludingTrailingWhitespace) + 2 * Side, Tall);

    protected override void OnRender(DrawingContext context)
    {
        var isChosen = IsChecked == true;
        Rect area = new(RenderSize);
        context.DrawRoundedRectangle(isChosen ? palette.On : Ink.Gone, isChosen ? Draw.Line(palette.OnEdge, 1) : null, Rect.Inflate(area, -0.5, -0.5), 5, 5);
        var words = Words(isChosen ? palette.KnobOn : IsMouseOver ? palette.Text : palette.Quiet);
        context.DrawText(words, new((area.Width - words.Width) / 2, (area.Height - words.Height) / 2));
        FocusRing.Draw(context, this, RenderSize, 5, palette.Text);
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
        context.DrawRoundedRectangle(palette.Edge, null, new(RenderSize), 2, 2);
        context.DrawRoundedRectangle(palette.On, null, new(0, 0, Math.Max(4, ActualWidth * Value), ActualHeight), 2, 2);
    }
}
