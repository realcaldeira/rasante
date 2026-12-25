using System.Text.RegularExpressions;

namespace Rasante.Core;

/// <summary>Resolve sem IA os comandos que cabem inteiros numa regra. O que sobrar, em dúvida, vai para o modelo.</summary>
public sealed partial class ReflexParser(IEnumerable<string> installedApps)
{
    internal AppNames Apps { get; } = new(installedApps);

    public Step? Parse(string utterance)
    {
        var spoken = WithoutOpening(utterance.Trim());
        if (Dictated(spoken) is { } text) return IsOnlyText(text) ? new Step.Type(text) : NamedField(text);

        string command = WithoutCourtesy(spoken), plain = WithoutTail(command);
        if ((ByLanguage(FixedCommands, EnglishCommands).GetValueOrDefault(Fold(plain)) ?? KeyIn(plain)) is { } step) return step;
        if (IsStop(Words(command))) return new Step.Stop();
        if (Remainder(command, ClickVerbs) is { } label) return new Step.Click(WithoutLinks(label));
        if (Remainder(command, ChooseVerbs) is { } option) return new Step.Choose(WithoutLinks(option));
        if (Remainder(plain, OpenVerbs) is { } name) return (IsEnglish ? EnglishApp(plain) : Apps.Closest(WithoutNoun(name))) is { } app ? new Step.OpenApp(app) : null;
        if (Remainder(plain, ScrollVerbs) is { } side) return ByLanguage(Directions, EnglishDirections).TryGetValue(Fold(Dropping(Articles, side)), out var direction) ? new Step.Scroll(direction) : null;
        if ((IsEnglish ? EnglishScroll(plain) : LooseScroll(plain)) is { } loose) return new Step.Scroll(loose);
        if (FieldOrder(command) is { } order) return order;
        // "E clica em Salvar", depois de uma pausa, continua a frase anterior.
        return Remainder(command, LinkPhrases) is { } rest && Parse(rest) is { } linked and not Step.Stop ? linked : null;
    }

    private static string? Dictated(string utterance) =>
        Remainder(WithoutOpening(utterance.Trim()), TypeVerbs) is { } text ? Remainder(text, TypingCourtesies) ?? text : null;

    private static string WithoutArticle(string text) => Dropping(Articles, text);

    private static Step? NamedField(string text) => FieldOrder(ByLanguage("coloca ", "put ") + text) is Step.FillField { Replaces: true } order ? order : null;

    private static string WithoutLinks(string label) =>
        IsEnglish ? Dropping(Articles, Dropping(Prepositions, label)) : Dropping(ElementNouns, Dropping(PrepositionsAndArticles, label));

    internal IReadOnlyList<Naming> Namings(Heard heard)
    {
        if (heard.Pending is not null || heard.Readings.Any(reading => reading.HasNo) || heard.HasRestrictions || !Commands(heard).All(MayBeNamed)) return [];
        return [.. heard.WholeReadings.Select(reading => WithoutTail(WithoutCourtesy(reading.Text))).Select(said => new Naming(NamesToOpen(said), said))];
    }

    private static string[] NamesToOpen(string text)
    {
        if (Remainder(text, OpenOrGoVerbs) is not { } said) return [];
        var name = Dropping(Articles, said);
        return [.. new[] { said, name, IsEnglish ? WithoutEnglishNoun(name) : Dropping(ElementNouns, name) }.Where(one => !Words(one).All(Pointers.Contains))];
    }

    private static bool MayBeNamed(Step step) => step is Step.Choose or Step.FillField or Step.Key("ctrl+s");

    internal static bool GoesBack(Heard heard) => heard.Pending is null && heard.WholeReadings is { Count: > 0 } whole
        && whole.All(reading => BackPhrases.Contains(Fold(WithoutTail(WithoutCourtesy(reading.Text)))));

    private static Step? KeyIn(string command) => IsEnglish ? EnglishKeyIn(command) : Words(command) is [var verb, .. var between, var name] && KeyVerbs.Contains(verb)
        && Keys.TryGetValue(name, out var key) && between.All(KeyFillers.Contains) ? new Step.Key(key) : null;

