namespace Rasante.Core.Tests;

public class HoldTests
{
    private sealed class Board : IDisplay
    {
        public List<string> Shown { get; } = [];
        public bool IsAsking => false;
        public bool IsTyping => false;
        public void Show(string text, TimeSpan? hidingAfter) => Shown.Add(text);
        public void Caption(string text, CaptionKind kind, TimeSpan? hidingAfter) => Shown.Add(text);
        public Task<bool> Ask(string question) => Task.FromResult(false);
        public void AnswerQuestion(bool isAccepted) { }
    }

    private sealed class Quiet : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    private sealed class SlowHands(Snapshot screen, bool isHeld = false) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<HandAction> performed = [];
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public HandAction[] Performed { get { lock (guard) return [.. performed]; } }
        public void LetGo() => released.TrySetResult();

        public Task<string> FrontmostAppId() => Task.FromResult(screen.AppId);
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(screen);

        public async Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard) performed.Add(action);
            await Task.Delay(200, cancel);
            if (isHeld) await released.Task.WaitAsync(cancel);
        }
    }

    private sealed class Interrupted(Snapshot screen, Action whenRead) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<HandAction> performed = [];
        private Action? whenRead = whenRead;
        public HandAction[] Performed { get { lock (guard) return [.. performed]; } }

        public Task<string> FrontmostAppId() => Task.FromResult(screen.AppId);
        public Task<string> WindowTitle() => Task.FromResult("");

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            Interlocked.Exchange(ref whenRead, null)?.Invoke();
            return Task.FromResult(screen);
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard) performed.Add(action);
            return Task.CompletedTask;
        }
    }

    private static readonly Snapshot Store = new("loja", "Loja", elements: [new(1, "button", "Salvar"), new(2, "button", "Filtrar")]);
    private static readonly PlanLine[] Walk = [Do(ScrollDown), Do(ScrollUp), Do(ScrollDown), Do(ScrollUp), Done("Arrumei.")];

    private readonly Board board = new();

    private Conversation NewConversation(IHands hands, IBrain brain) => new(new(["Mail"]), hands, brain, board, TimeSpan.Zero);

    private static void Say(Heard heard, Conversation conversation)
    {
        conversation.VoiceBegan();
        conversation.Ended(heard);
    }

    [Theory]
    [InlineData("não continua")]
    [InlineData("não pode continuar")]
    [InlineData("Não, não continua")]
    [InlineData("não segue")]
    public void AskingNotToGoOnIsAPause(string said) => Assert.Equal(SpokenControl.Pause, SpokenControls.In(new(said)));

    [Theory]
    [InlineData("não continua", true)]
    [InlineData("espera carregar", true)]
    [InlineData("não", false)]
    [InlineData("continua", false)]
    public void AWordMayBecomeAPause(string said, bool may) => Assert.Equal(may, SpokenControls.MayBePausing(new(said)));

    [Fact] public void OneReadingWithTheNoIsEnough() =>
        Assert.Equal(SpokenControl.Pause, SpokenControls.In(new(new Reading("continua"), new Reading("não continua"))));

    [Fact] public Task APausedRequestStaysStillWhenToldNotToGoOn() => OneThread.Run(async () =>
    {
        SlowHands hands = new(Store, isHeld: true);
        var conversation = NewConversation(hands, new FakeBrain([Walk, [Do(new Step.ClickRef(1)), Done("Arrumei.")]]));
        Say(new("arruma as mensagens de ontem"), conversation);
        await WaitUntil(() => hands.Performed.Length == 1);
        Say(new("Espera"), conversation);
        hands.LetGo();
        await WaitUntil(() => board.Shown[^1].Contains("Pausado"));
        Say(new("não continua"), conversation);
        await Task.Delay(500);
        Assert.Single(hands.Performed);
        conversation.Interrupt();
    });

    [Fact] public Task ARunningRequestHoldsWhenToldNotToGoOn() => OneThread.Run(async () =>
    {
        SlowHands hands = new(Store);
        var conversation = NewConversation(hands, new FakeBrain([Walk]));
        Say(new("arruma as mensagens de ontem"), conversation);
        await WaitUntil(() => hands.Performed.Length == 1);
        Say(new("não pode continuar"), conversation);
        await WaitUntil(() => board.Shown[^1].Contains("Pausado"));
        await Task.Delay(500);
        Assert.True(hands.Performed.Length < 3);
        conversation.Interrupt();
    });

    [Theory]
    [InlineData("para, para")]
    [InlineData("Para! Para!")]
    [InlineData("não, para")]
    [InlineData("opa, para")]
    [InlineData("para já")]
    [InlineData("ei, para tudo")]
    [InlineData("cancela, cancela")]
    [InlineData("tá bom, pode parar")]
    public Task StoppingInAHurryStopsASequence(string said) => OneThread.Run(async () =>
    {
        SlowHands hands = new(Store);
        var conversation = NewConversation(hands, new FakeBrain([[Done()]]));
        Say(new("rola para baixo, clica em Filtrar, rola para cima e clica em Salvar"), conversation);
        await WaitUntil(() => hands.Performed.Length == 1);
        Say(new(said), conversation);
        await WaitUntil(() => board.Shown[^1] == "Parei." || hands.Performed.Length == 4);
        Assert.True(hands.Performed.Length < 3);
        Assert.Equal("Parei.", board.Shown[^1]);
    });

    [Theory]
    [InlineData("Parei")]
    [InlineData("Parece")]
    [InlineData("Pra")]
    [InlineData("Chega")]
    [InlineData("Já chega")]
    public Task AStopHeardWrongStillStopsTheWork(string said) => OneThread.Run(async () =>
    {
        SlowHands hands = new(Store);
        var conversation = NewConversation(hands, new FakeBrain([Walk]));
        Say(new("arruma as mensagens de ontem"), conversation);
        await WaitUntil(() => hands.Performed.Length == 1);
        Say(new(said), conversation);
        await WaitUntil(() => !conversation.IsWorking);
        Assert.False(conversation.IsWorking);
        Assert.True(hands.Performed.Length < 3);
        Assert.Equal("Parei.", board.Shown[^1]);
    });

    [Theory]
    [InlineData("Parei")]
    [InlineData("Parece")]
    public Task WithNothingToStopItIsJustSpeech(string said) => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Ignore]]);
        Say(new(said), NewConversation(new SlowHands(Store), brain));
        await WaitUntil(() => brain.Requests.Length > 0);
        Assert.Single(brain.Requests);
    });

    [Fact] public Task WhatIsWrittenIsTakenAsItIs() => OneThread.Run(async () =>
    {
        SlowHands hands = new(Store);
        FakeBrain brain = new([Walk, [Done("Arrumei.")]]);
        var conversation = NewConversation(hands, brain);
        Say(new("arruma as mensagens de ontem"), conversation);
        await WaitUntil(() => hands.Performed.Length == 1);
        conversation.Wrote("Parece");
        await WaitUntil(() => brain.Requests.Length > 1);
        Assert.Equal(["Parece"], brain.Requests[^1].Later);
        conversation.Interrupt();
    });

    [Theory]
    [InlineData("Para")]
    [InlineData("Parei")]
    public Task TheFirstSoundOfAStopAlreadyHoldsTheHands(string sound) => OneThread.Run(async () =>
    {
        SlowHands hands = new(Store);
        var conversation = NewConversation(hands, new FakeBrain([Walk]));
        Say(new("arruma as mensagens de ontem"), conversation);
        await WaitUntil(() => hands.Performed.Length == 1);
        conversation.VoiceBegan();
        conversation.Preview(new(sound));
        await Task.Delay(900);
        Assert.True(hands.Performed.Length < 3);
        conversation.Ended(new("Para a Ana também"));
        await WaitUntil(() => hands.Performed.Length >= 3);
        Assert.True(hands.Performed.Length >= 3);
        conversation.Interrupt();
    });

    [Theory]
    [InlineData("para baixo")]
    [InlineData("para a Ana")]
    [InlineData("não para de chover")]
    [InlineData("para de olhar")]
    [InlineData("para o Bruno também")]
    [InlineData("não")]
    [InlineData("opa")]
    [InlineData("já")]
    [InlineData("tá bom")]
    [InlineData("isso")]
    [InlineData("cancela isso")]
    public void OtherWordsWithParaDoNotStop(string said) => Assert.IsNotType<Step.Stop>(new ReflexParser([]).Parse(said));

    private static Dictionary<string, ScreenElement[]> Labelled(params (string Page, string[] Labels)[] pages) =>
        pages.ToDictionary(page => page.Page, page => page.Labels.Select((label, index) => new ScreenElement(index + 1, "button", label)).ToArray());

    private static async Task<string[]> ClicksAfter(Pages hands, FakeBrain brain, string said, int count, Action<FollowUps> interrupt)
    {
        FollowUps followUps = new();
        using CancellationTokenSource stop = new();
        TaskCompletionSource interrupted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        hands.WhenPressed = () => { if (hands.Clicked.Length == count) _ = Interrupt(); };
        var run = new Engine(new([]), hands, brain, new Quiet(), Milliseconds(1000)).Run(new(said), followUps: followUps, cancel: stop.Token);
        await interrupted.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await Task.Delay(1200);
        var clicked = hands.Clicked;
        stop.Cancel();
        await run;
        return clicked;

        async Task Interrupt()
        {
            await Task.Delay(60);
            interrupt(followUps);
            interrupted.TrySetResult();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NothingIsClickedAfterAWaitOrACorrection(bool isPause)
    {
        Pages hands = new(Labelled(("Lista", ["Ana"]), ("Ana", ["Arquivar"])), Milliseconds(500));
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), Do(new Step.Click("Arquivar")), Done("Arquivei.")], [Done("Certo.")]]);
        Assert.Equal(["Ana"], await ClicksAfter(hands, brain, "tira a conversa da Ana daqui", 1, followUps => { if (isPause) followUps.Pause(); else followUps.Add(new("não, essa não")); }));
    }

    [Fact] public async Task AWalkThroughTheListStopsWhereItIs()
    {
        Pages hands = new(Labelled(("Lista", ["Básico", "Médio"]), ("Básico", ["Custa 90 reais", "Voltar"]), ("Médio", ["Custa 45 reais", "Voltar"])), Milliseconds(500));
        FakeBrain brain = new([[new PlanLine.Tour(["Básico", "Médio"])], [Done("Médio.")]]);
        Assert.Equal(["Básico", "Voltar"], await ClicksAfter(hands, brain, "compara o preço dos planos dessa página", 2, followUps => followUps.Pause()));
    }

    [Fact] public async Task TheLocalStartAlsoWaits()
    {
        Pages hands = new(Labelled(("Lista", ["Pedido 975"]), ("Pedido 975", ["Marcar como conferido", "Arquivar"])), Milliseconds(500));
        Assert.Equal(["Pedido 975"], await ClicksAfter(hands, new([[Done("Certo.")]]), "Abre o pedido 975, clica em Arquivar e escreve no recado o que ficou faltando", 1, followUps => followUps.Pause()));
    }

    [Fact] public async Task ThePauseThatComesWhileTheLocalStartReadsTheScreenHoldsTheClick()
    {
        FollowUps followUps = new();
        Interrupted hands = new(Store, followUps.Pause);
        HandAction[]? held = null;
        Wanderer companion = new(followUps, () => held = hands.Performed);
        await new Engine(new([]), hands, new FakeBrain([[Done("Certo.")]]), companion, TimeSpan.Zero)
            .Run(new("Clica em Salvar, clica em Filtrar e escreve no recado o que ficou faltando"), followUps: followUps);
        Assert.NotNull(held);
        Assert.Empty(held);
    }

    [Fact] public async Task WhatIsSaidWhileTheScreenIsReadComesBeforeTheClick()
    {
        FollowUps followUps = new();
        Interrupted hands = new(Store, () => followUps.Add(new("não, esse não")));
        FakeBrain brain = new([[Done("Certo.")]]);
        await new Engine(new([]), hands, brain, new Quiet(), TimeSpan.Zero).Run(new("clica em Salvar"), followUps: followUps);
        Assert.Empty(hands.Performed);
        Assert.Equal(["não, esse não"], brain.Requests[0].Later);
    }

    private sealed class Saver : IBrain
    {
        public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default)
        {
            var button = request.History.Count > 0 ? null : request.Snapshot.Elements.FirstOrDefault(element => element.Label == "Salvar");
            PlanLine[] lines = button is null ? [Done("Salvei.")] : [Do(new Step.ClickRef(button.Ref)), Done("Salvei.")];
            return lines.ToAsyncEnumerable();
        }
    }

    [Theory]
    [InlineData("clica em Salvar", false)]
    [InlineData("clica em Salvar", true)]
    [InlineData("arruma o pedido de ontem para mim", false)]
    [InlineData("arruma o pedido de ontem para mim", true)]
    public async Task WhatWasSeenBeforeThePauseIsSeenAgain(string said, bool isAnticipated)
    {
        FakeHands hands = new([Store]);
        FollowUps followUps = new();
        Snapshot then = new("loja", "Loja", elements: [new(101, "button", "Voltar"), new(102, "button", "Salvar")]);
        Engine engine = new(new([]), hands, new Saver(), new Wanderer(followUps, () => hands.BringToFront(then)), TimeSpan.Zero);
        using var early = isAnticipated ? engine.Anticipate(new(said), labels: ["Filtrar"]) : null;
        Assert.Equal(isAnticipated, early is not null);
        if (early is not null) await early.Plan;
        followUps.Pause();
        await engine.Run(new(said), early: early, followUps: followUps);
        Assert.Equal([new HandAction.Press(102)], hands.Performed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnItemFoundByItsNameIsLookedForAfterThePause(bool isAnticipated)
    {
        static Snapshot Orders(int first) => new("loja", "Loja", elements: [new(first, "button", "Voltar"), new(first + 1, "button", "Pedido 975")]);
        FakeHands hands = new([Orders(1)]);
        FollowUps followUps = new();
        FakeBrain brain = new([[Done("Abri.")]]);
        Engine engine = new(new([]), hands, brain, new Wanderer(followUps, () => hands.BringToFront(Orders(101))), TimeSpan.Zero);
        using var early = isAnticipated ? engine.Anticipate(new("abre o pedido 975"), labels: ["Filtrar"]) : null;
        Assert.Equal(isAnticipated, early is not null);
        if (early is not null) await early.Plan;
        var asked = brain.Requests.Length;
        followUps.Pause();
        await engine.Run(new("abre o pedido 975"), early: early, followUps: followUps);
        Assert.Equal([new HandAction.Press(102)], hands.Performed);
        Assert.Equal(asked, brain.Requests.Length);
    }

    [Fact] public async Task WhatLeftTheScreenDuringThePauseIsNotClicked()
    {
        FakeHands hands = new([Store]);
        FollowUps followUps = new();
        Engine engine = new(new([]), hands, new Saver(), new Wanderer(followUps, () => hands.BringToFront(new("loja", "Loja", elements: [new(101, "button", "Voltar")]))), TimeSpan.Zero);
        using var early = engine.Anticipate(new("clica em Salvar"), labels: ["Filtrar"]);
        Assert.NotNull(early);
        await early.Plan;
        followUps.Pause();
        await engine.Run(new("clica em Salvar"), early: early, followUps: followUps);
        Assert.Empty(hands.Performed);
    }

    [Fact] public async Task WhatYouFoundDuringThePauseEndsTheSearch()
    {
        FakeHands hands = new([Store]);
        FollowUps followUps = new();
        Pondering brain = new(new([[new PlanLine.Seek(ScrollDirection.Down, ["Pedido 981"])], [Done("Pronto.")]]), followUps.Pause);
        Wanderer companion = new(followUps, () => hands.BringToFront(new("loja", "Loja", elements: [new(101, "text", "Pedido 981")])));
        await new Engine(new([]), hands, brain, companion, TimeSpan.Zero).Run(new("vai descendo até o pedido de ontem"), followUps: followUps);
        Assert.Empty(hands.Performed);
    }

    [Fact] public async Task AWalkThatWaitedLooksAgain()
    {
        FakeHands hands = new([Store]);
        FollowUps followUps = new();
        Pondering brain = new(new([[new PlanLine.Tour(["Salvar"])], [Done("Pronto.")]]), followUps.Pause);
        Wanderer companion = new(followUps, () => hands.BringToFront(new("loja", "Loja", elements: [new(101, "button", "Filtrar"), new(102, "button", "Salvar")])));
        await new Engine(new([]), hands, brain, companion, TimeSpan.Zero).Run(new("compara o preço dos planos dessa página"), followUps: followUps);
        Assert.Equal([new HandAction.Press(102)], hands.Performed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APauseThatEndsWhileTheModelThinksAlsoCounts(bool isWalk)
    {
        FakeHands hands = new([Store]);
        FollowUps followUps = new();
        FakeBrain brain = new(isWalk ? [[new PlanLine.Tour(["Salvar"])], [Done("Salvei.")]] : [[Do(new Step.ClickRef(1))], [Do(new Step.ClickRef(102))], [Done("Salvei.")]]);
        Pondering pondering = new(brain, () =>
        {
            followUps.Pause();
            hands.BringToFront(new("loja", "Loja", elements: [new(101, "button", "Filtrar"), new(102, "button", "Salvar")]));
            followUps.Resume();
        });
        await new Engine(new([]), hands, pondering, new Quiet(), TimeSpan.Zero).Run(new("arruma o pedido de ontem para mim"), followUps: followUps);
        Assert.Equal([new HandAction.Press(102)], hands.Performed);
    }

    [Fact] public async Task AWordThatOnlySoundedLikeAPauseCostsNothing()
    {
        async Task<(HandAction[] Performed, int Asked)> Run(Action<FollowUps> whileThinking)
        {
            FakeHands hands = new([Store]);
            FollowUps followUps = new();
            FakeBrain brain = new([[Do(new Step.ClickRef(1)), Done("Salvei.")], [Done("Salvei.")]]);
            await new Engine(new([]), hands, new Pondering(brain, () => whileThinking(followUps)), new Quiet(), TimeSpan.Zero).Run(new("arruma o pedido de ontem para mim"), followUps: followUps);
            return (hands.Performed, brain.Requests.Length);
        }

        var calm = await Run(_ => { });
        var guessed = await Run(followUps =>
        {
            followUps.Hold();
            followUps.Resume();
        });
        Assert.Equal([new HandAction.Press(1)], guessed.Performed);
        Assert.Equal(calm.Asked, guessed.Asked);
    }

    [Fact] public async Task AWalkThroughTheListGoesOnFromTheScreenThePersonLeft()
    {
        Pages hands = new(Labelled(("Lista", ["Básico", "Médio", "Assinar"]), ("Básico", ["Básico por mês", "Custa 90 reais", "Voltar"]), ("Médio", ["Médio por mês", "Custa 45 reais", "Voltar"])));
        FollowUps followUps = new();
        FakeBrain brain = new([[new PlanLine.Tour(["Básico", "Médio"])], [Done("Médio.")]]);
        await new Engine(new([]), hands, brain, new Wanderer(followUps, () => hands.Show("Lista"), "Clicar em “Básico”"), Milliseconds(20)).Run(new("compara o preço dos planos dessa página"), followUps: followUps);
        Assert.Equal(["Básico", "Médio"], hands.Clicked);
        Assert.Equal(["percorri e só li, sem mudar nada: “Básico”, “Médio”. A tela de “Médio” ficou aberta"], brain.Requests[1].History);
    }

    [Theory]
    [InlineData("pausa")]
    [InlineData("pause")]
    [InlineData("pausar")]
    public Task ALonePauseIsAnOrderForTheScreen(string said) => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), Done("Pausei.")]]);
        var conversation = NewConversation(new SlowHands(new("spotify", "Spotify", elements: [new(1, "button", "Tocar")])), brain);
        Say(new(said), conversation);
        await WaitUntil(() => brain.Requests.Length > 0);
        Assert.NotEmpty(brain.Requests);
        conversation.Interrupt();
    });

    [Theory]
    [InlineData("espera")]
    [InlineData("calma")]
    [InlineData("um momento")]
    public Task WaitingWithNothingToHoldIsJustTalk(string said) => OneThread.Run(async () =>
    {
        FakeBrain brain = new([[Done()]]);
        Say(new(said), NewConversation(new SlowHands(Store), brain));
        await Task.Delay(100);
        Assert.Empty(brain.Requests);
        Assert.Empty(board.Shown);
    });
}
