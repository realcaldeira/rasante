namespace Rasante.Core;

internal sealed class ClaudeWire : IWire
{
    internal const string Version = "2026-10-21";
    private static readonly string QuickModel = Provider.Claude.ModelFor(Tier.Quick), PromptModel = Provider.Claude.ModelFor(Tier.Prompt);

    private sealed record Event(Message? Message, Usage? Usage, Delta? Delta, Failure? Error);
    private sealed record Delta(string? Type, string? Text, string? StopReason);
    private sealed record Failure(string Type);
    private sealed record Message(Usage? Usage);
    private sealed record Usage(int? InputTokens, int? CacheReadInputTokens, int? CacheCreationInputTokens, int? OutputTokens);

    private static string? Thinking(Briefing briefing) =>
        briefing.Model == PromptModel ? "between_tools" : briefing.Model == QuickModel && briefing.IsShort ? "disabled" : null;

    public HttpRequestMessage UrlRequest(Briefing briefing, Credential credential) => Post(new
    {
        // Se o modelo recusar por engano, a própria API repete o pedido em outro.
        Fallbacks = FallbacksOf(briefing.Model),
        MaxTokens = 4096,
        Messages = new[] { new { Content = briefing.Parts.Select(Content).ToArray(), Role = "user" } },
        briefing.Model,
        OutputConfig = new { Effort = "low" },
        Stream = true,
        System = briefing.Passages.Select(Written).ToArray(),
        // Num pedido curto, pensar só atrasa: os acertos são os mesmos. Numa tarefa de várias telas, sem pensar ele parava no meio.
        Thinking = Thinking(briefing) is { } kind ? new { Type = kind } : null,
    }, briefing.Model, credential);

    public HttpRequestMessage Probe(string model, Passage passage, Credential credential) => Post(new
    {
        Fallbacks = FallbacksOf(model),
        MaxTokens = 0,
        Messages = new[] { new { Content = (object[])[Written(new("ready"))], Role = "user" } },
        Model = model,
        OutputConfig = new { Effort = "low" },
        System = (object[])[Written(passage)],
        Thinking = new { Type = model == PromptModel ? "between_tools" : "disabled" },
    }, model, credential);

    private static string? FallbacksOf(string model) => model == QuickModel ? null : "default";

    private static object Written(Passage passage) => new { CacheControl = passage.IsKept ? new { Type = "ephemeral" } : null, passage.Text, Type = "text" };

    /// <summary>Melhor um erro do que uma foto encolhida lá: os pontos sairiam todos do lugar.</summary>
    private static object Content(Part part) => part switch
    {
        Part.Picture(var photo) => new { Source = new { Data = photo.Jpeg, MediaType = "image/jpeg", Type = "base64" }, Transformations = new { OversizedImage = "error" }, Type = "image" },
        Part.Words(var text) => Written(new(text)),
        _ => throw new InvalidOperationException(),
    };

    private static HttpRequestMessage Post(object body, string model, Credential credential)
    {
        var message = Wiring.Post(body, new(Provider.Claude.Home, "v1/messages"), Wiring.Snake);
        message.Headers.Add("anthropic-version", Version);
        if (credential is Credential.ApiKey(var key)) message.Headers.Add("x-api-key", key);
        else message.Headers.Authorization = new("Bearer", credential.Secret());
        if (FallbacksOf(model) is not null) message.Headers.Add("anthropic-beta", "server-side-fallback-2026-07-01");
        return message;
    }

    public Received? Received(string line)
    {
        if (Wiring.Event<Event>(line, Wiring.Snake) is not { } received) return null;
        return new(received.Delta is { Type: "text_delta" } ? received.Delta.Text : null,
            received.Message?.Usage is { } usage ? new TokenUsage(usage.InputTokens ?? 0, 0, usage.CacheReadInputTokens ?? 0, usage.CacheCreationInputTokens ?? 0) : null,
            received.Usage?.OutputTokens,
            received.Error is { } failure ? new BrainError.Service(failure.Type) : received.Delta?.StopReason switch
            {
                "refusal" => new BrainError.Refused(),
                "max_tokens" => new BrainError.Truncated(),
                _ => null,
            });
    }

    public BrainError Error(int status, string body) => status switch
    {
        400 when body.Contains("credit balance", StringComparison.Ordinal) => new BrainError.NoCredit(Provider.Claude),
        401 => new BrainError.Unauthorized(),
        404 => new BrainError.Unavailable(),
        _ => new BrainError.Http(status),
    };
}
