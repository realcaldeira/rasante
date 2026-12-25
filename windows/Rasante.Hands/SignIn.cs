using System.ComponentModel;
using System.Diagnostics;
using Rasante.Core;

namespace Rasante.Hands;

/// <summary>
/// O acesso ao modelo. O login é feito no navegador com `ant auth login`, e quem guarda e renova o acesso é o próprio `ant`;
/// aqui o token só passa pela memória, e nunca vai para registro, arquivo ou mensagem de erro.
/// </summary>
public sealed class SignIn(Route? route = null) : IDisposable
{
    private const string Program = "ant.exe";
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60), Limit = TimeSpan.FromSeconds(15);

    private readonly SemaphoreSlim turn = new(1, 1);
    private readonly Task<string> owner = Task.Run(() => Account.Name);
    private (string Token, long ReadAt)? cached;

    /// <summary>A chave salva no Windows, se houver; senão, o login do navegador. null sem nenhum dos dois.</summary>
    public async Task<Credential?> Credential()
    {
        if (KeyVault.Read() is { } key) return new Credential.ApiKey(key);
        // Procura o programa em várias pastas e o abre: não pode ser na thread da tela.
        return await Task.Run(Token).ConfigureAwait(false) is { } token ? new Credential.Token(token) : null;
    }

    /// <summary>O modelo com este acesso. Um acesso recusado não fica guardado: depois de um login novo, vale o novo na hora.</summary>
    public ClaudeBrain Brain => new(Credential, onRejected: Forget, owner: () => owner.IsCompletedSuccessfully ? owner.Result : "", route: route);

    public async Task Forget()
    {
        await turn.WaitAsync().ConfigureAwait(false);
        try { cached = null; }
        finally { turn.Release(); }
    }

    public void Dispose() => turn.Dispose();

    /// <summary>Onde está o programa oficial do login. null se não estiver neste computador.</summary>
    public static string? ProgramPath => Folders.Select(folder => Path.Combine(folder, Program)).FirstOrDefault(File.Exists);

    /// <summary>A pasta do próprio app vem antes do PATH, em que qualquer programa pode ter posto uma pasta.</summary>
    private static IEnumerable<string> Folders
    {
        get
        {
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin");
            yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ant");
            yield return AppContext.BaseDirectory;
            foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                // Uma pasta relativa seria a de onde o app foi aberto.
                if (Path.IsPathFullyQualified(folder.Trim('"'))) yield return folder.Trim('"');
        }
    }

    private async Task<string?> Token()
    {
        await turn.WaitAsync().ConfigureAwait(false);
        try
        {
            if (cached is var (known, readAt) && Stopwatch.GetElapsedTime(readAt) < Lifetime) return known;
            if (ProgramPath is not { } program || await Output(program, "auth", "print-credentials", "--access-token").ConfigureAwait(false) is not { } token) return null;
            cached = (token, Stopwatch.GetTimestamp());
            return token;
        }
        finally { turn.Release(); }
    }

    /// <summary>O que o programa escreveu. null se ele falhar ou demorar demais.</summary>
    private static async Task<string?> Output(string program, params string[] arguments)
    {
        ProcessStartInfo start = new(program, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using CancellationTokenSource limit = new(Limit);
        using Process process = new() { StartInfo = start };
        try
        {
            if (!process.Start()) return null;
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            // Lido e jogado fora: sem ninguém lendo, um programa que reclama muito para no meio.
            var complaints = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            await complaints.ConfigureAwait(false);
            var text = (await output.ConfigureAwait(false)).Trim();
            return process.ExitCode == 0 && text != "" ? text : null;
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (Exception error) when (error is InvalidOperationException or Win32Exception) { }
            Log.Sink?.Invoke("login", "o programa do login não respondeu a tempo");
            return null;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            // Só o tipo do erro: a mensagem poderia trazer o que o programa escreveu.
            Log.Sink?.Invoke("login", $"o programa do login não rodou: {error.GetType().Name}");
            return null;
        }
    }
}
