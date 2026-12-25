using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace Rasante.Core.Tests;

public class RouteTests
{
    private const string Answered = """data: {"type":"content_block_delta","delta":{"type":"text_delta","text":"{\"do\":\"done\",\"text\":\"Salvo.\"}\n"}}""";
    private static readonly int Once = Route.Openings.Count * 3;
    private static readonly Snapshot Notes = new("a", "Bloco de Notas", "Contrato da Ana");
    private static readonly BrainRequest Request = new("salva o contrato da Ana", Notes, []), Long = After(), Doubtful = After(isInDoubt: true), Stuck = After(failures: 1);
    private static readonly string Fast = ClaudeBrain.Model(Request), Middle = ClaudeBrain.Model(Long);

    private static BrainRequest After(int failures = 0, bool isInDoubt = false) => new("salva o contrato da Ana", Notes, ["clicar em “Ana”"], failures: failures, screens: 1, isInDoubt: isInDoubt);

    private static string FirstRule(string body) => (string)JsonNode.Parse(body)!["system"]![0]!["text"]!;

    private static string Body(BrainRequest request, string opening)
    {
        using var message = ClaudeBrain.UrlRequest(request, new Credential.Token("a"), opening: opening);
        return new StreamReader(message.Content!.ReadAsStream()).ReadToEnd();
    }

    private sealed class Servers(string? quick, string quickFarther = "", string? gone = null)
    {
        private readonly ConcurrentQueue<string> bodies = new();
        public string[] Requests => [.. bodies];

        public async Task<(int Status, IAsyncEnumerable<string> Lines)> Answer(HttpRequestMessage request, CancellationToken cancel)
        {
            var body = await request.Content!.ReadAsStringAsync(cancel);
            bodies.Enqueue(body);
            if (quick is null) throw new HttpRequestException("sem rede");
            var sent = JsonNode.Parse(body)!;
            if ((string?)sent["model"] == gone) return (404, Array.Empty<string>().ToAsyncEnumerable());
            var rule = FirstRule(body);
            await Task.Delay(rule[..^rule.TrimStart('\n').Length] == (sent["fallbacks"] is null ? quick : quickFarther) ? 5 : 90, cancel);
            string[] lines = (bool?)sent["stream"] == true ? [Answered] : [];
            return (200, lines.ToAsyncEnumerable());
        }
    }

    private static Task Look(Route route, params (int Opening, double[] Times)[] others) =>
        route.Look(Fast, Route.Openings.Count, Clock.Now, Timing(Route.Openings.Select((opening, place) => (opening, others.FirstOrDefault(other => other.Opening == place).Times ?? [50, 50, 50])).ToDictionary(each => each.opening, each => new ConcurrentQueue<double>(each.Item2))));

    private static Func<string, Task<TimeSpan?>> Timing(Dictionary<string, ConcurrentQueue<double>> times) =>
        opening => Task.FromResult<TimeSpan?>(times[opening].TryDequeue(out var time) ? Milliseconds(time) : null);

    private static ClaudeBrain Brain(Servers servers, Route? route, string owner = "") =>
        new(() => Task.FromResult<Credential?>(new Credential.Token("a")), servers.Answer, owner: () => owner, route: route);

    [Fact] public async Task GoesWhereTheAnswerStartsSooner()
    {
        var quick = Route.Openings[2];
        Route route = new();
        Assert.Equal("", route.Opening(Fast));
        await Brain(new(quick), route).FindRoute();
        Assert.Equal(quick, route.Opening(Fast));
        Assert.Equal("", route.Opening(Middle));
        Assert.StartsWith(quick + "You operate", FirstRule(Body(Request, route.Opening(Fast))));
    }

    [Fact] public async Task TheBestTimeOfEachCountsWithoutTheFirst()
    {
        Route route = new();
        await Look(route, (3, [1, 40, 45]), (5, [90, 60, 20]));
        Assert.Equal(Route.Openings[5], route.Opening(Fast));
    }

