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

/// <summary>As cores das janelas comuns, claras, escuras ou as do alto contraste.</summary>
internal sealed record Palette(Brush Page, Brush Card, Brush Edge, Brush Text, Brush Quiet, Brush Button, Brush ButtonEdge,
    Brush On, Brush OnEdge, Brush Knob, Brush KnobOn, Brush OffEdge, Brush Good, Brush Alert, bool IsDark)
{
    public static Palette Now()
    {
        if (Ink.IsHighContrast)
        {
            Brush page = SystemColors.WindowBrush, text = SystemColors.WindowTextBrush, chosen = SystemColors.HighlightBrush;
            return new(page, page, text, text, text, SystemColors.ControlBrush, SystemColors.ControlTextBrush,
                chosen, text, text, SystemColors.HighlightTextBrush, text, text, text, IsDark: false);
        }
        static Brush Of(uint rgb) => Ink.Solid((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return Ink.IsDark
            ? new(Of(0x202020), Of(0x2B2B2B), Of(0x3A3A3A), Of(0xFFFFFF), Of(0xC8C8C8), Of(0x373737), Of(0x454545),
                Ink.Orange, Ink.Orange, Of(0xCFCFCF), Ink.OnOrange, Of(0x9E9E9E), Of(0x32D158), Ink.Orange, IsDark: true)
            : new(Of(0xF3F3F3), Of(0xFCFCFC), Of(0xE3E3E3), Of(0x1B1B1B), Of(0x5F5F5F), Of(0xFFFFFF), Of(0xCCCCCC),
                Ink.Orange, Of(0xB85A00), Of(0x5D5D5D), Ink.OnOrange, Of(0x868686), Of(0x1F9D43), Of(0xC25E00), IsDark: false);
    }
}

/// <summary>Avisa quando mudam o tema, o contraste ou os monitores.</summary>
internal static class Surroundings
{
    public static event Action? Changed;

    /// <summary>Uma troca de tema chega como uma rajada de avisos.</summary>
    private static readonly Later Settling = new();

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
