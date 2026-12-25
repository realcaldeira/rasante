using System.Text.Json;
using System.Text.Json.Nodes;

namespace Rasante.Core.Tests;

public class ProviderTests
{
    private const string Finished = """{"do":"done","text":"Salvo."}""";
    private static readonly Snapshot Mail = new("outlook", "Outlook", elements: [new(1, "button", "Salvar")]);
    private static readonly ScreenPhoto Photo = new([1, 2, 3], 1456, 910, new(0, 0, 2912, 1820), []);
    public static readonly TheoryData<Provider> Everyone = [Provider.Claude, Provider.ChatGPT, Provider.Gemini];

    private sealed class Service(params (int Status, string[] Lines)[] answers)
    {
        private readonly Queue<(int Status, string[] Lines)> answers = new(answers);
        public List<(Uri Address, string? Bearer, string? Key, string Body)> Requests { get; } = [];

        public Task<(int Status, IAsyncEnumerable<string> Lines)> Answer(HttpRequestMessage request, CancellationToken cancel)
        {
            using StreamReader reader = new(request.Content!.ReadAsStream(cancel));
            Requests.Add((request.RequestUri!, request.Headers.Authorization?.ToString(), request.Headers.TryGetValues("x-goog-api-key", out var keys) ? keys.Single() : null, reader.ReadToEnd()));
            var (status, lines) = answers.Count > 1 ? answers.Dequeue() : answers.Peek();
            return Task.FromResult((status, lines.ToAsyncEnumerable()));
        }

        public string[] Models => [.. Requests.Select(request => request.Address.AbsolutePath.Contains("/models/") ? request.Address.Segments[^1].Split(':')[0] : (string)JsonNode.Parse(request.Body)!["model"]!)];
        public JsonNode Body => JsonNode.Parse(Requests[0].Body)!;
    }

    private static BrainRequest Asked(string said = "grava o rascunho", int failures = 0, int screens = 0, ScreenPhoto[]? photos = null) =>
        new(said, Mail, [], failures: failures, screens: screens, photos: photos);

    private static ModelBrain Brain(Provider provider, Service service, string? model = null, Credential? access = null) =>
        new(() => Task.FromResult<Credential?>(access ?? new Credential.ApiKey("chave")), service.Answer, renewal: TimeSpan.FromMilliseconds(1), provider: provider, chosen: model);

    private static Task<List<PlanLine>> Ask(ModelBrain brain, BrainRequest? request = null) => brain.Plan(request ?? Asked()).ToListAsync().AsTask();

    private static async Task<BrainError> Failure(ModelBrain brain) => (await Assert.ThrowsAsync<BrainException>(() => Ask(brain))).Error;

    private static string Data(object made) => "data: " + JsonSerializer.Serialize(made);

    private static string[] Stream(Provider provider, params string[] pieces) => provider switch
    {
        Provider.Claude => [.. pieces.Select(text => Data(new { type = "content_block_delta", delta = new { type = "text_delta", text } }))],
        Provider.ChatGPT =>
        [
            "event: response.created", Data(new { type = "response.created", response = new { } }), .. pieces.Select(delta => Data(new { type = "response.output_text.delta", delta })),
            Data(new { type = "response.completed", response = new { usage = new { input_tokens = 3000, input_tokens_details = new { cached_tokens = 2600 }, output_tokens = 42 } } }),
        ],
        _ =>
        [
            .. pieces.Select(text => Data(new { candidates = new[] { new { content = new { parts = new[] { new { text } }, role = "model" } } } })),
            Data(new { candidates = new[] { new { content = new { parts = new[] { new { text = "" } } }, finishReason = "STOP" } }, usageMetadata = new { promptTokenCount = 3000, cachedContentTokenCount = 2600, candidatesTokenCount = 30, thoughtsTokenCount = 12 } }),
        ],
    };

    [Theory, MemberData(nameof(Everyone))] public async Task EveryServiceBringsTheSameSteps(Provider provider)
    {
        Service service = new((200, Stream(provider, "{\"do\":\"click\",", "\"ref\":1}\n", Finished)));
        Assert.Equal([Do(new Step.ClickRef(1)), Done("Salvo.")], await Ask(Brain(provider, service)));
        Assert.Single(service.Requests);
    }

