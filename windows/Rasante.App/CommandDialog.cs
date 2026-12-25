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
        plain = new(palette.Button, palette.Text, palette.ButtonEdge, palette.Text);
        main = new(palette.On, palette.KnobOn, palette.OnEdge, palette.Text);
        Title = "Rotinas e correções";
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
        SettingsWindow.ScrollMark mark = new(scroll, palette.OffEdge);
        StackPanel tabs = new() { Orientation = Orientation.Horizontal };
        foreach (var (title, page) in new[] { ("Rotinas", RoutinePage()), ("Correções de voz", CorrectionPage()) })
        {
            tabs.Children.Add(new Segment(title, "tipo", palette, () => Open(page)) { IsChecked = scroll.Content is null });
            scroll.Content ??= page;
        }
        void Open(StackPanel page)
        {
            if (scroll.Content == page) return;
            scroll.Content = page;
            scroll.ScrollToTop();
            message.Text = "";
        }
        var choice = Boxed(tabs);
        choice.HorizontalAlignment = HorizontalAlignment.Center;
        choice.Margin = new(0, 0, 0, 14);
        var footer = SettingsWindow.Columns(null, message, new TextButton("Concluir", plain, () => { }) { IsCancel = true });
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
        Native.DressFrame(new WindowInteropHelper(this).Handle, palette.IsDark);
    }

    private StackPanel RoutinePage()
    {
        var (name, nameBox) = Field("Nome da rotina");
        var (steps, stepsBox) = Field("Passos da rotina", lines: 92);
        var recent = model.Commands.Recent;
        TextButton reuse = new("Usar aberturas e rolagens recentes", plain, () => steps.Text = string.Join(Environment.NewLine, recent)) { IsEnabled = recent.Count > 0 };
        TextButton approve = new("Aprovar e salvar", main, () =>
        {
            if (!model.Commands.Add(new Routine(name.Text, steps.Text.ReplaceLineEndings("\n").Split('\n')), model.Parser))
            {
                Say("Use um nome novo e de 1 a 12 passos locais. Não inclua ditado nem atalhos.", palette.Alert);
                return;
            }
            name.Clear();
            steps.Clear();
            ShowSaved();
            Say("Rotina salva neste PC.", palette.Quiet);
        });
        reuse.HorizontalAlignment = HorizontalAlignment.Left;
        Loaded += (_, _) => name.Focus();
        return Page(Line("Diga “rotina” e o nome salvo. Revise cada passo antes de aprovar."), nameBox,
            Line("Um passo por linha. Ex.: Abre o Edge, Janela à esquerda, Clica em Favoritos, Rola para baixo."), stepsBox,
            SettingsWindow.Columns(null, reuse, approve), routines);
    }

    private StackPanel CorrectionPage()
    {
        WrapPanel apps = new();
        AutomationProperties.SetName(apps, "Aplicativo");
        var (spoken, spokenBox) = Field("Como o Rasante ouviu");
        var (label, labelBox) = Field("Nome exato do botão");
        TextButton save = new("Salvar correção", main, () =>
        {
            if (!model.Commands.Add(new LabelCorrection(app, spoken.Text.Trim(), label.Text.Trim())))
            {
                Say("Confira o app e os nomes. Não use ações sensíveis nem repita uma correção.", palette.Alert);
                return;
            }
            spoken.Clear();
            label.Clear();
            ShowSaved();
            Say("Correção salva neste PC.", palette.Quiet);
        }) { HorizontalAlignment = HorizontalAlignment.Right };
        IReadOnlyList<(string Id, string Name)>? listed = null;
        Activated += async (_, _) =>
        {
            var open = await model.OpenApps();
            if (listed is not null && open.SequenceEqual(listed)) return;
            listed = open;
            if (open.All(one => one.Id != app)) app = "";
            apps.Children.Clear();
            foreach (var (id, name) in open) apps.Children.Add(new Segment(name, "app", palette, () => app = id) { IsChecked = id == app });
            if (open.Count == 0) apps.Children.Add(SettingsWindow.Small("Nenhum app aberto.", palette.Quiet));
        };
        var choice = Boxed(apps);
        choice.Margin = new(0, 0, 0, 10);
        return Page(Line("Escolha um app aberto. Ao ouvir “clica em” e o nome corrigido, o Rasante confere o botão e pergunta antes de agir."),
            SettingsWindow.Small("Aplicativo", palette.Quiet), choice, spokenBox, labelBox, save, corrections);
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
        TextButton button = new("Remover", plain, () =>
        {
            remove();
            ShowSaved();
        });
        AutomationProperties.SetName(button, $"Remover {title}");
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
        new() { Child = options, Background = palette.Card, BorderBrush = palette.Edge, BorderThickness = new(1), CornerRadius = new(7), Padding = new(2) };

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
        Border box = new()
        {
            Child = new Grid { Children = { hint, field } }, Background = palette.Button, BorderBrush = palette.ButtonEdge, BorderThickness = new(1), CornerRadius = new(5),
            Padding = new(8, 5, 8, 5), Margin = new(0, 0, 0, 10),
        };
        field.IsKeyboardFocusedChanged += (_, _) => box.BorderBrush = field.IsKeyboardFocused ? palette.OnEdge : palette.ButtonEdge;
        return (field, box);
    }
}
