using System.Net;
using System.Security.Cryptography;
using System.Text;
using Rasante.Ears;
using Xunit;

namespace Rasante.Core.Tests;

public sealed class SpeechModelsTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"rasante-{Guid.NewGuid():N}");
    private readonly Site site = new();

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    /// <summary>Um site de mentira, que pode cair no meio ou mandar outra coisa.</summary>
    private sealed class Site : HttpMessageHandler
    {
        public Dictionary<string, byte[]> Files { get; } = new() { ["/a"] = Encoding.UTF8.GetBytes("primeiro arquivo"), ["/b"] = Encoding.UTF8.GetBytes("segundo") };
        public List<string> Asked { get; } = [];
        public bool KnowsRanges { get; set; } = true;
        public bool NeverAnswers { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (NeverAnswers) await Task.Delay(Timeout.Infinite, cancel);
            var path = request.RequestUri!.AbsolutePath;
            var from = (int?)request.Headers.Range?.Ranges.Single().From ?? 0;
            Asked.Add($"{path} {from}");
            var isPartial = from > 0 && KnowsRanges;
            return new(isPartial ? HttpStatusCode.PartialContent : HttpStatusCode.OK) { Content = new ByteArrayContent(isPartial ? Files[path][from..] : Files[path]) };
        }
    }

    private SpeechModels Models() => new(folder, [Part("um/a", "/a", "primeiro arquivo"), Part("dois/b", "/b", "segundo")]);

    private static SpeechModels.Part Part(string name, string path, string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        return new(name, $"https://exemplo.test{path}", bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    private sealed class Steps : List<double>, IProgress<double> { public void Report(double value) => Add(value); }

    [Fact]
    public async Task DownloadsOnlyOnceAndShowsHowFarItIs()
    {
        var models = Models();
        var steps = new Steps();
        Assert.False(models.AreReady);
        await models.DownloadAsync(new(site), steps);
        Assert.True(models.AreReady);
        Assert.Equal(1, steps[^1]);
        Assert.Equal(steps.Order(), steps);
        await models.DownloadAsync(new(site));
        Assert.Equal(["/a 0", "/b 0"], site.Asked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ContinuesFromWhereItStopped(bool knowsRanges)
    {
        site.KnowsRanges = knowsRanges;
        Directory.CreateDirectory(Path.Combine(folder, "um"));
        await File.WriteAllTextAsync(Path.Combine(folder, "um", "a.part"), "primeiro");
        await Models().DownloadAsync(new(site));
        Assert.Equal("/a 8", site.Asked[0]);
        Assert.Equal("primeiro arquivo", await File.ReadAllTextAsync(Path.Combine(folder, "um", "a")));
    }

    /// <summary>Um servidor mudo não pode parecer que foi você quem desistiu: a tela ficaria parada, sem oferecer outra tentativa.</summary>
    [Fact]
    public async Task ASilentServerIsANetworkProblem()
    {
        site.NeverAnswers = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => Models().DownloadAsync(new(site) { Timeout = TimeSpan.FromMilliseconds(50) }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Models().DownloadAsync(new(site), cancel: new(canceled: true)));
    }

    /// <summary>Cada aviso redesenha a janela, e o arquivo de verdade chega em quase 50 mil pedaços.</summary>
    [Fact]
    public async Task TellsHowFarItIsOnlyWhenThePercentageChanges()
    {
        var content = new string('a', 20_000_000);
        site.Files["/a"] = Encoding.UTF8.GetBytes(content);
        var steps = new Steps();
        await new SpeechModels(folder, [Part("a", "/a", content)]).DownloadAsync(new(site), steps);
        Assert.InRange(steps.Count, 50, 101);
        Assert.Equal(1, steps[^1]);
    }

    /// <summary>A biblioteca de voz não reclama de um modelo que não abriu: derruba o programa inteiro na primeira leitura.</summary>
    [Fact]
    public void AModelThatDoesNotOpenIsAnErrorAndNotACrash() => Assert.ThrowsAny<IOException>(() => new Ear(folder));

    [Fact]
    public async Task EnglishOnlyDownloadsTheModelThatKnowsIt()
    {
        SpeechModels models = new(folder, [Part("small/a", "/a", "primeiro arquivo"), Part("large/b", "/b", "segundo")]);
        await In(Language.English, async () =>
        {
            await models.DownloadAsync(new(site));
            Assert.True(models.AreReady);
        });
        Assert.Equal(["/b 0"], site.Asked);
        Assert.False(models.AreReady);
        await models.DownloadAsync(new(site));
        Assert.True(models.AreReady);
        Assert.Equal(["/b 0", "/a 0"], site.Asked);
    }

    /// <summary>Um arquivo trocado no caminho não é usado, e a tentativa seguinte começa do zero.</summary>
    [Fact]
    public async Task RefusesAnythingElse()
    {
        site.Files["/a"] = Encoding.UTF8.GetBytes("trocado, mas igu");
        await Assert.ThrowsAsync<InvalidDataException>(() => Models().DownloadAsync(new(site)));
        Assert.False(Models().AreReady);
        site.Files["/a"] = Encoding.UTF8.GetBytes("primeiro arquivo");
        await Models().DownloadAsync(new(site));
        Assert.True(Models().AreReady);
        Assert.Equal("/a 0", site.Asked[1]);
    }
}
