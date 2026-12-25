namespace Rasante.Core;

internal sealed class GeminiWire : IWire
{
    private static readonly HashSet<string> AlwaysThinks = ["gemini-3.8-flash"], Refusals = ["SAFETY", "RECITATION", "PROHIBITED_CONTENT", "BLOCKLIST", "SPII"];

    private sealed record Event(Candidate[]? Candidates, Feedback? PromptFeedback, Usage? UsageMetadata);
    private sealed record Candidate(Said? Content, string? FinishReason);
    private sealed record Said(Piece[]? Parts);
    private sealed record Piece(string? Text, bool? Thought);
    private sealed record Feedback(string? BlockReason);
    private sealed record Usage(int? PromptTokenCount, int? CachedContentTokenCount, int? CandidatesTokenCount, int? ThoughtsTokenCount);
    private sealed record Refusal(Failure? Error);
    private sealed record Failure(string? Status);

    public HttpRequestMessage UrlRequest(Briefing briefing, Credential credential)
    {
        var message = Wiring.Post(new
        {
            Contents = new[] { new { Parts = briefing.Parts.Select(Content).ToArray(), Role = "user" } },
            GenerationConfig = new { MaxOutputTokens = 8192, ThinkingConfig = new { ThinkingLevel = briefing.IsShort && !AlwaysThinks.Contains(briefing.Model) ? "minimal" : "low" } },
            SystemInstruction = new { Parts = briefing.Passages.Select(passage => new { passage.Text }).ToArray() },
        }, new(Provider.Gemini.Home, $"v1beta/models/{briefing.Model}:streamGenerateContent?alt=sse"), Wiring.Camel);
        message.Headers.Add("x-goog-api-key", credential.Secret());
        return message;
    }

    private static object Content(Part part) => part switch
    {
        Part.Picture(var photo) => new { InlineData = new { Data = photo.Jpeg, MimeType = "image/jpeg" } },
        Part.Words(var text) => new { Text = text },
        _ => throw new InvalidOperationException(),
    };

    public Received? Received(string line)
    {
        if (Wiring.Event<Event>(line, Wiring.Camel) is not { } received) return null;
        var candidate = received.Candidates?.FirstOrDefault();
        var said = string.Concat((candidate?.Content?.Parts ?? []).Where(piece => piece.Thought != true).Select(piece => piece.Text));
        var usage = received.UsageMetadata;
        var cached = usage?.CachedContentTokenCount ?? 0;
        BrainError? failure = received.PromptFeedback?.BlockReason is not null ? new BrainError.Refused() : candidate?.FinishReason switch
        {
            null or "STOP" => null,
            "MAX_TOKENS" => new BrainError.Truncated(),
            var reason => Refusals.Contains(reason) ? new BrainError.Refused() : new BrainError.Service(reason),
        };
        return new(said == "" ? null : said, usage is null ? null : new TokenUsage((usage.PromptTokenCount ?? 0) - cached, 0, cached),
            usage is null ? null : (usage.CandidatesTokenCount ?? 0) + (usage.ThoughtsTokenCount ?? 0), failure, candidate?.FinishReason == "STOP");
    }

    public BrainError Error(int status, string body) => status switch
    {
        400 when body.Contains("API_KEY_INVALID", StringComparison.Ordinal) => new BrainError.Unauthorized(),
        400 when Wiring.Details<Refusal>(body, Wiring.Camel)?.Error?.Status == "FAILED_PRECONDITION" => new BrainError.NotAllowed(Provider.Gemini),
        401 => new BrainError.Unauthorized(),
        403 => new BrainError.NotAllowed(Provider.Gemini),
        404 => new BrainError.Unavailable(),
        429 when body.Contains("PerDay", StringComparison.Ordinal) => new BrainError.Limit(Provider.Gemini),
        _ => new BrainError.Http(status),
    };
}
