using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Rasante.Core;

public enum SignInProblem { Refused, GaveUp, NotShared, Untrusted, Unreachable }

public sealed class SignInException(SignInProblem problem) : Exception(Said(problem))
{
    public SignInProblem Problem { get; } = problem;

    private static string Said(SignInProblem problem) => problem switch
    {
        SignInProblem.Refused => Tr("O acesso não foi autorizado no ChatGPT.", "Access wasn't authorized in ChatGPT."),
        SignInProblem.GaveUp => Tr("O login não terminou. Pode tentar de novo.", "The sign-in didn't finish. You can try again."),
        SignInProblem.NotShared => Tr("O ChatGPT não liberou o uso do seu plano aqui. Dá para usar uma chave da API.", "ChatGPT didn't allow your plan to be used here. You can use an API key instead."),
        SignInProblem.Untrusted => Tr("A resposta do login não veio como devia, e eu não a usei. Tente de novo.", "The sign-in reply wasn't what it should be, so I didn't use it. Try again."),
        _ => Tr("Não consegui falar com o ChatGPT. Confira a internet e tente de novo.", "I couldn't reach ChatGPT. Check your internet and try again."),
    };
}

public sealed record Shelf(Func<byte[]?> Read, Func<byte[], bool> Write);

public sealed class ChatGPTSignIn(Shelf shelf, Web? web = null, TimeSpan? patience = null) : IDisposable
{
    internal sealed record Session(string IdToken, string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

    internal sealed record Registration
    {
        public string HostId { get; init; } = $"urn:uuid:{Guid.NewGuid()}";
        public string? ClientId { get; init; }
        public Session? Session { get; init; }
    }

    private sealed record Grant(string? AccessToken, string? RefreshToken, string? IdToken, double ExpiresIn, string? Scope);
    private sealed record Refusal(string? Error);

    internal const string Issuer = "https://auth.openai.com", Service = "https://api.openai.com/v1", Newcomer = "dynamic_agent_client", PlanScope = "chatgpt.tokens.use.direct";
    private const string AuthorizePage = "https://auth.openai.com/api/accounts/authorize", TokenPage = "https://auth.openai.com/api/accounts/oauth/token";
    private const string RevokePage = "https://auth.openai.com/api/accounts/oauth/revoke", KeysPage = "https://auth.openai.com/.well-known/jwks.json", ReturnPath = "/auth/callback";
    private static readonly HashSet<string> DeadClients = ["invalid_client", "unauthorized_client"];
    private static readonly HashSet<string> DeadRefreshes = ["invalid_grant", "invalid_refresh_token", "token_expired", "refresh_token_expired", "refresh_token_invalidated", "refresh_token_reused"];
    private static readonly TimeSpan Margin = TimeSpan.FromMinutes(5);

    private readonly Web web = web ?? ModelBrain.Fetch;
    private readonly TimeSpan patience = patience ?? TimeSpan.FromMinutes(10);
    private readonly SemaphoreSlim turn = new(1, 1);
    private Registration? known;
    private bool isRejected;

    public void Dispose() => turn.Dispose();

    private Registration Saved
    {
        get => known ??= (shelf.Read() is { } data ? Wiring.Details<Registration>(Encoding.UTF8.GetString(data), Wiring.Camel) : null) ?? new();
        set
        {
            known = value;
            shelf.Write(JsonSerializer.SerializeToUtf8Bytes(value, Wiring.Camel));
        }
    }

    private async Task<T> InTurn<T>(Func<Task<T>> work)
    {
        await turn.WaitAsync().ConfigureAwait(false);
        try { return await work().ConfigureAwait(false); }
        finally { turn.Release(); }
    }

    public async Task SignIn(Action<Uri> open, CancellationToken cancel = default)
    {
        var before = await InTurn(() => Task.FromResult(Saved = Saved)).ConfigureAwait(false);
        string state = Secret(32), nonce = Secret(32), verifier = Secret(48);
        using LocalDoor door = new(ReturnPath, state);
        open(Authorization(before, door.Address, state, nonce, verifier));
        var visit = await door.Visit(patience, cancel).ConfigureAwait(false) ?? throw new SignInException(SignInProblem.GaveUp);
        if (visit.TryGetValue("error", out var error))
        {
            if (DeadClients.Contains(error)) await InTurn(() => Task.FromResult(Saved = Saved with { ClientId = null })).ConfigureAwait(false);
            throw new SignInException(error == "access_denied" ? SignInProblem.Refused : SignInProblem.GaveUp);
        }
        var client = visit.GetValueOrDefault("client_id") ?? before.ClientId;
        if (!visit.TryGetValue("code", out var code) || client is null || (before.ClientId ?? client) != client || visit.GetValueOrDefault("iss", Issuer) != Issuer) throw new SignInException(SignInProblem.Untrusted);
        var grant = await Ask(new() { ["grant_type"] = "authorization_code", ["code"] = code, ["code_verifier"] = verifier, ["redirect_uri"] = door.Address.AbsoluteUri, ["client_id"] = client }, cancel).ConfigureAwait(false);
        if (grant.IdToken is not { } identity || !new IdentityToken(identity).IsGenuine(Issuer, client, nonce, await Keys(cancel).ConfigureAwait(false))) throw new SignInException(SignInProblem.Untrusted);
        if (!(grant.Scope ?? visit.GetValueOrDefault("scope", "")).Split(' ').Contains(PlanScope)) throw new SignInException(SignInProblem.NotShared);
        await InTurn(() =>
        {
            Saved = Saved with { ClientId = client, Session = SessionOf(grant, identity) };
            isRejected = false;
            return Task.FromResult(true);
        }).ConfigureAwait(false);
    }

    public Task<string?> Token() => InTurn(async () =>
    {
        if (Saved.Session is not { } session) return null;
        return !isRejected && session.ExpiresAt - DateTimeOffset.UtcNow > Margin ? session.AccessToken : await Renew(session).ConfigureAwait(false);
    });

    public Task Reject() => InTurn(() => Task.FromResult(isRejected = true));

    public Task<bool> SignOut() => InTurn(async () =>
    {
        var old = Saved;
        Saved = old with { Session = null };
        if (old is not { Session: { } session, ClientId: { } client }) return true;
        try
        {
            using var request = Form(RevokePage, new() { ["token"] = session.RefreshToken, ["token_type_hint"] = "refresh_token", ["client_id"] = client });
            return (await web(request, CancellationToken.None).ConfigureAwait(false)).Status == 200;
        }
        catch (Exception error) when (error is HttpRequestException or TimeoutException) { return false; }
    });

    private async Task<string?> Renew(Session session)
    {
        if (Saved.ClientId is not { } client) return null;
        try
        {
            var grant = await Ask(new() { ["grant_type"] = "refresh_token", ["refresh_token"] = session.RefreshToken, ["client_id"] = client }, CancellationToken.None).ConfigureAwait(false);
            var renewed = SessionOf(grant, grant.IdToken ?? session.IdToken);
            Saved = Saved with { Session = renewed };
            isRejected = false;
            return renewed.AccessToken;
        }
        catch (SignInException error) when (error.Problem == SignInProblem.GaveUp)
        {
            Saved = Saved with { Session = null };
            return null;
        }
        catch (SignInException) { return session.AccessToken; }
    }

    private async Task<Grant> Ask(Dictionary<string, string> fields, CancellationToken cancel)
    {
        fields["resource"] = Service;
        int status;
        string body;
        try
        {
            using var request = Form(TokenPage, fields);
            (status, body) = await web(request, cancel).ConfigureAwait(false);
        }
        catch (Exception error) when (error is HttpRequestException or TimeoutException) { throw new SignInException(SignInProblem.Unreachable); }
        if (status == 200) return Wiring.Details<Grant>(body, Wiring.Snake) is { AccessToken: not null, RefreshToken: not null } grant ? grant : throw new SignInException(SignInProblem.Untrusted);
        var refusal = Wiring.Details<Refusal>(body, Wiring.Snake)?.Error ?? "";
        if (DeadClients.Contains(refusal)) known = Saved with { ClientId = null };
        throw new SignInException(DeadClients.Contains(refusal) || DeadRefreshes.Contains(refusal) ? SignInProblem.GaveUp : SignInProblem.Unreachable);
    }

    private async Task<IdentityToken.KeySet> Keys(CancellationToken cancel)
    {
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, KeysPage);
            var (status, body) = await web(request, cancel).ConfigureAwait(false);
            if (status != 200) throw new SignInException(SignInProblem.Unreachable);
            return Wiring.Details<IdentityToken.KeySet>(body, Wiring.Snake) ?? throw new SignInException(SignInProblem.Untrusted);
        }
        catch (Exception error) when (error is HttpRequestException or TimeoutException) { throw new SignInException(SignInProblem.Unreachable); }
    }

    private static Session SessionOf(Grant grant, string identity) => new(identity, grant.AccessToken!, grant.RefreshToken!, DateTimeOffset.UtcNow.AddSeconds(grant.ExpiresIn));

    private static string Secret(int count) => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(count));

    private static Uri Authorization(Registration registration, Uri address, string state, string nonce, string verifier)
    {
        Dictionary<string, string> fields = new()
        {
            ["client_id"] = registration.ClientId ?? Newcomer, ["ext_agent_host_id"] = registration.HostId, ["response_type"] = "code", ["redirect_uri"] = address.AbsoluteUri,
            ["scope"] = $"openid profile email offline_access resource.invoke {PlanScope}", ["resource"] = Service, ["state"] = state, ["nonce"] = nonce,
            ["code_challenge_method"] = "S256", ["code_challenge"] = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
        };
        if (registration.ClientId is null) fields["agent_name_hint"] = "Rasante";
        if (registration.Session is { } session) fields["id_token_hint"] = session.IdToken;
        return new($"{AuthorizePage}?{string.Join('&', fields.Select(field => $"{field.Key}={Uri.EscapeDataString(field.Value)}"))}");
    }

    private static HttpRequestMessage Form(string page, Dictionary<string, string> fields) => new(HttpMethod.Post, page) { Content = new FormUrlEncodedContent(fields) };
}
