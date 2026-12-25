using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Rasante.App;

/// <summary>Uma janela por cima de tudo, só de desenho: o mouse passa por ela, e ela nunca tira o teclado do app em uso.</summary>
internal sealed class Overlay : Window
{
    private const int DoNotActivate = 3;

    /// <summary>Todas as do app, que nunca se fecham.</summary>
    private static readonly List<Overlay> All = [];

    private PixelRect? place;
    private bool takesClicks, takesFocus;

    public Overlay(Func<string> name, UIElement content)
    {
        Title = name();
        Surroundings.Changed += () => Title = name();
        Content = content;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        FontFamily = Ink.Text;
        UseLayoutRounding = true;
        Width = Height = 10;
        All.Add(this);
    }

    /// <summary>Que partes da janela estão pintadas agora. Sem dizer nada, conta ela toda.</summary>
    public Func<PixelRect, IEnumerable<PixelRect>> Painted { get; set; } = place => [place];

    /// <summary>Onde o Rasante está desenhando por cima da tela, em pixels. Só na thread da interface.</summary>
    public static IReadOnlyList<PixelRect> Drawn() =>
        [.. All.Where(overlay => overlay.IsVisible).SelectMany(overlay => overlay.place is { } place ? overlay.Painted(place) : [])];

    public nint Handle { get; private set; }

    /// <summary>Recebe cliques, sem virar a janela em uso.</summary>
    public bool TakesClicks { get => takesClicks; set { takesClicks = value; UpdateStyle(); } }

    /// <summary>Também recebe o teclado. Só enquanto a pessoa responde nela.</summary>
    public bool TakesFocus { get => takesFocus; set { takesFocus = value; UpdateStyle(); } }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(Handle)?.AddHook(Hook);
        UpdateStyle();
    }

    /// <summary>Uma janela fechada não abre de novo, e esta serve até o app sair.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel = true;
    }

    private void UpdateStyle()
    {
        if (Handle == 0) return;
        var style = Native.GetWindowLongPtrW(Handle, Native.ExStyle) & ~(nint)(Native.ExTransparent | Native.ExNoActivate) | Native.ExToolWindow;
        if (!takesClicks) style |= Native.ExTransparent;
        if (!takesFocus) style |= Native.ExNoActivate;
        Native.SetWindowLongPtrW(Handle, Native.ExStyle, style);
    }

    private nint Hook(nint window, int message, nint wide, nint @long, ref bool isHandled)
    {
        if (message != Native.MouseActivate || takesFocus) return 0;
        isHandled = true;
        return DoNotActivate;
    }

    /// <summary>Põe a janela neste lugar da tela, por cima das outras, e a mostra.</summary>
    public void ShowAt(PixelRect rect)
    {
        place = rect;
        if (Handle == 0) new WindowInteropHelper(this).EnsureHandle();
        Apply();
        if (IsVisible) return;
        Show();
        Apply();
    }

    /// <summary>Muda a janela de lugar sem passar na frente das outras, como a seta do cursor.</summary>
    public void MoveTo(PixelRect rect)
    {
        if (place == rect) return;
        place = rect;
        Apply(Native.KeepOrder);
    }

    /// <summary>
    /// Passar para um monitor com outro zoom muda o DPI no meio do caminho, e o WPF responde mudando o tamanho da janela. A segunda
    /// vez já encontra a janela no monitor certo.
    /// </summary>
    private void Apply(uint order = 0)
    {
        if (place is not { } rect || Handle == 0) return;
        for (var turn = 0; turn < 2; turn++)
        {
            Native.SetWindowPos(Handle, Native.Topmost, rect.X, rect.Y, rect.Width, rect.Height, Native.NoActivate | Native.NoOwnerOrder | order);
            if (Native.GetWindowRect(Handle, out var now) != 0 && now.Left == rect.X && now.Top == rect.Y && now.Right == rect.Right && now.Bottom == rect.Bottom) return;
        }
    }

    protected override void OnDpiChanged(DpiScale before, DpiScale after)
    {
        base.OnDpiChanged(before, after);
        Dispatcher.BeginInvoke(() => Apply(Native.KeepOrder));
    }
}
