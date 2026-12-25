global using Xunit;
global using static Rasante.Core.Tests.Fakes;

using System.Collections.Concurrent;

namespace Rasante.Core.Tests;

internal static class Fakes
{
    public static Heard TwoReadings(string sentence, double confidence, string dictation, double dictationConfidence) =>
        new(new Reading(sentence, confidence), new Reading(dictation, dictationConfidence));

    public static TimeSpan Milliseconds(double count) => TimeSpan.FromMilliseconds(count);
    public static TimeSpan Seconds(double count) => TimeSpan.FromSeconds(count);

    public static PlanLine Do(Step step) => new PlanLine.Step(step);
    public static PlanLine Done(string text = "") => new PlanLine.Done(text);
    public static PlanLine Ask(string text) => new PlanLine.Ask(text);
    public static readonly PlanLine Look = new PlanLine.Look();
    public static readonly PlanLine Ignore = new PlanLine.Ignore();

    public static readonly Step ScrollDown = new Step.Scroll(ScrollDirection.Down);
    public static readonly Step ScrollUp = new Step.Scroll(ScrollDirection.Up);

    public static async Task WaitUntil(Func<bool> isReached)
    {
        var deadline = Clock.Now + Seconds(20);
        while (!isReached() && Clock.Now < deadline) await Task.Delay(2);
    }
}

internal sealed class StaleElement : Exception;

/// <summary>As mãos trabalham noutra thread, como as de verdade.</summary>
internal sealed class FakeHands(Snapshot[] screens, params Exception[] errors) : IHands
{
    private readonly Lock guard = new();
    private readonly List<Snapshot> screens = [.. screens];
    private readonly Queue<Exception> errors = new(errors);
    private readonly List<HandAction> performed = [];
    private readonly List<WindowPlacement> placed = [];
    private int reads;

    /// <summary>Como nas mãos de verdade: cada leitura da tela dá números novos aos itens, e os de antes deixam de valer.</summary>
    public bool Renumbers { get; init; }
    public HandAction[] Performed { get { lock (guard) return [.. performed]; } }
    public WindowPlacement[] Placed { get { lock (guard) return [.. placed]; } }

    public Task<string> FrontmostAppId() => Read(screen => screen.AppId);
    public Task<string> WindowTitle() => Read(screen => screen.WindowTitle);

    public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Read(screen =>
    {
        if (!Renumbers) return screen;
        reads++;
        return new Snapshot(screen.AppId, screen.AppName, screen.WindowTitle, [.. screen.Elements.Select(element => element with { Ref = element.Ref + reads * 100 })]);
    });

    public Task Perform(HandAction action, CancellationToken cancel = default) => Task.Run(() =>
    {
        lock (guard)
        {
            if (errors.TryDequeue(out var error)) throw error;
            if (Renumbers && action is HandAction.Press(var number, _) && number / 100 != reads) throw new StaleElement();
            performed.Add(action);
            if (action is HandAction.OpenApp && screens.Count > 1) screens.RemoveAt(0);
        }
    });

    public Task PlaceWindow(WindowPlacement placement, CancellationToken cancel = default) => Task.Run(() =>
    {
        lock (guard)
        {
            if (errors.TryDequeue(out var error)) throw error;
            placed.Add(placement);
        }
    });

    /// <summary>Você troca de app no meio de um pedido.</summary>
    public void BringToFront(Snapshot screen) { lock (guard) screens[0] = screen; }

    private Task<T> Read<T>(Func<Snapshot, T> what) => Task.Run(() => { lock (guard) return what(screens[0]); });
}

/// <summary>Entrega um plano por rodada; o último se repete.</summary>
internal sealed class FakeBrain(PlanLine[][] rounds, Func<CancellationToken, Task>? betweenLines = null) : IBrain
{
    private readonly Lock guard = new();
    private readonly Queue<PlanLine[]> rounds = new(rounds);
    private readonly List<BrainRequest> received = [];
    private readonly List<CancellationToken> stops = [];

    public BrainRequest[] Requests { get { lock (guard) return [.. received]; } }
    /// <summary>O que desfaz cada pedido.</summary>
    public CancellationToken[] Stops { get { lock (guard) return [.. stops]; } }

    public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default)
    {
        PlanLine[] lines;
        lock (guard)
        {
            received.Add(request);
            stops.Add(cancel);
            lines = rounds.Count > 1 ? rounds.Dequeue() : rounds.Peek();
        }
        return EagerStream.Start<PlanLine>(async (deliver, stop) =>
        {
            foreach (var line in lines)
            {
                deliver(line);
                if (betweenLines is not null) await betweenLines(stop);
            }
        }, cancel);
    }
}

internal sealed class Pondering(FakeBrain brain, Action whileThinking) : IBrain
{
    public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default)
    {
        if (brain.Requests.Length == 0) whileThinking();
        return brain.Plan(request, cancel);
    }
}

internal sealed class Wanderer(FollowUps followUps, Action wander, string? pausingAt = null) : ICompanion
{
    private string? pausingAt = pausingAt;

    public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(true);

    public Task Tell(string progress)
    {
        if (pausingAt is not null && progress.StartsWith(pausingAt, StringComparison.Ordinal))
        {
            pausingAt = null;
            followUps.Pause();
        }
        return Task.CompletedTask;
    }

    public Task Paused()
    {
        wander();
        followUps.Resume();
        return Task.CompletedTask;
    }
}

/// <summary>Uma thread só para o teste inteiro, como a da interface: tudo que é retomado volta para ela.</summary>
internal sealed class OneThread : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Work, object? State)> queue = [];

    public override void Post(SendOrPostCallback work, object? state)
    {
        // O que chega depois do fim do teste é como o que chega com a janela já fechada.
        try { queue.Add((work, state)); } catch (InvalidOperationException) { }
    }

    public static Task Run(Func<Task> test) => Task.Factory.StartNew(() =>
    {
        var context = new OneThread();
        SetSynchronizationContext(context);
        var running = test();
        running.ContinueWith(_ => context.queue.CompleteAdding(), TaskScheduler.Default);
        foreach (var (work, state) in context.queue.GetConsumingEnumerable()) work(state);
        running.GetAwaiter().GetResult();
    }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
}