    [Theory, MemberData(nameof(Everyone))] public async Task EveryServiceGetsTheSameInstructionsAndWords(Provider provider)
    {
        Service service = new((200, Stream(provider, Finished)));
        await Ask(Brain(provider, service), Asked(photos: [Photo]));
        foreach (var words in new[] { "You operate the user's Windows PC by yourself", "You can also see the screens", "<request>\\ngrava o rascunho\\n</request>", "Salvar", "AQID" })
            Assert.Contains(words, service.Requests[0].Body);
    }

    [Fact] public async Task ChatGPTIsAskedAsItsPageSays()
    {
        Service service = new((200, Stream(Provider.ChatGPT, Finished)));
        await Ask(Brain(Provider.ChatGPT, service, access: new Credential.Token("acesso")), Asked(photos: [Photo]));
        var (address, bearer, _, _) = service.Requests[0];
        Assert.Equal(("https://api.openai.com/v1/responses", "Bearer acesso"), (address.AbsoluteUri, bearer));
        Assert.Equal(["input", "model", "reasoning", "store", "stream"], service.Body.AsObject().Select(field => field.Key).Order());
        Assert.False((bool)service.Body["store"]!);
        Assert.True((bool)service.Body["stream"]!);
        Assert.Equal(["developer", "user"], service.Body["input"]!.AsArray().Select(message => (string)message!["role"]!));
        Assert.Equal("data:image/jpeg;base64,AQID", (string)service.Body["input"]![1]!["content"]!.AsArray().Single(part => (string)part!["type"]! == "input_image")!["image_url"]!);
    }

    [Fact] public async Task GeminiIsAskedAsItsPageSays()
    {
        Service service = new((200, Stream(Provider.Gemini, Finished)));
        await Ask(Brain(Provider.Gemini, service), Asked(photos: [Photo]));
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-3.5-flash-lite:streamGenerateContent?alt=sse", service.Requests[0].Address.AbsoluteUri);
        Assert.Equal("chave", service.Requests[0].Key);
        Assert.Equal(["contents", "generationConfig", "systemInstruction"], service.Body.AsObject().Select(field => field.Key).Order());
        var picture = Assert.Single(service.Body["contents"]![0]!["parts"]!.AsArray(), part => part!["inlineData"] is not null)!["inlineData"]!;
        Assert.Equal(("image/jpeg", "AQID"), ((string)picture["mimeType"]!, (string)picture["data"]!));
    }

    [Theory]
    [InlineData(Provider.ChatGPT, "gpt-6-luna", "gpt-6.1-terra", "gpt-6.2-sol")]
    [InlineData(Provider.Gemini, "gemini-3.5-flash-lite", "gemini-3.6-flash", "gemini-3.8-flash")]
    public async Task AutomaticMovesUpWithTheTask(Provider provider, string quick, string steady, string strong)
    {
        Service service = new((200, Stream(provider, Finished)));
        foreach (var request in new[] { Asked(), Asked(screens: 1), Asked(failures: 1) }) await Ask(Brain(provider, service), request);
        Assert.Equal([quick, steady, strong], service.Models);
    }

    [Theory, MemberData(nameof(Everyone))] public async Task TheChosenModelDoesEverything(Provider provider)
    {
        foreach (var model in provider.Models)
        {
            Service service = new((200, Stream(provider, Finished)));
            foreach (var request in new[] { Asked(), Asked(screens: 1), Asked(failures: 1) }) await Ask(Brain(provider, service, model.Id), request);
            Assert.Equal([model.Id, model.Id, model.Id], service.Models);
        }
    }

    [Theory]
    [InlineData("gpt-6-luna", 0, "none")]
    [InlineData("gpt-6-luna", 1, "low")]
    [InlineData("gpt-6.1-terra", 0, "none")]
    [InlineData("gpt-6.2-sol", 0, "low")]
    [InlineData("gpt-6.3-astra", 0, "low")]
    public async Task ChatGPTThinksOnlyWhenItHelps(string model, int screens, string effort)
    {
        Service service = new((200, Stream(Provider.ChatGPT, Finished)));
        await Ask(Brain(Provider.ChatGPT, service, model), Asked(screens: screens));
        Assert.Equal(effort, (string)service.Body["reasoning"]!["effort"]!);
    }

