using System.Text.RegularExpressions;

namespace Rasante.Core;

internal static partial class Reach
{
    private const int LongestName = 5;
    private const string ClauseEnds = ",.;:!?";
    private static readonly Regex Please = new(@",?\s*por favor\b,?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex EnglishPlease = new(@",?\s*\bplease\b,?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly HashSet<string> Things = ["button", "link", "item", "menu", "text"];
    private static readonly HashSet<string> Controls = ["field", "radio", "checkbox", "toggle", "slider"];
    private static readonly Worded Dictated = new(["dizendo", "escrito", "falando", "perguntando"], ["saying", "asking", "telling", "reading"]);
    private static readonly Worded Seekers = new(
        ["acha", "ache", "encontra", "encontre", "busca", "busque", "procura", "procure", "pesquisa", "pesquise", "explica", "explique"],
        ["find", "search", "look", "explain", "locate"]);
    private static readonly Worded Searches = new(["onde", "cade", "clico", "clicar"], ["where"]);
    private static readonly Worded Whoever = new(["os", "as", "aqueles", "aquelas", "todos", "todas"], ["those", "everyone", "anyone", "people", "ones", "all", "whoever"]);
    internal static readonly Worded Openings = new(
        ["agora", "ai", "depois", "e", "entao", "favor", "me", "pode", "por", "so"],
        ["now", "then", "and", "please", "just", "also", "so", "ok", "okay", "me", "first", "next"]);
    internal static readonly Worded Orders = ReflexParser.RequestVerbs.Union(ReflexParser.NounLikeVerbs, Doubt.AskingWords, new Worded(
    [
        "acha", "ache", "acrescenta", "acrescente", "adiciona", "adicione", "agenda", "agende", "altera", "altere", "anota", "anote", "aprova", "aprove", "arquiva", "arquive", "arrasta", "arraste",
        "ativa", "ative", "atualiza", "atualize", "avisa", "avise", "baixa", "baixe", "cadastra", "cadastre", "cancela", "cancele", "compartilha", "compartilhe", "compra", "compre",
        "confirma", "confirme", "corrige", "corrija", "deixa", "deixe", "desativa", "desative", "duplica", "duplique", "edita", "edite", "encaminha", "encaminhe", "encontra", "encontre",
        "faz", "faca", "imprime", "imprima", "inclui", "inclua", "insere", "insira", "junta", "junte", "limpa", "limpe", "monta", "monte", "move", "mova", "organiza", "organize",
        "paga", "pague", "passa", "passe", "prepara", "prepare", "publica", "publique", "recusa", "recuse", "registra", "registre", "remove", "remova", "renomeia", "renomeie",
        "repete", "repita", "separa", "separe", "substitui", "substitua", "transfere", "transfira",
    ],
    [
        "accept", "adjust", "alter", "approve", "archive", "arrange", "attach", "bookmark", "book", "buy", "cancel", "clean", "clear", "complete", "confirm", "correct", "deactivate",
        "disable", "do", "download", "duplicate", "edit", "enable", "finish", "fix", "forward", "include", "insert", "install", "join", "log", "merge", "note", "notify", "order",
        "organize", "pass", "pay", "post", "prepare", "publish", "purchase", "refuse", "register", "reject", "rename", "repeat", "schedule", "separate", "sign", "sort", "subscribe",
        "transfer", "turn", "unsubscribe", "upload", "warn",
    ]));
    private static readonly Worded Showing = new(
    [
        "acessa", "acesse", "ajusta", "ajuste", "aponta", "aponte", "chama", "chame", "circula", "circule", "desenha", "desenhe", "ensina", "ensine", "exporta", "exporte", "filtra", "filtre", "importa", "importe",
        "leva", "leve", "mostra", "mostre", "ordena", "ordene", "pega", "pegue", "risca", "risque", "sublinha", "sublinhe", "traz", "traga",
    ],
    [
        "access", "adjust", "point", "call", "circle", "draw", "teach", "export", "filter", "import", "take", "show", "sort", "get", "grab", "underline", "bring", "highlight",
    ]);
    private static readonly Worded Placing = new(["aqui", "ali", "em", "la", "na", "nas", "no", "nos"], ["here", "there", "in", "on", "inside", "under"]);
    private static readonly Worded Courtesies = new(
        ["agora", "ai", "depois", "e", "entao", "eu", "favor", "por", "que", "sera", "so", "voce"],
        ["now", "then", "and", "please", "just", "also", "so", "ok", "okay", "well", "hey", "first", "next"]);
    private static readonly HashSet<string> Wishes = ["pode", "poderia", "podia", "consegue", "conseguiria", "quero", "queria", "gostaria", "preciso", "precisava"];
    private static readonly string[] Endings = ["sse", "ndo", "r"];
    private static readonly Worded Makers = new(["faz", "faca"], ["do", "make"]);
    private static readonly Worded Findings = new(
        ["calculo", "comparacao", "conta", "contas", "media", "resumo", "soma"],
        ["math", "calculation", "comparison", "total", "average", "summary", "sum", "list"]);
    private static readonly Worded Tellers = new(["envia", "envie", "manda", "mande", "passa", "passe", "responde", "responda"], ["send", "pass", "reply", "answer"]);
    private static readonly Worded Writers = new(["anota", "anote", "digita", "digite", "escreve", "escreva", "preenche", "preencha"], ["write", "note", "type", "fill", "jot", "enter"]);
    private static readonly Worded Messengers = new(["avisa", "avise", "responde", "responda"], ["tell", "reply", "answer", "notify", "warn", "respond"]);
    private static readonly Worded Speakers = new(["diga", "diz", "fala", "fale"], ["say", "tell"]), Towards = new(["para", "pra", "pro"], ["to"]);
    private static readonly Worded ForSeveral = new(["cada", "aos", "pras", "pros"], ["each", "every", "everyone", "everybody"]), Relatives = new(["que"], ["that", "who", "whose", "with", "without"]);
    private static readonly Worded Several = new(["ambas", "ambos", "as", "elas", "eles", "os", "todas", "todos"], ["both", "them", "all", "everyone", "everybody", "each"]);
    private static readonly Worded Openers = new(
    [
        "abre", "abra", "abri", "aperta", "aperte", "clica", "clique", "desce", "desca", "entra", "entre", "escolhe", "escolha", "fecha", "feche", "rola", "role", "seleciona", "selecione",
        "sobe", "suba", "toca", "toque", "va", "vai", "volta", "volte",
    ],
    [
        "open", "press", "click", "tap", "go", "enter", "choose", "close", "scroll", "select", "hit", "back", "pick", "launch", "switch",
    ]);
    private static readonly Worded Rarer = new(
    [
        "aceita", "aceite", "agrupa", "agrupe", "alinha", "alinhe", "amplia", "amplie", "anexa", "anexe", "arruma", "arrume", "calcula", "calcule", "comeca", "comece", "conserta", "conserte", "continua",
        "continue", "corta", "corte", "curta", "curte", "destaca", "destaque", "divida", "divide", "esconda", "esconde", "favorita", "favorite", "finaliza", "finalize", "formata", "formate", "grava", "grave",
        "guarda", "guarde", "inverta", "inverte", "joga", "jogue", "maximiza", "maximize", "minimiza", "minimize", "pausa", "pause", "pula", "pule", "puxa", "puxe", "recarrega", "recarregue", "recorta",
        "recorte", "recupera", "recupere", "reduz", "reduza", "refaca", "refaz", "sai", "saia", "silencia", "silencie", "traduz", "traduza",
    ],
    [
        "accept", "group", "align", "expand", "attach", "fix", "calculate", "start", "continue", "cut", "like", "highlight", "split", "divide", "hide", "finish", "format", "record", "keep",
        "invert", "throw", "maximize", "minimize", "pause", "skip", "pull", "reload", "refresh", "crop", "recover", "reduce", "redo", "leave", "mute", "translate", "sign", "log", "print",
        "merge", "restore",
    ]);
    private static readonly Worded Changers = Orders.Except(Openers, Doubt.AskingWords, Seekers);
    internal static readonly Worded PlainWords = Topics.Places.Union(Orders, ReflexParser.NumberWords, new Worded(
    [
        "agora", "ainda", "ali", "aqui", "aquela", "aquele", "ate", "baixo", "cada", "cima", "direita", "esquerda", "fim", "meio", "topo", "calma", "coisa", "com", "como", "das", "depois", "dizer", "dos", "ela", "elas", "ele", "eles", "entao",
        "espera", "essa", "essas", "esse", "esses", "esta", "este", "favor", "foi", "isso", "isto", "lista", "mais", "mas", "menos", "mesma", "mesmo", "meu", "minha", "muito",
        "nada", "nao", "nas", "nos", "pagina", "para", "por", "pra", "preciso", "pro", "que", "queria", "quero", "quis", "sao", "sem", "ser", "seu", "sua", "tambem", "tela", "tem",
        "toda", "todas", "todo", "todos", "tudo", "umas", "uns",
    ],
    [
        "about", "again", "all", "also", "any", "bottom", "but", "can", "could", "down", "each", "end", "every", "everything", "for", "from", "have", "her", "here", "him", "his", "how",
        "just", "left", "less", "like", "list", "middle", "more", "much", "need", "not", "nothing", "now", "off", "one", "ones", "only", "out", "over", "page", "please", "right", "same",
        "screen", "some", "still", "than", "that", "the", "their", "them", "then", "there", "these", "they", "thing", "things", "this", "those", "too", "top", "until", "very", "want",
        "was", "were", "what", "when", "where", "which", "who", "will", "with", "without", "would", "you", "your",
    ]));

    private static readonly Worded LastOnes = new(["ultimo", "ultima", "ultimos", "ultimas", "penultimo", "penultima"], ["last", "penultimate", "latest"]);
    private static readonly Worded FirstOnes = new(["primeiro", "primeira", "primeiros", "primeiras"], ["first"]);
    private static readonly Worded Wholes = new(
    [
        "maior", "maiores", "menor", "menores", "melhor", "melhores", "pior", "piores", "quantos", "quantas", "quais", "todos", "todas", "algum", "alguma", "alguns", "algumas", "nenhum", "nenhuma",
    ],
    [
        "biggest", "largest", "bigger", "larger", "smallest", "smaller", "best", "better", "worst", "worse", "highest", "lowest", "most", "least", "many", "all", "every", "each", "any",
        "some", "none", "no", "cheapest", "oldest", "newest", "longest", "shortest", "total",
    ]);
    private static readonly HashSet<string> StatingForms = ["any", "are", "is"];
    private static readonly Worded Existing = new(["existe", "existem", "ha", "tem"], ["there"]), Comparisons = new(["mais", "menos"], ["more", "less", "fewer"]), WhichOnes = new(["qual", "quem"], ["which", "who"]);
    private static readonly Worded Amounts = ReflexParser.NumberWords.Union(new Worded(
    [
        "abaixo", "acima", "alguem", "baixo", "cedo", "cima", "coisa", "coisas", "da", "de", "detalhe", "detalhes", "devagar", "do", "e", "em", "embaixo", "informacao", "informacoes", "isso", "nada", "ninguem",
        "ou", "para", "perto", "pouco", "pra", "que", "rapido", "tarde", "um", "uma", "umas", "uns", "vez", "vezes",
    ],
    [
        "a", "about", "above", "anyone", "anything", "below", "bit", "detail", "details", "down", "early", "for", "in", "info", "information", "it", "late", "little", "near", "nothing",
        "of", "one", "or", "quickly", "slowly", "some", "than", "that", "thing", "things", "time", "times", "to", "up",
    ]));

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
        return Wholes.Overlaps(said) || ClausesIn(spoken).Any(clause => clause is [var first, .. var rest] && Existing.Contains(first) && (!IsEnglish || rest is [var form, ..] && StatingForms.Contains(form))) || Compares(said) || IsAboutWhoever(said);
    }

