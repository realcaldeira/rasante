using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Rasante.Core.Tests;

public class ChatGPTSignInTests
{
    private sealed class Drawer
    {
        private byte[]? content;

        public Drawer(ChatGPTSignIn.Registration? registration = null)
        {
            if (registration is not null) content = JsonSerializer.SerializeToUtf8Bytes(registration, Wiring.Camel);
        }

        public Shelf Shelf => new(() => content, data =>
        {
            content = data;
            return true;
        });

        public ChatGPTSignIn.Registration? Registration => content is null ? null : JsonSerializer.Deserialize<ChatGPTSignIn.Registration>(content, Wiring.Camel);
    }

    private sealed class Office
    {
        public const string Client = "oaiapp_novo";
        private static readonly RSA Key = RSA.Create(2048), Forger = RSA.Create(2048);
        private readonly Lock guard = new();
        private readonly List<Dictionary<string, string>> asked = [];

        public string Issuer { get; init; } = ChatGPTSignIn.Issuer;
        public string? Audience { get; init; }
        public string? LiedNonce { get; init; }
        public double Lifetime { get; init; } = 3600;
        public bool IsForged { get; init; }
        public string Scope { get; init; } = "openid chatgpt.tokens.use.direct";
        public string? Refusal { get; init; }
        public bool IsOffline { get; init; }
        public string Nonce { get; set; } = "";
        public IReadOnlyList<Dictionary<string, string>> Asked { get { lock (guard) return [.. asked]; } }

        public async Task<(int Status, string Body)> Answer(HttpRequestMessage request, CancellationToken cancel)
        {
            if (IsOffline) throw new HttpRequestException("caiu");
            var page = request.RequestUri!.Segments[^1];
            if (page == "jwks.json")
            {
                var open = Key.ExportParameters(false);
                return (200, JsonSerializer.Serialize(new { keys = new[] { new { kid = "um", kty = "RSA", alg = "RS256", n = Base64Url.EncodeToString(open.Modulus), e = Base64Url.EncodeToString(open.Exponent) } } }));
            }
            var fields = LocalDoor.Fields(await request.Content!.ReadAsStringAsync(cancel));
            fields["page"] = page;
            int count;
            lock (guard)
            {
                asked.Add(fields);
                count = asked.Count;
            }
            if (page == "revoke") return (200, "");
            if (Refusal is not null) return (400, JsonSerializer.Serialize(new { error = Refusal }));
            return (200, JsonSerializer.Serialize(new
            {
                access_token = $"acesso-{count}", refresh_token = $"renova-{count}", id_token = Identity(fields["client_id"]), token_type = "Bearer", expires_in = 3600, scope = Scope,
            }));
        }

