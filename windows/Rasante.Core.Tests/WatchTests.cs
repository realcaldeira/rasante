namespace Rasante.Core.Tests;

public class WatchTests
{
    private sealed class FakeDisplay : IDisplay
    {
        public bool IsAsking => false;
        public bool IsTyping => false;
        public List<string> Shown { get; } = [];
        public List<string> Alerts { get; } = [];
        public List<string[]> Goals { get; } = [];
        public int Flashes { get; private set; }
        public int Pages { get; private set; }

        public void Show(string text, TimeSpan? hidingAfter) => Shown.Add(text);
        public void Caption(string text, CaptionKind kind, TimeSpan? hidingAfter) => Show(text, hidingAfter);
        public Task<bool> Ask(string question) => Task.FromResult(true);
        public void AnswerQuestion(bool isAccepted) { }
        public void Alert(string text) => Alerts.Add(text);
        public void Flash() => Flashes++;
        public void TurnPage() => Pages++;

        public void Watching(IReadOnlyList<string> goals)
        {
            Assert.IsType<OneThread>(SynchronizationContext.Current);
            Goals.Add([.. goals]);
        }
    }

    private sealed class Silent : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    /// <summary>Um app de senhas à vista nas primeiras olhadas.</summary>
    private sealed class PeekingHands(Snapshot screen, int refusals) : IHands
    {
        private int refusals = refusals;
        public Task<string> FrontmostAppId() => Task.FromResult(screen.AppId);
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(screen);
        public Task Perform(HandAction action, CancellationToken cancel = default) => Task.CompletedTask;
        public Task<bool> CanSee() => Task.FromResult(true);
        public Task<IReadOnlyList<ScreenPhoto>> Look(CancellationToken cancel = default) =>
            --refusals >= 0 ? throw new SightRefusedException(SightRefusal.Passwords) : Task.FromResult<IReadOnlyList<ScreenPhoto>>([DrawingHands.View()]);
    }

    private sealed class FailingBrain : IBrain
    {
        public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default) =>
            EagerStream.Start<PlanLine>((_, _) => throw new BrainException(new BrainError.Http(500)), cancel);
    }

    /// <summary>Aceita vigiar o que for pedido e nunca acha que aconteceu.</summary>
    private sealed class GoalBrain : IBrain
    {
        public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default) => EagerStream.Start<PlanLine>((deliver, _) =>
        {
            deliver(request.Watching is null ? new PlanLine.Watch(new(request.Utterance)) : Ignore);
            return Task.CompletedTask;
        }, cancel);
    }

    private static readonly Snapshot Shop = new("loja", "Loja", elements: [new(1, "button", "Salvar")]);
    private static readonly Watch Download = new("o download terminar");
    private static readonly ScreenPhoto[] Before = [DrawingHands.View()], After = [DrawingHands.View(255, count: 50)];
    private readonly FakeDisplay display = new();

    private static Engine NewEngine(IHands hands, IBrain brain) => new(new([]), hands, brain, new Silent(), TimeSpan.Zero);
    private Conversation NewConversation(IHands hands, IBrain brain) => new(new(["Notas"]), hands, brain, display, TimeSpan.Zero);

    private static void Say(string text, Conversation conversation)
    {
        conversation.VoiceBegan();
        conversation.Ended(new(text));
    }

    /// <summary>Olhar é de graça: a IA só recebe a foto quando a tela muda.</summary>
    [Fact] public async Task AsksOnlyWhenTheScreenChanges()
    {
        DrawingHands hands = new([Shop], [.. Enumerable.Repeat(Before, 30), After]);
        FakeBrain brain = new([[Ignore], [Done("O download terminou.")]]);
        Assert.Equal(new WatchEnding.Happened("O download terminou."), await NewEngine(hands, brain).KeepWatch(Download));
        Assert.Equal(2, brain.Requests.Length);
        Assert.True(hands.Looks >= 31);
        Assert.All(brain.Requests, request => Assert.True(request.Watching == Download && request.Photos.Count == 1));
    }

    [Fact] public async Task APasswordAppOnlyPausesTheWatch() =>
        Assert.Equal(new WatchEnding.Happened("Aconteceu: o download terminar."), await NewEngine(new PeekingHands(Shop, refusals: 3), new FakeBrain([[Done()]])).KeepWatch(Download));

    [Fact] public async Task GivesUpWhenTheModelKeepsFailing()
    {
        DrawingHands hands = new([Shop], [.. Enumerable.Range(0, 40).Select(index => index % 2 == 0 ? Before : After)]);
        Assert.IsType<WatchEnding.Failed>(await NewEngine(hands, new FailingBrain()).KeepWatch(Download));
    }

    [Fact] public async Task AStoppedWatchEndsAtOnce()
    {
        using var stop = new CancellationTokenSource();
        var watching = NewEngine(new DrawingHands([Shop], [Before]), new FakeBrain([[Ignore]])).KeepWatch(Download, stop.Token);
        stop.Cancel();
        Assert.Equal(new WatchEnding.Stopped(), await watching);
    }

    [Fact] public Task TellsAndThenDoesWhatWasAsked() => OneThread.Run(async () =>
    {
        DrawingHands hands = new([Shop], [Before, Before, After]);
        FakeBrain brain = new([[new PlanLine.Watch(new("o download terminar", "clica em Salvar"))], [Ignore], [Done("Terminou.")]]);
        Say("quando o download terminar clica em Salvar", NewConversation(hands, brain));
        await WaitUntil(() => hands.Performed.Length > 0);
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        Assert.Contains("De olho. Aviso quando o download terminar.", display.Shown);
        Assert.Equal(["Terminou."], display.Alerts);
        Assert.Equal([["o download terminar"], []], display.Goals);
        Assert.Equal(2, display.Flashes);
        Assert.Equal(2, display.Pages);
    });

    /// <summary>Vigiar não ocupa: dá para pedir outras coisas enquanto isso.</summary>
    [Fact] public Task OtherRequestsGoOnMeanwhile() => OneThread.Run(async () =>
    {
        DrawingHands hands = new([Shop], [Before]);
        var conversation = NewConversation(hands, new FakeBrain([[new PlanLine.Watch(Download)], [Ignore]]));
        Say("me avisa quando o download terminar", conversation);
        await WaitUntil(() => display.Goals.Count == 1);
        Say("clica em Salvar", conversation);
        await WaitUntil(() => hands.Performed.Length > 0);
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        // Esc larga o pedido, não a vigia: essa tecla se usa o dia todo.
        conversation.Interrupt();
        Assert.Equal([["o download terminar"]], display.Goals);
        await WaitUntil(() => display.Shown[^1] is "Feito." or "Parei.");
        Say("para", conversation);
        await WaitUntil(() => display.Goals.Count == 2);
        Assert.Equal([], display.Goals[^1]);
        Assert.Contains("Parei de olhar.", display.Shown);
        var looks = hands.Looks;
        await Task.Delay(60);
        Assert.True(hands.Looks <= looks + 1);
    });

    [Fact] public Task KeepsFewWatches() => OneThread.Run(async () =>
    {
        var conversation = NewConversation(new DrawingHands([Shop], [Before]), new GoalBrain());
        foreach (var goal in (string[])["um", "outro", "mais um", "o último"])
        {
            var before = display.Goals.Count;
            Say($"me avisa quando chegar {goal}", conversation);
            await WaitUntil(() => display.Goals.Count > before);
        }
        Assert.Equal(3, display.Goals[^1].Length);
        Assert.EndsWith("o último", display.Goals[^1][^1]);
        conversation.ForgetWatches();
        Assert.Equal([], display.Goals[^1]);
    });
}
