using System.Net;
using System.Net.Http.Headers;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rasante.Core;

internal sealed record Passage(string Text, bool IsKept = false);

internal abstract record Part
{
    public sealed record Words(string Text) : Part;
    public sealed record Picture(ScreenPhoto Photo) : Part;
}

internal sealed record Briefing(string Model, bool IsShort, IReadOnlyList<Passage> Passages, IReadOnlyList<Part> Parts);

internal sealed record Received(string? Text = null, TokenUsage? Usage = null, int? Output = null, BrainError? Failure = null, bool IsLast = false);

internal interface IWire
{
    bool AnnouncesTheEnd => false;
    HttpRequestMessage UrlRequest(Briefing briefing, Credential credential);
    Received? Received(string line);
    BrainError Error(int status, string body);
}

internal static class Wiring
{
    public static readonly JsonSerializerOptions Snake = Options(JsonNamingPolicy.SnakeCaseLower), Camel = Options(JsonNamingPolicy.CamelCase);

    private static JsonSerializerOptions Options(JsonNamingPolicy names) => new()
    {
        PropertyNamingPolicy = names, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static T? Event<T>(string line, JsonSerializerOptions names) where T : class
    {
        if (!line.StartsWith("data:", StringComparison.Ordinal)) return null;
        var data = line.AsSpan("data:".Length).Trim();
        if (data is "[DONE]") return null;
        try { return JsonSerializer.Deserialize<T>(data, names); }
        // A mensagem do JsonException é em inglês e técnica, e esta aparece para a pessoa.
        catch (JsonException) { throw new BrainException(new BrainError.Service("resposta ilegível")); }
    }

    public static T? Details<T>(string body, JsonSerializerOptions names) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(body, names); }
        catch (JsonException) { return null; }
    }

    public static HttpRequestMessage Post(object body, Uri address, JsonSerializerOptions names) => new(HttpMethod.Post, address)
    {
        Version = HttpVersion.Version20,
        Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, names)) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } },
    };

    public static string Secret(this Credential credential) => credential switch { Credential.ApiKey(var key) => key, Credential.Token(var token) => token, _ => "" };
}
