using System.Text.RegularExpressions;

namespace Rasante.Core;

internal static partial class Topics
{
    private static readonly Worded Moves = new(
        ["desce", "desca", "descer", "descendo", "sobe", "suba", "subir", "subindo", "rola", "role", "rolar", "rolando", "ate"],
        ["scroll", "scrolling", "scrolled", "down", "up", "until", "bottom", "top"]);
    private static readonly Worded Days = new(
    [
        "hoje", "ontem", "anteontem", "amanha", "dia", "dias", "data", "datas", "semana", "semanas", "mes", "meses", "ano", "anos", "prazo", "prazos",
        "segunda", "terca", "quarta", "quinta", "sexta", "sabado", "domingo", "atrasado", "atrasada", "atrasados", "atrasadas", "vence", "vencem", "venceu", "venceram", "vencido", "vencida", "vencidos", "vencidas",
    ],
    [
        "today", "yesterday", "tomorrow", "day", "days", "date", "dates", "week", "weeks", "month", "months", "year", "years", "deadline", "deadlines", "monday", "tuesday", "wednesday",
        "thursday", "friday", "saturday", "sunday", "late", "overdue", "due", "expires", "expire", "expired", "tonight", "weekend",
    ]);
    public static readonly Worded Places = new(
    [
        "primeiro", "primeira", "primeiros", "primeiras", "segundo", "segunda", "terceiro", "terceira", "quarto", "quinto", "sexto", "setimo", "setima", "oitavo", "oitava", "nono", "nona", "decimo", "decima",
        "ultimo", "ultima", "ultimos", "ultimas", "penultimo", "penultima",
    ],
    [
        "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "last", "penultimate",
    ]);
    private static readonly Worded Copies = new(
        ["copia", "copiando", "copiar", "copie", "cola", "colar", "cole", "leva", "levar", "leve", "passa", "passar", "passe", "transfere", "transferir", "transfira", "repassa", "repassar"],
        ["copy", "copies", "copying", "copied", "paste", "pasting", "bring", "transfer", "transferring", "move", "carry"]);
    private static readonly Regex Endings = new(
        @"\A(?:(salv|grav|guard|aplic|envi|mand|confirm|finaliz|termin|continu|cadastr|registr|encerr|adicion|public|cri|lanc|fech)(a|e|o|ar|ado|ada|ados|adas|os|as|ando)|(apli|publi)que|(conclu|inclu)(i|a|ir|ido|ida)|submet[ae]r?|avan(ca|ce|car|cando)|pross(egue|eguir|iga)|seg(ue|uir|uinte|uindo)|siga|proxim[oa]|adiante|frente|rascunho)\z",
        RegexOptions.CultureInvariant);
    private static readonly Regex Presses = new(@"\A(?:(clic|apert|toc|pression)(a|e|ar)|cli?que|toque)\z", RegexOptions.CultureInvariant);
    private static readonly Worded Goings = new(
        ["anda", "chega", "chegue", "ir", "leva", "leve", "para", "pare", "passa", "passe", "pula", "pule", "va", "vai"],
        ["go", "get", "take", "bring", "move", "skip", "jump", "stop", "head", "going"]);
    private static readonly Worded Goals = new(["ao", "ate", "na", "no", "para", "pra", "pro"], ["to", "until", "till"]);
    private static readonly Worded Makers = new(["faca", "faz", "fazer"], ["make", "do", "create"]);
    private static readonly HashSet<string> Articles = ["a", "o", "um", "uma"];
    private static readonly Worded Links = new(["e", "mas", "depois", "entao", "ai"], ["and", "but", "then"]);
    private static readonly Worded Reasons = new(["que", "porque", "pois", "dizendo", "escrito", "falando", "perguntando"], ["that", "because", "since", "saying", "asking", "telling", "reading"]);
    private static readonly Worded Hurries = new(["direto", "logo", "la", "ja", "agora", "reto"], ["straight", "right", "directly", "now", "over", "back", "on"]);
    private static readonly Worded Subjects = new(
        ["a", "as", "o", "os", "ela", "elas", "ele", "eles", "eu", "essa", "esse", "esta", "este", "meu", "minha", "um", "uma"],
        ["the", "a", "an", "it", "he", "she", "they", "i", "we", "this", "that", "my", "his", "her", "their"]);
    private static readonly Worded Repeats = new(["igual", "mesma", "mesmo", "novo", "outra", "outro", "tambem"], ["same", "again", "another", "also", "too", "new", "other"]);
    private static readonly Worded Missing = new(
        ["falta", "faltam", "faltando", "faltante", "faltantes", "faltar", "faltaram", "faltava", "faltavam", "faltou"],
        ["missing", "lack", "lacks", "lacking", "remaining", "remains", "left", "incomplete", "unfinished"]);

    public static bool IsAboutCopying(this BrainRequest request) => SpeaksOf(Copies, request);
    public static bool IsAboutAmounts(this BrainRequest request) =>
        new[] { request.Utterance, request.OtherReading }.OfType<string>().Concat(request.Later).Any(text => new Numerals(text).HasAmount);
    public static bool IsAboutLacks(this BrainRequest request) => SpeaksOf(Missing, request);
    public static bool IsAboutPlaces(this BrainRequest request) => SpeaksOf(Places, request);
    public static bool IsAboutScrolling(this BrainRequest request) => SpeaksOf(Moves, request);
    public static bool IsAboutDays(this BrainRequest request) => SpeaksOf(Days, request);

    public static bool Leaves(this BrainRequest request, ScreenElement item) => OpenEnd.IsLast(item)
        && (!AsksToFinish(request) || new Restrictions([.. new[] { request.Utterance, request.OtherReading }.OfType<string>(), .. request.Later]).Forbids(new Step.Click(item.Label)) is not null);

    private static bool AsksToFinish(BrainRequest request)
    {
        string?[] told = [request.Pending?.Request, request.Pending?.Question, .. SpeaksOf(Repeats, request) ? request.Recent : []];
        var orders = Reach.ClausesIn([.. new[] { request.Utterance, request.OtherReading }.OfType<string>(), .. request.Later]).SelectMany(PartsOf);
        return told.OfType<string>().Any(text => Finishes(Words(text)))
            || orders.Any(part => (part.Length < 3 || !Subjects.Contains(part[0])) && Finishes([.. part.TakeWhile(word => !Reasons.Contains(word))]));
    }

    private static IEnumerable<string[]> PartsOf(string[] clause)
    {
        var start = 0;
        for (var place = 0; place <= clause.Length; place++)
        {
            if (place < clause.Length && !Links.Contains(clause[place])) continue;
            if (place > start) yield return clause[start..place];
            start = place + 1;
        }
    }

    private static bool Finishes(string[] said) => IsEnglish ? FinishesInEnglish(said) : said.Any(word => Endings.IsMatch(word) || Presses.IsMatch(word)) || Enumerable.Range(0, said.Length).Any(place =>
    {
        var next = said[(place + 1)..];
        return Goings.Contains(said[place]) && next.SkipWhile(Hurries.Contains).FirstOrDefault() is { } goal && Goals.Contains(goal)
            || Makers.Contains(said[place]) && next is [var article, ..] && Articles.Contains(article) && !next.Skip(1).Take(1).Any(Repeats.Contains);
    });

    private static bool SpeaksOf(Worded topic, BrainRequest request)
    {
        string?[] said = [request.Utterance, request.OtherReading, request.Pending?.Request, .. request.Later];
        return said.OfType<string>().Any(text => topic.Overlaps(Words(text)));
    }
}
