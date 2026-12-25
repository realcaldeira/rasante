using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Rasante.Core;

namespace Rasante.App;

/// <summary>A janela de Ajustes. Fechar só a esconde: o app continua na bandeja.</summary>
public sealed class SettingsWindow : Window
{
    private const double Wide = 520, HeaderHeight = 220;

    private readonly SettingsModel model;
    private readonly DispatcherTimer checking = new() { Interval = TimeSpan.FromSeconds(1) };
    /// <summary>Leva o que o modelo diz para cada peça da janela. Refeito junto com ela, quando o tema muda.</summary>
    private Action sync = () => { };
    private FrameworkElement? sheet;

    public SettingsWindow(SettingsModel model)
    {
        this.model = model;
        Title = "Ajustes do Rasante";
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = Wide;
        FontFamily = Ink.Text;
        FontSize = 14;
        UseLayoutRounding = true;
        // O desenho do topo vai até a borda, por baixo dos botões da janela. O fio de vidro embaixo mantém a sombra e os cantos do Windows.
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 40, ResizeBorderThickness = new(0), GlassFrameThickness = new(0, 0, 0, 1), CornerRadius = new(0), UseAeroCaptionButtons = false,
        });
        checking.Tick += (_, _) => model.Refresh();
        IsVisibleChanged += (_, _) => checking.IsEnabled = IsVisible;
        model.Changed += () => sync();
        model.Preferences.Changed += () => Dispatcher.BeginInvoke(() => sync());
        Surroundings.Changed += Build;
        Build();
    }

    /// <summary>Mostra a janela, na frente das outras.</summary>
    public void Present()
    {
        model.Refresh();
        model.RefreshAccount();
        Fit();
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Native.BringToFront(new WindowInteropHelper(this).Handle);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.DressFrame(new WindowInteropHelper(this).Handle, Ink.IsDark);
    }

    /// <summary>Minimizada, a janela ainda conta como à vista, e a água seguiria se mexendo à toa.</summary>
    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (Content is UIElement root) root.Visibility = WindowState == WindowState.Minimized ? Visibility.Hidden : Visibility.Visible;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        e.Cancel = true;
        Hide();
    }

    /// <summary>A altura do que há dentro, até onde a tela deixa. O que passar disso rola.</summary>
    private void Fit()
    {
        if (sheet is null) return;
        if (!sheet.IsArrangeValid || sheet.ActualHeight == 0) sheet.Measure(new(Wide, double.PositiveInfinity));
        var needed = sheet.ActualHeight > 0 ? sheet.ActualHeight : sheet.DesiredSize.Height;
        var handle = new WindowInteropHelper(this).Handle;
        var (x, y) = Native.Mouse;
        var room = (handle == 0 ? Native.ScreenAt(x, y) : Native.ScreenOf(handle)).Room;
        Height = Math.Min(HeaderHeight + needed, room.Height - 16);
    }

    private void Build()
    {
        var palette = Palette.Now();
        if (new WindowInteropHelper(this).Handle is var handle && handle != 0) Native.DressFrame(handle, palette.IsDark);
        Background = palette.Page;
        Foreground = palette.Text;
        sync = () => { };
        var header = Header(palette);
        StackPanel groups = new() { Children = { Needs(palette), Choices(palette), Hints(palette) } };
        Border body = new() { Padding = new(20, 20, 20, 8), Child = groups };
        body.SizeChanged += (_, _) => Fit();
        sheet = body;
        ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = body };
        ScrollMark mark = new(scroll, palette.OffEdge);
        Grid root = new() { RowDefinitions = { new() { Height = new(HeaderHeight) }, new() }, Children = { header, scroll, mark } };
        Grid.SetRow(scroll, 1);
        Grid.SetRow(mark, 1);
        Content = root;
        sync();
    }

    private Grid Header(Palette palette)
    {
        var ink = Horizon.TextOver(palette.IsDark);
        Horizon horizon = new(model.Level, palette.IsDark);
        TextBlock headline = new() { FontSize = 28, FontWeight = FontWeights.SemiBold, FontFamily = Ink.Title, Foreground = ink };
        TextBlock advice = new() { FontSize = 13, Foreground = ink, Opacity = Ink.IsHighContrast ? 1 : 0.85, Margin = new(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
        StackPanel words = new() { Margin = new(28, 40, 124, 0), VerticalAlignment = VerticalAlignment.Top, Children = { headline, advice } };
        Switch listening = new("Escuta", null, palette, isBig: true) { Margin = new(0, 44, 28, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        listening.Click += (_, _) =>
        {
            model.OnSwitch(listening.IsChecked == true);
            sync();
        };
        StackPanel frame = new()
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Children = { new CaptionButton("Minimizar", Glyph.Minimize, false, ink, () => WindowState = WindowState.Minimized), new CaptionButton("Fechar", Glyph.Close, true, ink, Close) },
        };
        WindowChrome.SetIsHitTestVisibleInChrome(frame, true);
        sync += () =>
        {
            var state = model.State;
            (headline.Text, advice.Text) = (state.Headline, state.Advice);
            horizon.IsHearing = state.IsHearing;
            listening.Set(state.IsOn);
        };
        return new() { Children = { horizon, words, listening, frame } };
    }

    // MARK: o que precisa estar certo

    private Border Needs(Palette palette)
    {
        StatusRow microphone = new(Glyph.MicrophoneOutline, "Microfone", palette), account = new(Glyph.Person, "Conta da IA", palette);
        ButtonLook plain = new(palette.Button, palette.Text, palette.ButtonEdge, palette.Text), main = new(palette.On, palette.KnobOn, palette.OnEdge, palette.Text);
        var allow = microphone.Offer("Liberar…", plain, MicrophoneConsent.OpenSettings);
        var enter = account.Offer("Entrar", main, model.EnterAccount);
        var add = account.Offer("Usar uma chave…", plain, EditKey);
        var change = account.Offer("Trocar…", plain, EditKey);
        var forget = account.Offer("Remover", plain, model.ForgetKey);
        AutomationProperties.SetName(change, "Trocar a chave");
        AutomationProperties.SetName(forget, "Remover a chave");

        // Na primeira vez, o reconhecimento de voz ainda precisa ser baixado.
        TextBlock progress = new() { TextWrapping = TextWrapping.Wrap };
        Meter meter = new("Baixando o reconhecimento de voz", palette) { Margin = new(0, 7, 0, 0) };
        TextButton retry = new("Tentar de novo", plain, () => model.RetryDownload()) { Margin = new(12, 0, 0, 0) };
        StackPanel lines = new() { VerticalAlignment = VerticalAlignment.Center, Children = { progress, meter } };
        Grid download = Columns(new GlyphView(Glyph.Download, 18, palette.Text) { Margin = new(0, 0, 10, 0) }, lines, retry);
        var card = Card(palette, microphone, download, account);

        sync += () =>
        {
            var isDenied = model.IsMicrophoneDenied;
            microphone.Show(isDenied ? "Sem permissão" : model.MicrophoneName ?? "Nenhum conectado", !isDenied && model.MicrophoneName is not null);
            Appear(allow, isDenied);

            var state = model.Account;
            account.Show(model.AccountDetail, state is AccountState.Checking || model.IsSigningIn ? null : state != AccountState.None);
            Appear(enter, state == AccountState.None && !model.IsSigningIn && model.SignIn is not null);
            Appear(add, state is AccountState.None or AccountState.Browser);
            Appear(change, state == AccountState.Key);
            Appear(forget, state == AccountState.Key);

            Appear((UIElement)download.Parent, model.Download is not null || model.DownloadProblem is not null);
            progress.Text = model.DownloadProblem ?? ListeningState.DownloadLine(model.Download ?? 0);
            meter.Value = model.Download ?? 0;
            Appear(meter, model.DownloadProblem is null);
            Appear(retry, model.DownloadProblem is not null);
        };
        return card;
    }

    private void EditKey()
    {
        if (new KeyDialog(this, model.SaveKey).ShowDialog() == true) model.RefreshAccount();
    }

    // MARK: escolhas

    private Border Choices(Palette palette)
    {
        var saved = model.Preferences;
        Grid Toggle(string title, string? help, Func<bool> read, Action<bool> write)
        {
            Switch toggle = new(title, help, palette);
            toggle.Click += (_, _) => write(toggle.IsChecked == true);
            sync += () => toggle.Set(read());
            return Columns(null, Named(title, help, palette), toggle);
        }

        StackPanel options = new() { Orientation = Orientation.Horizontal };
        foreach (var (pace, title) in new[] { (Pace.Quick, "Na hora"), (Pace.Relaxed, "Com uma pausa"), (Pace.Calm, "Com calma") })
        {
            Segment option = new(title, "ritmo", palette, () => saved.Pace = pace);
            options.Children.Add(option);
            sync += () => option.IsChecked = saved.Pace == pace;
        }
        Border pacing = new() { Child = options, Background = palette.Page, BorderBrush = palette.Edge, BorderThickness = new(1), CornerRadius = new(7), Padding = new(2), VerticalAlignment = VerticalAlignment.Center };

        Switch start = new("Abrir ao ligar o PC", null, palette);
        start.Click += (_, _) => model.SetOpensAtLogin(start.IsChecked == true);
        TextBlock problem = Small("", palette.Alert);
        StackPanel startName = new() { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = "Abrir ao ligar o PC" }, problem } };
        sync += () =>
        {
            start.Set(model.OpensAtLogin);
            problem.Text = model.LoginProblem ?? "";
            Appear(problem, model.LoginProblem is not null);
        };

        return Card(palette,
            Toggle("Ver a tela", "Para o que não tem nome, como “clica no círculo azul”. Só nesses pedidos uma foto das telas vai para a IA, e a borda pisca em laranja.",
                () => saved.SeesScreen, value => saved.SeesScreen = value),
            Toggle("Só atender pelo nome", "Comece com “Rasante”. Nos 10 segundos depois de um pedido, não precisa.", () => saved.NeedsName, value => saved.NeedsName = value),
            Toggle("Mostrar o cursor", "Uma seta vai até o lugar antes de cada clique.", () => saved.ShowsCursor, value => saved.ShowsCursor = value),
            Toggle("Mostrar legendas", "O que ele ouviu e está fazendo. Avisos e perguntas aparecem sempre.", () => saved.ShowsCaptions, value => saved.ShowsCaptions = value),
            Toggle("Mostrar “Ouvindo” no topo", "Uma etiqueta pequena no alto da tela. O mouse passa por ela.", () => saved.ShowsTag, value => saved.ShowsTag = value),
            Columns(null, Named("Agir depois que eu falo", "Se ele corta as suas frases, escolha um mais calmo.", palette), pacing),
            Columns(null, startName, start));
    }

    private Border Hints(Palette palette)
    {
        Grid Hint(string title, string how) => Columns(null, new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center },
            new TextBlock { Text = how, Foreground = palette.Quiet, TextWrapping = TextWrapping.Wrap, MaxWidth = 300, TextAlignment = TextAlignment.Right });
        TextButton edit = new("Editar…", new(palette.Button, palette.Text, palette.ButtonEdge, palette.Text), () => new CommandDialog(this, model).ShowDialog());
        AutomationProperties.SetName(edit, "Editar rotinas e correções de voz");
        return Card(palette,
            Hint("Interromper", "diga “para”, aperte Esc ou mexa o mouse"),
            Hint("Escrever um pedido", "toque no Ctrl direito"),
            Hint("Ligar e desligar", "clique no microfone, na bandeja"),
            Columns(null, Named("Rotinas e correções de voz", "Diga “rotina” e o nome salvo.", palette), edit));
    }

    // MARK: peças

    internal static void Appear(UIElement element, bool isShown) => element.Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;

    internal static TextBlock Small(string text, Brush brush) => new() { Text = text, FontSize = 12, Foreground = brush, TextWrapping = TextWrapping.Wrap, Margin = new(0, 1, 0, 0) };

    internal static StackPanel Named(string title, string? help, Palette palette)
    {
        StackPanel name = new() { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap } } };
        if (help is not null) name.Children.Add(Small(help, palette.Quiet));
        return name;
    }

    /// <summary>Um desenho, o nome, que ocupa a sobra, e o controle.</summary>
    internal static Grid Columns(UIElement? picture, UIElement name, UIElement control)
    {
        Grid row = new() { ColumnDefinitions = { new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto } }, Children = { name, control } };
        if (picture is not null) row.Children.Add(picture);
        Grid.SetColumn(name, 1);
        Grid.SetColumn(control, 2);
        if (name is FrameworkElement { Margin: var margin } words) words.Margin = margin with { Right = 16 };
        return row;
    }

    /// <summary>As linhas num cartão, com um risco entre uma e outra. O risco vai junto quando a linha some.</summary>
    internal static Border Card(Palette palette, params Grid[] rows)
    {
        StackPanel lines = new();
        foreach (var row in rows)
        {
            row.Margin = new(14, 8, 14, 8);
            row.MinHeight = 26;
            DockPanel line = new();
            if (lines.Children.Count > 0)
            {
                Border divider = new() { Height = 1, Background = palette.Edge, Margin = new(14, 0, 14, 0) };
                DockPanel.SetDock(divider, Dock.Top);
                line.Children.Add(divider);
            }
            line.Children.Add(row);
            lines.Children.Add(line);
        }
        return new() { Child = lines, Background = palette.Card, BorderBrush = palette.Edge, BorderThickness = new(1), CornerRadius = new(8), Margin = new(0, 0, 0, 12) };
    }

    /// <summary>Uma coisa de que o Rasante precisa. Quando falta, o botão que resolve fica na mesma linha.</summary>
    private sealed class StatusRow : Grid
    {
        private readonly string name;
        private readonly Palette palette;
        private readonly TextBlock detail = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Right };
        private readonly Border mark = new() { Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        private readonly StackPanel actions = new() { Orientation = Orientation.Horizontal };
        private bool? isReady;

        public StatusRow(Glyph glyph, string name, Palette palette)
        {
            (this.name, this.palette) = (name, palette);
            GlyphView picture = new(glyph, 18, palette.Text) { Margin = new(0, 0, 10, 0) };
            TextBlock title = new() { Text = name, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
            UIElement[] parts = [picture, title, detail, mark, actions];
            for (var at = 0; at < parts.Length; at++)
            {
                // Quem cede espaço é o detalhe: o nome de um microfone pode ser comprido.
                ColumnDefinitions.Add(new() { Width = at == 2 ? new(1, GridUnitType.Star) : GridLength.Auto });
                SetColumn(parts[at], at);
                Children.Add(parts[at]);
            }
        }

        public TextButton Offer(string title, ButtonLook look, Action press)
        {
            TextButton button = new(title, look with { Height = 28 }, press) { Margin = new(8, 0, 0, 0) };
            actions.Children.Add(button);
            return button;
        }

        /// <param name="ready">null enquanto não se sabe.</param>
        public void Show(string text, bool? ready)
        {
            detail.Text = text;
            detail.Foreground = ready == false ? palette.Text : palette.Quiet;
            AutomationProperties.SetName(detail, $"{name}: {text}{ready switch { true => ". Pronto", false => ". Falta resolver", _ => "" }}");
            if (ready == isReady && (mark.Child is null) == ready is null) return;
            isReady = ready;
            mark.Child = ready switch
            {
                true => new GlyphView(Glyph.Done, 17, palette.Good, palette.Card),
                false => new GlyphView(Glyph.Warning, 17, palette.Alert, palette.Card),
                _ => null,
            };
        }
    }

    /// <summary>Numa tela baixa a janela rola, e este risco mostra onde se está. Só aparece quando há o que rolar.</summary>
    internal sealed class ScrollMark : FrameworkElement
    {
        private readonly ScrollViewer scroll;
        private readonly Brush brush;

        public ScrollMark(ScrollViewer scroll, Brush brush)
        {
            (this.scroll, this.brush) = (scroll, brush);
            IsHitTestVisible = false;
            Width = 8;
            HorizontalAlignment = HorizontalAlignment.Right;
            scroll.ScrollChanged += (_, _) => InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            if (scroll.ScrollableHeight < 1 || scroll.ExtentHeight <= 0) return;
            double track = ActualHeight - 8, tall = Math.Max(24, track * scroll.ViewportHeight / scroll.ExtentHeight);
            context.DrawRoundedRectangle(brush, null, new(2, 4 + (track - tall) * scroll.VerticalOffset / scroll.ScrollableHeight, 3, tall), 1.5, 1.5);
        }
    }
}
