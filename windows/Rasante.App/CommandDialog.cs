using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Rasante.Core;

namespace Rasante.App;

internal sealed class CommandDialog : Window
{
    private readonly SettingsModel model;
    private readonly Palette palette = Palette.Now();
    private readonly ButtonLook plain, main;
    private readonly TextBlock message;
    private readonly Border routines = new(), corrections = new();
    private string app = "";

    public CommandDialog(Window owner, SettingsModel model)
    {
        this.model = model;
        (plain, main) = (palette.Plain, palette.Main);
        Title = Tr("Rotinas e correções", "Routines and corrections");
        Owner = owner;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = Ink.Text;
        FontSize = 14;
        UseLayoutRounding = true;
        Background = palette.Page;
        Foreground = palette.Text;

        message = SettingsWindow.Small("", palette.Quiet);
        message.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        SettingsWindow.ScrollMark mark = new(scroll, palette.Quiet);
        List<Segment> tabs = [];
        foreach (var (title, page) in new[] { (Tr("Rotinas", "Routines"), RoutinePage()), (Tr("Correções de voz", "Voice corrections"), CorrectionPage()) })
        {
            tabs.Add(new Segment(title, "tipo", palette, () => Open(page)) { IsChecked = scroll.Content is null });
            scroll.Content ??= page;
        }
        void Open(StackPanel page)
        {
            if (scroll.Content == page) return;
            scroll.Content = page;
            scroll.ScrollToTop();
            message.Text = "";
            Animate.Enter(page);
        }
        Choice choice = new(Tr("Tipo", "Kind"), tabs, palette) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 14) };
        var footer = SettingsWindow.Columns(null, message, new TextButton(Tr("Concluir", "Done"), plain, () => { }) { IsCancel = true });
        footer.Margin = new(0, 14, 0, 0);
        Grid.SetRow(scroll, 1);
        Grid.SetRow(mark, 1);
        Grid.SetRow(footer, 2);
        Content = new Grid
        {
            Width = 460, Height = 440, Margin = new(20),
            RowDefinitions = { new() { Height = GridLength.Auto }, new(), new() { Height = GridLength.Auto } },
            Children = { choice, scroll, mark, footer },
        };
        ShowSaved();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.DressFrame(new WindowInteropHelper(this).Handle, palette.HasDarkFrame);
    }

    private StackPanel RoutinePage()
    {
        var (name, nameBox) = Field(Tr("Nome da rotina", "Routine name"));
        var (steps, stepsBox) = Field(Tr("Passos da rotina", "Routine steps"), lines: 92);
        var recent = model.Commands.Recent;
        TextButton reuse = new(Tr("Usar aberturas e rolagens recentes", "Use recent openings and scrolls"), plain, () => steps.Text = string.Join(Environment.NewLine, recent)) { IsEnabled = recent.Count > 0 };
        TextButton approve = new(Tr("Aprovar e salvar", "Approve and save"), main, () =>
        {
            if (!model.Commands.Add(new Routine(name.Text, steps.Text.ReplaceLineEndings("\n").Split('\n')), model.Parser))
            {
                Say(Tr("Use um nome novo e de 1 a 12 passos locais. Não inclua ditado nem atalhos.", "Use a new name and 1 to 12 local steps. Leave out dictation and shortcuts."), palette.Alert);
                return;
            }
            name.Clear();
            steps.Clear();
            ShowSaved();
            Say(Tr("Rotina salva neste PC.", "Routine saved on this PC."), palette.Quiet);
        });
        reuse.HorizontalAlignment = HorizontalAlignment.Left;
        Loaded += (_, _) => name.Focus();
        return Page(Line(Tr("Diga “rotina” e o nome salvo. Revise cada passo antes de aprovar.", "Say “routine” and the saved name. Review each step before you approve it.")), nameBox,
            Line(Tr("Um passo por linha. Ex.: Abre o Edge, Janela à esquerda, Clica em Favoritos, Rola para baixo.", "One step per line. E.g.: Open Edge, Window left, Click Favorites, Scroll down.")), stepsBox,
            SettingsWindow.Columns(null, reuse, approve), routines);
    }

    private StackPanel CorrectionPage()
    {
        WrapPanel apps = new();
        AutomationProperties.SetName(apps, Tr("Aplicativo", "App"));
        var (spoken, spokenBox) = Field(Tr("Como o Rasante ouviu", "What Rasante heard"));
        var (label, labelBox) = Field(Tr("Nome exato do botão", "Exact button name"));
        TextButton save = new(Tr("Salvar correção", "Save correction"), main, () =>
        {
            if (!model.Commands.Add(new LabelCorrection(app, spoken.Text.Trim(), label.Text.Trim())))
            {
                Say(Tr("Confira o app e os nomes. Não use ações sensíveis nem repita uma correção.", "Check the app and the names. Don't use sensitive actions or repeat a correction."), palette.Alert);
                return;
            }
            spoken.Clear();
            label.Clear();
            ShowSaved();
            Say(Tr("Correção salva neste PC.", "Correction saved on this PC."), palette.Quiet);
        }) { HorizontalAlignment = HorizontalAlignment.Right };
        IReadOnlyList<(string Id, string Name)>? listed = null;
        Activated += async (_, _) =>
        {
            var open = await model.OpenApps();
            if (listed is not null && open.SequenceEqual(listed)) return;
            listed = open;
            if (open.All(one => one.Id != app)) app = "";
            apps.Children.Clear();
            foreach (var (id, name) in open) apps.Children.Add(new Segment(name, "app", palette, () => app = id, isAlone: true) { IsChecked = id == app });
            if (open.Count > 0) return;
            var nothing = SettingsWindow.Small(Tr("Nenhum app aberto.", "No open apps."), palette.Quiet);
            nothing.Margin = new(12, 6, 12, 6);
            apps.Children.Add(nothing);
        };
        var choice = Boxed(apps);
        choice.Margin = new(0, 0, 0, 10);
        return Page(Line(Tr("Escolha um app aberto. Ao ouvir “clica em” e o nome corrigido, o Rasante confere o botão e pergunta antes de agir.", "Choose an open app. When it hears “click” and the corrected name, Rasante checks the button and asks before acting.")),
            SettingsWindow.Small(Tr("Aplicativo", "App"), palette.Quiet), choice, spokenBox, labelBox, save, corrections);
    }

    private void ShowSaved()
    {
        Fill(routines, model.Commands.Routines.Select(routine => Saved(routine.Name, string.Join(" → ", routine.Commands), () => model.Commands.Remove(routine))));
        Fill(corrections, model.Commands.Corrections.Select(correction => Saved($"{correction.Spoken} → {correction.Label}", correction.AppId, () => model.Commands.Remove(correction))));
    }

    private void Fill(Border place, IEnumerable<Grid> rows)
    {
        Grid[] all = [.. rows];
        place.Child = all.Length > 0 ? SettingsWindow.Card(palette, all) : null;
    }

    private Grid Saved(string title, string help, Action remove)
    {
        TextButton button = new(Tr("Remover", "Remove"), plain, () =>
        {
            remove();
            ShowSaved();
        });
        AutomationProperties.SetName(button, Tr($"Remover {title}", $"Remove {title}"));
        return SettingsWindow.Columns(null, SettingsWindow.Named(title, help, palette), button);
    }

    private void Say(string text, Brush brush)
    {
        (message.Text, message.Foreground) = (text, brush);
        UIElementAutomationPeer.CreatePeerForElement(message)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private static StackPanel Page(params UIElement[] parts)
    {
        StackPanel page = new() { Margin = new(4, 4, 12, 4) };
        foreach (var part in parts) page.Children.Add(part);
        if (parts[^1] is FrameworkElement last) last.Margin = new(0, 14, 0, 0);
        return page;
    }

    private static TextBlock Line(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 10) };

    private Border Boxed(Panel options) =>
        new() { Child = options, Background = palette.Track, BorderBrush = palette.Edge, BorderThickness = new(palette.IsPlain ? 1 : 0), CornerRadius = new(18), Padding = new(3) };

    private (TextBox Field, Border Box) Field(string name, double? lines = null)
    {
        TextBox field = new()
        {
            FontSize = 14, BorderThickness = new(0), Background = Ink.Gone, Foreground = palette.Text, CaretBrush = palette.Text, SelectionBrush = Ink.Orange, Padding = new(0, 2, 0, 2),
        };
        if (lines is { } height)
        {
            (field.Height, field.AcceptsReturn, field.TextWrapping) = (height, true, TextWrapping.Wrap);
            field.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        }
        AutomationProperties.SetName(field, name);
        TextBlock hint = new() { Text = name, Foreground = palette.Quiet, IsHitTestVisible = false, Margin = new(2, 2, 0, 0) };
        field.TextChanged += (_, _) => SettingsWindow.Appear(hint, field.Text == "");
        return (field, new InputBox(new Grid { Children = { hint, field } }, field, palette) { Margin = new(0, 0, 0, 10) });
    }
}
