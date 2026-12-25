using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Rasante.App;

internal abstract class SmallDialog : Window
{
    protected readonly Palette palette = Palette.Now();
    protected readonly ButtonLook plain, main;

    protected SmallDialog(Window? owner, string title)
    {
        (plain, main) = (palette.Plain, palette.Main);
        Title = title;
        if (owner is { IsVisible: true }) Owner = owner;
        WindowStartupLocation = Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.Height;
        Width = 440;
        FontFamily = Ink.Text;
        FontSize = 14;
        UseLayoutRounding = true;
        Background = palette.Page;
        Foreground = palette.Text;
    }

    protected static TextBlock Line(string text, Brush brush, double space) => new() { Text = text, Foreground = brush, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, space) };

    protected static StackPanel Buttons(params UIElement[] buttons)
    {
        StackPanel row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var button in buttons) row.Children.Add(button);
        return row;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.DressFrame(new WindowInteropHelper(this).Handle, palette.HasDarkFrame);
    }
}

internal sealed class PlanDialog : SmallDialog
{
    public PlanDialog(Window? owner) : base(owner, Tr("Você está usando o seu plano do ChatGPT", "You're using your ChatGPT plan"))
    {
        TextButton accept = new(Tr("Entendi", "Got it"), main, () => DialogResult = true) { IsDefault = true, IsCancel = true };
        Content = new StackPanel
        {
            Margin = new(20),
            Children =
            {
                Line(Title, palette.Text, 6),
                Line(Tr("Cada pedido ao Rasante conta no limite do seu plano, junto com o que você usa no ChatGPT.", "Each request to Rasante counts toward your plan's limit, along with what you use in ChatGPT."), palette.Quiet, 16),
                Buttons(accept),
            },
        };
    }
}
