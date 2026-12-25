using System.Text.RegularExpressions;

namespace Rasante.Core;

/// <summary>
/// Entre "Ana Lima" e "Ana Souza", o modelo rápido abre a primeira mesmo com a instrução de perguntar. O mais forte acertou as 24
/// vezes em que o rápido tropeçou, então essa decisão é dele.
/// </summary>
public static class Doubt
{
    /// <summary>Quem diz "o primeiro" ou "o mais novo" já escolheu, e quem diz "os contratos" quer mais de um.</summary>
    private static readonly HashSet<string> ChoosingWords =
    [
        "primeiro", "primeira", "segundo", "segunda", "terceiro", "terceira", "ultimo", "ultima", "cima", "baixo", "esquerda", "direita", "meio",
        "mais", "maior", "menor", "qualquer", "os", "as", "dos", "das", "nos", "nas", "todos", "todas", "cada",
    ];

    internal static readonly HashSet<string> AskingWords =
    [
        "onde", "cade", "qual", "quais", "quem", "quanto", "quanta", "quantos", "quantas", "quando", "porque", "diz", "diga", "fala", "fale", "conta", "conte",
        "le", "leia", "resume", "resuma", "olha", "olhe", "ve", "veja", "confere", "confira", "verifica", "verifique", "compara", "compare", "soma", "some",
    ];

    private static readonly HashSet<string> NounLikeAskingWords = ["conta", "soma", "fala"];
    internal static readonly HashSet<string> Determiners =
    [
        "a", "as", "o", "os", "da", "das", "do", "dos", "na", "nas", "no", "nos", "um", "uma", "umas", "uns", "essa", "esta", "aquela", "dessa", "desta", "daquela", "nessa", "nesta", "naquela",
        "minha", "sua", "tua", "nossa", "cada", "toda", "outra", "mesma", "pela", "primeira", "segunda", "terceira", "ultima",
    ];

