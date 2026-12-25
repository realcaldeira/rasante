using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Rasante.Core;

namespace Rasante.App;

internal sealed class KeyDialog : SmallDialog
{
    private readonly PasswordBox field;
    private readonly TextButton accept;
    private readonly TextBlock message;
    private readonly KeyGuide guide;
    private bool isChecking;

    public KeyDialog(Window? owner, Provider provider, Func<string, Task<string?>> connect) : base(owner, Tr($"Conectar o {provider.Name}", $"Connect {provider.Name}"))
    {
        guide = AccountText.Guide(provider);
        field = new()
        {
            FontSize = 14, BorderThickness = new(0), Background = Ink.Gone, Foreground = palette.Text, CaretBrush = palette.Text, SelectionBrush = Ink.Orange, Padding = new(0, 2, 0, 2),
        };
        AutomationProperties.SetName(field, Tr($"Chave do {provider.Name}", $"{provider.Name} key"));
        message = Line(guide.Note, palette.Quiet, 16);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        accept = new(Tr("Conectar", "Connect"), main, () => Connect(connect)) { IsDefault = true, IsEnabled = false, Margin = new(0, 0, 8, 0) };
        TextButton refuse = new(Tr("Cancelar", "Cancel"), plain, () => { }) { IsCancel = true };
        field.PasswordChanged += (_, _) =>
        {
            Allow();
            (message.Text, message.Foreground) = (guide.Note, palette.Quiet);
        };
        InputBox box = new(field, field, palette) { Margin = new(0, 8, 0, 0) };
        TextButton open = new(Tr($"Abrir o {guide.Place}", $"Open {guide.Place}"), plain, () => Process.Start(new ProcessStartInfo(guide.Page.AbsoluteUri) { UseShellExecute = true })?.Dispose())
        {
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 8, 0, 0),
        };
        Content = new StackPanel
        {
            Margin = new(20),
            Children =
            {
                Step(1, guide.Entry, open), Step(2, Tr("Crie uma chave de API e copie.", "Create an API key and copy it.")), Step(3, Tr("Cole a chave aqui.", "Paste the key here."), box),
                message, Buttons(accept, refuse),
            },
        };
        Loaded += (_, _) => field.Focus();
    }

    private void Allow() => accept.IsEnabled = !isChecking && field.SecurePassword.Length > 0;

    private Grid Step(int number, string text, UIElement? below = null)
    {
        StackPanel words = new() { Children = { new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap } } };
        if (below is not null) words.Children.Add(below);
        words.Margin = new(0, 2, 0, 0);
        TextBlock figure = new() { Text = $"{number}", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = palette.OnText, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Border mark = new() { Child = figure, Background = palette.On, Width = 24, Height = 24, CornerRadius = new(12), Margin = new(0, 0, 11, 0), VerticalAlignment = VerticalAlignment.Top };
        Grid.SetColumn(words, 1);
        return new() { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() }, Margin = new(0, 0, 0, 14), Children = { mark, words } };
    }

    private async void Connect(Func<string, Task<string?>> connect)
    {
        var key = KeyCheck.Cleaned(field.Password);
        if (isChecking || key == "") return;
        isChecking = true;
        Allow();
        (message.Text, message.Foreground) = (Tr("Conferindo a chave…", "Checking the key…"), palette.Quiet);
        var problem = await connect(key);
        isChecking = false;
        if (!IsLoaded) return;
        if (problem is null)
        {
            DialogResult = true;
            return;
        }
        (message.Text, message.Foreground) = (problem, palette.Alert);
        Allow();
    }
}
