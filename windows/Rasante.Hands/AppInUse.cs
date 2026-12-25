using System.Collections.Concurrent;
using System.Diagnostics;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>Uma janela e o app de verdade por trás dela.</summary>
/// <param name="Id">O executável em minúsculas, sem ".exe".</param>
internal sealed record AppWindow(nint Handle, int Process, string Id, string Path);

/// <summary>O app que a pessoa está usando. Com uma janela do próprio Rasante na frente, é o que está logo atrás dela.</summary>
internal static class AppInUse
{
    private static readonly TimeSpan SwitchLimit = TimeSpan.FromMilliseconds(600);

    /// <summary>null quando não há janela nenhuma, como na tela de bloqueio.</summary>
    public static AppWindow? Current
    {
        get
        {
            var front = Native.GetForegroundWindow();
            if (front == 0 || Desktop.ProcessOf(front) == Environment.ProcessId) front = Behind;
            return front == 0 ? null : Identify(front);
        }
    }

    private static bool IsOurs => Native.GetForegroundWindow() is not 0 and var front && Desktop.ProcessOf(front) == Environment.ProcessId;

    private static nint Behind => FirstBehind(Environment.ProcessId, Desktop.Windows(), Desktop.ProcessOf, Desktop.IsOrdinary);

    /// <summary>windows vem da frente para trás.</summary>
    internal static nint FirstBehind(int own, IEnumerable<nint> windows, Func<nint, int> processOf, Func<nint, bool> isOrdinary) =>
        windows.FirstOrDefault(window => processOf(window) != own && isOrdinary(window));

    /// <summary>Traz esse app para a frente, porque o teclado e o mouse agem em quem está nela.</summary>
    public static async Task BringForward(CancellationToken cancel = default)
    {
        if (!IsOurs || IsAsking || Behind is not (not 0 and var window)) return;
        // Quem está na frente pode entregar o lugar, então aqui o Windows aceita sem truque.
        Native.SetForegroundWindow(window);
        for (var start = Stopwatch.GetTimestamp(); IsOurs && Stopwatch.GetElapsedTime(start) < SwitchLimit;) await Task.Delay(10, cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// No meio de uma pergunta do próprio app, como a da chave, ninguém troca a janela. O Windows desliga as outras janelas do
    /// app enquanto uma pergunta está aberta.
    /// </summary>
    private static bool IsAsking => Desktop.Windows().Any(window =>
        Desktop.ProcessOf(window) == Environment.ProcessId && Native.IsWindowVisible(window) != 0 && Native.IsWindowEnabled(window) == 0);

    public static AppWindow Identify(nint window)
    {
        var process = Desktop.ProcessOf(window);
        var path = PathOf(process);
        if (NameOf(path) == StoreHost && StoreProcess(window, process) is { } real) (process, path) = (real, PathOf(real));
        return new(window, process, NameOf(path), path);
    }

    /// <summary>Todo app da Loja no formato antigo aparece dentro de uma moldura que é de outro programa.</summary>
    private const string StoreHost = "applicationframehost";

    private static int? StoreProcess(nint window, int host)
    {
        foreach (var child in Desktop.Children(window))
            if (Desktop.ClassOf(child) == "Windows.UI.Core.CoreWindow" && Desktop.ProcessOf(child) is var process && process != 0 && process != host) return process;
        return null;
    }

    private static string NameOf(string path) => Path.GetFileNameWithoutExtension(path).ToLowerInvariant();

    private static unsafe string PathOf(int process)
    {
        var handle = Native.OpenProcess(Native.QueryLimited, 0, (uint)process);
        if (handle == 0) return "";
        try
        {
            const int longest = 1024;
            var path = stackalloc char[longest];
            uint length = longest;
            return Native.QueryFullProcessImageNameW(handle, 0, path, ref length) != 0 ? new(path, 0, (int)length) : "";
        }
        finally { Native.CloseHandle(handle); }
    }

    /// <summary>O identificador de quem veio num pacote, como os da Loja. null para os outros.</summary>
    public static unsafe string? PackagedId(int process)
    {
        var handle = Native.OpenProcess(Native.QueryLimited, 0, (uint)process);
        if (handle == 0) return null;
        try
        {
            const int longest = 512;
            var id = stackalloc char[longest];
            uint length = longest;
            // O tamanho devolvido conta o zero do fim.
            return Native.GetApplicationUserModelId(handle, ref length, id) == 0 && length > 1 ? new(id, 0, (int)length - 1) : null;
        }
        finally { Native.CloseHandle(handle); }
    }

    private static readonly ConcurrentDictionary<string, string> Descriptions = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>O nome que o fabricante escreveu no programa, como "Google Chrome".</summary>
    public static string DescriptionOf(AppWindow app) => app.Path == "" ? app.Id : Descriptions.GetOrAdd(app.Path, path =>
    {
        try { return FileVersionInfo.GetVersionInfo(path).FileDescription is { } name && !string.IsNullOrWhiteSpace(name) ? name.Trim() : Path.GetFileNameWithoutExtension(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return Path.GetFileNameWithoutExtension(path); }
    });

    /// <summary>
    /// O Windows não deixa um programa comum ler nem comandar um que está como administrador, e não avisa: os cliques só não
    /// chegam. Por isso a pergunta é feita antes.
    /// </summary>
    public static bool IsAboveUs(AppWindow app)
    {
        if (LevelOf(Native.GetCurrentProcess()) is not { } own) return false;
        var handle = Native.OpenProcess(Native.QueryLimited, 0, (uint)app.Process);
        // Sem acesso nem para perguntar, também não haverá para mexer.
        if (handle == 0) return app.Process != 0;
        try { return LevelOf(handle) is not { } level || level > own; }
        finally { Native.CloseHandle(handle); }
    }

    /// <summary>O nível de integridade: 0x2000 para um programa comum, 0x3000 para um de administrador.</summary>
    private static unsafe uint? LevelOf(nint process)
    {
        if (Native.OpenProcessToken(process, Native.TokenQuery, out var token) == 0) return null;
        try
        {
            const int longest = 256;
            var label = stackalloc byte[longest];
            if (Native.GetTokenInformation(token, Native.IntegrityLevel, label, longest, out _) == 0) return null;
            // TOKEN_MANDATORY_LABEL começa com o ponteiro para o SID, e o nível é a última parte dele.
            var sid = *(nint*)label;
            return *Native.GetSidSubAuthority(sid, (uint)(*Native.GetSidSubAuthorityCount(sid) - 1));
        }
        finally { Native.CloseHandle(token); }
    }
}