    /// <summary>
    /// "Coloca Ana no nome", "preenche o nome com Ana", "troca a cidade para Natal". Só quando não há dúvida sobre o que é nome
    /// e o que é valor: número por extenso, email ditado e dois campos juntos são com o modelo.
    /// </summary>
    internal static Step? FieldOrder(string command, bool isSure = true)
    {
        if (Remainder(command, PutVerbs) is { } put && Halves(put, PlaceLinks, atLast: true) is var (value, place))
        {
            // "No campo nome" diz qual é o campo; "na lista" pode ser para juntar ao que já está lá.
            var named = Named(place);
            return Order(named ?? place, value, replaces: named is not null);
        }
        if (PlaceSaidFirst(command) is var (first, said)) return Order(Named(first) ?? first, said, replaces: Named(first) is not null);
        var halves = Remainder(command, FillVerbs) is { } filling ? Halves(filling, ValueLinks, atLast: false) : null;
        halves ??= Remainder(command, ChangeVerbs) is { } changing ? Halves(changing, ChangeLinks, atLast: false) : null;
        if (halves is not var (field, text)) return null;
        var name = Dropping(Articles, field);
        return Order(Named(name) ?? name, text, replaces: true);

        static string? Named(string field) => IsEnglish ? EnglishField(field) : Remainder(field, FieldNouns) is { } name ? Dropping(ArticlesAndLinks, name) : null;

        Step? Order(string field, string whole, bool replaces)
        {
            var name = Words(WithoutTail(IsEnglish ? Dropping(Articles, field) : field));
            if (name.Length is < 1 or > 4 || UnclearInValue.Overlaps(name) || (isSure ? Literal(whole, name) : WithoutArticle(whole)) is not { } value) return null;
            var text = SpokenPercent.Replace(value, "$1%");
            var said = Words(text);
            if (said.Length == 0 || isSure && (said.Length > 6 || UnclearInValue.Overlaps(said) || IsWrittenInManyWays(text))) return null;
            return new Step.FillField(string.Join(' ', name), Capitalized(text.Trim(EdgePunctuation), name), replaces);
        }

        static (string, string)? Halves(string text, string[] links, bool atLast)
        {
            var spoken = SplitAtSpaces(text);
            var places = Enumerable.Range(1, Math.Max(0, spoken.Length - 2)).Where(index => links.Contains(PlainWord(spoken[index]))).ToArray();
            if (places.Length == 0) return null;
            var cut = atLast ? places[^1] : places[0];
            return (string.Join(' ', spoken[..cut]), string.Join(' ', spoken[(cut + 1)..]));
        }
    }

    private static (string Field, string Text)? PlaceSaidFirst(string command)
    {
        if (Remainder(command, BeforePlaces) is not { } rest) return null;
        var spoken = SplitAtSpaces(rest);
        var verb = Enumerable.Range(1, Math.Max(0, spoken.Length - 1)).Take(LongestPlace).FirstOrDefault(index => PlacingVerbs.Contains(PlainWord(spoken[index])));
        if (verb == 0 || Remainder(string.Join(' ', spoken[verb..]), [.. PutVerbs, .. TypeVerbs]) is not { } text) return null;
        return (WithoutEnd(ByLanguage<string[][]>([["voce"]], [["you"]]), string.Join(' ', spoken[..verb])), text);
    }