    [Theory]
    [InlineData("gemini-3.5-flash-lite", 0, "minimal")]
    [InlineData("gemini-3.6-flash", 1, "low")]
    [InlineData("gemini-3.6-flash", 0, "minimal")]
    [InlineData("gemini-3.8-flash", 0, "low")]
    public async Task GeminiThinksOnlyWhenItHelps(string model, int screens, string level)
    {
        Service service = new((200, Stream(Provider.Gemini, Finished)));
        await Ask(Brain(Provider.Gemini, service, model), Asked(screens: screens));
        Assert.Equal(level, (string)service.Body["generationConfig"]!["thinkingConfig"]!["thinkingLevel"]!);
    }

    [Theory]
    [InlineData(Provider.Claude, "[728,455]")]
    [InlineData(Provider.ChatGPT, "[728,455]")]
    [InlineData(Provider.Gemini, "[500,500]")]
    public async Task APlaceInAPictureIsTheSamePlaceOnTheScreen(Provider provider, string middle)
    {
        Service service = new((200, Stream(provider, $$"""{"do":"click","name":"balão","at":{{middle}}}""")));
        var lines = await Ask(Brain(provider, service), Asked("clica no balão", photos: [Photo]));
        var spot = Assert.IsType<Step.ClickAt>(Assert.IsType<PlanLine.Step>(lines[0]).Value).Spot;
        Assert.Equal(1456, spot.Area.X + spot.Area.Width / 2, 2.0);
        Assert.Equal(910, spot.Area.Y + spot.Area.Height / 2, 2.0);
        var sent = service.Requests[0].Body;
        Assert.Equal(provider != Provider.Gemini, sent.Contains("1456x910 pixels"));
        Assert.Equal(provider == Provider.Gemini, sent.Contains("from 0 at its left edge to 1000"));
    }

    [Fact] public async Task WhatGeminiThinksIsNotAStep()
    {
        var thinking = Data(new { candidates = new[] { new { content = new { parts = new[] { new { text = "hum", thought = true } } } } } });
        Assert.Equal([Done("Salvo.")], await Ask(Brain(Provider.Gemini, new((200, [thinking, .. Stream(Provider.Gemini, Finished)])))));
    }

    [Fact] public async Task AChatGPTAnswerWithoutAnEndIsNotTrusted() =>
        Assert.Equal(new BrainError.Truncated(), await Failure(Brain(Provider.ChatGPT, new((200, Stream(Provider.ChatGPT, Finished + "\n")[..^1])))));

    public static readonly TheoryData<Provider, string, BrainError> Halfway = new()
    {
        { Provider.ChatGPT, """{"type":"response.failed","response":{"error":{"code":"subscription_sharing_usage_limit_exceeded"}}}""", new BrainError.Limit(Provider.ChatGPT) },
        { Provider.ChatGPT, """{"type":"response.failed","response":{"error":{"code":"server_error"}}}""", new BrainError.Service("server_error") },
        { Provider.ChatGPT, """{"type":"response.incomplete","response":{"incomplete_details":{"reason":"content_filter"}}}""", new BrainError.Refused() },
        { Provider.ChatGPT, """{"type":"response.incomplete","response":{"incomplete_details":{"reason":"max_output_tokens"}}}""", new BrainError.Truncated() },
        { Provider.ChatGPT, """{"type":"error","code":"rate_limit_exceeded","message":"x"}""", new BrainError.Service("rate_limit_exceeded") },
        { Provider.Gemini, """{"promptFeedback":{"blockReason":"SAFETY"}}""", new BrainError.Refused() },
        { Provider.Gemini, """{"candidates":[{"finishReason":"PROHIBITED_CONTENT"}]}""", new BrainError.Refused() },
        { Provider.Gemini, """{"candidates":[{"finishReason":"MAX_TOKENS"}]}""", new BrainError.Truncated() },
        { Provider.Gemini, """{"candidates":[{"finishReason":"OTHER"}]}""", new BrainError.Service("OTHER") },
    };

