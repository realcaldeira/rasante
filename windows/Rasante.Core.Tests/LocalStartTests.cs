namespace Rasante.Core.Tests;

public class LocalStartTests
{
    private const string Said = "Abre o pedido 975 e marca ele como já conferido";

    private sealed class Sales(FakeBrain brain, TimeSpan? opensAfter) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<HandAction> performed = [];
        private readonly List<int> askedBefore = [];
        private int? opened;

        public HandAction[] Performed { get { lock (guard) return [.. performed]; } }
        public int[] AskedBefore { get { lock (guard) return [.. askedBefore]; } }

        private Snapshot Screen
        {
            get
            {
                lock (guard) return new("loja", "Loja", elements: opened is { } number
                    ? [new(20, "text", $"Pedido {number}"), new(21, "button", "Marcar como conferido"), new(22, "button", "Voltar")]
                    : [new(1, "button", "Pedido 975"), new(2, "button", "Pedido 974"), new(3, "button", "Enviar tudo")]);
            }
        }

        public Task<string> FrontmostAppId() => Task.FromResult("loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Screen);
        public Task<Snapshot?> Peek(CancellationToken cancel = default) => Task.FromResult<Snapshot?>(Screen);

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard)
            {
                performed.Add(action);
                askedBefore.Add(brain.Requests.Length);
            }
            if (action is HandAction.Press(var number, _) && number < 3 && opensAfter is { } delay) _ = Open(976 - number, delay);
            return Task.CompletedTask;
        }

        private async Task Open(int number, TimeSpan delay)
        {
            if (delay > TimeSpan.Zero) await Task.Delay(delay);
            lock (guard) opened = number;
        }
    }

    private sealed class Silent : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    private static readonly PlanLine[] Marking = [Do(new Step.ClickRef(21)), Done("Marquei.")];
    private static readonly HandAction[] OpenedAndMarked = [new HandAction.Press(1), new HandAction.Press(21)];

    private static Engine NewEngine(Sales hands, FakeBrain brain, double patience = 20) => new(new([]), hands, brain, new Silent(), Milliseconds(patience));

    private static async Task<(Outcome Outcome, Sales Hands, FakeBrain Brain)> Run(Heard said, PlanLine[]? answer = null, double? opensAfter = 0, double patience = 20, FollowUps? followUps = null)
    {
        FakeBrain brain = new([answer ?? Marking]);
        Sales hands = new(brain, opensAfter is { } delay ? Milliseconds(delay) : null);
        return (await NewEngine(hands, brain, patience).Run(said, followUps: followUps), hands, brain);
    }

    [Fact] public async Task WhatIsPlainInALongerRequestIsDoneBeforeAsking()
    {
        var (outcome, hands, brain) = await Run(new(Said));
        Assert.Equal(new Outcome.Done("Marquei."), outcome);
        Assert.Equal(OpenedAndMarked, hands.Performed);
        Assert.Equal([0, 1], hands.AskedBefore);
        var request = Assert.Single(brain.Requests);
        Assert.Equal(["clicar em “Pedido 975”"], request.History);
        Assert.Equal(["text", "button", "button"], request.Snapshot.Elements.Select(element => element.Role));
        Assert.Equal(Said, request.Utterance);
    }

    [Fact] public async Task TheModelOnlySeesTheScreenThatWasOpened()
    {
        var (_, hands, brain) = await Run(new(Said), opensAfter: 150, patience: 3000);
        var request = Assert.Single(brain.Requests);
        Assert.Equal("Pedido 975", request.Snapshot.Elements[0].Label);
        Assert.Equal(3, request.Snapshot.Elements.Count);
        Assert.Contains(request.Earlier, line => line.Contains("Pedido 974"));
        Assert.Equal(OpenedAndMarked, hands.Performed);
    }

    [Fact] public async Task TheModelIsToldWhenNothingOpened()
    {
        var (_, _, brain) = await Run(new(Said), [Done("Ok.")], opensAfter: null);
        var history = brain.Requests[0].History;
        Assert.Equal(2, history.Count);
        Assert.StartsWith("a tela não mudou depois disso", history[^1]);
    }

    [Fact] public async Task ASecondPlainRequestWaitsForTheScreenOfTheFirst()
    {
        var (outcome, hands, brain) = await Run(new("Abre o pedido 975 e clica em Marcar como conferido"), opensAfter: 60, patience: 3000);
        Assert.Equal(new Outcome.Done(""), outcome);
        Assert.Equal(OpenedAndMarked, hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Theory]
    [InlineData("marca ele como já conferido", false)]
    [InlineData("marca os três clientes que mais devem", true)]
    public async Task OnlyWhatIsLeftSaysWhichModelIsNeeded(string left, bool isBeyond)
    {
        var request = (await Run(new($"Abre o pedido 975 e {left}"), [Done("Ok.")])).Brain.Requests[0];
        Assert.Equal(left, request.Left);
        Assert.Equal(isBeyond, request.IsBeyondTheScreen());
    }

    [Theory]
    [InlineData("Abre o pedido 975 e clica em Voltar antes")]
    [InlineData("Abre o pedido 975 e clica em Voltar primeiro")]
    [InlineData("Abre o pedido 975, não, o 974, e marca ele como já conferido")]
    [InlineData("Abre o pedido 975 e marca ele como já conferido, mas não salva")]
    [InlineData("Abre o pedido 970 e marca ele como já conferido")]
    [InlineData("Vê o pedido 975 e abre o 974")]
    [InlineData("Clica em Enviar tudo e abre o relatório do mês passado")]
    public async Task WhatMayStillChangeWaitsForTheWholeSentence(string said)
    {
        var (_, hands, brain) = await Run(new(said), [Ignore]);
        Assert.Empty(hands.Performed);
        Assert.Empty(brain.Requests[0].History);
        Assert.Null(brain.Requests[0].Left);
    }

    [Fact] public async Task TheLocalStepsWaitWhileItIsPaused()
    {
        FollowUps followUps = new();
        FakeBrain brain = new([Marking]);
        Sales hands = new(brain, TimeSpan.Zero);
        followUps.Pause();
        var run = NewEngine(hands, brain).Run(new(Said), followUps: followUps);
        await Task.Delay(80);
        Assert.Empty(hands.Performed);
        followUps.Resume();
        await run;
        Assert.Equal(OpenedAndMarked, hands.Performed);
    }

    [Fact] public async Task APlanAskedInThePauseIsNotRepeatedByTheLocalSteps()
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), Done("Abri.")]]);
        Sales hands = new(brain, TimeSpan.Zero);
        var engine = NewEngine(hands, brain);
        Assert.Equal(new Outcome.Done("Abri."), await engine.Run(new(Said), early: engine.Anticipate(new(Said))));
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task EachDirectStepWaitsForTheScreenOfTheOneBefore()
    {
        FakeBrain brain = new([[Ignore]]);
        Sales hands = new(brain, Milliseconds(60));
        var engine = NewEngine(hands, brain, patience: 3000);
        var outcome = await engine.Run(new("Clica em Pedido 975 e clica em Marcar como conferido"), early: engine.Anticipate(new("vê o que tem aqui")));
        Assert.Equal(new Outcome.Done(""), outcome);
        Assert.Equal(OpenedAndMarked, hands.Performed);
    }

    [Fact] public async Task ASearchAfterAClickStartsOnTheScreenItOpened()
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), new PlanLine.Seek(ScrollDirection.Down, ["Marcar como conferido"])], [Done("Achei.")]]);
        Sales hands = new(brain, Milliseconds(40));
        await NewEngine(hands, brain, patience: 2000).Run(new("vê se dá para conferir o mais novo"));
        Assert.Equal(["clicar em “Pedido 975”", "“Marcar como conferido” já está na tela, em “Marcar como conferido”"], brain.Requests[1].History);
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
    }

    [Fact] public async Task WhatIsSaidMeanwhileStopsTheLocalSteps()
    {
        FollowUps followUps = new();
        followUps.Add(new("na verdade é o 974"));
        var (_, hands, brain) = await Run(new(Said), [Done("Ok.")], followUps: followUps);
        Assert.Empty(hands.Performed);
        Assert.Equal(["na verdade é o 974"], brain.Requests[0].Later);
    }

    [Fact] public async Task AnAnswerToAQuestionIsNotCutInPieces()
    {
        var (_, hands, brain) = await Run(new Heard("abre o pedido 975 e marca ele") with { Pending = new("Confere o pedido", "Qual?") }, [Ignore]);
        Assert.Empty(hands.Performed);
        Assert.NotEmpty(brain.Requests);
    }
}