    [Fact] public void EachOpeningIsOnlyBlankLines() =>
        Assert.Equal(["", "\n", "\n\n", "\n\n\n", "\n\n\n\n", "\n\n\n\n\n", "\n\n\n\n\n\n", "\n\n\n\n\n\n\n"], Route.Openings);

    [Fact] public async Task TwoAtOnceLookOnlyOnce()
    {
        var asked = 0;
        TaskCompletionSource<TimeSpan?> answer = new();
        Task<TimeSpan?> Timing(string opening)
        {
            Interlocked.Increment(ref asked);
            return answer.Task;
        }
        Route route = new();
        var first = route.Look(Fast, Route.Openings.Count, Clock.Now, Timing);
        await route.Look(Fast, Route.Openings.Count, Clock.Now, Timing);
        answer.SetResult(Milliseconds(5));
        await first;
        Assert.Equal(Once, asked);
    }

    [Fact] public async Task WhatIsRefusedIsNotATime()
    {
        Route route = new();
        ClaudeBrain brain = new(() => Task.FromResult<Credential?>(new Credential.Token("a")), async (request, cancel) =>
        {
            var isLast = FirstRule(await request.Content!.ReadAsStringAsync(cancel)).StartsWith(Route.Openings[^1], StringComparison.Ordinal);
            if (isLast) await Task.Delay(20, cancel);
            return (isLast ? 200 : 401, Array.Empty<string>().ToAsyncEnumerable());
        }, route: route);
        await brain.FindRoute();
        Assert.Equal(Route.Openings[^1], route.Opening(Fast));
    }

    [Fact] public async Task WithoutACredentialNothingIsSent()
    {
        Servers servers = new("");
        await new ClaudeBrain(() => Task.FromResult<Credential?>(null), servers.Answer, route: new()).FindRoute();
        Assert.Empty(servers.Requests);
    }

    [Fact] public async Task LooksWithoutSayingAnythingAboutTheUser()
    {
        Servers servers = new("");
        await Brain(servers, new(), owner: "Tadeu Quaresma").FindRoute();
        Assert.Equal(Once, servers.Requests.Length);
        Assert.All(servers.Requests, body =>
        {
            Assert.Contains("\"max_tokens\":0", body);
            Assert.DoesNotContain("\"stream\"", body);
            Assert.DoesNotContain("Quaresma", body);
        });
    }

    [Fact] public async Task LooksAgainOnlyAfterAnHour()
    {
        Servers servers = new("");
        var brain = Brain(servers, new());
        var start = Clock.Now;
        await brain.FindRoute(start);
        await brain.FindRoute(start + Seconds(3500));
        Assert.Equal(Once, servers.Requests.Length);
        await brain.FindRoute(start + Seconds(3600));
        Assert.True(servers.Requests.Length > Once);
    }

    [Theory]
    [InlineData(60, 3, 3)]
    [InlineData(62, 3, 3)]
    [InlineData(63, 0, 3 + 4 * 3)]
    [InlineData(200, 0, 3 + 4 * 3)]
    public async Task ItLooksForAnotherOnlyWhenTheOneItHasGotSlow(int now, int chosen, int asked)
    {
        var times = Route.Openings.Zip([90, 80, 70, 50]).ToDictionary(each => each.First, each => each.Second);
        ConcurrentQueue<string> openings = new();
        Task<TimeSpan?> Timing(string opening)
        {
            openings.Enqueue(opening);
            return Task.FromResult<TimeSpan?>(Milliseconds(times[opening]));
        }
        Route route = new();
        var start = Clock.Now;
        await route.Look(Middle, 4, start, Timing);
        Assert.Equal(Route.Openings[3], route.Opening(Middle));
        openings.Clear();
        (times[Route.Openings[3]], times[""]) = (now, 20);
        await route.Look(Middle, 4, start + Seconds(3600), Timing);
        Assert.Equal(Route.Openings[chosen], route.Opening(Middle));
        Assert.Equal(asked, openings.Count);
        Assert.All(openings.Take(3), opening => Assert.Equal(Route.Openings[3], opening));
        Assert.False(route.IsDue(Middle, start + Seconds(7100)));
        Assert.True(route.IsDue(Middle, start + Seconds(7200)));
    }

