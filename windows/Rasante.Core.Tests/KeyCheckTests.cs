namespace Rasante.Core.Tests;

public class KeyCheckTests
{
    [Theory]
    [InlineData(Provider.Claude, 200, "{}", true)]
    [InlineData(Provider.Claude, 401, """{"type":"error"}""", false)]
    [InlineData(Provider.ChatGPT, 200, "{}", true)]
    [InlineData(Provider.ChatGPT, 401, """{"error":{"code":"invalid_api_key"}}""", false)]
    [InlineData(Provider.ChatGPT, 403, "{}", true)]
    [InlineData(Provider.Gemini, 200, "{}", true)]
    [InlineData(Provider.Gemini, 400, """{"error":{"details":[{"reason":"API_KEY_INVALID"}]}}""", false)]
    [InlineData(Provider.Gemini, 403, "{}", false)]
    [InlineData(Provider.Gemini, 503, "{}", true)]
    public async Task AKeyIsCheckedBeforeItIsKept(Provider provider, int status, string body, bool isGood)
    {
        string? sent = null;
        Assert.Equal(isGood, await provider.Accepts("chave", (request, _) =>
        {
            Assert.Equal((HttpMethod.Get, null), (request.Method, request.Content));
            Assert.DoesNotContain("chave", request.RequestUri!.AbsoluteUri);
            sent = string.Join('\n', request.Headers.SelectMany(header => header.Value));
            return Task.FromResult((status, body));
        }));
        Assert.Contains("chave", sent);
    }

    [Fact] public async Task WithoutInternetTheKeyIsNeitherGoodNorBad() =>
        await Assert.ThrowsAsync<HttpRequestException>(() => Provider.Gemini.Accepts("chave", (_, _) => throw new HttpRequestException("caiu")));

    [Theory]
    [InlineData("chave")]
    [InlineData(" chave\n")]
    [InlineData("\"chave\"")]
    [InlineData("“chave”")]
    public void WhatCameAlongWithTheKeyIsLeftOut(string pasted) => Assert.Equal("chave", KeyCheck.Cleaned(pasted));
}