    [Theory, MemberData(nameof(Halfway))] public async Task AnAnswerThatStopsHalfwayIsAnError(Provider provider, string line, BrainError expected) =>
        Assert.Equal(expected, await Failure(Brain(provider, new((200, ["data: " + line])))));

    public static readonly TheoryData<Provider, int, string, BrainError> Accounts = new()
    {
        { Provider.ChatGPT, 429, """{"error":{"code":"subscription_sharing_usage_limit_exceeded"}}""", new BrainError.Limit(Provider.ChatGPT) },
        { Provider.ChatGPT, 429, """{"error":{"code":"insufficient_quota"}}""", new BrainError.NoCredit(Provider.ChatGPT) },
        { Provider.ChatGPT, 429, """{"error":{"code":"rate_limit_exceeded"}}""", new BrainError.Http(429) },
        { Provider.ChatGPT, 403, """{"error":{"code":"subscription_sharing_user_not_eligible"}}""", new BrainError.NotAllowed(Provider.ChatGPT) },
        { Provider.ChatGPT, 403, """{"detail":"Not available in this region."}""", new BrainError.NotAllowed(Provider.ChatGPT) },
        { Provider.ChatGPT, 401, """{"error":{"code":"invalid_api_key"}}""", new BrainError.Unauthorized() },
        { Provider.ChatGPT, 400, """{"error":{"code":"invalid_request_error"}}""", new BrainError.Http(400) },
        { Provider.Gemini, 400, """{"error":{"code":400,"status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_INVALID"}]}}""", new BrainError.Unauthorized() },
        { Provider.Gemini, 400, """{"error":{"code":400,"status":"INVALID_ARGUMENT"}}""", new BrainError.Http(400) },
        { Provider.Gemini, 400, """{"error":{"code":400,"status":"FAILED_PRECONDITION"}}""", new BrainError.NotAllowed(Provider.Gemini) },
        { Provider.Gemini, 403, """{"error":{"code":403,"status":"PERMISSION_DENIED"}}""", new BrainError.NotAllowed(Provider.Gemini) },
        { Provider.Gemini, 429, """{"error":{"code":429,"details":[{"violations":[{"quotaId":"GenerateRequestsPerDayPerProjectPerModel-FreeTier"}]}]}}""", new BrainError.Limit(Provider.Gemini) },
        { Provider.Gemini, 429, """{"error":{"code":429,"details":[{"violations":[{"quotaId":"GenerateRequestsPerMinutePerProjectPerModel"}]}]}}""", new BrainError.Http(429) },
        { Provider.Claude, 400, """{"type":"error","error":{"type":"invalid_request_error","message":"Your credit balance is too low to access the Anthropic API."}}""", new BrainError.NoCredit(Provider.Claude) },
        { Provider.Claude, 400, """{"type":"error","error":{"type":"invalid_request_error","message":"x"}}""", new BrainError.Http(400) },
        { Provider.Claude, 429, """{"type":"error","error":{"type":"rate_limit_error"}}""", new BrainError.Http(429) },
    };

    [Theory, MemberData(nameof(Accounts))] public async Task SaysWhatIsWrongWithTheAccount(Provider provider, int status, string body, BrainError expected) =>
        Assert.Equal(expected, await Failure(Brain(provider, new((status, [body])))));

    [Fact] public void EveryProblemIsToldInWordsThatSayWhatToDo()
    {
        foreach (var provider in Providers.All)
            Assert.All((BrainError[])[new BrainError.Limit(provider), new BrainError.NoCredit(provider), new BrainError.NotAllowed(provider)], error =>
            {
                Assert.Contains(provider.Name, error.Description);
                Assert.Contains("Ajustes", error.Description);
            });
        Assert.Contains("Ajustes", new BrainError.Unavailable().Description);
        Assert.DoesNotContain("429", new BrainError.Http(429).Description);
    }