    [Fact] public async Task GettingSlowLittleByLittleIsNoticedToo()
    {
        var times = Route.Openings.Zip([90, 80, 70, 50]).ToDictionary(each => each.First, each => each.Second);
        Route route = new();
        var start = Clock.Now;
        foreach (var (hour, now) in new[] { 50, 60, 72 }.Index())
        {
            times[Route.Openings[3]] = now;
            if (hour == 2) times[Route.Openings[1]] = 20;
            await route.Look(Middle, 4, start + Seconds(3600 * hour), opening => Task.FromResult<TimeSpan?>(Milliseconds(times[opening])));
            Assert.Equal(Route.Openings[hour == 2 ? 1 : 3], route.Opening(Middle));
        }
    }

    [Fact] public async Task WithoutTheNetworkItKeepsTheOneItHasAndLooksAgainLater()
    {
        Servers servers = new(null);
        Route route = new();
        var brain = Brain(servers, route);
        await brain.FindRoute();
        var once = servers.Requests.Length;
        Assert.Equal("", route.Opening(Fast));
        await brain.FindRoute();
        Assert.True(servers.Requests.Length > once);
    }

    [Fact] public async Task AConnectionThatDropsInTheMiddleOfTheAnswerKeepsTheOneItHas()
    {
        static async IAsyncEnumerable<string> Dropped()
        {
            await Task.Yield();
            yield return "data: {}";
            throw new IOException("a conexão caiu");
        }
        Route route = new();
        await new ClaudeBrain(() => Task.FromResult<Credential?>(new Credential.Token("a")), (_, _) => Task.FromResult((200, Dropped())), route: route).FindRoute();
        Assert.Equal("", route.Opening(Fast));
    }

    [Fact] public async Task TheFirstRequestIsNotHeldByTheSearch()
    {
        Servers servers = new(Route.Openings[1]);
        Route route = new();
        Assert.Equal([Done("Salvo.")], await Brain(servers, route).Plan(Request).ToListAsync());
        Assert.True((bool?)JsonNode.Parse(servers.Requests[0])!["stream"]);
        await WaitUntil(() => route.Opening(Fast) != "");
        Assert.Equal(Route.Openings[1], route.Opening(Fast));
    }