    private static bool Compares(string[] said) => IsEnglish ? Comparisons.Overlaps(said) && (WhichOnes.Overlaps(said) || said.Contains("than")) : said.Where((word, place) =>
        Comparisons.Contains(word) && (place + 1 == said.Length ? WhichOnes.Overlaps(said) : !Amounts.Contains(said[place + 1]))).Any();

    private static bool IsUnderWay(BrainRequest request) =>
        request.Screens != 0 || request.History.Count > 0 && request.Left is null || request.Pending is not null || request.Watching is not null || request.Photos.Count > 0;

    public static bool IsAboutWhoever(this BrainRequest request) => IsAboutWhoever(AskedIn([request.Utterance, .. request.Later]));

    public static bool AsksForAChange(this BrainRequest request) => ClausesIn([request.Utterance, .. request.Later]).Any(clause => clause.Where((word, place) =>
    {
        if (!Changers.Contains(word) || place > 0 && !Openings.Contains(clause[place - 1])) return false;
        return !(clause.ElementAtOrDefault(IsEnglish ? place + 1 : place - 1) == "me" && Tellers.Contains(word) || Makers.Contains(word) && clause.Skip(place + 1).Take(2).Any(Findings.Contains));
    }).Any());

    public static bool AsksForWords(this BrainRequest request) => request.Later is [] && ClausesIn([request.Utterance]).Any(clause => IsEnglish ? AsksForEnglishWords(clause) : clause.Where((verb, place) =>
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
        spoken.SelectMany(text => (IsEnglish ? EnglishPlease : Please).Replace(text, " ").Split([.. ClauseEnds], StringSplitOptions.RemoveEmptyEntries)).Select(clause => Plain(Words(clause)));

    private static IEnumerable<string> OrdersIn(string[] clause) => clause.Where((word, place) => Orders.Contains(word) && (place == 0 || Openings.Contains(clause[place - 1])));

    private static string[] Plain(string[] clause) => OrderIn(clause) is (var verb, var what) ? [verb, .. what] : clause;

    internal static (string Verb, string[] What)? OrderIn(IEnumerable<string> clause)
    {
        if (IsEnglish) return EnglishOrderIn(clause);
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

    private static bool IsAboutWhoever(string[] said) => said.Contains(ByLanguage("quem", "whoever")) || said.Zip(said.Skip(1)).Any(pair => Whoever.Contains(pair.First) && Relatives.Contains(pair.Second));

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
        bool IsAct(string[] name) => name is [var first, ..] && (IsEnglish ? IsAnOrder(first) : first is { Length: > 3 } && first[^2..] is "ar" or "er" or "ir") && !content.Any(word => Snapshot.IsSameWord(word, first));
        if (items.Any(item => Controls.Contains(item.Role) && IsSaid(item.Name))) return false;
        var isNamed = items.Any(item => Things.Contains(item.Role) && item.IsEnabled && item.Name.Length <= LongestName && !IsAct(item.Name) && IsSaid(item.Name));
        if (isLeaning) return isNamed;
        if (request.Left is null && !isNamed && !IsAboutWhoever(said) && !verbs.Take(2).Any(Doubt.AskingWords.Contains) && !Topics.Places.Overlaps(said)) return false;
        return content.Any(word => !items.Any(item => item.Name.Any(known => Snapshot.IsSameWord(known, word))));
    }
}
