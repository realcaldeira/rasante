using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>Abre um app ou, se ele já estiver aberto, traz a janela dele para a frente.</summary>
internal static class AppLauncher
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(4), SearchInterval = TimeSpan.FromMilliseconds(120);
    private const string FileManager = "Microsoft.Windows.Explorer";
    private const int UserSaidNo = 1223;

    /// <summary>A janela que ficou na frente.</summary>
    public static async Task<nint> Open(InstalledApp app, CancellationToken cancel)
    {
        var before = Native.GetForegroundWindow();
        if (before != 0 && Desktop.ProcessOf(before) != Environment.ProcessId && Belongs(before, app)) return before;
        if (WindowOf(app) is not 0 and var known && await Foreground.Bring(known, cancel).ConfigureAwait(false)) return known;
        // Sem isto, a janela do app novo nasce atrás da que está em uso e pisca na barra de tarefas.
        InputEvents.Nudge();
        Native.AllowSetForegroundWindow(Native.AnyProcess);
        // Uma pergunta do Windows, como a de administrador, segura quem abre até alguém responder.
        var launch = Task.Run(() => ShellThread.Run(() => { Launch(app); return true; }), CancellationToken.None);
        var start = Stopwatch.GetTimestamp();
        var searched = start;
        while (Stopwatch.GetElapsedTime(start) < Limit)
        {
            if (launch.IsFaulted) await launch.ConfigureAwait(false);
            var front = Native.GetForegroundWindow();
            if (front != 0 && front != before && IsAnswer(front, before, app)) return front;
            if (Stopwatch.GetElapsedTime(searched) > SearchInterval)
            {
                searched = Stopwatch.GetTimestamp();
                if (WindowOf(app) is not 0 and var opened && await Foreground.Bring(opened, cancel).ConfigureAwait(false)) return opened;
            }
            await Task.Delay(15, cancel).ConfigureAwait(false);
        }
        _ = launch.ContinueWith(late => _ = late.Exception, TaskScheduler.Default);
        throw new HandsException(Tr($"O app {app.Name} não abriu a tempo.", $"{app.Name} didn't open in time."));
    }

    /// <summary>
    /// Há atalhos que apontam para outro programa, que é quem abre o app. Neles não dá para reconhecer a janela, e vale a
    /// primeira de outro programa que tomar a frente.
    /// </summary>
    private static bool IsAnswer(nint front, nint before, InstalledApp app)
    {
        var process = Desktop.ProcessOf(front);
        if (process == Environment.ProcessId) return false;
        return Belongs(front, app) || process != Desktop.ProcessOf(before) && Desktop.IsOrdinary(front);
    }

    private static void Launch(InstalledApp app)
    {
        if (app.IsPackaged && Ole.Create<IApplicationActivationManager>(Shell.ActivationManager) is { } manager)
        {
            var result = manager.ActivateApplication(app.Id, null, 0, out _);
            Ole.Release(manager);
            if (result == Ole.Ok) return;
        }
        try { Process.Start(new ProcessStartInfo(@"shell:AppsFolder\" + app.Id) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception error)
        {
            throw new HandsException(error.NativeErrorCode == UserSaidNo ? Tr($"O app {app.Name} pediu permissão ao Windows, e ela não foi dada.", $"{app.Name} asked Windows for permission, and it wasn't given.") : Tr($"O Windows não abriu o app {app.Name}.", $"Windows didn't open {app.Name}."));
        }
    }

    /// <summary>A janela do app mais perto da frente, mesmo minimizada. 0 se não houver.</summary>
    private static nint WindowOf(InstalledApp app) => Desktop.Windows().FirstOrDefault(window =>
        Native.IsWindowVisible(window) != 0 && Desktop.OwnerOf(window) == 0 && !Desktop.IsShell(window)
        && (Desktop.Has(window, Native.AppWindow) || !Desktop.Has(window, Native.ToolWindow | Native.NoActivate))
        && Desktop.ProcessOf(window) != Environment.ProcessId && Belongs(window, app));

    private static bool Belongs(nint window, InstalledApp app)
    {
        var real = AppInUse.Identify(window);
        // A barra de tarefas, a mesa e as pastas são todas do mesmo programa.
        if (real.Id == "explorer") return app.Id == FileManager && Desktop.ClassOf(window) is "CabinetWClass" or "ExploreWClass";
        if (app.IsPackaged) return IsSame(AppInUse.PackagedId(real.Process), app.Id);
        var id = IdOf(window);
        if (IsSame(id, app.Id)) return true;
        // Um site instalado como app roda no Chrome, mas não é o Chrome.
        return id?.Contains("_crx_", StringComparison.Ordinal) != true && app.Arguments == "" && app.Target != "" && IsSame(real.Path, app.Target);
    }

    private static bool IsSame(string? one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    /// <summary>O identificador que o app deu à própria janela. null para quem não deu nenhum, que é a maioria.</summary>
    private static string? IdOf(nint window)
    {
        if (Shell.SHGetPropertyStoreForWindow(window, typeof(IPropertyStore).GUID, out var pointer) != Ole.Ok) return null;
        var store = Ole.Wrap<IPropertyStore>(pointer);
        if (store is null) return null;
        try
        {
            if (store.GetValue(PropertyKey.AppId, out var value) != Ole.Ok) return null;
            using (value) return value.VarType == VarEnum.VT_LPWSTR ? Marshal.PtrToStringUni(value.GetRawDataRef<nint>()) : null;
        }
        finally { Ole.Release(store); }
    }
}
