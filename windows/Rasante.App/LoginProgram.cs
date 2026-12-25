using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Rasante.Hands;

namespace Rasante.App;

/// <summary>
/// Entrar na conta pelo navegador, com o programa oficial da Anthropic. Se ele não estiver no computador, vem do endereço
/// oficial. Quem guarda o acesso é ele: o Rasante não vê senha nenhuma.
/// </summary>
internal static class LoginProgram
{
    private const string Release = "https://github.com/anthropics/anthropic-cli/releases/download/v2.24.0/ant_2.24.0_windows_";
    /// <summary>Quem desiste no navegador só fecha a aba, e o programa ficaria esperando para sempre.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(10);

    /// <summary>Abre o navegador e termina quando a pessoa entra. false se ela desistiu ou algo falhou.</summary>
    public static async Task<bool> SignIn(HttpClient http, CancellationToken cancel = default)
    {
        var program = BrowserSignIn.ProgramPath ?? await Install(http, cancel);
        using var process = Process.Start(new ProcessStartInfo(program, ["auth", "login"]) { UseShellExecute = false, CreateNoWindow = true });
        if (process is null) return false;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Patience);
        try { await process.WaitForExitAsync(limit.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            return false;
        }
        return process.ExitCode == 0;
    }

    /// <summary>Na pasta em que BrowserSignIn.ProgramPath procura.</summary>
    private static async Task<string> Install(HttpClient http, CancellationToken cancel)
    {
        var (name, hash) = RuntimeInformation.OSArchitecture == Architecture.Arm64
            ? ("arm64.zip", "9ee9f3628092334396f3de82b413d9cd8989e53593bbeb64d28cd55c86f2b48a")
            : ("amd64.zip", "5a09a9a1cab197ef3f171223a1534e0812cae797bd0f039f2f06ecb439616377");
        // O limite do HttpClient valeria para o arquivo inteiro, e ele divide a internet com os modelos de voz.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Patience);
        using var response = await http.GetAsync(Release + name, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        response.EnsureSuccessStatusCode();
        var zip = await response.Content.ReadAsByteArrayAsync(limit.Token);
        if (Convert.ToHexStringLower(SHA256.HashData(zip)) != hash) throw new InvalidDataException(Tr("O programa de login veio com defeito.", "The sign-in program arrived damaged."));
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ant");
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, "ant.exe");
        using var archive = new ZipArchive(new MemoryStream(zip));
        var program = archive.Entries.Single(entry => entry.Name.Equals("ant.exe", StringComparison.OrdinalIgnoreCase));
        program.ExtractToFile(target, overwrite: true);
        return target;
    }
}