    /// <summary>O reconhecedor às vezes escreve "ana lima". Num campo de nome ou lugar, vai com maiúscula.</summary>
    internal static string Capitalized(string text, string[] field)
    {
        if (text != text.ToLowerInvariant() || !ProperFields.Overlaps(field) || CodeFields.Overlaps(field)) return text;
        return string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => SmallWords.Contains(word) ? word : char.ToUpperInvariant(word[0]) + word[1..]));
    }

    /// <summary>"Desce um pouco a página", "sobe mais um pouquinho": o verbo já diz o lado, se o resto não pedir outra coisa.</summary>
    private static ScrollDirection? LooseScroll(string command)
    {
        if (Words(command) is not [var verb, .. var rest]) return null;
        if (DownVerbs.Contains(verb) && rest.All(word => word == "baixo" || ScrollFillers.Contains(word))) return ScrollDirection.Down;
        if (UpVerbs.Contains(verb) && rest.All(word => word == "cima" || ScrollFillers.Contains(word))) return ScrollDirection.Up;
        if (!RollVerbs.Contains(verb) || !rest.All(word => ScrollFillers.Contains(word) || Directions.ContainsKey(word))) return null;
        return rest.Where(Directions.ContainsKey).ToArray() switch
        {
            [var side] => Directions[side],
            [] when !rest.Contains("mais") => ScrollDirection.Down,
            _ => null,
        };
    }

    private static bool LacksASide(string text) => Words(WithoutCourtesy(text)) is [var verb, ..] said && RollVerbs.Contains(verb) && !said.Any(ByLanguage(Directions, EnglishDirections).ContainsKey);

    /// <summary>"Abre o Mail, clica em Escrever e desce": os passos, quando cada pedaço é um comando direto. Vazio se algum não for.</summary>
    internal IReadOnlyList<Step> Sequence(string text)
    {
        var pieces = Pieces(text);
        if (pieces is [.., var last] && Chase(last) is not null) return [];
        var direct = pieces.Select(piece => Command(SplitAtSpaces(piece))).OfType<Step>().ToArray();
        if (pieces.Count > 1 && direct.Length == pieces.Count) return direct;
        return Steps(SplitAtSpaces(text)) is { Count: > 1 } steps ? steps : [];
    }

    private List<Step>? Steps(string[] spokenWords)
    {
        for (var index = 1; index < spokenWords.Length; index++)
        {
            if (!IsLink(spokenWords[index]) && !spokenWords[index - 1].EndsWith(',')) continue;
            if (Command(spokenWords[..index]) is not { } first) continue;
            // O que se digita vai até o fim da frase, com os "e" que tiver.
            if (first is Step.Type) break;
            string[] next = [.. spokenWords[index..].SkipWhile(IsLink)];
            if (index > 1 && next is [var after, ..] && Pairs.Contains((PlainWord(spokenWords[index - 1]), PlainWord(after)))) continue;
            if (FreeText(string.Join(' ', spokenWords[..index])) is { } said && !IsAClearOrder(next, said)) continue;
            if (Steps(next) is { } others) return [first, .. others];
        }
        return Command(spokenWords) is { } only ? [only] : null;
    }

    private Step? Command(string[] spokenWords) =>
        Parse(string.Join(' ', spokenWords).Trim(EdgePunctuation)) is { } step and not Step.Stop ? step : null;

    private static bool IsLink(string word) => Links.Contains(PlainWord(word));

    /// <summary>A frase para no meio, como "abre o" ou "manda um email para": a pessoa está pensando no resto.</summary>
    internal static bool IsUnfinished(string text)
    {
        var said = Words(text);
        if (IsEnglish && EndsInAParticle(said)) return false;
        if (said is [.., var last] && DanglingWords.Contains(last)) return true;
        var whole = string.Join(' ', said);
        return new[] { TypeVerbs, ClickVerbs, OpenVerbs, ChooseVerbs, PutVerbs, FillVerbs, ChangeVerbs }.Any(verbs => verbs.Contains(whole));
    }

    /// <summary>O app que a frase manda abrir antes de fazer o resto, como em "abre as Notas e escreve…".</summary>
    public string? AppToOpenFirst(string text) => Opening(text)?.App;

    /// <summary>O app e o que vem depois dele. O "e" muitas vezes se perde na fala: "abre as notas procura o recibo".</summary>
    internal (string App, string After)? Opening(string text)
    {
        if (IsEnglish) return EnglishOpening(text);
        if (Remainder(text, OpenVerbs) is not { } rest) return null;
        var spokenWords = SplitAtSpaces(WithoutNoun(rest));
        string[] plain = [.. spokenWords.Select(PlainWord)];
        var end = Array.FindIndex(plain, NextRequestWords.Contains);
        if (end <= 0 || WaitsForSomething(plain) || Apps.Closest(string.Join(' ', spokenWords[..end]).Trim(EdgePunctuation)) is not { } app) return null;
        return (app, string.Join(' ', spokenWords[end..]));
    }

    private static string WithoutNoun(string name) => Dropping(AppNouns, Dropping(Articles, name));

    private static readonly Phrases TypeVerbs = new(["digita", "digite", "digitar"], ["type out", "type"]);
    private static readonly Phrases TypingCourtesies = new(["ai", "pra mim", "para mim", "por favor"], ["please", "for me"]);
    /// <summary>"Três, clica em" soa "três explica em".</summary>
    private static readonly Phrases ClickVerbs = new(
        ["clica", "clique", "clicar", "aperta", "aperte", "apertar", "explica em", "explica e", "explica ai", "explica no", "explica na"],
        ["click on", "click", "tap on", "tap", "press on", "press", "hit", "push"]);
    /// <summary>"Escolhi" e "escolho" são como o reconhecedor costuma ouvir "escolhe".</summary>
    private static readonly Phrases ChooseVerbs = new(
        ["escolhe", "escolha", "escolher", "escolhi", "escolho", "seleciona", "selecione", "selecionar", "marca", "marque", "marcar"],
        ["select", "choose", "pick", "tick"]);
    private static readonly Phrases PutVerbs = new(
        ["coloca ai", "coloca", "coloque", "bota ai", "bota", "bote", "poe ai", "poe", "ponha", "escreve", "escreva"],
        ["put", "enter", "write", "type in", "type"]);
    private static readonly Phrases FillVerbs = new(["preenche", "preencha", "preencher", "preenchi"], ["fill in", "fill out", "fill"]);
    private static readonly Phrases ChangeVerbs = new(["troca", "troque", "trocar", "muda", "mude", "mudar"], ["change", "set", "replace", "update", "switch"]);
    private static readonly Phrases PlaceLinks = new(["no", "na", "em"], ["in", "into", "on"]), ValueLinks = new(["com"], ["with"]), ChangeLinks = new(["para", "pra", "por"], ["to", "with"]);
    /// <summary>"Canto" e "tanto" são como ele costuma ouvir "campo".</summary>
    private static readonly Phrases FieldNouns = new(["campo", "canto", "tanto"], ["field", "box"]);
    private static readonly Phrases BeforePlaces = new(["no", "na", "em", "nesse", "nessa", "neste", "nesta"], ["in", "into", "on"]);
    internal static readonly Worded NumberWords = new(
        ["um", "uma", "dois", "duas", "tres", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "vinte", "trinta", "cem", "mil"],
        ["one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "twenty", "thirty", "hundred", "thousand"]);
    /// <summary>Com uma destas no meio, não dá para saber onde acaba o valor ou como ele se escreve.</summary>
    private static readonly Worded UnclearInValue = new(
    [
        .. Numerals.Spelled.Keys,
        "no", "na", "em", "com", "que", "e", "ou", "nao", "dizendo", "campo", "arroba", "ponto", "barra", "traco", "hifen", "underline", "mais", "menos",
        "isso", "isto", "aquilo", "ele", "ela", "mesmo", "mesma", "hoje", "amanha", "mim", "ai", "agora",
    ],
    [
        .. Numerals.SpelledInEnglish.Keys,
        "in", "on", "into", "with", "to", "that", "and", "or", "not", "don", "saying", "field", "at", "dot", "slash", "dash", "hyphen", "underscore", "plus", "minus",
        "this", "it", "he", "she", "they", "same", "today", "tomorrow", "me", "there", "now",
    ]);
    private static readonly Regex SpokenPercent = new(@"(\d) (?:por cento|percent)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static bool IsWrittenInManyWays(string number) => IsEnglish && WrittenInManyEnglishWays.IsMatch(number) || WrittenInManyWays.IsMatch(number);
    private static readonly Regex WrittenInManyEnglishWays = new(@"\d (?:dollars?|cents?|hours?|o'clock|am|pm|a\.m|p\.m|of \p{L}+)\b|\d[ap]m\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex WrittenInManyWays = new(@"\$|\d\)?[\s/.:-]+\d|\d (?:reais|real|centavos?|horas?|de \p{L}+)\b|\dh(?:\d\d)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Worded ProperFields = new(
        ["nome", "sobrenome", "cidade", "bairro", "rua", "estado", "pais", "endereco"],
        ["name", "surname", "lastname", "city", "neighborhood", "street", "state", "country", "address"]);
    private static readonly Worded CodeFields = new(
        ["usuario", "arquivo", "pasta", "dominio", "login", "rede", "email", "mail", "computador", "servidor", "site", "url", "ip", "barra", "busca", "buscar", "digitar", "pesquisa", "pesquisar", "procurar"],
        ["user", "username", "file", "folder", "domain", "login", "network", "email", "mail", "computer", "server", "site", "website", "url", "ip", "bar", "search", "find"]);
    private static readonly Worded SmallWords = new(["de", "da", "do", "das", "dos"], ["of", "the", "and", "de", "da", "van", "von"]);
    /// <summary>"abri", "abriu" e "vola" são como o reconhecedor costuma ouvir "abre", "abre o" e "rola".</summary>
    private static readonly Phrases OpenVerbs = new(
        ["abre", "abra", "abrir", "abri", "abriu", "vai para", "va para", "ir para", "muda para"],
        ["open up", "open", "launch", "go to", "switch to", "start", "bring up"]);
    private static readonly Phrases OpenOrGoVerbs = OpenVerbs + new Phrases(
        ["entra em", "entra no", "entra na", "entre em", "entre no", "entre na", "vai no", "vai na", "vai pra", "va pra", "muda pra", "volta para", "volta pra", "volte para"],
        ["go into", "go back to", "enter", "get into", "move to"]);
    private static readonly Worded Pointers = new(
        ["o", "a", "os", "as", "primeiro", "primeira", "segundo", "segunda", "terceiro", "terceira", "ultimo", "ultima", "ele", "ela", "isso", "isto", "esse", "essa", "este", "esta", "aquele", "aquela", "outro", "outra"],
        ["the", "a", "an", "first", "second", "third", "last", "it", "this", "that", "these", "those", "one", "other", "another", "them", "next", "previous"]);
    /// <summary>"Olhe para baixo" foi como ele ouviu "rola para baixo" numa voz de verdade, e "enrola", "e rola".</summary>
    private static readonly Phrases ScrollVerbs = new(
        ["rola para", "rola pra", "role para", "role pra", "rolar para", "vola para", "enrola para", "enrola pra", "olha para", "olha pra", "olhe para", "olhe pra"],
        ["scroll to the", "scroll towards the", "scroll toward the"]);
    private static readonly Worded DownVerbs = new(["desce", "desca", "descer"], []);
    private static readonly Worded UpVerbs = new(["sobe", "suba", "subir"], []);
    private static readonly Worded RollVerbs = new(["rola", "role", "rolar"], ["scroll"]);
    private static readonly Worded ScrollFillers = new(
        ["um", "pouco", "pouquinho", "mais", "a", "pagina", "tela", "para", "pra", "ai"],
        ["a", "an", "little", "bit", "more", "the", "this", "page", "screen", "some", "just", "for", "me", "further", "back"]);
    private static readonly Dictionary<string, ScrollDirection> Directions = new()
    {
        ["baixo"] = ScrollDirection.Down, ["cima"] = ScrollDirection.Up, ["direita"] = ScrollDirection.Right, ["esquerda"] = ScrollDirection.Left,
    };
    /// <summary>"e" e "ai" são como o reconhecedor costuma ouvir "em" antes de vogal.</summary>
    private static readonly Phrases Prepositions = new(["em", "no", "na", "nos", "nas", "e", "ai"], ["on", "at", "in"]);
    private static readonly Phrases Articles = new(["o", "a", "os", "as", "um", "uma"], ["the", "a", "an"]);
    private static readonly string[] PrepositionsAndArticles = [.. Prepositions.Portuguese, .. Articles.Portuguese], ArticlesAndLinks = [.. Articles.Portuguese, "de", "do", "da"];
    private static readonly Phrases ElementNouns = new(["botao", "link", "aba", "opcao", "menu"], ["button", "link", "tab", "option", "menu"]);
    private static readonly Phrases AppNouns = new(["app", "aplicativo", "programa"], ["app", "application", "program"]);
    /// <summary>O que costuma vir logo depois do nome do app. O "e" muitas vezes se perde na fala.</summary>
    private static readonly Worded NextRequestWords = new(
        ["e", "depois", "ai", "entao", "procura", "procure", "pesquisa", "pesquise", "busca", "busque", "escreve", "escreva", "cria", "crie", "manda", "mande", "coloca", "coloque", "responde", "responda"],
        ["and", "then", "search", "find", "look", "write", "create", "make", "send", "put", "reply", "type", "click"]);

    private static readonly Phrases LinkPhrases = new(["e", "depois", "ai", "entao"], ["and", "then"]);
    internal static readonly Worded Links = LinkPhrases.AsWords;
    private static readonly Worded DanglingWords = new(
        ["o", "a", "os", "as", "um", "uma", "em", "no", "na", "nos", "nas", "de", "do", "da", "dos", "das", "para", "pra", "pro", "com", "por", "e", "ou", "que", "dizendo", "meu", "minha", "esse", "essa", "este", "esta"],
        ["the", "a", "an", "in", "on", "into", "onto", "to", "of", "for", "with", "from", "by", "at", "and", "or", "that", "saying", "my", "your", "his", "her", "their", "our", "then"]);

    private static readonly Dictionary<string, Step> FixedCommands = new(Clearing())
    {
        ["para"] = new Step.Stop(), ["pare"] = new Step.Stop(), ["parar"] = new Step.Stop(), ["cancela"] = new Step.Stop(), ["cancelar"] = new Step.Stop(),
        ["para tudo"] = new Step.Stop(), ["pare tudo"] = new Step.Stop(), ["parar tudo"] = new Step.Stop(),
        ["cancela tudo"] = new Step.Stop(), ["cancele tudo"] = new Step.Stop(), ["para com isso"] = new Step.Stop(),
        ["parar com isso"] = new Step.Stop(), ["pare com isso"] = new Step.Stop(),
        ["salva"] = new Step.Key("ctrl+s"), ["salve"] = new Step.Key("ctrl+s"), ["salvar"] = new Step.Key("ctrl+s"),
        ["desfaz"] = new Step.Key("ctrl+z"), ["desfaca"] = new Step.Key("ctrl+z"), ["desfazer"] = new Step.Key("ctrl+z"),
        ["copia"] = new Step.Key("ctrl+c"), ["copie"] = new Step.Key("ctrl+c"), ["copiar"] = new Step.Key("ctrl+c"), ["recorta"] = new Step.Key("ctrl+x"),
        ["cola"] = new Step.Key("ctrl+v"), ["cole"] = new Step.Key("ctrl+v"),
        ["seleciona tudo"] = new Step.Key("ctrl+a"), ["selecione tudo"] = new Step.Key("ctrl+a"),
        ["nova aba"] = new Step.Key("ctrl+t"), ["abre uma nova aba"] = new Step.Key("ctrl+t"),
        ["fecha a aba"] = new Step.Key("ctrl+w"), ["fecha essa aba"] = new Step.Key("ctrl+w"),
        ["salva isso"] = new Step.Key("ctrl+s"), ["desfaz isso"] = new Step.Key("ctrl+z"),
        ["nova guia"] = new Step.Key("ctrl+t"), ["abre uma aba nova"] = new Step.Key("ctrl+t"), ["abre nova aba"] = new Step.Key("ctrl+t"),
        ["abre uma nova guia"] = new Step.Key("ctrl+t"), ["abre uma guia nova"] = new Step.Key("ctrl+t"),
        ["fecha a guia"] = new Step.Key("ctrl+w"), ["fecha essa guia"] = new Step.Key("ctrl+w"),
        ["proxima aba"] = new Step.Key("ctrl+tab"), ["vai para a proxima aba"] = new Step.Key("ctrl+tab"),
        ["proxima guia"] = new Step.Key("ctrl+tab"), ["vai para a proxima guia"] = new Step.Key("ctrl+tab"),
        ["aba anterior"] = new Step.Key("ctrl+shift+tab"), ["volta para a aba anterior"] = new Step.Key("ctrl+shift+tab"),
        ["guia anterior"] = new Step.Key("ctrl+shift+tab"), ["volta para a guia anterior"] = new Step.Key("ctrl+shift+tab"),
        ["para de olhar"] = new Step.StopWatching(), ["pare de olhar"] = new Step.StopWatching(), ["parar de olhar"] = new Step.StopWatching(),
        ["para de vigiar"] = new Step.StopWatching(), ["pare de vigiar"] = new Step.StopWatching(), ["parar de vigiar"] = new Step.StopWatching(),
    };

    private static bool IsStop(string[] said)
    {
        string[] orders = [.. said.Where(word => !StopFillers.Contains(word))];
        return orders.Length > 0 && (orders.All(word => StopVerbs.Contains(word) || CancelVerbs.Contains(word))
            || orders.Any(StopVerbs.Contains) && orders.All(word => StopVerbs.Contains(word) || StopObjects.Contains(word)));
    }

    private static readonly Worded StopVerbs = new(["para", "pare", "parar", "chega"], ["stop"]), StopObjects = new(["isso", "com"], ["it", "that", "this", "doing"]);
    private static readonly Worded CancelVerbs = new(["cancela", "cancele", "cancelar"], ["cancel"]);
    private static readonly Worded StopFillers = new(
        ["nao", "opa", "ei", "ai", "ja", "agora", "tudo", "por", "favor", "ta", "ok", "bom", "pode"],
        ["no", "oh", "hey", "now", "please", "ok", "okay", "just", "right", "everything", "all", "wait", "you", "can", "whoa"]);
    internal static readonly Worded KeyVerbs = new(["aperta", "aperte", "apertar", "da", "pressiona", "pressione"], ["press", "hit", "push"]);
    internal static readonly Worded KeyFillers = new(["o", "a", "um", "tecla"], ["the", "a", "key"]);
    private static readonly Dictionary<string, string> Keys = new() { ["enter"] = "return", ["esc"] = "esc", ["escape"] = "esc", ["tab"] = "tab", ["espaco"] = "space" };
    private static readonly Worded BackPhrases = new(
    [
        "volta", "volte", "voltar", "volta uma pagina", "volta uma tela", "volta para a pagina anterior", "volta pra pagina anterior", "volta para a tela anterior", "volta pra tela anterior", "pagina anterior", "tela anterior",
    ],
    [
        "back", "go back", "go back a page", "go back one page", "go back a screen", "go back one screen", "go back to the previous page", "go back to the last page",
        "go to the previous page", "go back to the previous screen", "previous page", "previous screen",
    ]);

    /// <summary>Tirar da tela o que o Rasante desenhou.</summary>
    private static Dictionary<string, Step> Clearing()
    {
        string[] verbs = ["limpa", "limpe", "limpar", "apaga", "apague", "apagar", "tira", "tire", "tirar"];
        string[] drawings = ["os desenhos", "o desenho", "as marcas", "a marca", "as marcacoes", "a marcacao", "os rabiscos", "as setas", "a seta", "as anotacoes"];
        return verbs.SelectMany(verb => drawings.Select(drawing => $"{verb} {drawing}")).Concat(["limpa a tela", "limpe a tela", "limpar a tela"])
            .ToDictionary(said => said, Step (_) => new Step.Clear());
    }

    private static readonly char[] EdgePunctuation = [.. ".,;:!?… "];

    private static readonly Phrases OpeningCourtesies = new(
    [
        "por favor", "agora", "pode", "me",
    ],
    [
        "please", "now", "okay", "ok", "alright", "so", "just", "can you", "could you", "would you", "will you", "you can", "go ahead and", "let's", "let’s", "i want you to", "i want to",
        "i need you to", "i need to", "i'd like you to", "i'd like to", "i’d like to", "i would like you to", "i would like to",
    ]);
    private static readonly string[][] MiddleCourtesies = [["ai"], ["ali"], ["la"], ["aqui"], ["pra", "mim"], ["para", "mim"], ["por", "favor"], ["de", "novo"]], EnglishMiddleCourtesies = [["please"]];
    private static readonly string[][] ClosingCourtesies = [["por", "favor"], ["pra", "mim"], ["para", "mim"], ["ai"], ["agora"], ["tambem"], ["de", "novo"]];
    private static readonly string[][] EnglishClosingCourtesies = [["please"], ["for", "me"], ["right", "now"], ["now"], ["there"], ["too"], ["again"], ["thanks"], ["thank", "you"]];

    private static readonly HashSet<string> Explaining = ["explica", "explique", "explicar"];

    private static string WithoutOpening(string text)
    {
        if (Remainder(text, OpeningCourtesies) is not { } rest) return text;
        return !IsEnglish && Words(text) is ["me", var verb, ..] && Explaining.Contains(verb) ? text : WithoutOpening(rest);
    }

    private static readonly HashSet<string> AfterWhat = ["de", "que", "do", "da", "dos", "das"], LaterWords = ["after", "before", "once", "when", "until", "unless", "if"];

    internal static bool WaitsForSomething(string[] said) => IsEnglish ? said.Any(LaterWords.Contains) : said.Index().Any(item => item.Item == "depois"
        && (item.Index + 1 < said.Length ? AfterWhat.Contains(said[item.Index + 1]) : item.Index > 0 && said[item.Index - 1] != "e"));

    private static string WithoutCourtesy(string text)
    {
        List<string> spoken = [.. SplitAtSpaces(WithoutOpening(text.Trim(EdgePunctuation)))];
        if (spoken is not [var verb, ..] || PlainWord(verb) != "explica")
            while (ByLanguage(MiddleCourtesies, EnglishMiddleCourtesies).FirstOrDefault(phrase => spoken.Count > phrase.Length + 1 && spoken.Skip(1).Take(phrase.Length).Select(PlainWord).SequenceEqual(phrase)) is { } phrase)
                spoken.RemoveRange(1, phrase.Length);
        return WithoutEnd(ByLanguage<string[][]>([["por", "favor"]], [["please"]]), string.Join(' ', spoken));
    }

    internal static string WithoutTail(string text) => WithoutEnd(ByLanguage(ClosingCourtesies, EnglishClosingCourtesies), text);

    internal static string[] Labels(string saidAs) =>
        IsEnglish ? [.. new[] { saidAs, WithoutTail(saidAs) }.SelectMany(name => new[] { name, WithoutEnglishNoun(name) })] : [saidAs, WithoutTail(saidAs)];

    private static string WithoutEnd(string[][] phrases, string text)
    {
        var spoken = SplitAtSpaces(text.Trim(EdgePunctuation));
        while (phrases.FirstOrDefault(phrase => spoken.Length > phrase.Length && spoken.TakeLast(phrase.Length).Select(PlainWord).SequenceEqual(phrase)) is { } phrase)
            spoken = spoken[..^phrase.Length];
        return string.Join(' ', spoken).Trim(EdgePunctuation);
    }

    /// <summary>O que vem depois de uma das frases, como foi dito. null quando nenhuma abre o texto ou não sobra nada.</summary>
    private static string? Remainder(string text, string[] phrases)
    {
        var spokenWords = Located(text);
        foreach (var phrase in phrases)
        {
            var phraseWords = phrase.Split(' ');
            if (spokenWords.Count <= phraseWords.Length) continue;
            if (spokenWords.Take(phraseWords.Length).Select(spoken => PlainWord(spoken.Word)).SequenceEqual(phraseWords))
                return text[spokenWords[phraseWords.Length].Start..];
        }
        return null;
    }

    /// <summary>Tira a palavra de ligação do começo, a não ser que ela seja o texto inteiro ("clica no menu").</summary>
    private static string Dropping(string[] fillers, string text) => Remainder(text, fillers) ?? text;

    /// <summary>Cada palavra e onde ela começa.</summary>
    private static List<(string Word, int Start)> Located(string text)
    {
        var located = new List<(string, int)>();
        for (int start = 0, end; start < text.Length; start = end + 1)
        {
            end = start;
            while (end < text.Length && !char.IsWhiteSpace(text[end])) end++;
            if (end > start) located.Add((text[start..end], start));
        }
        return located;
    }
}
