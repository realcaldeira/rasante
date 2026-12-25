using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Rasante.App;

/// <summary>A caixa para colar a chave da API. Fecha sozinha quando a chave foi guardada.</summary>
internal sealed class KeyDialog : Window
{
    private readonly Palette palette = Palette.Now();

    public KeyDialog(Window? owner, Func<string, bool> save)
    {
        Title = "Chave da API da Anthropic";
        if (owner is { IsVisible: true }) Owner = owner;
        WindowStartupLocation = Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.Height;
        Width = 420;
        FontFamily = Ink.Text;
        FontSize = 14;
        UseLayoutRounding = true;
        Background = palette.Page;
        Foreground = palette.Text;

        TextBlock Line(string text, Brush brush, double space) => new() { Text = text, Foreground = brush, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, space) };
        PasswordBox field = new()
        {
            FontSize = 14, BorderThickness = new(0), Background = Ink.Gone, Foreground = palette.Text, CaretBrush = palette.Text, SelectionBrush = Ink.Orange, Padding = new(0, 2, 0, 2),
        };
        AutomationProperties.SetName(field, Title);
        var problem = Line("Não consegui salvar a chave.", palette.Alert, 12);
        problem.Visibility = Visibility.Collapsed;
        ButtonLook plain = new(palette.Button, palette.Text, palette.ButtonEdge, palette.Text), main = new(palette.On, palette.KnobOn, palette.OnEdge, palette.Text);
        TextButton accept = new("Salvar", main, () =>
        {
            var key = field.Password.Trim();
            if (key.Length > 0 && save(key)) DialogResult = true;
            else if (key.Length > 0) problem.Visibility = Visibility.Visible;
        }) { IsDefault = true, IsEnabled = false, Margin = new(0, 0, 8, 0) };
        TextButton refuse = new("Cancelar", plain, () => { }) { IsCancel = true };
        field.PasswordChanged += (_, _) =>
        {
            accept.IsEnabled = field.SecurePassword.Length > 0;
            problem.Visibility = Visibility.Collapsed;
        };
        StackPanel buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { accept, refuse } };
        Border box = new() { Child = field, Background = palette.Button, BorderBrush = palette.ButtonEdge, BorderThickness = new(1), CornerRadius = new(5), Padding = new(8, 5, 8, 5), Margin = new(0, 0, 0, 14) };
        field.IsKeyboardFocusedChanged += (_, _) => box.BorderBrush = field.IsKeyboardFocused ? palette.OnEdge : palette.ButtonEdge;
        Content = new StackPanel
        {
            Margin = new(20),
            Children = { Line("Só é preciso se você não usa o login do navegador. Fica guardada no Gerenciador de Credenciais do Windows.", palette.Quiet, 14), box, problem, buttons },
        };
        Loaded += (_, _) => field.Focus();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.DressFrame(new WindowInteropHelper(this).Handle, palette.IsDark);
    }
}
