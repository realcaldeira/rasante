namespace Rasante.Core.Tests;

/// <summary>O que o AsyncThrowingStream do Swift dá de graça e a conversa inteira supõe.</summary>
public class EagerStreamTests
{
    [Fact] public async Task StartsBeforeAnyoneReads()
    {
        var hasStarted = false;
        _ = EagerStream.Start<int>((_, _) => { hasStarted = true; return Task.CompletedTask; }, default);
        await WaitUntil(() => hasStarted);
        Assert.True(hasStarted);
    }

    [Fact] public async Task StopsWhenTheReaderLeaves()
    {
        var wasStopped = false;
        var numbers = EagerStream.Start<int>(async (deliver, stop) =>
        {
            deliver(1);
            try { await Task.Delay(Timeout.Infinite, stop); }
            finally { wasStopped = true; }
        }, default);
        await foreach (var number in numbers)
        {
            Assert.Equal(1, number);
            break;
        }
        await WaitUntil(() => wasStopped);
        Assert.True(wasStopped);
    }

    [Fact] public async Task DeliversWhatCameBeforeTheError()
    {
        var seen = new List<int>();
        var numbers = EagerStream.Start<int>((deliver, _) => { deliver(1); deliver(2); throw new StaleElement(); }, default);
        await Assert.ThrowsAsync<StaleElement>(async () => { await foreach (var number in numbers) seen.Add(number); });
        Assert.Equal([1, 2], seen);
    }
}
