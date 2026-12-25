using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Rasante.Core;

/// <summary>
/// O AsyncThrowingStream do Swift: começa a trabalhar na hora, antes de alguém ler, guarda o que chegar e para quando
/// quem lê vai embora. Um iterador comum só começaria na primeira leitura, e o pedido adiantado não adiantaria nada.
/// </summary>
internal static class EagerStream
{
    /// <summary>work entrega cada item pela função que recebe. Sem ninguém para ler, quem o desfaz é cancel.</summary>
    public static IAsyncEnumerable<T> Start<T>(Func<Action<T>, CancellationToken, Task> work, CancellationToken cancel)
    {
        var items = Channel.CreateUnbounded<T>();
        var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        _ = Task.Run(async () =>
        {
            try
            {
                await work(item => items.Writer.TryWrite(item), stop.Token);
                items.Writer.Complete();
            }
            catch (Exception error) { items.Writer.Complete(error); }
        });
        return Read(items.Reader, stop);
    }

    private static async IAsyncEnumerable<T> Read<T>(ChannelReader<T> items, CancellationTokenSource stop, [EnumeratorCancellation] CancellationToken cancel = default)
    {
        try
        {
            await foreach (var item in items.ReadAllAsync(cancel)) yield return item;
        }
        finally { stop.Cancel(); }
    }
}
