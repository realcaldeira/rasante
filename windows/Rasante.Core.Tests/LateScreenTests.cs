namespace Rasante.Core.Tests;

public class LateScreenTests
{
    private sealed class Counter(TimeSpan? savesAfter) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<HandAction> performed = [];
        private bool isMarked, isSaved;

        public HandAction[] Performed { get { lock (guard) return [.. performed]; } }

        private Snapshot Screen
        {
            get
            {
                lock (guard)
                {
                    ScreenElement[] shown = [new(1, "radio", "Urgente", isMarked ? "1" : "0"), new(2, "button", "Salvar")];
                    return new("local.loja", "Loja", elements: isSaved ? [.. shown, new(3, "text", "Cliente salvo")] : shown);
                }
            }
        }

        public Task<string> FrontmostAppId() => Task.FromResult("local.loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Screen);
        public Task<Snapshot?> Peek(CancellationToken cancel = default) => Task.FromResult<Snapshot?>(Screen);

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard)
            {
                performed.Add(action);
                isMarked |= action == new HandAction.Press(1);
            }
            if (action == new HandAction.Press(2) && savesAfter is { } delay) _ = Save(delay);
            return Task.CompletedTask;
        }

        private async Task Save(TimeSpan delay)
        {
            await Task.Delay(delay);
            lock (guard) isSaved = true;
        }
    }

    private sealed class Restless(TimeSpan peekTakes = default, bool canPeek = true) : IHands
    {
        private int peeks, touches;

        public int Touches => Volatile.Read(ref touches);
        public int Peeks => Volatile.Read(ref peeks);

        public Task<string> FrontmostAppId() => Task.FromResult("local.loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Showing("12:00"));

        public async Task<Snapshot?> Peek(CancellationToken cancel = default)
        {
            await Task.Delay(peekTakes, cancel);
            var count = Interlocked.Increment(ref peeks);
            return canPeek ? Showing($"12:00:{count}") : null;
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            Interlocked.Increment(ref touches);
            return Task.CompletedTask;
        }

        private static Snapshot Showing(string time) => new("local.loja", "Loja", elements: [new(1, "button", "Salvar"), new(2, "button", "Conferir"), new(3, "text", time)]);
    }

    private sealed class Timed(TimeSpan reading) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<(TimeSpan Start, TimeSpan End)> looks = [];

        public (TimeSpan Start, TimeSpan End)[] Looks { get { lock (guard) return [.. looks]; } }

        public Task<string> FrontmostAppId() => Task.FromResult("local.loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task Perform(HandAction action, CancellationToken cancel = default) => Task.CompletedTask;

        public async Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            var start = Clock.Now;
            if (reading > TimeSpan.Zero) await Task.Delay(reading, cancel);
            lock (guard) looks.Add((start, Clock.Now));
            return new("local.loja", "Loja", elements: [new(1, "button", "Salvar")]);
        }
    }

    private sealed class Reloading(string[] shown, TimeSpan? returnsAfter = null) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<string> clicked = [];
        private int reads;
        private bool isAway;

        public string[] Clicked { get { lock (guard) return [.. clicked]; } }
        public int Reads { get { lock (guard) return reads; } }

        private string[] Labels => isAway ? ["Mensagens", .. shown] : ["Mensagens", "Ana Lima", "Bruno Reis", "Davi Rocha"];

        public Task<string> FrontmostAppId() => Task.FromResult("local.loja");
        public Task<string> WindowTitle() => Task.FromResult("");

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            lock (guard)
            {
                reads++;
                return Task.FromResult<Snapshot>(new("local.loja", "Loja", elements: [.. Labels.Select((label, index) => new ScreenElement(reads * 100 + index + 1, "button", label))]));
            }
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard)
            {
                if (action is not HandAction.Press(var number, _) || number / 100 != reads || number % 100 > Labels.Length) throw new StaleElement();
                clicked.Add(Labels[number % 100 - 1]);
                if (number % 100 != 1) return Task.CompletedTask;
                isAway = true;
            }
            if (returnsAfter is { } delay) _ = Return(delay);
            return Task.CompletedTask;
        }

        private async Task Return(TimeSpan delay)
        {
            await Task.Delay(delay);
            lock (guard) isAway = false;
        }
    }

    private sealed class SlowBrain(PlanLine[][] rounds, Func<int, TimeSpan> wait) : IBrain
    {
        private readonly Lock guard = new();
        private readonly Queue<PlanLine[]> rounds = new(rounds);
        private readonly List<int> dropped = [];
        private readonly List<BrainRequest> received = [];

        public BrainRequest[] Requests { get { lock (guard) return [.. received]; } }
        public int[] Dropped { get { lock (guard) return [.. dropped]; } }

        public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default)
        {
            PlanLine[] lines;
            int turn;
            lock (guard)
            {
                lines = rounds.Count > 1 ? rounds.Dequeue() : rounds.Peek();
                received.Add(request);
                turn = received.Count;
            }
            return EagerStream.Start<PlanLine>(async (deliver, stop) =>
            {
                PlanLine[] talk = [.. lines.TakeWhile(line => line is PlanLine.Sight)];
                foreach (var line in talk) deliver(line);
                try { await Task.Delay(wait(turn), stop); }
                catch (OperationCanceledException)
                {
                    lock (guard) dropped.Add(turn);
                    throw;
                }
                foreach (var line in lines[talk.Length..]) deliver(line);
            }, cancel);
        }
    }

    private sealed class Silent : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(true);
    }

    private static Task<Outcome> Run(IHands hands, IBrain brain, double patience = 100, string said = "arruma o cliente de ontem para mim", string[]? recent = null, CancellationToken cancel = default) =>
        new Engine(new([]), hands, brain, new Silent(), Milliseconds(patience)).Run(new(said), recent: recent, cancel: cancel);

    private static readonly PlanLine[] Save = [Do(new Step.ClickRef(1)), Do(new Step.ClickRef(2)), Look];

    private static readonly PlanLine[] OpenMessages = [Do(new Step.ClickRef(101)), Do(new Step.ClickRef(102)), Look];

    [Fact] public async Task AnItemOfTheScreenBeforeIsNotWaitedForOnceAnotherPageCame()
    {
        Reloading hands = new(["Ana Lima: Orçamento", "Bruno Reis: Pedido", "Davi Rocha: Reunião"]);
        FakeBrain brain = new([OpenMessages, [Done("ok")]]);
        await Run(hands, brain, patience: 400);
        Assert.Equal(2, brain.Requests.Length);
        Assert.Equal(["Mensagens"], hands.Clicked);
        Assert.True(hands.Reads < 10, $"{hands.Reads}");
    }

    [Fact] public async Task AnItemAskedForByNameIsWaitedForWhileThePageComesInPieces()
    {
        Reloading hands = new(["Arquivadas", "Favoritas", "Lixeira"], returnsAfter: Milliseconds(500));
        await Run(hands, new FakeBrain([[Do(new Step.ClickRef(101)), Do(new Step.Click("Bruno Reis")), Look], [Done("ok")]]), patience: 400);
        Assert.Equal(["Mensagens", "Bruno Reis"], hands.Clicked);
    }

    [Fact] public async Task AListThatIsLoadingAgainIsWaitedFor()
    {
        Reloading hands = new(["Carregando", "Cancelar"], returnsAfter: Milliseconds(500));
        await Run(hands, new FakeBrain([OpenMessages, [Done("ok")]]), patience: 400);
        Assert.Equal(["Mensagens", "Ana Lima"], hands.Clicked);
    }

    private static async Task<TimeSpan> ShortestGap(double reading, Func<(TimeSpan Start, TimeSpan End), TimeSpan> from)
    {
        Timed hands = new(Milliseconds(reading));
        await Run(hands, new FakeBrain([[Do(new Step.Key("space")), Look], [Done()]]), patience: 500);
        var looks = hands.Looks[1..];
        return looks.Zip(looks.Skip(1), (one, next) => next.Start - from(one)).Min();
    }

    [Fact] public async Task ASlowReadingIsFollowedAtOnceByTheNext() => Assert.True(await ShortestGap(60, look => look.End) < Milliseconds(30));

    [Fact] public async Task QuickReadingsKeepTheirPace() => Assert.True(await ShortestGap(0, look => look.Start) >= Milliseconds(30));

    [Fact] public async Task ASaveThatDidNothingIsToldEvenIfTheStepBeforeItChangedTheScreen()
    {
        FakeBrain brain = new([Save, [Done("ok")]]);
        await Run(new Counter(savesAfter: null), brain);
        Assert.Contains("a tela não mudou", brain.Requests[1].History[^1]);
    }

    [Fact] public async Task ASaveThatShowedSomethingIsNot()
    {
        FakeBrain brain = new([Save, [Done("ok")]]);
        await Run(new Counter(savesAfter: TimeSpan.Zero), brain, patience: 400);
        Assert.Equal("clicar em “Salvar”", brain.Requests[1].History[^1]);
        Assert.Equal(3, brain.Requests[1].Snapshot.Elements.Count);
    }

    [Fact] public async Task ASlowSaveIsWaitedFor()
    {
        FakeBrain brain = new([Save, [Done("ok")]]);
        await Run(new Counter(savesAfter: Milliseconds(150)), brain, patience: 3000);
        Assert.Equal(3, brain.Requests[1].Snapshot.Elements.Count);
    }

    [Fact] public async Task OnlyAButtonIsExpectedToChangeTheScreen()
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), Do(ScrollDown), Look], [Done("ok")]]);
        await Run(new Counter(savesAfter: null), brain);
        Assert.Equal("rolar para baixo", brain.Requests[1].History[^1]);
    }

    [Fact] public async Task EachAnswerIsComparedWithTheScreenItStartedFrom()
    {
        FakeBrain brain = new([Save, [new PlanLine.Note("visto")], [Done("ok")]]);
        await Run(new Counter(savesAfter: TimeSpan.Zero), brain, patience: 400);
        Assert.Contains("a tela não mudou", brain.Requests[2].History[^1]);
    }

    [Fact] public async Task APlanMadeBeforeTheScreenReactedIsDropped()
    {
        Counter hands = new(savesAfter: Milliseconds(900));
        SlowBrain brain = new([Save, [Do(new Step.ClickRef(2)), Look], [Done("ok")]], turn => turn == 2 ? Seconds(5) : TimeSpan.Zero);
        Assert.Equal(new Outcome.Done("ok"), await Run(hands, brain));
        Assert.Equal([new HandAction.Press(1), new HandAction.Press(2)], hands.Performed);
        Assert.Equal(3, brain.Requests.Length);
        await WaitUntil(() => brain.Dropped.Length > 0);
        Assert.Equal([2], brain.Dropped);
    }

    [Fact] public async Task WhatTheModelSaysOutLoudIsNotYetAPlan()
    {
        Counter hands = new(savesAfter: Milliseconds(900));
        SlowBrain brain = new([Save, [new PlanLine.Sight("Ainda não salvou."), Do(new Step.ClickRef(2)), Look], [Done("ok")]], turn => turn == 2 ? Seconds(5) : TimeSpan.Zero);
        Assert.Equal(new Outcome.Done("ok"), await Run(hands, brain));
        Assert.Equal([new HandAction.Press(1), new HandAction.Press(2)], hands.Performed);
        Assert.Equal(3, brain.Requests.Length);
        await WaitUntil(() => brain.Dropped.Length > 0);
        Assert.Equal([2], brain.Dropped);
    }

    [Fact] public async Task WhatWasSaidOutLoudStaysWithThePlanOfAScreenThatDidNotMove()
    {
        Counter hands = new(savesAfter: null);
        SlowBrain brain = new([Save, [new PlanLine.Sight("Ainda não salvou."), new PlanLine.Sight("Vou de novo."), Do(new Step.ClickRef(2)), Look], [Done("ok")]], turn => turn == 2 ? Milliseconds(400) : TimeSpan.Zero);
        Assert.Equal(new Outcome.Done("ok"), await Run(hands, brain));
        Assert.Equal([new HandAction.Press(1), new HandAction.Press(2), new HandAction.Press(2)], hands.Performed);
        Assert.Equal(3, brain.Requests.Length);
        Assert.Contains(brain.Requests[2].History, line => line.Contains("Ainda não salvou. Vou de novo."));
        Assert.Empty(brain.Dropped);
    }

    [Fact] public async Task APlanThatOnlySaysSomethingOutLoudEndsToo()
    {
        SlowBrain brain = new([Save, [new PlanLine.Sight("Ainda não salvou.")], [Done("ok")]], turn => turn == 2 ? Milliseconds(300) : TimeSpan.Zero);
        Assert.Equal(new Outcome.Done("ok"), await Run(new Counter(savesAfter: null), brain).WaitAsync(Seconds(5)));
        Assert.Equal(3, brain.Requests.Length);
    }

    [Fact] public async Task TheCheckGoesAgainWithWhatWasSaidWhenTheScreenReacts()
    {
        SlowBrain brain = new([[Do(new Step.ClickRef(2)), Done("Salvei o cliente.")], [Done("Salvei.")]], turn => turn == 2 ? Seconds(5) : TimeSpan.Zero);
        var outcome = await Run(new Counter(savesAfter: Milliseconds(900)), brain, said: "agora faz o mesmo com este", recent: ["“Salva o Bruno” → Salvei."]);
        Assert.Equal(new Outcome.Done("Salvei."), outcome);
        Assert.Equal([null, "Salvei o cliente.", "Salvei o cliente."], brain.Requests.Select(request => request.Claim));
    }

    [Fact] public async Task AScreenThatNeverRestsDoesNotKeepDroppingPlans()
    {
        Restless hands = new();
        SlowBrain brain = new([Save, Save, Save, Save, Save, [Done("ok")]], turn => turn is 2 or 4 ? Seconds(5) : Milliseconds(200));
        Assert.Equal(new Outcome.Done("ok"), await Run(hands, brain, patience: 0));
        Assert.Equal(6, hands.Touches);
        Assert.Equal(6, brain.Requests.Length);
        Assert.Equal("clicar em “Conferir”", brain.Requests[2].History[^1]);
        await WaitUntil(() => brain.Dropped.Length == 2);
        Assert.Equal([2, 4], brain.Dropped);
    }

    [Fact] public async Task OnceThePlanStartsItIsFollowedToTheEnd()
    {
        Restless hands = new();
        FakeBrain brain = new([Save, [Do(new Step.ClickRef(1)), Do(ScrollDown), Look], [Done("ok")]], stop => Task.Delay(200, stop));
        Assert.Equal(new Outcome.Done("ok"), await Run(hands, brain, patience: 0));
        Assert.Equal(4, hands.Touches);
        Assert.Equal(3, brain.Requests.Length);
    }

    [Fact] public async Task ALineThatComesDuringAPeekDoesNotWaitForIt()
    {
        SlowBrain brain = new([Save, [Done("ok")]], turn => turn == 2 ? Milliseconds(200) : TimeSpan.Zero);
        Assert.Equal(new Outcome.Done("ok"), await Run(new Restless(peekTakes: Seconds(10)), brain, patience: 0).WaitAsync(Seconds(5)));
        Assert.Equal(2, brain.Requests.Length);
    }

    [Fact] public async Task HandsThatCannotPeekAreNotAskedAgain()
    {
        Restless hands = new(canPeek: false);
        SlowBrain brain = new([Save, [Done("ok")]], turn => turn == 2 ? Milliseconds(600) : TimeSpan.Zero);
        Assert.Equal(new Outcome.Done("ok"), await Run(hands, brain, patience: 0));
        Assert.Equal(2, brain.Requests.Length);
        Assert.Equal(1, hands.Peeks);
    }

    [Fact] public async Task StoppingWhileTheScreenIsWatchedEndsTheRequest()
    {
        SlowBrain brain = new([Save, [Done("ok")]], turn => turn == 2 ? Seconds(60) : TimeSpan.Zero);
        using CancellationTokenSource stop = new();
        var work = Run(new Counter(savesAfter: null), brain, patience: 0, cancel: stop.Token);
        await WaitUntil(() => brain.Requests.Length == 2);
        await Task.Delay(200);
        stop.Cancel();
        Assert.Equal(new Outcome.Cancelled(), await work.WaitAsync(Seconds(5)));
        await WaitUntil(() => brain.Dropped.Length > 0);
        Assert.Equal([2], brain.Dropped);
    }
}
