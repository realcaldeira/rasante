using System.Windows;

namespace Rasante.App;

internal static class PopupMenu
{
    private const uint Separator = 0x800, Popup = 0x10, Checked = 8, Disabled = 3, ReturnsChoice = 0x100, RightButton = 2, BottomAlign = 0x20, RightAlign = 8;

    public static Action? Choose(nint window, int x, int y, IReadOnlyList<MenuLine> lines, bool isAbove = false, bool isToTheLeft = false)
    {
        List<Action> actions = [];
        var menu = Made(lines, actions);
        try
        {
            // Sem isto o menu não fecha quando se clica fora dele. O aviso vazio no fim é da mesma receita da Microsoft.
            _ = Native.SetForegroundWindow(window);
            var choice = Native.TrackPopupMenuEx(menu, ReturnsChoice | RightButton | (isAbove ? BottomAlign : 0) | (isToTheLeft ? RightAlign : 0), x, y, window, 0);
            _ = Native.PostMessageW(window, 0, 0, 0);
            return choice > 0 && choice <= actions.Count ? actions[choice - 1] : null;
        }
        finally { _ = Native.DestroyMenu(menu); }
    }

    public static void Open(FrameworkElement button, IReadOnlyList<MenuLine> lines)
    {
        if (PresentationSource.FromVisual(button) is not System.Windows.Interop.HwndSource source) return;
        var corner = button.PointToScreen(new(button.ActualWidth, button.ActualHeight + 4));
        if (Choose(source.Handle, (int)corner.X, (int)corner.Y, lines, isToTheLeft: true) is { } press) button.Dispatcher.BeginInvoke(press);
    }

    private static nint Made(IReadOnlyList<MenuLine> lines, List<Action> actions)
    {
        var menu = Native.CreatePopupMenu();
        foreach (var line in lines)
        {
            if (line == MenuLine.Divider) _ = Native.AppendMenuW(menu, Separator, 0, null);
            else if (line.Inside is { } inside) _ = Native.AppendMenuW(menu, Popup, (nuint)Made(inside, actions), line.Title);
            else if (line.Press is { } press)
            {
                actions.Add(press);
                _ = Native.AppendMenuW(menu, line.IsChosen ? Checked : 0, (nuint)actions.Count, line.Title);
            }
            else _ = Native.AppendMenuW(menu, Disabled, 0, line.Title);
        }
        return menu;
    }
}
