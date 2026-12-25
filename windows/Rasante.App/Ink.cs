using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Rasante.App;

/// <summary>As cores e as fontes do app.</summary>
internal static class Ink
{
    public static readonly FontFamily Text = new("Segoe UI Variable Text, Segoe UI"), Title = new("Segoe UI Variable Display, Segoe UI");

    public static readonly Color OrangeColor = Color.FromRgb(0xFF, 0x8D, 0x28);
    public static readonly Brush Orange = Solid(OrangeColor), OnOrange = Solid(0x1F, 0x12, 0), Green = Solid(0x2F, 0xBF, 0x54);
    public static readonly Brush Gray = Solid(0x5E, 0x5E, 0x5E), Gone = Solid(Colors.Transparent);

    public static SolidColorBrush Solid(Color color)
    {
        SolidColorBrush brush = new(color);
        brush.Freeze();
        return brush;
    }

    public static SolidColorBrush Solid(byte red, byte green, byte blue, double alpha = 1) =>
        Solid(Color.FromArgb((byte)Math.Round(alpha * 255), red, green, blue));

    public static bool IsHighContrast => SystemParameters.HighContrast;
    public static bool IsDark => Setting("AppsUseLightTheme") is 0;
    /// <summary>A barra de tarefas pode ser escura com os apps claros.</summary>
    public static bool IsTaskbarDark => Setting("SystemUsesLightTheme") is null or 0;

    private static object? Setting(string name) =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", name, null);
}

internal static class Sea
{
    public static readonly Color SunColor = Color.FromRgb(0xFF, 0xAB, 0x3D), EmberColor = Color.FromRgb(0xFF, 0x78, 0x1A);
    public static readonly Brush Foam = Ink.Solid(0xB8, 0xE3, 0xEB), Sun = Ink.Solid(SunColor), Mint = Ink.Solid(0x80, 0xED, 0xAB), Night = Ink.Solid(0x05, 0x33, 0x42);
    public static readonly Brush Warmth = Down(SunColor, EmberColor);

    public static Color Of(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    public static Color Faded(Color color, double strength) => Color.FromArgb((byte)Math.Round(Math.Clamp(strength, 0, 1) * 255), color.R, color.G, color.B);

    public static Color Mix(Color from, Color to, double share)
    {
        byte Between(byte start, byte end) => (byte)Math.Round(start + (end - start) * Math.Clamp(share, 0, 1));
        return Color.FromRgb(Between(from.R, to.R), Between(from.G, to.G), Between(from.B, to.B));
    }

    public static Color Surface(bool isDark) => Of(isDark ? 0x082E3Bu : 0x0B5466u);
    public static Color Bottom(bool isDark) => Of(isDark ? 0x03171Fu : 0x052B38u);
    public static Brush Water(bool isDark) => Down(Surface(isDark), Bottom(isDark));

    public static Brush Down(Color top, Color bottom)
    {
        LinearGradientBrush brush = new(top, bottom, 90);
        brush.Freeze();
        return brush;
    }
}

/// <summary>As cores das janelas comuns, debaixo d'água, ou as do alto contraste.</summary>
internal sealed record Palette(Brush Page, Brush Edge, Brush Text, Brush Quiet, Brush Accent, Brush Button, Brush? ButtonEdge, Brush On, Brush OnText, Brush? OnEdge,
    Brush Off, Brush Knob, Brush Track, Brush Chosen, Brush ChosenText, Brush Field, Brush FieldEdge, Brush Focus, Brush Good, Brush Alert, bool IsDark, bool IsPlain)
{
    public static Palette Now()
    {
        if (Ink.IsHighContrast)
        {
            Brush page = SystemColors.WindowBrush, text = SystemColors.WindowTextBrush, chosen = SystemColors.HighlightBrush, onChosen = SystemColors.HighlightTextBrush;
            return new(page, text, text, text, text, SystemColors.ControlBrush, SystemColors.ControlTextBrush, chosen, onChosen, text,
                page, text, page, chosen, onChosen, page, text, chosen, text, text, IsDark: false, IsPlain: true);
        }
        static Brush White(double strength) => Ink.Solid(255, 255, 255, strength);
        var isDark = Ink.IsDark;
        return new(Sea.Water(isDark), White(0.11), Brushes.White, White(0.76), Sea.Foam, White(0.15), null, Sea.Warmth, Ink.OnOrange, null,
            White(0.2), Brushes.White, Ink.Solid(0, 0, 0, 0.18), White(0.94), Sea.Night, Ink.Solid(0, 0, 0, 0.2), White(0.16), Sea.Sun, Sea.Mint, Sea.Sun, isDark, IsPlain: false);
    }

    public bool HasDarkFrame => !IsPlain;
    public ButtonLook Plain => new(Button, Text, ButtonEdge, Text);
    public ButtonLook Main => new(On, OnText, OnEdge, Text);
}

/// <summary>Avisa quando mudam o tema, o contraste ou os monitores.</summary>
internal static class Surroundings
{
    public static event Action? Changed;

