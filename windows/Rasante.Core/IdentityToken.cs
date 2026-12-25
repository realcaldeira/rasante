using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Rasante.Core;

internal sealed record IdentityToken(string Text)
{
    internal sealed record Key(string? Kid, string? Kty, string? N, string? E);
    internal sealed record KeySet(Key[]? Keys);
    private sealed record Head(string? Alg, string? Kid);
    private sealed record Claims(string? Iss, JsonElement Aud, double Exp, string? Nonce);

    public bool IsGenuine(string issuer, string audience, string nonce, KeySet keys, DateTimeOffset? now = null)
    {
        var pieces = Text.Split('.');
        if (pieces.Length != 3 || Decoded<Head>(pieces[0]) is not { Alg: "RS256" } head || Decoded<Claims>(pieces[1]) is not { } claims || Bytes(pieces[2]) is not { } signature) return false;
        if (claims.Iss != issuer || !Audiences(claims.Aud).Contains(audience) || claims.Nonce != nonce || claims.Exp <= (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds()) return false;
        var signed = Encoding.ASCII.GetBytes($"{pieces[0]}.{pieces[1]}");
        return (keys.Keys ?? []).Any(key => key.Kty == "RSA" && (head.Kid is null || head.Kid == key.Kid) && IsSigned(signed, signature, key));
    }

    private static IEnumerable<string?> Audiences(JsonElement claimed) => claimed.ValueKind switch
    {
        JsonValueKind.String => [claimed.GetString()],
        JsonValueKind.Array => claimed.EnumerateArray().Where(one => one.ValueKind == JsonValueKind.String).Select(one => one.GetString()),
        _ => [],
    };

    private static bool IsSigned(byte[] signed, byte[] signature, Key key)
    {
        if (Bytes(key.N) is not { } modulus || Bytes(key.E) is not { } exponent) return false;
        try
        {
            using var rsa = RSA.Create(new RSAParameters { Modulus = modulus, Exponent = exponent });
            return rsa.VerifyData(signed, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (CryptographicException) { return false; }
    }

    private static T? Decoded<T>(string piece) where T : class => Bytes(piece) is { } bytes ? Wiring.Details<T>(Encoding.UTF8.GetString(bytes), Wiring.Snake) : null;

    private static byte[]? Bytes(string? text)
    {
        try { return text is null ? null : Base64Url.DecodeFromChars(text); }
        catch (FormatException) { return null; }
    }
}
