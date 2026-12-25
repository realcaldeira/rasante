using Rasante.Core;

namespace Rasante.App;

public enum Look { Heard, Working, Done, Notice, Question, Writing }

/// <summary>O que a legenda mostra agora. Step é o que está sendo feito, embaixo do que foi ouvido.</summary>
public sealed record Message(string Text = "", Look Look = Look.Notice, string? Step = null)
{
    /// <summary>Uma frase que não acaba nunca mostra só o fim.</summary>
    private const int MostWords = 34;

    /// <summary>Numa linha só, para a etiqueta do topo.</summary>
    public string Line => string.Join(' ', Lines(Step ?? Text));

    /// <summary>Sem a sua resposta, nada anda: estas aparecem mesmo sem espaço livre.</summary>
    public bool NeedsYou => Look is Look.Question or Look.Writing;

    public static Message From(string text, CaptionKind kind)
    {
        if (kind == CaptionKind.Heard) return new(text, Look.Heard);
        if (kind == CaptionKind.Done) return new(text, Look.Done);
        var lines = Lines(text);
        return new(string.Join('\n', lines.SkipLast(1)), Look.Working, lines.LastOrDefault());
    }

    public static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>As palavras à vista e quantas ficaram de fora no começo. A posição na frase diz quais já estavam na tela.</summary>
    public static (int Skipped, string[] Words) Words(string line)
    {
        var all = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var skipped = Math.Max(0, all.Length - MostWords);
        return (skipped, all[skipped..]);
    }
}
