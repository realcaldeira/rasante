namespace Rasante.Core;

/// <summary>Uma pergunta do modelo à espera da sua resposta.</summary>
/// <param name="at">Quando foi feita. Sem isto, agora.</param>
public sealed class OpenQuestion(string question, Heard request, TimeSpan? at = null)
{
    /// <summary>Quanto ela fica na tela. Depois disto, o que você disser é outro assunto.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(20);

    private readonly TimeSpan askedAt = at ?? Clock.Now;

    public bool IsOpen(TimeSpan? at = null) => (at ?? Clock.Now) - askedAt < Lifetime;

    /// <summary>
    /// O que foi dito, com a pergunta ao lado. Colado no pedido antigo, um assunto novo fazia o modelo refazer o antigo e
    /// perguntar de novo.
    /// </summary>
    internal Heard Answered(Heard answer)
    {
        var said = request.Readings is [var first, ..] ? first.Text : "";
        var before = request.Pending is { } pending ? $"{pending.Request}\nPergunta: {pending.Question}\nResposta: " : "";
        return answer with { Pending = new(before + said, Snapshot.Tamed(question)) };
    }
}

/// <summary>O pedido que gerou uma pergunta e a pergunta.</summary>
public sealed record PendingQuestion(string Request, string Question)
{
    private const string AskedMark = "Pergunta: ", AnsweredMark = "Resposta: ";

    internal IEnumerable<(string? Question, string Said)> Turns
    {
        get
        {
            string? asked = null;
            foreach (var line in Request.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith(AskedMark, StringComparison.Ordinal))
                {
                    asked = line[AskedMark.Length..];
                    continue;
                }
                yield return (asked, line.StartsWith(AnsweredMark, StringComparison.Ordinal) ? line[AnsweredMark.Length..] : line);
                asked = null;
            }
        }
    }
}

public sealed partial class ReflexParser
{
    /// <summary>O pedido que a fala faz: a resposta de uma pergunta aberta ou, se for um comando inteiro, outro assunto.</summary>
    public Heard Request(Heard heard, OpenQuestion? question, TimeSpan? at = null) =>
        question is not null && question.IsOpen(at) && !IsDirect(heard) ? question.Answered(heard) : heard;
}