    private static readonly HashSet<string> ControlWords = ["aba", "botao", "campo", "link", "menu", "opcao", "pagina", "tela"];
    private static readonly HashSet<string> TellingWords = ["alguem", "ela", "elas", "ele", "eles", "eu", "gente", "ja", "nao", "ninguem", "nunca", "quando", "que", "quem", "se", "sempre", "voce", "voces"];
    internal static readonly HashSet<string> SubjectWords =
    [
        "a", "alguem", "aquela", "aquele", "as", "cada", "ela", "elas", "ele", "eles", "essa", "esse", "esta", "este", "meu", "meus", "minha", "minhas", "ninguem", "nossa", "nosso", "o", "os", "quem", "seu", "sua", "toda", "todo", "um", "uma",
    ];
    private static readonly HashSet<string> ReportingWords =
    [
        "avisei", "avisou", "avisaram", "combinei", "combinou", "combinamos", "combinaram", "contei", "contou", "disse", "disseram", "esqueceu", "falei", "falou", "falaram", "mandei", "mandou", "mandaram",
        "pedi", "pediu", "pediram", "prometi", "prometeu", "prometeram", "resolveu", "resolveram", "esqueci", "esquecemos", "esqueceram", "lembrei", "lembrou", "tentei", "tentou", "tentaram", "consegui", "conseguiu",
    ];
    private static readonly HashSet<string> ComebackWords =
    [
        "ai", "ali", "aqui", "como", "ela", "elas", "ele", "eles", "isso", "isto", "la", "nela", "nelas", "nele", "neles", "para", "pra", "pras", "pro", "pros", "tambem",
    ];
    private static readonly HashSet<string> PointingWords = ["aquela", "aquelas", "aquele", "aqueles", "essa", "essas", "esse", "esses", "esta", "estas", "este", "estes"], NearbyWords = ["ai", "ali", "aqui"];
    private static readonly HashSet<string> AllWords = ["toda", "todas", "todo", "todos", "tudo"];
    private static readonly HashSet<string> StartingWords = ["abaixo", "acima", "dentro", "embaixo", "naquela", "naquele", "nessa", "nesse", "nesta", "neste", "pra", "pras", "pro", "pros"];
    private static readonly HashSet<string> StatingWords = ["é", "está", "estão", "ficaram", "ficou", "são", "tá", "tão"];
    private static readonly Regex Spoken = new(@"[\p{L}\p{N}]+", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> LeaningWords = ["mesma", "mesmo", "tambem", "igual", "quis"];

    /// <summary>
    /// Se esta linha fica para o modelo mais forte: uma pergunta, que interrompe você, a escolha entre dois nomes parecidos, ou não
    /// fazer nada com um "não" dito logo depois de um pedido, que costuma ser uma correção.
    /// </summary>
    public static bool IsForTheStrongModel(this BrainRequest request, PlanLine line, bool hasActed = false) => request.Failures == 0 && line switch
    {
        { IsAct: true } when !hasActed && request.Screens == 0 && request.History.Count == 0 && SoundsLikeTalk(request) && !NamesTheThingFirst(request) => true,
        PlanLine.Ask => true,
        PlanLine.Ignore => request.Recent.Count > 0 && Words(request.Utterance) is ["nao", ..] || HasAnOrderForThisScreen(request),
        PlanLine.Done => !hasActed && (request.History.Count == 0 || request.Left is not null) && request.Screens == 0 && (request.LeansOnTheLast() || !IsAskingToBeTold(request)),
        PlanLine.Step(Step.PointRef or Step.PointAt or Step.Draw) => !request.IsAboutShowing() && !IsAskingToBeTold(request),
        PlanLine.Step(Step.ClickRef(var number, _)) => request.Screens == 0 && HasRival(request, number),
        _ => false,
    };

    internal static bool LeansOnTheLast(this BrainRequest request) =>
        request.Recent.Count > 0 && Words(request.Utterance) is var said && (said is ["nao", ..] || said.Any(LeaningWords.Contains));

    internal static bool SoundsLikeTalk(this BrainRequest request)
    {
        string[][] clauses = [.. Reach.ClausesIn([request.Utterance, .. request.Later])];
        return !clauses.Any(Reach.StartsWithAnOrder) && clauses.Any(clause =>
        {
            int[] verbs = [.. Enumerable.Range(0, clause.Length).Where(place => Reach.Orders.Contains(clause[place]) && !AskingWords.Contains(clause[place]))];
            return clause.Any(ReportingWords.Contains) || verbs.Any(place => place > 0 && !Reach.Openings.Contains(clause[place - 1])) || verbs.Length > 0 && SubjectWords.Contains(clause[0]);
        });
    }

    internal static bool NamesTheThingFirst(this BrainRequest request) => request.Failures == 0 && request.Screens == 0 && request.History.Count == 0 && SoundsLikeTalk(request)
        && request.Later.Prepend(request.Utterance).Any(text => Reach.ClausesIn([text]).Any(clause => NamesTheThingFirst(request, clause, text)));

    private static bool NamesTheThingFirst(BrainRequest request, string[] clause, string text)
    {
        string[] said = [.. clause.SkipWhile(word => Reach.Openings.Contains(word) || word == "tambem")];
        if (said is ["da", _, ..]) return true;
        var verb = Enumerable.Range(0, said.Length).Where(place => Reach.IsAnOrder(said[place]) && (place == 0 || !Determiners.Contains(said[place - 1]))).DefaultIfEmpty(-1).First();
        if (verb < 1) return verb == 0;
        var before = said[verb - 1];
        string[] after = [.. said[(verb + 1)..].SkipWhile(AllWords.Contains)];
        if (before == "voce") return verb > 1;
        var isRecalled = verb > 3 && said[(verb - 3)..(verb - 1)] is ["que", "eu"];
        if (TellingWords.Contains(before) || !isRecalled && ReportingWords.Contains(before) || TellingWords.Contains(said[0]) || after is [] && AllWords.Contains(said[^1])) return false;
        if (StartingWords.Contains(said[0]) && !said[1..verb].Any(word => SubjectWords.Contains(word) || TellingWords.Contains(word))) return true;
        if (after is not [var next, .. var rest] || next == "e" && rest is [var other, ..] && Reach.IsAnOrder(other)) return true;
        if (ComebackWords.Contains(next) || char.IsNumber(next[0]) || PointingWords.Contains(said[0]) && NearbyWords.Contains(before)) return true;
        if (next == "que" && rest is [var answer, ..]) return answer is "sim" or "nao";
        return IsAlreadyStated(text, said[verb]) || ReflexParser.Insides.Contains(next) && rest.Take(3).Any(HereOnTheScreen(request));
    }

    private static bool IsAlreadyStated(string text, string verb) => Spoken.Matches(text.Normalize().ToLowerInvariant()).Select(word => word.Value).TakeWhile(word => Fold(word) != verb).Any(StatingWords.Contains);

    private static Func<string, bool> HereOnTheScreen(BrainRequest request)
    {
        string[] names = [.. request.Snapshot.Elements.SelectMany(element => Words(element.Label)).Where(word => word.Length > 3 && !Reach.PlainWords.Contains(word))];
        return word => ControlWords.Contains(word) || !Reach.PlainWords.Contains(word) && names.Any(name => Snapshot.IsSameWord(name, word));
    }

    private static bool HasAnOrderForThisScreen(BrainRequest request)
    {
        var isHere = HereOnTheScreen(request);
        return new[] { request.Utterance, request.OtherReading ?? "" }.Concat(request.Later).SelectMany(text => text.Split(LineBreaks.ToCharArray())).Any(text => Words(text) is var said
            && Enumerable.Range(0, said.Length).Any(place => Reach.Orders.Contains(said[place]) && !AskingWords.Contains(said[place]) && (place == 0 || !TellingWords.Contains(said[place - 1])) && said[(place + 1)..].Any(isHere)));
    }

    private static bool IsAskingToBeTold(BrainRequest request) => new[] { request.Utterance, request.OtherReading ?? "" }.Concat(request.Later)
        .Any(text => text.Contains('?') || WithoutNouns(Words(text)) is var said && (said.Any(AskingWords.Contains) || said is ["como", ..] or ["que", ..] or ["o", "que", ..]));

    internal static string[] WithoutNouns(string[] said) =>
        [.. said.Where((word, place) => place == 0 || !NounLikeAskingWords.Contains(word) || !Determiners.Contains(said[place - 1]))];

    /// <summary>Se outro item do mesmo tipo começa igual e nada do que foi dito diz qual dos dois é.</summary>
    private static bool HasRival(BrainRequest request, int number)
    {
        string[] said = [.. new[] { request.Utterance, request.OtherReading ?? "" }.Concat(request.Later).SelectMany(Words)];
        if (said.Any(ChoosingWords.Contains) || request.Snapshot.Elements.FirstOrDefault(element => element.Ref == number) is not { } chosen) return false;
        var name = Words(chosen.Label);
        bool IsSaid(string word) => said.Any(other => Snapshot.IsSameWord(other, word));
        return request.Snapshot.Elements.Any(other =>
        {
            if (other.Role != chosen.Role || !other.IsEnabled) return false;
            var shared = name.AsSpan().CommonPrefixLength(Words(other.Label));
            return shared < name.Length && name[..shared].Any(word => word.Length > 2 && IsSaid(word)) && !name[shared..].Any(IsSaid);
        });
    }
}
