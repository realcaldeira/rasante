using System.Diagnostics;
using System.IO;
using System.Security;
using Microsoft.Win32;
using Rasante.Core;

namespace Rasante.App;

/// <summary>Abrir junto com o Windows, pela lista de inicialização do usuário.</summary>
internal static class StartWithWindows
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    /// <summary>Onde o Gerenciador de Tarefas guarda o que a pessoa desligou por lá. O primeiro byte ímpar é desligado.</summary>
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string Name = "Rasante";

    /// <summary>Com --background, o app abre sem mostrar os Ajustes.</summary>
    private static string Command => $"\"{Environment.ProcessPath}\" --background";

    private static bool IsBlocked
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Approved);
            return key?.GetValue(Name) is byte[] { Length: > 0 } mark && (mark[0] & 1) == 1;
        }
    }

    public static bool IsOn
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(Run);
                return key?.GetValue(Name) is string saved && saved.Equals(Command, StringComparison.OrdinalIgnoreCase) && !IsBlocked;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) { return false; }
        }
    }

    /// <summary>O que impediu, em palavras, ou null.</summary>
    public static string? Set(bool isOn)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(Run);
            if (isOn) key.SetValue(Name, Command); else key.DeleteValue(Name, throwOnMissingValue: false);
            return isOn && IsBlocked ? Tr("Falta ligar em Configurações, Aplicativos, Inicialização.", "Turn it on in Settings, Apps, Startup.") : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) { return Tr($"O Windows não deixou: {error.Message}", $"Windows didn't allow it: {error.Message}"); }
    }
}

/// <summary>A permissão do microfone, em Configurações, Privacidade.</summary>
internal static class MicrophoneConsent
{
    private const string Store = @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";

    /// <summary>Há uma chave para o computador, uma para os apps da pessoa e outra só para os apps de fora da loja, como este.</summary>
    public static bool IsDenied()
    {
        try { return IsDeny(Registry.LocalMachine, Store) || IsDeny(Registry.CurrentUser, Store) || IsDeny(Registry.CurrentUser, Store + @"\NonPackaged"); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) { return false; }
    }

    private static bool IsDeny(RegistryKey root, string path)
    {
        using var key = root.OpenSubKey(path);
        return key?.GetValue("Value") is "Deny";
    }

    public static void OpenSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-microphone") { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) { Log.Sink?.Invoke("ajustes", $"não abriu as Configurações: {error.GetType().Name}"); }
    }
}
