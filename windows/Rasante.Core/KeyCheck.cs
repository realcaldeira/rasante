namespace Rasante.Core;

public delegate Task<(int Status, string Body)> Web(HttpRequestMessage request, CancellationToken cancel);

public static class KeyCheck
{
    public static string Cleaned(string key) => key.Trim().Trim('"', '\'', '“', '”').Trim();

    public static async Task<bool> Accepts(this Provider provider, string key, Web? web = null, CancellationToken cancel = default)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, new Uri(provider.Home, provider == Provider.Gemini ? "v1beta/models" : "v1/models"));
        switch (provider)
        {
            case Provider.Claude:
                request.Headers.TryAddWithoutValidation("x-api-key", key);
                request.Headers.Add("anthropic-version", ClaudeWire.Version);
                break;
            case Provider.ChatGPT: request.Headers.TryAddWithoutValidation("authorization", $"Bearer {key}"); break;
            default: request.Headers.TryAddWithoutValidation("x-goog-api-key", key); break;
        }
        var (status, body) = await (web ?? ModelBrain.Fetch)(request, cancel).ConfigureAwait(false);
        return status == 200 || provider.Wire.Error(status, body) switch
        {
            BrainError.Unauthorized => false,
            BrainError.NotAllowed => provider != Provider.Gemini,
            _ => true,
        };
    }
}
