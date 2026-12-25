using System.Collections.Concurrent;

namespace Rasante.Hands;

/// <summary>
/// Faz um trabalho de cada vez numa thread própria. Se um passa do limite, quem pediu segue em frente e a thread presa fica
/// para trás: os próximos ganham uma nova.
/// </summary>
/// <param name="open">Cria, já na thread, o que os trabalhos usam. Se falhar, a próxima vez tenta de novo.</param>
/// <param name="prepare">Chamado antes de a thread começar.</param>
/// <param name="around">Roda na thread, em volta de todos os trabalhos.</param>
internal class TimedWorker<T>(string name, Func<T> open, Action<Thread> prepare, Action<Action> around) where T : class
{
    private sealed class Lane
    {
        private readonly BlockingCollection<Action<Func<T>>> work = [];

        public Lane(TimedWorker<T> owner)
        {
            Thread thread = new(() => owner.Around(Serve(owner.Open))) { IsBackground = true, Name = owner.Name };
            owner.Prepare(thread);
            thread.Start();
        }

        public void Add(Action<Func<T>> item) => work.Add(item);
        public void Finish() => work.CompleteAdding();

        private Action Serve(Func<T> open) => () =>
        {
            T? tool = null;
            foreach (var item in work.GetConsumingEnumerable()) item(() => tool ??= open());
        };
    }

    /// <summary>Mais que a leitura mais demorada.</summary>
    private static readonly TimeSpan QueueLimit = TimeSpan.FromSeconds(3);

    private readonly object gate = new();
    private Lane? lane;

    private string Name => name;
    private Func<T> Open => open;
    private Action<Thread> Prepare => prepare;
    private Action<Action> Around => around;

    /// <summary>TimeoutException se passar do limite, que só conta depois de chegar a vez.</summary>
    public async Task<TResult> Run<TResult>(Func<T, TResult> work, TimeSpan limit, CancellationToken cancel = default)
    {
        TaskCompletionSource<TResult> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Lane used;
        lock (gate)
        {
            used = lane ??= new(this);
            used.Add(tool =>
            {
                // Quem desistiu de esperar não pode ver o clique acontecer depois.
                if (!started.TrySetResult()) return;
                if (cancel.IsCancellationRequested) { done.TrySetCanceled(cancel); return; }
                try { done.TrySetResult(work(tool())); }
                catch (Exception error) { done.TrySetException(error); }
            });
        }
        if (await Task.WhenAny(started.Task, Task.Delay(QueueLimit, cancel)).ConfigureAwait(false) != started.Task && started.TrySetCanceled(CancellationToken.None))
        {
            cancel.ThrowIfCancellationRequested();
            Abandon(used);
            throw new TimeoutException();
        }
        try { return await done.Task.WaitAsync(limit, cancel).ConfigureAwait(false); }
        catch (TimeoutException) when (!done.Task.IsCompleted)
        {
            Abandon(used);
            throw;
        }
        finally
        {
            // Um erro que chegue depois não tem mais quem o receba.
            if (!done.Task.IsCompleted) _ = done.Task.ContinueWith(late => _ = late.Exception, TaskScheduler.Default);
        }
    }

    private void Abandon(Lane stuck)
    {
        lock (gate)
        {
            if (lane != stuck) return;
            stuck.Finish();
            lane = null;
        }
    }
}
