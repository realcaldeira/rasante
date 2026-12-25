using System.ComponentModel;
using System.Diagnostics;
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
    private const double Wide = 540, HeaderHeight = Flight.Height, Side = 28;

    private readonly SettingsModel model;
    private readonly DispatcherTimer checking = new() { Interval = TimeSpan.FromSeconds(1) };
    /// <summary>Leva o que o modelo diz para cada peça da janela. Refeito junto com ela, quando o tema muda.</summary>
    private Action sync = () => { };
    private FrameworkElement? sheet;
    private Seascape? scene;
    private ScrollViewer? scroller;
    private int page;

    public SettingsWindow(SettingsModel model)
    {
        this.model = model;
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
        model.PlanUseBegan += ExplainPlanUse;
        model.Preferences.Changed += () => Dispatcher.BeginInvoke(() => sync());
        Surroundings.Changed += Build;
        Build();
    }

    /// <summary>Mostra a janela, na frente das outras.</summary>
    public void Present()
    {
        model.Refresh();
        model.RefreshAccounts();
        Fit();
        var isArriving = !IsVisible;
        Show();
        if (isArriving) scene?.Arrive();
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
        Title = Tr("Ajustes do Rasante", "Rasante Settings");
        if (new WindowInteropHelper(this).Handle is var handle && handle != 0) Native.DressFrame(handle, palette.IsDark);
        Background = palette.IsPlain ? palette.Page : Ink.Solid(Sea.Bottom(palette.IsDark));
        Foreground = palette.Text;
        sync = () => { };
        FrameworkElement[] pages = [Essentials(palette), Preferred(palette), Phrases(palette)];
        var header = Header(palette, pages);
        Grid stack = new();
        foreach (var (each, at) in pages.Select((each, at) => (each, at)))
        {
            each.VerticalAlignment = VerticalAlignment.Top;
            each.Visibility = at == page ? Visibility.Visible : Visibility.Hidden;
            stack.Children.Add(each);
        }
        Border body = new() { Padding = new(Side, 6, Side, 20), VerticalAlignment = VerticalAlignment.Top, Child = stack };
        body.SizeChanged += (_, _) => Fit();
        sheet = body;
        ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = body };
        scroller = scroll;
        ScrollMark mark = new(scroll, palette.Quiet);
        Border water = new() { Background = palette.Page };
        Grid root = new() { RowDefinitions = { new() { Height = new(HeaderHeight) }, new() }, Children = { header, water, scroll, mark } };
        Grid.SetRow(water, 1);
        Grid.SetRow(scroll, 1);
        Grid.SetRow(mark, 1);
        root.Visibility = WindowState == WindowState.Minimized ? Visibility.Hidden : Visibility.Visible;
        Content = root;
        sync();
    }

    private Grid Header(Palette palette, FrameworkElement[] pages)
    {
        var ink = Seascape.TextOver(palette.IsDark);
        Seascape sea = new(model.Level, palette.IsDark);
        scene = sea;
        TextBlock headline = new() { FontSize = 28, FontWeight = FontWeights.Bold, FontFamily = Ink.Title, Foreground = ink };
        TextBlock advice = new() { FontSize = 13.5, FontWeight = FontWeights.Medium, Foreground = ink, Margin = new(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
        StackPanel words = new() { Margin = new(Side, 38, 128, 0), VerticalAlignment = VerticalAlignment.Top, Children = { headline, advice } };
        Switch listening = new(Tr("Escuta", "Listening"), null, palette, isBig: true) { Margin = new(0, 44, Side, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        listening.Click += (_, _) =>
        {
            model.OnSwitch(listening.IsChecked == true);
            sync();
        };
        StackPanel frame = new()
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Children = { new CaptionButton(Tr("Minimizar", "Minimize"), Glyph.Minimize, false, ink, () => WindowState = WindowState.Minimized), new CaptionButton(Tr("Fechar", "Close"), Glyph.Close, true, ink, Close) },
        };
        WindowChrome.SetIsHitTestVisibleInChrome(frame, true);
        Choice tabs = new(Tr("Página", "Page"), new[] { Tr("Essencial", "Essentials"), Tr("Preferências", "Preferences"), Tr("O que dizer", "What to say") }
            .Select((title, at) => new Segment(title, "pagina", palette, () => Turn(pages, at)) { IsChecked = at == page }), palette) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(Side, 0, 0, 8) };
        sync += () =>
        {
            var state = model.State;
            if (headline.Text != "" && headline.Text != state.Headline && IsVisible) Animate.Enter(headline, 400);
            (headline.Text, advice.Text) = (state.Headline, state.Advice);
            sea.IsAwake = state.IsHearing;
            listening.Set(state.IsOn);
        };
        Grid header = new() { Background = Ink.Gone, Children = { sea, words, listening, tabs, frame } };
        header.MouseMove += (_, move) => sea.Follow(move.GetPosition(header).X);
        header.MouseLeave += (_, _) => sea.Follow(null);
        return header;
    }

    private void Turn(FrameworkElement[] pages, int next)
    {
        if (next == page) return;
        var from = next > page ? 40 : -40;
        pages[page].Visibility = Visibility.Hidden;
        page = next;
        pages[page].Visibility = Visibility.Visible;
        scroller?.ScrollToTop();
        Animate.Slide(pages[page], from);
    }

    private StackPanel Essentials(Palette palette) => new() { Children = { Needs(palette), Service(palette), Intelligence(palette) } };

    private StackPanel Preferred(Palette palette) => new() { Children = { Choices(palette) } };

    private StackPanel Phrases(Palette palette)
    {
        StackPanel examples = new() { Margin = new(0, 8, 0, 14) };
        string[] lines =
        [
            Tr("“Abre a Calculadora”", "“Open Calculator”"),
            Tr("“Clica em Salvar”", "“Click Save”"),
            Tr("“Coloca Ana Lima no nome e Recife na cidade”", "“Put Ana Lima in the name and Recife in the city”"),
            Tr("“Responde a Ana dizendo que mando amanhã, mas não envia”", "“Reply to Ana saying I'll send it tomorrow, but don't send it”"),
            Tr("“Onde fica o botão Continuar?”", "“Where is the Continue button?”"),
        ];
        foreach (var (line, at) in lines.Select((line, at) => (line, at)))
            examples.Children.Add(new TextBlock { Text = line, FontSize = 17, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap, Opacity = palette.IsPlain ? 1 : 1 - 0.055 * at, Margin = new(0, 0, 0, 7) });
        return new() { Children = { examples, Hints(palette) } };
    }

    // MARK: o que precisa estar certo

    private Border Needs(Palette palette)
    {
        StatusRow microphone = new(Glyph.MicrophoneOutline, Tr("Microfone", "Microphone"), palette);
        var plain = palette.Plain;
        var allow = microphone.Offer(Tr("Liberar…", "Allow…"), palette.Main, MicrophoneConsent.OpenSettings);

        // Na primeira vez, o reconhecimento de voz ainda precisa ser baixado.
        TextBlock progress = new() { TextWrapping = TextWrapping.Wrap };
        Meter meter = new(Tr("Baixando o reconhecimento de voz", "Downloading speech recognition"), palette) { Margin = new(0, 7, 0, 0) };
        TextButton retry = new(Tr("Tentar de novo", "Try again"), plain, () => model.RetryDownload()) { Margin = new(12, 0, 0, 0) };
        StackPanel lines = new() { VerticalAlignment = VerticalAlignment.Center, Children = { progress, meter } };
        Grid download = Columns(new GlyphView(Glyph.Download, 18, palette.Accent) { Margin = new(2, 0, 11, 0) }, lines, retry);
        var card = Card(palette, microphone, download);

        sync += () =>
        {
            var isDenied = model.IsMicrophoneDenied;
            microphone.Show(isDenied ? Tr("Sem permissão", "Not allowed") : model.MicrophoneName ?? Tr("Nenhum conectado", "None connected"), !isDenied && model.MicrophoneName is not null);
            Appear(allow, isDenied);

            Appear((UIElement)download.Parent, model.Download is not null || model.DownloadProblem is not null);
            progress.Text = model.DownloadProblem ?? ListeningState.DownloadLine(model.Download ?? 0);
            meter.Value = model.Download ?? 0;
            Appear(meter, model.DownloadProblem is null);
            Appear(retry, model.DownloadProblem is not null);
        };
        return card;
    }

    private void Connect()
    {
        var provider = model.Choice.Provider;
        new KeyDialog(this, provider, key => model.Connect(key, provider)).ShowDialog();
    }

    private void ExplainPlanUse()
    {
        new PlanDialog(this).ShowDialog();
        model.Preferences.KnowsPlanUse = true;
    }

    private Choice Service(Palette palette)
    {
        var options = Providers.All.Select(provider => (Provider: provider, Face: new Segment(provider.Name, "ia", palette, () => model.Choose(provider)))).ToArray();
        sync += () =>
        {
            foreach (var (provider, face) in options)
            {
                face.IsChecked = provider == model.Choice.Provider;
                face.IsMarked = model.AccountOf(provider) is AccountState.Browser or AccountState.Key;
                AutomationProperties.SetHelpText(face, face.IsMarked ? Tr("Conectado", "Connected") : "");
            }
        };
        return new(Tr("Inteligência artificial", "Artificial intelligence"), options.Select(option => option.Face), palette, isWide: true) { Margin = new(0, 12, 0, 12) };
    }

    private Border Intelligence(Palette palette)
    {
        ButtonLook plain = palette.Plain, main = palette.Main;
        StatusRow account = new(Glyph.Person, Tr("Conta", "Account"), palette);
        var enter = account.Offer("", main, () => { if (model.Choice.Provider == Provider.Gemini) Connect(); else model.EnterAccount(); });
        var cancel = account.Offer(Tr("Cancelar", "Cancel"), plain, model.CancelSignIn);
        var usage = account.Offer(Tr("Ver uso", "View usage"), plain, () => Process.Start(new ProcessStartInfo(AccountText.PlanUsage.AbsoluteUri) { UseShellExecute = true })?.Dispose());
        TextButton? more = null;
        more = account.Offer("", plain with { Mark = Glyph.More, Side = 8 }, () => PopupMenu.Open(more!, AccountLines()));
        AutomationProperties.SetName(more, Tr("Opções da conta", "Account options"));
        var choice = Pick(palette, Glyph.Spark, Tr("Modelo", "Model"), null, () => ModelMenu.Title(model.Choice, isDetailed: true), () => ModelMenu.Choices(model.Choice.Provider, model.Choice, model.Choose, isDetailed: true));
        var note = Small("", palette.Quiet);
        note.Margin = new(31, 0, 0, 0);
        var card = Card(palette, account, choice, new() { Children = { note } });
        sync += () =>
        {
            var (provider, state, isBusy) = (model.Choice.Provider, model.Account, model.IsSigningIn);
            account.Show(model.AccountDetail, state is AccountState.Checking || isBusy ? null : state != AccountState.None);
            enter.Title = AccountText.Enter(provider);
            Appear(enter, state == AccountState.None && !isBusy);
            Appear(cancel, isBusy);
            Appear(usage, provider == Provider.ChatGPT && state == AccountState.Browser && !isBusy);
            note.Text = AccountText.Note(provider, state);
        };
        return card;
    }

    private MenuLine[] AccountLines()
    {
        var (provider, state) = (model.Choice.Provider, model.Account);
        return
        [
            .. provider == Provider.ChatGPT && state == AccountState.Key ? [new(AccountText.Enter(provider), model.EnterAccount)] : (MenuLine[])[],
            new(state == AccountState.Key ? Tr("Trocar a chave…", "Change the key…") : Tr("Usar uma chave da API…", "Use an API key…"), Connect),
            .. state == AccountState.Key ? [new(Tr("Remover a chave", "Remove the key"), model.LeaveAccount)] : (MenuLine[])[],
            .. provider == Provider.ChatGPT && state == AccountState.Browser ? [new(Tr("Sair do ChatGPT", "Sign out of ChatGPT"), model.LeaveAccount)] : (MenuLine[])[],
            new(Tr("Conferir de novo", "Check again"), model.RefreshAccounts),
        ];
    }

    private Grid Pick(Palette palette, Glyph? glyph, string name, string? help, Func<string> read, Func<IEnumerable<MenuLine>> lines)
    {
        TextButton? pick = null;
        pick = new("", palette.Plain with { Height = 28, Radius = 14, Side = 12, Mark = Glyph.Down }, () => PopupMenu.Open(pick!, [.. lines()]));
        sync += () =>
        {
            pick.Title = read();
            AutomationProperties.SetName(pick, $"{name}: {pick.Title}");
        };
        return Columns(glyph is null ? null : new GlyphView(glyph, 18, palette.Accent) { Margin = new(2, 0, 11, 0) }, Named(name, help, palette), pick);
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

        static string NameOfPace(Pace pace) => pace switch { Pace.Quick => Tr("Na hora", "Right away"), Pace.Relaxed => Tr("Com uma pausa", "After a pause"), _ => Tr("Com calma", "Unhurried") };
        static string NameOf(Core.Language language) => language == Core.Language.English ? "English" : "Português (Brasil)";
        var pacing = Pick(palette, null, Tr("Agir depois que eu falo", "Act after I speak"), Tr("Se ele corta as suas frases, escolha um mais calmo.", "If it cuts you off, choose a slower one."),
            () => NameOfPace(saved.Pace), () => new[] { Pace.Quick, Pace.Relaxed, Pace.Calm }.Select(each => new MenuLine(NameOfPace(each), () => saved.Pace = each, each == saved.Pace)));
        var language = Pick(palette, null, Tr("Idioma (Language)", "Language"), null, () => NameOf(saved.Language), () => Languages.All.Select(each => new MenuLine(NameOf(each), () => saved.Language = each, each == saved.Language)));

        Switch start = new(Tr("Abrir ao ligar o PC", "Open when the PC starts"), null, palette);
        start.Click += (_, _) => model.SetOpensAtLogin(start.IsChecked == true);
        TextBlock problem = Small("", palette.Alert);
        StackPanel startName = new() { VerticalAlignment = VerticalAlignment.Center, Children = { Titled(Tr("Abrir ao ligar o PC", "Open when the PC starts")), problem } };
        sync += () =>
        {
            start.Set(model.OpensAtLogin);
            problem.Text = model.LoginProblem ?? "";
            Appear(problem, model.LoginProblem is not null);
        };

        return Card(palette,
            language,
            pacing,
            Toggle(Tr("Ver a tela", "See the screen"), Tr("Para o que não tem nome, como “clica no círculo azul”. Só nesses pedidos uma foto das telas vai para a IA, e a borda pisca em laranja.", "For things without a name, like “click the blue circle”. Only then does a picture of your screens go to the AI, and the border flashes orange."),
                () => saved.SeesScreen, value => saved.SeesScreen = value),
            Toggle(Tr("Só atender pelo nome", "Only answer to its name"), Tr("Comece com “Rasante”. Nos 10 segundos depois de um pedido, não precisa.", "Start with “Rasante”. For 10 seconds after a request, you don't need to."), () => saved.NeedsName, value => saved.NeedsName = value),
            Toggle(Tr("Mostrar o cursor", "Show the cursor"), Tr("Uma seta vai até o lugar antes de cada clique.", "An arrow moves to the spot before each click."), () => saved.ShowsCursor, value => saved.ShowsCursor = value),
            Toggle(Tr("Mostrar legendas", "Show captions"), Tr("O que ele ouviu e está fazendo. Avisos e perguntas aparecem sempre.", "What it heard and is doing. Alerts and questions always show."), () => saved.ShowsCaptions, value => saved.ShowsCaptions = value),
            Toggle(Tr("Mostrar “Ouvindo” no topo", "Show “Listening” at the top"), Tr("Uma etiqueta pequena no alto da tela. O mouse passa por ela.", "A small tag at the top of the screen. The mouse passes through it."), () => saved.ShowsTag, value => saved.ShowsTag = value),
            Columns(null, startName, start));
    }

    private Border Hints(Palette palette)
    {
        Grid Hint(Glyph glyph, string title, string how, UIElement? control = null) => Columns(new GlyphView(glyph, 18, palette.IsPlain ? palette.Text : Sea.Sun) { Margin = new(2, 0, 13, 0) }, Named(title, how, palette), control ?? new Border());
        TextButton edit = new(Tr("Abrir…", "Open…"), palette.Plain, () => new CommandDialog(this, model).ShowDialog());
        AutomationProperties.SetName(edit, Tr("Abrir rotinas e correções de voz", "Open routines and voice corrections"));
        return Card(palette,
            Hint(Glyph.Hand, Tr("Para interromper", "To interrupt"), Tr("Diga “para”, aperte Esc ou mexa o mouse. O Esc é o mais garantido.", "Say “stop”, press Esc or move the mouse. Esc is the surest.")),
            Hint(Glyph.Keyboard, Tr("Para escrever em vez de falar", "To type instead of talking"), Tr("Toque no Ctrl direito.", "Tap the right Ctrl key.")),
            Hint(Glyph.MicrophoneOutline, Tr("Para ligar e desligar", "To turn it on and off"), Tr("Clique no microfone, na bandeja, perto do relógio.", "Click the microphone in the system tray, near the clock.")),
            Hint(Glyph.Steps, Tr("Rotinas e correções", "Routines and corrections"), Tr("Junte vários passos num nome só, ou ensine um nome que ele ouve errado.", "Group steps under one name, or teach it a name it mishears."), edit));
    }

    // MARK: peças

    internal static void Appear(UIElement element, bool isShown) => element.Visibility = isShown ? Visibility.Visible : Visibility.Collapsed;

    internal static TextBlock Small(string text, Brush brush) => new() { Text = text, FontSize = 12, Foreground = brush, TextWrapping = TextWrapping.Wrap, Margin = new(0, 1, 0, 0) };

    internal static TextBlock Titled(string text) => new() { Text = text, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap };

    internal static StackPanel Named(string title, string? help, Palette palette)
    {
        StackPanel name = new() { VerticalAlignment = VerticalAlignment.Center, Children = { Titled(title) } };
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

    /// <summary>As linhas, com um risco entre uma e outra. O risco vai junto quando a linha some.</summary>
    internal static Border Card(Palette palette, params Grid[] rows)
    {
        StackPanel lines = new();
        foreach (var row in rows)
        {
            row.Margin = new(0, 9, 0, 9);
            DockPanel line = new();
            if (lines.Children.Count > 0)
            {
                Border divider = new() { Height = 1, Background = palette.Edge };
                DockPanel.SetDock(divider, Dock.Top);
                line.Children.Add(divider);
            }
            line.Children.Add(row);
            lines.Children.Add(line);
        }
        return new() { Child = lines };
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
            MinHeight = 30;
            GlyphView picture = new(glyph, 18, palette.Accent) { Margin = new(2, 0, 11, 0) };
            TextBlock title = new() { Text = name, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) };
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
            TextButton button = new(title, look, press) { Margin = new(8, 0, 0, 0) };
            actions.Children.Add(button);
            return button;
        }

        /// <param name="ready">null enquanto não se sabe.</param>
        public void Show(string text, bool? ready)
        {
            detail.Text = text;
            detail.Foreground = ready == false ? palette.Text : palette.Quiet;
            AutomationProperties.SetName(detail, $"{name}: {text}{ready switch { true => Tr(". Pronto", ". Ready"), false => Tr(". Falta resolver", ". Needs attention"), _ => "" }}");
            if (ready == isReady && (mark.Child is null) == ready is null) return;
            isReady = ready;
            mark.Child = ready switch
            {
                true => new GlyphView(Glyph.Done, 17, palette.Good, palette.IsPlain ? palette.Page : Sea.Night),
                false => new GlyphView(Glyph.Warning, 17, palette.Alert, palette.IsPlain ? palette.Page : Sea.Night),
                _ => null,
            };
            if (mark.Child is { } picture && IsVisible) Animate.Enter(picture);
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
