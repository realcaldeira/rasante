namespace Rasante.Core;

/// <summary>O registro do app: categoria e texto. Nunca leva o que a pessoa disse nem o que está na tela.</summary>
public static class Log
{
    public static Action<string, string>? Sink;

    internal static void Write(string category, string text) => Sink?.Invoke(category, text);

    /// <summary>Só o nome do tipo, como "clickRef", sem nada do que ele carrega.</summary>
    internal static string KindOf(object value)
    {
        var name = value.GetType().Name;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    internal static string Milliseconds(TimeSpan time) => $"{(long)time.TotalMilliseconds} ms";
}
