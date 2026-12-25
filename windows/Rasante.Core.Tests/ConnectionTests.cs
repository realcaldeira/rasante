namespace Rasante.Core.Tests;

public class ConnectionTests
{
    private sealed record Round(PlanLine[] Lines, Exception? Error = null);

    private sealed class FlakyBrain(params Round[] rounds) : IBrain
    {
        private readonly Lock guard = new();
        private readonly Queue<Round> rounds = new(rounds);
        private readonly List<BrainRequest> received = [];

        public BrainRequest[] Requests { get { lock (guard) return [.. received]; } }

        public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default)
        {
            Round round;
            lock (guard)
            {
                received.Add(request);
                round = rounds.Count > 1 ? rounds.Dequeue() : rounds.Peek();
            }
            return EagerStream.Start<PlanLine>((deliver, _) =>
            {
                foreach (var line in round.Lines) deliver(line);
                return round.Error is null ? Task.CompletedTask : Task.FromException(round.Error);
            }, cancel);
        }
    }

    private sealed class Silent : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(true);
    }

    private static readonly Snapshot Shop = new("loja", "Loja", elements: [new(1, "button", "Aumentar"), new(2, "button", "Continuar")]);

    private static Task<Outcome> Run(FlakyBrain brain, FakeHands hands, TimeSpan? patience = null, CancellationToken cancel = default) =>
        new Engine(new([]), hands, brain, new Silent(), patience ?? Milliseconds(5)).Run(new("arruma o pedido de ontem para mim"), cancel: cancel);

    private static HttpRequestException Drop() => new("caiu");

    public static readonly TheoryData<Exception, int> Drops = new()
    {
        { Drop(), 0 },
        { new TimeoutException(), 0 },
        { new BrainException(new BrainError.Service("overloaded_error")), 0 },
        { new BrainException(new BrainError.Http(529)), 0 },
        { new BrainException(new BrainError.Http(429)), 0 },
        { new BrainException(new BrainError.Truncated()), 1 },
    };

    [Theory, MemberData(nameof(Drops))]
    public async Task WhatWasDoneSurvivesADropInTheMiddle(Exception error, int failures)
    {
        FakeHands hands = new([Shop]);
        FlakyBrain brain = new(new([Do(new Step.ClickRef(1))], error), new([Do(new Step.ClickRef(2)), Done("Pronto.")]), new([Done("Pronto.")]));
        Assert.Equal(new Outcome.Done("Pronto."), await Run(brain, hands));
        Assert.Equal([new HandAction.Press(1), new HandAction.Press(2)], hands.Performed);
        Assert.Contains(brain.Requests[1].History, done => done.Contains("Aumentar"));
        Assert.Equal(failures, brain.Requests[1].Failures);
    }

    [Fact] public async Task AConnectionThatStaysDownEndsTheRequest()
    {
        FakeHands hands = new([Shop]);
        FlakyBrain brain = new(new Round([], Drop()));
        Assert.Equal(new Outcome.Failed("caiu"), await Run(brain, hands));
        Assert.Equal([0, 0, 0], brain.Requests.Select(request => request.Failures));
        Assert.Empty(hands.Performed);
    }

    [Fact] public async Task AProgressBetweenDropsStartsTheCountAgain()
    {
        FlakyBrain brain = new(new([], Drop()), new([], Drop()), new([Do(new Step.ClickRef(1)), Look]), new([], Drop()), new([], Drop()), new([Done("Pronto.")]));
        Assert.Equal(new Outcome.Done("Pronto."), await Run(brain, new([Shop])));
    }

    [Fact] public async Task AnAnswerCutTwiceEndsTheRequest()
    {
        FlakyBrain brain = new(new Round([], new BrainException(new BrainError.Truncated())));
        Assert.Equal(new Outcome.Failed("A resposta do modelo veio cortada."), await Run(brain, new([Shop])));
        Assert.Equal(2, brain.Requests.Length);
    }

    public static readonly TheoryData<BrainError> Lasting = [new BrainError.Unauthorized(), new BrainError.MissingKey(), new BrainError.Refused(), new BrainError.Http(400)];

    [Theory, MemberData(nameof(Lasting))]
    public async Task ALoginProblemIsNotAskedAgain(BrainError error)
    {
        FlakyBrain brain = new(new Round([], new BrainException(error)));
        Assert.Equal(new Outcome.Failed(error.Description), await Run(brain, new([Shop])));
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task StoppingDoesNotWaitForTheConnection()
    {
        FlakyBrain brain = new(new Round([], Drop()));
        using CancellationTokenSource stop = new();
        var work = Run(brain, new([Shop]), Seconds(60), stop.Token);
        await WaitUntil(() => brain.Requests.Length == 1);
        await Task.Delay(50);
        stop.Cancel();
        Assert.Equal(new Outcome.Cancelled(), await work.WaitAsync(Seconds(5)));
        Assert.Single(brain.Requests);
    }
}