    [Fact] public async Task TheModelOfLongTasksHasItsOwnRoute()
    {
        Servers servers = new(Route.Openings[2], Route.Openings[3]);
        Route route = new();
        var brain = Brain(servers, route);
        await brain.Plan(Long).ToListAsync();
        await WaitUntil(() => route.Opening(Middle) != "");
        Assert.Equal(Route.Openings[3], route.Opening(Middle));
        Assert.Equal("", route.Opening(Fast));
        var real = JsonNode.Parse(servers.Requests[0])!;
        JsonNode[] probes = [.. servers.Requests.Skip(1).Select(body => JsonNode.Parse(body)!)];
        var rule = FirstRule(servers.Requests[0]);
        Assert.True((bool?)real["stream"]);
        Assert.StartsWith("You operate", rule);
        Assert.Equal(4 * 3, probes.Length);
        Assert.Equal(Route.Openings.Take(4).Select(opening => opening + rule).ToHashSet(), servers.Requests.Skip(1).Select(FirstRule).ToHashSet());
        Assert.All(probes, probe =>
        {
            Assert.Equal(0, (int)probe["max_tokens"]!);
            Assert.All(["model", "thinking", "output_config", "fallbacks"], part => Assert.True(JsonNode.DeepEquals(real[part], probe[part]), part));
        });
        await brain.Plan(Long).ToListAsync();
        Assert.Equal(Route.Openings[3] + rule, FirstRule(servers.Requests[^1]));
        Assert.Equal(probes.Length + 2, servers.Requests.Length);
        await brain.FindRoute();
        Assert.Equal(Route.Openings[2], route.Opening(Fast));
        Assert.Equal(Route.Openings[3], route.Opening(Middle));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSearchForOneModelDoesNotCountForTheOther(bool startsWithTheLong)
    {
        Servers servers = new(Route.Openings[2], Route.Openings[3]);
        Route route = new();
        var brain = Brain(servers, route);
        foreach (var isLong in new[] { startsWithTheLong, !startsWithTheLong })
        {
            await brain.Plan(isLong ? Long : Request).ToListAsync();
            await WaitUntil(() => route.Opening(isLong ? Middle : Fast) != "");
        }
        Assert.Equal((Route.Openings[2], Route.Openings[3]), (route.Opening(Fast), route.Opening(Middle)));
    }

    [Fact] public async Task TheEndOfTheAnswerDoesNotWaitForTheSearch()
    {
        TaskCompletionSource search = new();
        ClaudeBrain brain = new(() => Task.FromResult<Credential?>(new Credential.Token("a")), async (request, cancel) =>
        {
            var isReal = (bool?)JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancel))!["stream"] == true;
            if (!isReal) await search.Task;
            return (200, (isReal ? new[] { Answered } : []).ToAsyncEnumerable());
        }, route: new());
        Assert.Equal([Done("Salvo.")], await brain.Plan(Request).ToListAsync().AsTask().WaitAsync(Seconds(10)));
        search.SetResult();
    }

    [Fact] public async Task TheOneThatWasFoundStaysWhenTheNextSearchFails()
    {
        Route route = new();
        await Look(route, (3, [1, 10, 10]));
        await route.Look(Fast, Route.Openings.Count, Clock.Now + Seconds(3600), _ => Task.FromResult<TimeSpan?>(null));
        Assert.Equal(Route.Openings[3], route.Opening(Fast));
        Assert.True(route.IsDue(Fast));
    }

    [Fact] public async Task EachProbeAsksForTheSameHeadersAsTheRequest()
    {
        ConcurrentQueue<string> betas = new();
        ClaudeBrain brain = new(() => Task.FromResult<Credential?>(new Credential.Token("a")), async (request, cancel) =>
        {
            betas.Enqueue(string.Join(',', request.Headers.TryGetValues("anthropic-beta", out var values) ? values : []));
            var isReal = (bool?)JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancel))!["stream"] == true;
            return (200, (isReal ? new[] { Answered } : []).ToAsyncEnumerable());
        }, route: new());
        await brain.Plan(Long).ToListAsync();
        await WaitUntil(() => betas.Count == 1 + 4 * 3);
        Assert.Equal("server-side-fallback-2026-07-01", Assert.Single(betas.Distinct()));
        betas.Clear();
        await brain.FindRoute();
        Assert.Equal("", Assert.Single(betas.Distinct()));
    }

    [Fact] public async Task AModelThatIsNoLongerServedIsNotSearched()
    {
        Servers servers = new("", gone: Middle);
        await Brain(servers, new()).Plan(Long).ToListAsync();
        await Task.Delay(50);
        Assert.Equal(2, servers.Requests.Length);
    }

    public static TheoryData<BrainRequest> SeldomUsed => new(Doubtful, Stuck);

    [Theory, MemberData(nameof(SeldomUsed))]
    public async Task TheModelsThatAreSeldomUsedAreNotSearched(BrainRequest request)
    {
        Assert.DoesNotContain(ClaudeBrain.Model(request), new[] { Fast, Middle });
        Servers servers = new("");
        await Brain(servers, new()).Plan(request).ToListAsync();
        await Task.Delay(50);
        Assert.Single(servers.Requests);
    }

    [Fact] public async Task WithoutARouteNothingIsSearched()
    {
        Servers servers = new("");
        var brain = Brain(servers, null);
        Assert.Equal([Done("Salvo.")], await brain.Plan(Request).ToListAsync());
        await brain.FindRoute();
        await Task.Delay(50);
        Assert.Single(servers.Requests);
    }
}