    [Theory]
    [InlineData(404, """{"error":{"code":"model_not_found","message":"The model does not exist or you do not have access to it."}}""")]
    [InlineData(400, """{"error":{"code":"subscription_sharing_unsupported_capability","param":"model"}}""")]
    [InlineData(400, """{"detail":"The model is not supported when using a ChatGPT account."}""")]
    public async Task APlanWithoutTheBiggerModelsStaysOnTheFirst(int status, string answer)
    {
        Service service = new((status, [answer]), (200, Stream(Provider.ChatGPT, Finished)));
        Assert.Equal([Done("Salvo.")], await Ask(Brain(Provider.ChatGPT, service), Asked(screens: 1)));
        Assert.Equal(["gpt-6.1-terra", "gpt-6-luna"], service.Models);
    }

    [Fact] public async Task TheChosenModelIsNeverSwappedInSilence()
    {
        Service service = new((404, ["""{"error":{"code":"model_not_found"}}"""]), (200, Stream(Provider.ChatGPT, Finished)));
        Assert.Equal(new BrainError.Unavailable(), await Failure(Brain(Provider.ChatGPT, service, "gpt-6.3-astra")));
        Assert.Single(service.Requests);
    }

    private static async Task<Measure> Measured(ModelBrain brain)
    {
        Trace trace = new(MeasureMode.Text);
        await foreach (var _ in Trace.With(trace, () => brain.Plan(Asked()))) { }
        return trace.Finish(new Outcome.Done(""));
    }

    [Theory]
    [InlineData(Provider.ChatGPT, "gpt-6-luna")]
    [InlineData(Provider.Gemini, "gemini-3.5-flash-lite")]
    public async Task WhatWasSpentIsCounted(Provider provider, string model)
    {
        var call = Assert.Single((await Measured(Brain(provider, new((200, Stream(provider, Finished)))))).Calls);
        Assert.Equal((model, new TokenUsage(400, 42, 2600)), (call.Model, call.Usage));
        Assert.NotNull(call.FirstToken);
        Assert.True(call.Cost > 0);
    }

    [Fact] public async Task WhatThePlanCoversCostsNothingMore()
    {
        var measure = await Measured(Brain(Provider.ChatGPT, new((200, Stream(Provider.ChatGPT, Finished))), access: new Credential.Token("acesso")));
        Assert.Equal(0, Assert.Single(measure.Calls).Cost);
        Assert.Contains("\"isInPlan\":true", measure.Line);
    }

    [Fact] public void EveryModelHasAPriceAndAName()
    {
        TokenUsage million = new(1_000_000, 1_000_000);
        foreach (var provider in Providers.All)
        {
            Assert.All(Enum.GetValues<Tier>().Select(tier => provider.ModelFor(tier)).Concat(provider.Models.Select(model => model.Id)), id => Assert.True(ModelCall.CostOf(million, id) > 0, id));
            Assert.All(provider.Models, model => Assert.True(model.Name != "" && model.Detail != ""));
        }
        Assert.Equal(6, ModelCall.CostOf(million, "gpt-6.1-terra")!.Value, 3);
    }

    [Fact] public void AModelThatNoLongerExistsGoesBackToAutomatic()
    {
        Assert.Null(new ModelChoice(Provider.Gemini, "gemini-1.0-pro").Model);
        Assert.Null(new ModelChoice(Provider.Gemini, "claude-opus-5-6").Model);
        Assert.Equal("Gemini 3.6 Flash", new ModelChoice(Provider.Gemini, "gemini-3.6-flash").Name);
    }

    [Fact] public async Task TheBrainInUseIsTheOneChosenNow()
    {
        Dictionary<Provider, Service> services = new() { [Provider.Claude] = new((200, Stream(Provider.Claude, Finished))), [Provider.Gemini] = new((200, Stream(Provider.Gemini, Finished))) };
        var chosen = Provider.Claude;
        ChosenBrain brain = new(() => Brain(chosen, services[chosen]));
        foreach (var provider in new[] { Provider.Claude, Provider.Gemini, Provider.Claude })
        {
            chosen = provider;
            await foreach (var _ in brain.Plan(Asked())) { }
        }
        Assert.Equal((2, 1), (services[Provider.Claude].Requests.Count, services[Provider.Gemini].Requests.Count));
    }
}
