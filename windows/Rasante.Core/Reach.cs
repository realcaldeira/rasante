using System.Text.RegularExpressions;

namespace Rasante.Core;

internal static class Reach
{
    private const int LongestName = 5;
    private const string ClauseEnds = ",.;:!?";
    private static readonly Regex Please = new(@",?\s*por favor\b,?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly HashSet<string> Things = ["button", "link", "item", "menu", "text"];
    private static readonly HashSet<string> Controls = ["field", "radio", "checkbox", "toggle", "slider"];
    private static readonly HashSet<string> Dictated = ["dizendo", "escrito", "falando", "perguntando"];
    private static readonly HashSet<string> Seekers = ["acha", "ache", "encontra", "encontre", "busca", "busque", "procura", "procure", "pesquisa", "pesquise", "explica", "explique"];
    private static readonly HashSet<string> Searches = ["onde", "cade", "clico", "clicar"];
    private static readonly HashSet<string> Whoever = ["os", "as", "aqueles", "aquelas", "todos", "todas"];
    internal static readonly HashSet<string> Openings = ["agora", "ai", "depois", "e", "entao", "favor", "me", "pode", "por", "so"];
    internal static readonly HashSet<string> Orders =
    [
        .. ReflexParser.RequestVerbs, .. ReflexParser.NounLikeVerbs, .. Doubt.AskingWords,
        "acha", "ache", "acrescenta", "acrescente", "adiciona", "adicione", "agenda", "agende", "altera", "altere", "anota", "anote", "aprova", "aprove", "arquiva", "arquive", "arrasta", "arraste",
        "ativa", "ative", "atualiza", "atualize", "avisa", "avise", "baixa", "baixe", "cadastra", "cadastre", "cancela", "cancele", "compartilha", "compartilhe", "compra", "compre",
        "confirma", "confirme", "corrige", "corrija", "deixa", "deixe", "desativa", "desative", "duplica", "duplique", "edita", "edite", "encaminha", "encaminhe", "encontra", "encontre",
        "faz", "faca", "imprime", "imprima", "inclui", "inclua", "insere", "insira", "junta", "junte", "limpa", "limpe", "monta", "monte", "move", "mova", "organiza", "organize",
        "paga", "pague", "passa", "passe", "prepara", "prepare", "publica", "publique", "recusa", "recuse", "registra", "registre", "remove", "remova", "renomeia", "renomeie",
        "repete", "repita", "separa", "separe", "substitui", "substitua", "transfere", "transfira",
    ];
    private static readonly HashSet<string> Showing =
    [
        "acessa", "acesse", "ajusta", "ajuste", "aponta", "aponte", "chama", "chame", "circula", "circule", "desenha", "desenhe", "ensina", "ensine", "exporta", "exporte", "filtra", "filtre", "importa", "importe",
        "leva", "leve", "mostra", "mostre", "ordena", "ordene", "pega", "pegue", "risca", "risque", "sublinha", "sublinhe", "traz", "traga",
    ];
    private static readonly HashSet<string> Placing = ["aqui", "ali", "em", "la", "na", "nas", "no", "nos"];
    private static readonly HashSet<string> Courtesies = ["agora", "ai", "depois", "e", "entao", "eu", "favor", "por", "que", "sera", "so", "voce"];
    private static readonly HashSet<string> Wishes = ["pode", "poderia", "podia", "consegue", "conseguiria", "quero", "queria", "gostaria", "preciso", "precisava"];
    private static readonly string[] Endings = ["sse", "ndo", "r"];
    private static readonly HashSet<string> Makers = ["faz", "faca"], Findings = ["calculo", "comparacao", "conta", "contas", "media", "resumo", "soma"];
    private static readonly HashSet<string> Tellers = ["envia", "envie", "manda", "mande", "passa", "passe", "responde", "responda"];
    private static readonly HashSet<string> Writers = ["anota", "anote", "digita", "digite", "escreve", "escreva", "preenche", "preencha"], Messengers = ["avisa", "avise", "responde", "responda"];
    private static readonly HashSet<string> Speakers = ["diga", "diz", "fala", "fale"], Towards = ["para", "pra", "pro"];
    private static readonly HashSet<string> ForSeveral = ["cada", "aos", "pras", "pros"], Several = ["ambas", "ambos", "as", "elas", "eles", "os", "todas", "todos"];
    private static readonly HashSet<string> Openers =
    [
        "abre", "abra", "abri", "aperta", "aperte", "clica", "clique", "desce", "desca", "entra", "entre", "escolhe", "escolha", "fecha", "feche", "rola", "role", "seleciona", "selecione",
        "sobe", "suba", "toca", "toque", "va", "vai", "volta", "volte",
    ];
    private static readonly HashSet<string> Rarer =
    [
        "aceita", "aceite", "agrupa", "agrupe", "alinha", "alinhe", "amplia", "amplie", "anexa", "anexe", "arruma", "arrume", "calcula", "calcule", "comeca", "comece", "conserta", "conserte", "continua",
        "continue", "corta", "corte", "curta", "curte", "destaca", "destaque", "divida", "divide", "esconda", "esconde", "favorita", "favorite", "finaliza", "finalize", "formata", "formate", "grava", "grave",
        "guarda", "guarde", "inverta", "inverte", "joga", "jogue", "maximiza", "maximize", "minimiza", "minimize", "pausa", "pause", "pula", "pule", "puxa", "puxe", "recarrega", "recarregue", "recorta",
        "recorte", "recupera", "recupere", "reduz", "reduza", "refaca", "refaz", "sai", "saia", "silencia", "silencie", "traduz", "traduza",
    ];
    private static readonly HashSet<string> Changers = [.. Orders.Except(Openers).Except(Doubt.AskingWords).Except(Seekers)];
    internal static readonly HashSet<string> PlainWords =
    [
        .. Topics.Places, .. Orders, .. ReflexParser.NumberWords,
        "agora", "ainda", "ali", "aqui", "aquela", "aquele", "ate", "baixo", "cada", "cima", "direita", "esquerda", "fim", "meio", "topo", "calma", "coisa", "com", "como", "das", "depois", "dizer", "dos", "ela", "elas", "ele", "eles", "entao",
        "espera", "essa", "essas", "esse", "esses", "esta", "este", "favor", "foi", "isso", "isto", "lista", "mais", "mas", "menos", "mesma", "mesmo", "meu", "minha", "muito",
        "nada", "nao", "nas", "nos", "pagina", "para", "por", "pra", "preciso", "pro", "que", "queria", "quero", "quis", "sao", "sem", "ser", "seu", "sua", "tambem", "tela", "tem",
        "toda", "todas", "todo", "todos", "tudo", "umas", "uns",
    ];

    private static readonly HashSet<string> LastOnes = ["ultimo", "ultima", "ultimos", "ultimas", "penultimo", "penultima"], FirstOnes = ["primeiro", "primeira", "primeiros", "primeiras"];
    private static readonly HashSet<string> Wholes =
    [
        "maior", "maiores", "menor", "menores", "melhor", "melhores", "pior", "piores", "quantos", "quantas", "quais", "todos", "todas", "algum", "alguma", "alguns", "algumas", "nenhum", "nenhuma",
    ];
    private static readonly HashSet<string> Existing = ["existe", "existem", "ha", "tem"], Comparisons = ["mais", "menos"], WhichOnes = ["qual", "quem"];
    private static readonly HashSet<string> Amounts =
    [
        .. ReflexParser.NumberWords,
        "abaixo", "acima", "alguem", "baixo", "cedo", "cima", "coisa", "coisas", "da", "de", "detalhe", "detalhes", "devagar", "do", "e", "em", "embaixo", "informacao", "informacoes", "isso", "nada", "ninguem",
        "ou", "para", "perto", "pouco", "pra", "que", "rapido", "tarde", "um", "uma", "umas", "uns", "vez", "vezes",
    ];

    public static bool IsAboutTheWholeList(this BrainRequest request)
    {
        bool goesDown = request.Snapshot.GoesOn.Contains(ScrollDirection.Down), goesUp = request.Snapshot.GoesOn.Contains(ScrollDirection.Up);
        if (!goesDown && !goesUp || IsUnderWay(request)) return false;
        string[] spoken = [request.Left ?? request.Utterance, .. request.Later], said = AskedIn(spoken);
        return IsAboutAll(spoken) || goesDown && LastOnes.Overlaps(said) || goesUp && FirstOnes.Overlaps(said);
    }

    public static bool IsAboutAll(this BrainRequest request) => IsAboutAll([request.Utterance, .. request.Later]);

    private static bool IsAboutAll(string[] spoken)
    {
        var said = AskedIn(spoken);
        return Wholes.Overlaps(said) || ClausesIn(spoken).Any(clause => clause is [var first, ..] && Existing.Contains(first)) || Compares(said) || IsAboutWhoever(said);
    }

    private static bool Compares(string[] said) => said.Where((word, place) =>
        Comparisons.Contains(word) && (place + 1 == said.Length ? WhichOnes.Overlaps(said) : !Amounts.Contains(said[place + 1]))).Any();

    private static bool IsUnderWay(BrainRequest request) =>
        request.Screens != 0 || request.History.Count > 0 && request.Left is null || request.Pending is not null || request.Watching is not null || request.Photos.Count > 0;

    public static bool IsAboutWhoever(this BrainRequest request) => IsAboutWhoever(AskedIn([request.Utterance, .. request.Later]));

    public static bool AsksForAChange(this BrainRequest request) => ClausesIn([request.Utterance, .. request.Later]).Any(clause => clause.Where((word, place) =>
    {
        var previous = place == 0 ? "e" : clause[place - 1];
        if (!Changers.Contains(word) || !Openings.Contains(previous)) return false;
        return !(previous == "me" && Tellers.Contains(word) || Makers.Contains(word) && clause.Skip(place + 1).Take(2).Any(Findings.Contains));
    }).Any());

    public static bool AsksForWords(this BrainRequest request) => request.Later is [] && ClausesIn([request.Utterance]).Any(clause => clause.Where((verb, place) =>
    {
        var previous = place == 0 ? "e" : clause[place - 1];
        if (!Openings.Contains(previous) || clause[(place + 1)..] is not [var next, ..] rest) return false;
        var isDictated = Dictated.Overlaps(rest);
        if (Writers.Contains(verb)) return isDictated || next is not ("um" or "uma" or "uns" or "umas");
        if (previous == "me") return false;
        return isDictated && Tellers.Contains(verb) || (isDictated || rest.Contains("que")) && Messengers.Contains(verb)
            || Speakers.Contains(verb) && Towards.Overlaps(rest.TakeWhile(word => word != "que")) && rest.Contains("que");
    }).Any());

    public static bool IsForEach(this BrainRequest request) => request.Later.Prepend(request.Utterance).Select(Words).Any(said =>
        ForSeveral.Overlaps(said) || said.Zip(said.Skip(1)).Any(pair => (Towards.Contains(pair.First) || Messengers.Contains(pair.First)) && Several.Contains(pair.Second)));

    internal static bool StartsWithAnOrder(string[] clause)
    {
        string[] said = [.. clause.SkipWhile(Openings.Contains)];
        if (said is not [var first, ..]) return false;
        var verb = Enumerable.Range(1, said.Length - 1).FirstOrDefault(place => IsOrder(said[place]) && !Doubt.Determiners.Contains(said[place - 1]));
        return IsOrder(first) || Placing.Contains(first) && verb > 0 && !Doubt.SubjectWords.Overlaps(said[..verb]);
    }

    private static bool IsOrder(string word) => Orders.Contains(word) || Showing.Contains(word);
    internal static bool IsAnOrder(string word) => IsOrder(word) || Openers.Contains(word) || Rarer.Contains(word);

    internal static IEnumerable<string[]> ClausesIn(IEnumerable<string> spoken) =>
        spoken.SelectMany(text => Please.Replace(text, " ").Split([.. ClauseEnds], StringSplitOptions.RemoveEmptyEntries)).Select(clause => Plain(Words(clause)));

    private static IEnumerable<string> OrdersIn(string[] clause) => clause.Where((word, place) => Orders.Contains(word) && (place == 0 || Openings.Contains(clause[place - 1])));

    private static string[] Plain(string[] clause) => OrderIn(clause) is (var verb, var what) ? [verb, .. what] : clause;

    internal static (string Verb, string[] What)? OrderIn(IEnumerable<string> clause)
    {
        string[]? wished = clause.SkipWhile(Courtesies.Contains).ToArray() switch
        {
            [var wish, "que" or "de", .. var more] when Wishes.Contains(wish) => more,
            [var wish, .. var more] when Wishes.Contains(wish) => more,
            ["da" or "daria", "para" or "pra", .. var more] => more,
            ["tem" or "teria", "como", .. var more] => more,
            _ => null,
        };
        if (wished is ["voce", .. var yours]) wished = yours;
        if (wished is ["me", .. var mine]) wished = mine;
        if (wished is ["ja" or "ir", .. var next]) wished = next;
        if (wished is not [var verb, .. var what]) return null;
        var stem = Endings.FirstOrDefault(ending => verb.EndsWith(ending, StringComparison.Ordinal)) is { } end ? verb[..^end.Length] : verb;
        var root = stem[..Math.Max(0, stem.Length - 1)];
        string[] stems = verb == "por" ? ["poe"] : stem == verb ? [verb] : [stem, root, root + "e"];
        return stems.FirstOrDefault(Orders.Contains) is { } order ? (order, what) : null;
    }

    private static string[] AskedIn(IEnumerable<string> spoken) => [.. spoken.SelectMany(text => ClausesIn([text]).SelectMany(clause => clause).TakeWhile(word => !Dictated.Contains(word)))];

    private static bool IsAboutWhoever(string[] said) => said.Contains("quem") || said.Zip(said.Skip(1)).Any(pair => Whoever.Contains(pair.First) && pair.Second == "que");

    public static bool IsBeyondTheScreen(this BrainRequest request)
    {
        if (IsUnderWay(request) || request.IsAboutShowing()) return false;
        string[] spoken = [request.Left ?? request.Utterance, .. request.Later], said = AskedIn(spoken);
        var verbs = Doubt.WithoutNouns(said);
        string[][] clauses = [.. ClausesIn(spoken)];
        var isOrder = clauses.Any(clause => clause.SkipWhile(Openings.Contains).FirstOrDefault() is { } first && Orders.Contains(first));
        var isMoreThanOpening = clauses.SelectMany(OrdersIn).Any(word => !Openers.Contains(word));
        var isLeaning = request.LeansOnTheLast();
        if (!(isOrder && isMoreThanOpening || isLeaning) || said.Any(Searches.Contains)) return false;

        HashSet<string> content = [.. said.Where(word => word.Length > 2 && !PlainWords.Contains(word))];
        (string Role, bool IsEnabled, string[] Name)[] items = [.. request.Snapshot.Elements.Select(element => (element.Role, element.IsEnabled, Words(element.Label)))];
        bool IsSaid(string[] name) => name.Any(word => word.Length > 2 && content.Any(other => Snapshot.IsSameWord(other, word)));
        bool IsAct(string[] name) => name is [{ Length: > 3 } first, ..] && first[^2..] is "ar" or "er" or "ir" && !content.Any(word => Snapshot.IsSameWord(word, first));
        if (items.Any(item => Controls.Contains(item.Role) && IsSaid(item.Name))) return false;
        var isNamed = items.Any(item => Things.Contains(item.Role) && item.IsEnabled && item.Name.Length <= LongestName && !IsAct(item.Name) && IsSaid(item.Name));
        if (isLeaning) return isNamed;
        if (request.Left is null && !isNamed && !IsAboutWhoever(said) && !verbs.Take(2).Any(Doubt.AskingWords.Contains) && !Topics.Places.Overlaps(said)) return false;
        return content.Any(word => !items.Any(item => item.Name.Any(known => Snapshot.IsSameWord(known, word))));
    }
}
