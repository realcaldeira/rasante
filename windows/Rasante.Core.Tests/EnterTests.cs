namespace Rasante.Core.Tests;

public class EnterTests
{
    private static readonly Snapshot Chat = new("chrome", "Google Chrome", "WhatsApp - Google Chrome", [new(1, "field", "Digite uma mensagem", "chego às nove")]);
    private static readonly Snapshot Warning = new("explorer", "Explorador de Arquivos", elements:
    [
        new(1, "text", "Tem certeza de que deseja apagar “Fotos” permanentemente?"), new(2, "button", "Cancelar"), new(3, "button", "Apagar"),
    ]);
    private static readonly Snapshot Search = new("chrome", "Google Chrome", "Loja - Google Chrome", [new(1, "field", "Buscar", "camisa")]);

    private sealed class Witness : ICompanion
    {
        public List<string> Questions { get; } = [];

        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            Questions.Add(question);
            return Task.FromResult(false);
        }
    }

    private sealed class Vault : IHands
    {
        private int reads;

        public int Reads => Volatile.Read(ref reads);
        public Task<string> FrontmostAppId() => Task.FromResult("1password");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task Perform(HandAction action, CancellationToken cancel = default) => Task.CompletedTask;

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            Interlocked.Increment(ref reads);
            return Task.FromResult(new Snapshot("1password", "1Password"));
        }
    }

    private static async Task<(HandAction[] Performed, List<string> Questions, Outcome Outcome)> Run(string said, Snapshot screen)
    {
        FakeHands hands = new([screen]);
        Witness witness = new();
        var outcome = await new Engine(new([]), hands, new FakeBrain([[Done()]]), witness, TimeSpan.Zero).Run(new(said));
        return (hands.Performed, witness.Questions, outcome);
    }

    [Theory]
    [InlineData("aperta enter")]
    [InlineData("dá um enter")]
    [InlineData("aperta o enter")]
    [InlineData("pressiona enter")]
    public async Task InAChatInTheBrowserItAsks(string said)
    {
        var (performed, questions, outcome) = await Run(said, Chat);
        Assert.Single(questions);
        Assert.Empty(performed);
        Assert.Equal(new Outcome.Declined(), outcome);
    }

    [Theory]
    [InlineData("aperta enter")]
    [InlineData("dá um enter")]
    public async Task OnAWarningItAsks(string said)
    {
        var (performed, questions, _) = await Run(said, Warning);
        Assert.Equal(["Posso apertar return? A tela diz: “Tem certeza de que deseja apagar “Fotos” permanentemente?”"], questions);
        Assert.Empty(performed);
    }

    [Fact] public async Task AtTheStartOfALongerRequestItAsksToo() => Assert.Empty((await Run("Dá um enter e abre o relatório do mês passado", Chat)).Performed);

    [Fact] public async Task ATextWithSeveralLinesSendsTheFirstOnes()
    {
        var (performed, questions, _) = await Run("digita oi\ntudo bem?", Chat);
        Assert.Single(questions);
        Assert.Empty(performed);
    }

    [Fact] public async Task InASearchItJustGoes()
    {
        var (performed, questions, _) = await Run("dá um enter", Search);
        Assert.Equal([new HandAction.Key("return")], performed);
        Assert.Empty(questions);
    }

    [Fact] public async Task APasswordAppIsNotReadToKnowWhatEnterWouldDo()
    {
        Vault hands = new();
        Assert.Equal(new Outcome.Blocked(), await new Engine(new([]), hands, new FakeBrain([[Done()]]), new Witness(), TimeSpan.Zero).Run(new("aperta enter")));
        Assert.Equal(0, hands.Reads);
    }

    [Fact] public async Task OtherKeysDoNotAsk() => Assert.Equal([new HandAction.Key("esc")], (await Run("aperta esc", Chat)).Performed);
}