    /// <summary>Uma troca de tema chega como uma rajada de avisos.</summary>
    private static readonly Later Settling = new();

    public static void Renew() => Changed?.Invoke();

    /// <summary>Uma vez só, na thread da interface.</summary>
    static Surroundings()
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        void Tell() => dispatcher.BeginInvoke(() => Settling.Start(TimeSpan.FromMilliseconds(200), () => Changed?.Invoke()));
        SystemEvents.UserPreferenceChanged += (_, _) => Tell();
        SystemEvents.DisplaySettingsChanged += (_, _) => Tell();
    }
}

/// <summary>Algo marcado para daqui a pouco, que dá para desmarcar.</summary>
internal sealed class Later
{
    private DispatcherTimer? timer;

    public bool IsPending => timer is not null;

    public void Start(TimeSpan delay, Action action)
    {
        Cancel();
        DispatcherTimer mine = new(DispatcherPriority.Normal) { Interval = delay };
        mine.Tick += (_, _) =>
        {
            mine.Stop();
            if (timer != mine) return;
            timer = null;
            action();
        };
        timer = mine;
        mine.Start();
    }

    public void Cancel()
    {
        timer?.Stop();
        timer = null;
    }
}

internal static class Animate
{
    private static readonly IEasingFunction Smooth = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });

    /// <summary>O "mostrar animações" do Windows.</summary>
    public static bool IsOn => SystemParameters.ClientAreaAnimation;

    /// <summary>Leva a propriedade até o valor, de onde ela estiver. Com as animações desligadas, vai na hora.</summary>
    public static void To<T>(T target, DependencyProperty property, double value, double milliseconds) where T : DependencyObject, IAnimatable
    {
        if (milliseconds > 0 && IsOn)
        {
            target.BeginAnimation(property, new DoubleAnimation(value, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = Smooth });
            return;
        }
        target.BeginAnimation(property, null);
        target.SetValue(property, value);
    }

    private static readonly IEasingFunction Springy = Frozen(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 });

    public static void Spring<T>(T target, DependencyProperty property, double value, double milliseconds) where T : DependencyObject, IAnimatable
    {
        if (milliseconds <= 0 || !IsOn)
        {
            To(target, property, value, 0);
            return;
        }
        target.BeginAnimation(property, new DoubleAnimation(value, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = Springy });
    }

    public static void Slide(UIElement element, double from, double milliseconds = 320)
    {
        if (!IsOn) return;
        TranslateTransform place = new();
        element.RenderTransform = place;
        place.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = Smooth });
        Enter(element, milliseconds);
    }

    /// <summary>Entra aos poucos.</summary>
    public static T Enter<T>(T element, double milliseconds = 260) where T : UIElement
    {
        if (IsOn && milliseconds > 0) element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = Smooth });
        return element;
    }

    private static T Frozen<T>(T easing) where T : Freezable
    {
        easing.Freeze();
        return easing;
    }
}