        private string Identity(string client)
        {
            static string Encoded(object part) => Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(part));
            var signed = $"{Encoded(new { alg = "RS256", kid = "um" })}.{Encoded(new { iss = Issuer, aud = new[] { Audience ?? client }, nonce = LiedNonce ?? Nonce, sub = "pessoa", exp = DateTimeOffset.UtcNow.AddSeconds(Lifetime).ToUnixTimeSeconds() })}";
            return $"{signed}.{Base64Url.EncodeToString((IsForged ? Forger : Key).SignData(Encoding.ASCII.GetBytes(signed), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))}";
        }
    }

    private static async Task<HttpStatusCode> Visit(string address, Dictionary<string, string> items)
    {
        using HttpClient browser = new(new HttpClientHandler { UseProxy = false });
        using var answer = await browser.GetAsync($"{address}?{string.Join('&', items.Select(item => $"{item.Key}={Uri.EscapeDataString(item.Value)}"))}");
        return answer.StatusCode;
    }

    private static async Task<Dictionary<string, string>> SignIn(Drawer drawer, Office office, Dictionary<string, string>? answer = null)
    {
        Dictionary<string, string> opened = [];
        using ChatGPTSignIn person = new(drawer.Shelf, office.Answer, Seconds(10));
        await person.SignIn(page =>
        {
            opened = LocalDoor.Fields(page.Query);
            office.Nonce = opened["nonce"];
            _ = Visit(opened["redirect_uri"], new(answer ?? new() { ["code"] = "codigo", ["client_id"] = Office.Client }) { ["state"] = opened["state"] });
            opened["page"] = page.AbsoluteUri;
        });
        return opened;
    }

    private static async Task<SignInProblem> Problem(Func<Task> work) => (await Assert.ThrowsAsync<SignInException>(work)).Problem;

    [Fact] public async Task TheFirstTimeRegistersThisComputerAndKeepsTheAccess()
    {
        Drawer drawer = new();
        Office office = new();
        var page = await SignIn(drawer, office);
        Assert.StartsWith("https://auth.openai.com/api/accounts/authorize?", page["page"]);
        Assert.Equal(("dynamic_agent_client", "Rasante", "https://api.openai.com/v1"), (page["client_id"], page["agent_name_hint"], page["resource"]));
        Assert.Matches("^urn:uuid:[0-9a-f-]{36}$", page["ext_agent_host_id"]);
        Assert.Matches(@"^http://127\.0\.0\.1:\d+/auth/callback$", page["redirect_uri"]);
        Assert.Contains("chatgpt.tokens.use.direct", page["scope"].Split(' '));
        var asked = office.Asked[0];
        Assert.Equal(("authorization_code", "codigo", Office.Client, page["redirect_uri"]), (asked["grant_type"], asked["code"], asked["client_id"], asked["redirect_uri"]));
        Assert.Equal(page["code_challenge"], Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(asked["code_verifier"]))));
        Assert.DoesNotContain(asked["code_verifier"], page["page"]);
        var kept = drawer.Registration!;
        Assert.Equal((Office.Client, "acesso-1", page["ext_agent_host_id"]), (kept.ClientId, kept.Session?.AccessToken, kept.HostId));
        Assert.Equal("acesso-1", await new ChatGPTSignIn(drawer.Shelf, office.Answer).Token());
    }

    [Fact] public async Task TheNextTimesUseTheSameRegistration()
    {
        Drawer drawer = new();
        Office office = new();
        var first = await SignIn(drawer, office);
        var second = await SignIn(drawer, office, new() { ["code"] = "outro" });
        Assert.Equal(Office.Client, second["client_id"]);
        Assert.DoesNotContain("agent_name_hint", second.Keys);
        Assert.Equal(first["ext_agent_host_id"], second["ext_agent_host_id"]);
        Assert.All((string[])["state", "nonce", "code_challenge"], name => Assert.NotEqual(first[name], second[name]));
        Assert.Equal("acesso-2", drawer.Registration?.Session?.AccessToken);
    }

    [Theory]
    [InlineData("assinatura")]
    [InlineData("origem")]
    [InlineData("destino")]
    [InlineData("pedido")]
    [InlineData("prazo")]
    public async Task AnAnswerFromSomeoneElseIsNotUsed(string lie)
    {
        Office office = lie switch
        {
            "assinatura" => new() { IsForged = true },
            "origem" => new() { Issuer = "https://exemplo.com" },
            "destino" => new() { Audience = "outro" },
            "pedido" => new() { LiedNonce = "outro" },
            _ => new() { Lifetime = -10 },
        };
        Drawer drawer = new();
        Assert.Equal(SignInProblem.Untrusted, await Problem(() => SignIn(drawer, office)));
        Assert.Null(drawer.Registration?.Session);
    }

    [Theory]
    [InlineData("error=access_denied", SignInProblem.Refused)]
    [InlineData("code=a&client_id=b&iss=https://exemplo.com", SignInProblem.Untrusted)]
    [InlineData("code=a", SignInProblem.Untrusted)]
    public async Task ALoginThatDidNotHappenSaysWhy(string answer, SignInProblem expected)
    {
        Drawer drawer = new();
        Office office = new();
        Assert.Equal(expected, await Problem(() => SignIn(drawer, office, LocalDoor.Fields(answer))));
        Assert.Null(drawer.Registration?.Session);
        Assert.Empty(office.Asked);
    }

    [Fact] public async Task WithoutThePlanThereIsNoAccess()
    {
        Drawer drawer = new();
        Assert.Equal(SignInProblem.NotShared, await Problem(() => SignIn(drawer, new() { Scope = "openid profile" })));
        Assert.Null(drawer.Registration?.Session);
    }

    [Fact] public async Task AVisitWithoutTheSecretIsIgnored()
    {
        using LocalDoor door = new("/auth/callback", "certo");
        Assert.Equal(HttpStatusCode.NotFound, await Visit(door.Address.AbsoluteUri, new() { ["state"] = "errado", ["code"] = "a" }));
        Assert.Equal(HttpStatusCode.NotFound, await Visit(door.Address.AbsoluteUri.Replace("/auth/callback", "/favicon.ico"), new() { ["state"] = "certo", ["code"] = "a" }));
        Assert.Equal(HttpStatusCode.OK, await Visit(door.Address.AbsoluteUri, new() { ["state"] = "certo", ["code"] = "b" }));
        Assert.Equal("b", (await door.Visit(Seconds(5)))?["code"]);
    }

    [Fact] public async Task SomeoneWhoClosesTheTabIsNotWaitedForever()
    {
        using ChatGPTSignIn person = new(new Drawer().Shelf, new Office().Answer, Milliseconds(100));
        Assert.Equal(SignInProblem.GaveUp, await Problem(() => person.SignIn(_ => { })));
        using CancellationTokenSource stop = new(Milliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ChatGPTSignIn(new Drawer().Shelf, new Office().Answer).SignIn(_ => { }, stop.Token));
    }

    private static Drawer Registered(double seconds) =>
        new(new() { HostId = "urn:uuid:a", ClientId = "oaiapp_a", Session = new("id", "velho", "renova", DateTimeOffset.UtcNow.AddSeconds(seconds)) });

    [Fact] public async Task AnAccessAboutToEndIsRenewedOnlyOnce()
    {
        var drawer = Registered(60);
        Office office = new();
        using ChatGPTSignIn person = new(drawer.Shelf, async (request, cancel) =>
        {
            await Task.Delay(50, cancel);
            return await office.Answer(request, cancel);
        });
        Assert.All(await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => person.Token())), token => Assert.Equal("acesso-1", token));
        var asked = Assert.Single(office.Asked);
        Assert.Equal(("refresh_token", "renova"), (asked["grant_type"], asked["refresh_token"]));
        Assert.Equal("renova-1", drawer.Registration?.Session?.RefreshToken);
    }

    [Fact] public async Task AGoodAccessIsNotRenewedUntilItIsRefused()
    {
        Office office = new();
        using ChatGPTSignIn person = new(Registered(3600).Shelf, office.Answer);
        Assert.Equal("velho", await person.Token());
        Assert.Empty(office.Asked);
        await person.Reject();
        Assert.Equal("acesso-1", await person.Token());
        Assert.Equal("acesso-1", await person.Token());
        Assert.Single(office.Asked);
    }

    [Fact] public async Task WithoutInternetTheAccessIsKept()
    {
        var drawer = Registered(60);
        Assert.Equal("velho", await new ChatGPTSignIn(drawer.Shelf, new Office { IsOffline = true }.Answer).Token());
        Assert.Equal("renova", drawer.Registration?.Session?.RefreshToken);
    }

    [Theory]
    [InlineData("invalid_grant", "oaiapp_a")]
    [InlineData("refresh_token_reused", "oaiapp_a")]
    [InlineData("invalid_client", null)]
    public async Task AnAccessTakenAwayAsksForANewLogin(string error, string? client)
    {
        var drawer = Registered(60);
        Assert.Null(await new ChatGPTSignIn(drawer.Shelf, new Office { Refusal = error }.Answer).Token());
        Assert.Equal((null, client, "urn:uuid:a"), (drawer.Registration?.Session, drawer.Registration?.ClientId, drawer.Registration?.HostId));
    }

    [Fact] public async Task LeavingTakesTheAccessBack()
    {
        var drawer = Registered(3600);
        Office office = new();
        using ChatGPTSignIn person = new(drawer.Shelf, office.Answer);
        Assert.True(await person.SignOut());
        Assert.Equal(new Dictionary<string, string> { ["page"] = "revoke", ["token"] = "renova", ["token_type_hint"] = "refresh_token", ["client_id"] = "oaiapp_a" }, Assert.Single(office.Asked));
        Assert.Null(await person.Token());
        Assert.Null(drawer.Registration?.Session);
    }

    [Fact] public async Task LeavingWithoutInternetSaysTheAccessWasNotTakenBack()
    {
        var drawer = Registered(3600);
        Assert.False(await new ChatGPTSignIn(drawer.Shelf, new Office { IsOffline = true }.Answer).SignOut());
        Assert.Null(drawer.Registration?.Session);
    }
}
