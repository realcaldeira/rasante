using System.Text.Json;

namespace Rasante.Core;

internal sealed class ChatGPTWire : IWire
{
    private static readonly HashSet<string> QuickToAnswer = ["gpt-6-luna", "gpt-6.1-terra"];

    private sealed record Failure(string? Code, string? Param);
    private sealed record Refusal(Failure? Error, string? Detail);
    private sealed record Event(string Type, JsonElement Delta, JsonElement Code, Response? Response);
    private sealed record Response(Usage? Usage, Failure? Error, Incomplete? IncompleteDetails);
    private sealed record Usage(int? InputTokens, Details? InputTokensDetails, int? OutputTokens);
    private sealed record Details(int? CachedTokens);
    private sealed record Incomplete(string? Reason);

    public bool AnnouncesTheEnd => true;

    public HttpRequestMessage UrlRequest(Briefing briefing, Credential credential)
    {
        var message = Wiring.Post(new
        {
            Input = (object[])
            [
                new { Content = briefing.Passages.Select(passage => Written(passage.Text)).ToArray(), Role = "developer", Type = "message" },
                new { Content = briefing.Parts.Select(Content).ToArray(), Role = "user", Type = "message" },
            ],
            briefing.Model,
            Reasoning = new { Effort = briefing.IsShort && QuickToAnswer.Contains(briefing.Model) ? "none" : "low" },
            Store = false,
            Stream = true,
        }, new(Provider.ChatGPT.Home, "v1/responses"), Wiring.Snake);
        message.Headers.Authorization = new("Bearer", credential.Secret());
        return message;
    }

    private static object Written(string text) => new { Text = text, Type = "input_text" };

    private static object Content(Part part) => part switch
    {
        Part.Picture(var photo) => new { Detail = "auto", ImageUrl = $"data:image/jpeg;base64,{Convert.ToBase64String(photo.Jpeg)}", Type = "input_image" },
        Part.Words(var text) => Written(text),
        _ => throw new InvalidOperationException(),
    };

    public Received? Received(string line)
    {
        if (Wiring.Event<Event>(line, Wiring.Snake) is not { } received) return null;
        var response = received.Response;
        switch (received.Type)
        {
            case "response.output_text.delta": return new(TextOf(received.Delta));
            case "response.completed":
                var usage = response?.Usage;
                var cached = usage?.InputTokensDetails?.CachedTokens ?? 0;
                return new(Usage: usage is null ? null : new TokenUsage((usage.InputTokens ?? 0) - cached, 0, cached), Output: usage?.OutputTokens, IsLast: true);
            case "response.incomplete": return new(Failure: response?.IncompleteDetails?.Reason == "content_filter" ? new BrainError.Refused() : new BrainError.Truncated());
            case "response.failed": return new(Failure: Problem(response?.Error) ?? new BrainError.Service(response?.Error?.Code ?? "failed"));
            case "error": return new(Failure: Problem(new(TextOf(received.Code), null)) ?? new BrainError.Service(TextOf(received.Code) ?? "error"));
            default: return received.Type.StartsWith("response.refusal", StringComparison.Ordinal) ? new(Failure: new BrainError.Refused()) : null;
        }
    }

    private static string? TextOf(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public BrainError Error(int status, string body)
    {
        var refusal = Wiring.Details<Refusal>(body, Wiring.Snake);
        if (Problem(refusal?.Error) is { } problem) return problem;
        var isAboutTheModel = refusal?.Detail?.Contains("model", StringComparison.OrdinalIgnoreCase) == true;
        return status switch
        {
            401 => new BrainError.Unauthorized(),
            404 => new BrainError.Unavailable(),
            400 or 403 when isAboutTheModel => new BrainError.Unavailable(),
            403 => new BrainError.NotAllowed(Provider.ChatGPT),
            _ => new BrainError.Http(status),
        };
    }

    private static BrainError? Problem(Failure? failure) => failure?.Code switch
    {
        "subscription_sharing_usage_limit_exceeded" => new BrainError.Limit(Provider.ChatGPT),
        "insufficient_quota" => new BrainError.NoCredit(Provider.ChatGPT),
        "subscription_sharing_user_not_eligible" or "chatpass_v2_scope_not_authorized" or "chatpass_v2_invalid_authorization_context" => new BrainError.NotAllowed(Provider.ChatGPT),
        "subscription_sharing_invalid_user" or "invalid_api_key" => new BrainError.Unauthorized(),
        "model_not_found" => new BrainError.Unavailable(),
        "subscription_sharing_unsupported_capability" when failure.Param == "model" => new BrainError.Unavailable(),
        _ => null,
    };
}
