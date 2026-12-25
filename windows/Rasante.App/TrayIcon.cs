using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rasante.Core;

namespace Rasante.App;

/// <summary>O ícone na bandeja: o clique liga e desliga a escuta, e o botão direito abre o menu.</summary>
public sealed unsafe class TrayIcon : IDisposable
{
    // O que o Windows manda e recebe, com os nomes que ele não dá.
    private const uint Add = 0, Modify = 1, Delete = 2, SetVersion = 4;
    private const uint HasMessage = 1, HasIcon = 2, HasTip = 4, ShowsTip = 0x80;
    private const int Selected = 0x400, SelectedByKey = 0x401;
    private const uint Separator = 0x800, ReturnsChoice = 0x100, RightButton = 2, BottomAlign = 0x20;

    private readonly HwndSource window = new(new HwndSourceParameters("Rasante na bandeja") { WindowStyle = 0, Width = 0, Height = 0 });
    private readonly uint restarted = Native.RegisterWindowMessageW("TaskbarCreated");
    private readonly Later retry = new();
    private ListeningState state;
    private IReadOnlyList<string> goals = [];
    private nint icon;
    private (ListeningState State, bool IsWatching, bool IsDark, int Side)? drawn;
    private bool isAdded, isMenuOpen;
    private long toggledAt;

    /// <summary>Clique no ícone, ou Enter com ele em foco.</summary>
    public event Action? Toggle;
    public event Action? WriteRequest;
    public event Action? OpenSettings;
    public event Action? StopWatching;
    public event Action? Quit;

    public TrayIcon()
    {
        window.AddHook(Hook);
        // Com o Rasante aberto como administrador, o aviso do Explorer só chega se a janela deixar.
        _ = Native.ChangeWindowMessageFilterEx(window.Handle, restarted, 1, 0);
        AllowDarkMenus();
        Surroundings.Changed += Refresh;
    }

    /// <summary>O ícone e a dica. Aparece na primeira vez.</summary>
    /// <param name="watched">O que está sendo vigiado na tela.</param>
    public void Show(ListeningState next, IReadOnlyList<string> watched)
    {
        // A cada pedacinho baixado chega um estado novo, e aqui só importa que está baixando.
        if (next.Download is not null) next = next with { Download = 0 };
        if (isAdded && next == state && watched.SequenceEqual(goals)) return;
        (state, goals) = (next, watched);
        Refresh();
    }

    private void Refresh()
    {
        var old = Redraw();
        Send(isAdded ? Modify : Add);
        // O antigo só pode sair depois da troca.
        if (old != 0) _ = Native.DestroyIcon(old);
    }

    private void Send(uint what)
    {
        NotifyIconData data = new()
        {
            Size = sizeof(NotifyIconData), Window = window.Handle, Id = 1, Flags = HasMessage | HasIcon | HasTip | ShowsTip,
            CallbackMessage = Native.FromTray, Icon = icon,
        };
        var tip = state.Tip(goals).AsSpan();
        tip[..Math.Min(tip.Length, ListeningState.LongestTip)].CopyTo(new Span<char>(data.Tip, 128));
        var isDone = Native.Shell_NotifyIconW(what, ref data) != 0;
        // Com o Explorer ocupado, o pedido de entrar pode falhar por demora e mesmo assim ter valido.
        if (!isDone && what == Add) isDone = Native.Shell_NotifyIconW(Modify, ref data) != 0;
        if (what == Delete) return;
        if (!isDone)
        {
            // Logo depois de ligar o computador a bandeja pode ainda não existir, e com o Explorer reiniciando ela some.
            isAdded = false;
            retry.Start(TimeSpan.FromSeconds(2), () => Send(Add));
            return;
        }
        retry.Cancel();
        if (what != Add) return;
        isAdded = true;
        data.Version = 4;
        _ = Native.Shell_NotifyIconW(SetVersion, ref data);
    }

    private nint Hook(nint handle, int message, nint wide, nint @long, ref bool isHandled)
    {
        if (message == restarted)
        {
            isAdded = false;
            Refresh();
        }
        else if (message == Native.FromTray)
        {
            isHandled = true;
            switch ((int)(@long & 0xFFFF))
            {
                // Um clique duplo, ou o Enter, chegam como dois pedidos, e o segundo desfaria o primeiro.
                case Selected or SelectedByKey when Stopwatch.GetElapsedTime(toggledAt).TotalMilliseconds > Native.GetDoubleClickTime():
                    toggledAt = Stopwatch.GetTimestamp();
                    Toggle?.Invoke();
                    break;
                case Native.ContextMenu:
                    // As coordenadas vêm com sinal: um monitor à esquerda do principal tem X negativo.
                    OpenMenu((short)(wide & 0xFFFF), (short)((wide >> 16) & 0xFFFF));
                    break;
            }
        }
        return 0;
    }

