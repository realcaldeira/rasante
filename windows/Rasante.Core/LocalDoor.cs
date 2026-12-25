using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Rasante.Core;

internal sealed class LocalDoor : IDisposable
{
    private const int LongestRequest = 16_384;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly TcpListener listener = new(IPAddress.Loopback, 0) { ExclusiveAddressUse = true };
    private readonly CancellationTokenSource closing = new();
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>> visited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly string path, state;

    public LocalDoor(string path, string state)
    {
        (this.path, this.state) = (path, state);
        listener.Start();
        Address = new($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}{path}");
        _ = Task.Run(Receive);
    }

    public Uri Address { get; }

    public async Task<IReadOnlyDictionary<string, string>?> Visit(TimeSpan patience, CancellationToken cancel = default)
    {
        try { return await visited.Task.WaitAsync(patience, cancel).ConfigureAwait(false); }
        catch (TimeoutException) { return null; }
    }

    public void Dispose()
    {
        closing.Cancel();
        listener.Dispose();
    }

    private async Task Receive()
    {
        while (!closing.IsCancellationRequested)
        {
            try { _ = Answer(await listener.AcceptTcpClientAsync(closing.Token).ConfigureAwait(false)); }
            catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException) { return; }
            catch (SocketException) { }
        }
    }

    private async Task Answer(TcpClient visitor)
    {
        using var _ = visitor;
        using CancellationTokenSource limit = new(Patience);
        try
        {
            var stream = visitor.GetStream();
            if (await Head(stream, limit.Token).ConfigureAwait(false) is not { } head) return;
            var words = head[..head.IndexOf("\r\n", StringComparison.Ordinal)].Split(' ');
            var asked = words is ["GET", ['/', ..] target, ..] ? new Uri(Address, target) : null;
            var items = Fields(asked?.Query ?? "");
            var isExpected = asked?.AbsolutePath == path && asked.Authority == Address.Authority && items.GetValueOrDefault("state") == state;
            var page = Encoding.UTF8.GetBytes(isExpected ? Page(items.ContainsKey("error") ? Tr("O login não foi feito", "You're not signed in") : Tr("Tudo certo por aqui", "You're all set"), Tr("Pode fechar esta aba e voltar ao Rasante.", "You can close this tab and go back to Rasante.")) : "");
            var answer = $"HTTP/1.1 {(isExpected ? "200 OK" : "404 Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {page.Length}\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync((byte[])[.. Encoding.ASCII.GetBytes(answer), .. page], limit.Token).ConfigureAwait(false);
            if (isExpected) visited.TrySetResult(items);
        }
        catch (Exception error) when (error is IOException or SocketException or OperationCanceledException or UriFormatException) { }
    }

    private static async Task<string?> Head(NetworkStream stream, CancellationToken cancel)
    {
        var known = new byte[LongestRequest];
        var count = 0;
        while (count < known.Length)
        {
            var read = await stream.ReadAsync(known.AsMemory(count), cancel).ConfigureAwait(false);
            if (read == 0) return null;
            count += read;
            if (known.AsSpan(0, count).IndexOf("\r\n\r\n"u8) >= 0) return Encoding.UTF8.GetString(known, 0, count);
        }
        return null;
    }

    internal static Dictionary<string, string> Fields(string query)
    {
        Dictionary<string, string> fields = [];
        foreach (var field in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var at = field.IndexOf('=');
            fields.TryAdd(WebUtility.UrlDecode(at < 0 ? field : field[..at]), at < 0 ? "" : WebUtility.UrlDecode(field[(at + 1)..]));
        }
        return fields;
    }

    private static string Page(string title, string text) => $$"""
        <!doctype html><html lang="{{Current.Code}}"><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>Rasante</title>
        <style>:root{color-scheme:light dark}body{font:17px/1.5 system-ui,sans-serif;display:grid;place-content:center;min-height:100vh;margin:0;padding:24px;text-align:center}h1{font-size:28px;margin:0 0 8px}p{margin:0;opacity:.75}</style>
        <h1>{{title}}</h1><p>{{text}}</p></html>
        """;
}
