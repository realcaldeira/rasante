namespace Rasante.Core;

public sealed record AIModel(string Id, string Name, string Detail);

public enum Provider { Claude, ChatGPT, Gemini }

internal enum Tier { Quick, Prompt, Steady, Strong }

public static class Providers
{
    public static readonly IReadOnlyList<Provider> All = Enum.GetValues<Provider>();

    private static AIModel[] Claude =>
    [
        new("claude-haiku-5-5", "Haiku 5.5", Tr("o mais rápido e barato", "the fastest and cheapest")), new("claude-sonnet-5-6", "Sonnet 5.6", Tr("equilibrado", "balanced")), new("claude-opus-5-6", "Opus 5.6", Tr("o mais capaz", "the most capable")),
    ];
    private static AIModel[] ChatGPT =>
    [
        new("gpt-6-luna", "GPT-6 Luna", Tr("o mais barato", "the cheapest")), new("gpt-6.1-terra", "GPT-6.1 Terra", Tr("equilibrado", "balanced")),
        new("gpt-6.2-sol", "GPT-6.2 Sol", Tr("mais capaz", "more capable")), new("gpt-6.3-astra", "GPT-6.3 Astra", Tr("o mais capaz e o mais caro", "the most capable and most expensive")),
    ];
    private static AIModel[] Gemini =>
    [
        new("gemini-3.5-flash-lite", "Gemini 3.5 Flash-Lite", Tr("o mais barato", "the cheapest")), new("gemini-3.6-flash", "Gemini 3.6 Flash", Tr("equilibrado", "balanced")), new("gemini-3.8-flash", "Gemini 3.8 Flash", Tr("o mais capaz", "the most capable")),
    ];

    extension(Provider provider)
    {
        public string Name => provider.ToString();

        public IReadOnlyList<AIModel> Models => provider switch { Provider.Claude => Claude, Provider.ChatGPT => ChatGPT, _ => Gemini };

        internal Uri Home => new(provider switch
        {
            Provider.Claude => "https://api.anthropic.com/",
            Provider.ChatGPT => "https://api.openai.com/",
            _ => "https://generativelanguage.googleapis.com/",
        });

        internal IWire Wire => provider switch { Provider.Claude => new ClaudeWire(), Provider.ChatGPT => new ChatGPTWire(), _ => new GeminiWire() };

        internal bool CountsInThousandths => provider == Provider.Gemini;

        internal string ModelFor(Tier tier) => (provider, tier) switch
        {
            (Provider.Claude, Tier.Quick) => "claude-haiku-5-5",
            (Provider.Claude, Tier.Prompt) => "claude-sonnet-5-5",
            (Provider.Claude, Tier.Steady) => "claude-sonnet-5-6",
            (Provider.Claude, _) => "claude-opus-5-6",
            (Provider.ChatGPT, Tier.Quick) => "gpt-6-luna",
            (Provider.ChatGPT, Tier.Prompt or Tier.Steady) => "gpt-6.1-terra",
            (Provider.ChatGPT, _) => "gpt-6.2-sol",
            (_, Tier.Quick) => "gemini-3.5-flash-lite",
            (_, Tier.Prompt or Tier.Steady) => "gemini-3.6-flash",
            _ => "gemini-3.8-flash",
        };
    }
}

public sealed record ModelChoice
{
    public ModelChoice(Provider provider, string? model = null)
    {
        Provider = provider;
        Model = provider.Models.FirstOrDefault(each => each.Id == model);
    }

    public Provider Provider { get; }
    public AIModel? Model { get; }
    public string Name => Model?.Name ?? Tr($"{Provider.Name} automático", $"{Provider.Name} automatic");
}

public sealed class ChosenBrain(Func<IBrain> pick) : IBrain
{
    public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default) => pick().Plan(request, cancel);
}