    private void OpenMenu(int x, int y)
    {
        if (isMenuOpen) return;
        isMenuOpen = true;
        var menu = Native.CreatePopupMenu();
        try
        {
            _ = Native.AppendMenuW(menu, 0, 1, "Escrever um pedido…");
            _ = Native.AppendMenuW(menu, 0, 2, "Ajustes…");
            if (goals.Count > 0) _ = Native.AppendMenuW(menu, 0, 4, "Parar de olhar a tela");
            _ = Native.AppendMenuW(menu, Separator, 0, null);
            _ = Native.AppendMenuW(menu, 0, 3, "Sair");
            // Sem isto o menu não fecha quando se clica fora dele. O aviso vazio no fim é da mesma receita da Microsoft.
            _ = Native.SetForegroundWindow(window.Handle);
            var choice = Native.TrackPopupMenuEx(menu, ReturnsChoice | RightButton | BottomAlign, x, y, window.Handle, 0);
            _ = Native.PostMessageW(window.Handle, 0, 0, 0);
            var chosen = choice switch { 1 => WriteRequest, 2 => OpenSettings, 3 => Quit, 4 => StopWatching, _ => null };
            if (chosen is not null) window.Dispatcher.BeginInvoke(chosen);
        }
        finally
        {
            _ = Native.DestroyMenu(menu);
            isMenuOpen = false;
        }
    }

    /// <summary>O menu acompanha o tema do Windows. A função não tem nome público, então, se um dia sumir, ele só fica claro.</summary>
    private static void AllowDarkMenus()
    {
        try
        {
            _ = Native.SetPreferredAppMode(1);
            Native.FlushMenuThemes();
        }
        catch (Exception error) when (error is EntryPointNotFoundException or DllNotFoundException) { Log.Sink?.Invoke("bandeja", "sem menu escuro"); }
    }

    /// <summary>Laranja quando ouve, cinza quando falta algo, e só o microfone riscado, na cor da barra, quando está desligado.
    /// Enquanto algo é vigiado na tela, o desenho no meio é um olho, com as mesmas cores.</summary>
    /// <returns>O ícone que deixou de valer, ou 0.</returns>
    private nint Redraw()
    {
        var side = Math.Clamp((int)Math.Round(16 * Native.PrimaryScreen.Scale), 16, 64);
        var isDark = Ink.IsHighContrast ? SystemColors.WindowColor.R < 128 : Ink.IsTaskbarDark;
        var isWatching = goals.Count > 0;
        var next = (state, isWatching, isDark, side);
        if (drawn == next && icon != 0) return 0;
        DrawingVisual picture = new();
        using (var context = picture.RenderOpen())
        {
            context.PushTransform(new ScaleTransform(side / 16.0, side / 16.0));
            if (!state.IsOn) Draw.Glyph(context, isWatching ? Glyph.Eye : Glyph.MicrophoneOff, 0, 0, 16, isDark ? Brushes.White : Brushes.Black);
            else
            {
                context.DrawRoundedRectangle(state.IsHearing ? Ink.Orange : Ink.Gray, null, new(0, 0, 16, 16), 4, 4);
                Draw.Glyph(context, isWatching ? Glyph.Eye : state.IsHearing ? Glyph.Microphone : Glyph.Warning, 1.5, 1.5, 13, state.IsHearing ? Ink.OnOrange : Brushes.White, Ink.Gray);
            }
            context.Pop();
        }
        RenderTargetBitmap image = new(side, side, 96, 96, PixelFormats.Pbgra32);
        image.Render(picture);
        var pixels = new byte[side * side * 4];
        image.CopyPixels(pixels, side * 4, 0);
        var bits = IconImage.From(pixels, side);
        nint fresh;
        fixed (byte* start = bits) fresh = Native.CreateIconFromResourceEx(start, (uint)bits.Length, 1, 0x30000, side, side, 0);
        if (fresh == 0) return 0;
        var old = icon;
        (icon, drawn) = (fresh, next);
        return old;
    }

    public void Dispose()
    {
        Surroundings.Changed -= Refresh;
        retry.Cancel();
        Send(Delete);
        isAdded = false;
        if (icon != 0) _ = Native.DestroyIcon(icon);
        icon = 0;
        window.Dispose();
    }
}
