namespace Rasante.Core;

/// <summary>
/// Uma frase comprida costuma ter vários pedidos: "Coloca Ana no nome, escolhe retirar na loja e clica em Continuar".
/// Aqui ela é cortada, para cada um ser feito assim que o próximo começa.
/// </summary>
public sealed partial class ReflexParser
{
    /// <summary>Quem corta é o verbo, porque o reconhecedor perde as vírgulas e os "e". O que se dita ("escreve que…") vai inteiro.</summary>
    internal IReadOnlyList<string> Pieces(string text) => [.. Orders(text).SelectMany(EachField)];

    private string[] Orders(string text, bool hasEnded = true)
    {
        var spoken = SplitAtSpaces(WithoutOpening(text));
        var plain = spoken.Select(PlainWord).ToArray();
        int start = 0, verb = 0;
        var pieces = new List<string[]>();
        for (var index = 1; index < spoken.Length; index++)
        {
            if (IsDictation(plain[verb..index]))
            {
                if (TypeVerbs.Contains(plain[verb]) && KeyAtTheEnd(spoken, verb + 1) is { } key)
                {
                    pieces.Add(spoken[start..key]);
                    start = key;
                }
                break;
            }
            if (!Begins(index, plain, verb, hasStop: EndsAClause(spoken[index - 1]), isClosed: EndsAClause(spoken[index]))) continue;
            if (start < verb || HasAnOrder(string.Join(' ', spoken[start..index])))
            {
                var place = StartOfPlace(index, plain, verb, spoken);
                if (TextSoFar(plain[start..place]) is { } said && !IsAClearOrder(spoken[place..], said, hasEnded)) continue;
                pieces.Add(spoken[start..place]);
                start = place;
            }
            verb = index;
        }
        pieces.Add(spoken[start..]);
        return [.. pieces.Select(words =>
        {
            var piece = words.SkipWhile(IsLink).ToList();
            if (pieces.Count == 1) return string.Join(' ', piece);
            while (piece is [.., var last] && IsBetweenOrders(PlainWord(last))) piece.RemoveAt(piece.Count - 1);
            return string.Join(' ', piece).Trim(EdgePunctuation);
        }).Where(piece => piece != "")];
    }

    private bool HasAnOrder(string text) => Parse(text) is not null || Reach.ClausesIn([text]).Any(clause => Enumerable.Range(0, clause.Length).Any(place =>
        Reach.IsAnOrder(clause[place]) && (place == 0 || clause[place - 1] == ByLanguage("voce", "you") || !NeverBeforeRequest.Contains(clause[place - 1]) && !Doubt.Determiners.Contains(clause[place - 1]))));

    internal bool IsOnlyAPlace(string text) =>
        Words(text).SkipWhile(Links.Contains).ToArray() is { Length: >= 2 and <= LongestPlace + 1 } said && BeforePlaces.Contains(said[0]) && !HasAnOrder(text);

    private static int StartOfPlace(int index, string[] plain, int verb, string[] spoken)
    {
        var earliest = Math.Max(verb + 1, index - LongestPlace - 1);
        if (!PlacingVerbs.Contains(plain[index]) || earliest >= index) return index;
        var place = Array.FindLastIndex(plain, index - 1, index - earliest, Insides.Contains);
        if (place < 0 || place + 1 >= index) return index;
        string[] next = [.. plain[(index + 1)..].TakeWhile(word => !Links.Contains(word))];
        if (Enumerable.Range(0, next.Length).Any(at => Insides.Contains(next[at]) && StartsAField(next[(at + 1)..]))) return index;
        if (Links.Contains(plain[place - 1]) || EndsAClause(spoken[place - 1])) return place;
        return StartsAField(plain[(place + 1)..]) && FieldOrder(string.Join(' ', spoken[verb..place])) is not null ? place : index;
    }

    private static bool StartsAField(string[] said) => said.SkipWhile(word => IsEnglish && FieldArticles.Contains(word)).FirstOrDefault() is { } first && IsAField(first);
    private static bool IsAField(string word) => FormFields.Contains(word) || Containers.Contains(word);
    internal static bool EndsAClause(string word) => ".,;!?".Contains(word[^1]);

    private static string[] EachField(string piece)
    {
        string[] spoken = SplitAtSpaces(piece), plain = [.. spoken.Select(PlainWord)];
        if (plain is not [var verb, ..] || !FieldVerbs.Contains(verb)) return [piece];
        var known = new string[]?[spoken.Length + 1];
        return FieldsFrom(1);

        string[] FieldsFrom(int start)
        {
            if (known[start] is { } found) return found;
            for (var index = start + 1; index < spoken.Length; index++)
            {
                var isLink = plain[index] == ByLanguage("e", "and");
                if (!isLink && !spoken[index - 1].EndsWith(',') && !NamesAField(plain[index..])) continue;
                var first = Order(start, index).Trim(EdgePunctuation);
                if (FieldOrder(first) is null) continue;
                var others = FieldsFrom(StartOfOrder(isLink ? index + 1 : index));
                if (others.All(FillsAForm) && (!others.Any(WritesANote) || WritesANote(first) || FillsAForm(first) && !MayBeInANote(spoken[start..index], verb))) return known[start] = [first, .. others];
            }
            return known[start] = [Order(start, spoken.Length)];
        }

        int StartOfOrder(int index)
        {
            var next = Array.FindIndex(plain, index, word => !IsBetweenOrders(word));
            return next >= 0 && (char.IsUpper(spoken[next][0]) || char.IsNumber(spoken[next][0]) || NamesAField(plain[next..])) ? next : index;
        }

        string Order(int start, int end) => string.Join(' ', spoken.Take(1).Concat(spoken[start..end]));
    }

    private static bool IsBetweenOrders(string word) => Links.Contains(word) || word == ByLanguage("tambem", "also");

    private static bool NamesAField(string[] words) => words is [var article, .. var after] && FieldArticles.Contains(article)
        && after.SkipWhile(word => word == "campo").ToArray() is [var name, .. var value] && FormFields.Contains(name)
        && value.SkipWhile(word => IsEnglish && FieldNouns.Contains(word)).FirstOrDefault() is { } link && FieldLinks.Contains(link);

    private static bool FillsAForm(string piece) => FieldOrder(piece) is Step.FillField(var name, _, _) && Words(name) is [var first, ..] && FormFields.Contains(first);

    private static bool MayBeInANote(string[] value, string verb) =>
        PutVerbs.Contains(verb) && (value.FirstOrDefault(word => !IsAside(PlainWord(word))) is not { } start || !char.IsUpper(start[0]) && !char.IsNumber(start[0]));

    private static bool WritesANote(string piece) => FieldOrder(piece) is Step.FillField(var name, _, _) && Words(name) is [var first, ..] && NoteFields.Contains(first);

    /// <summary>Se um pedido novo começa nesta palavra.</summary>
    private bool Begins(int index, string[] plain, int start, bool hasStop, bool isClosed)
    {
        string word = plain[index], previous = plain[index - 1];
        if (previous == "me" && word is "explica" or "explique") return false;
        if (IsEnglish) return BeginsInEnglish(index, plain, start, hasStop, isClosed);
        if (!RequestVerbs.Contains(word) && !NounLikeVerbs.Contains(word) || JoinsTwoNames(index, plain, start)) return false;
        if (Links.Contains(previous) || hasStop) return true;
        if (NounLikeVerbs.Contains(word) || NeverBeforeRequest.Contains(previous)) return false;
        // "Coloca abre no nome": um verbo sozinho ainda não é um pedido, a não ser "desce" ou "salva".
        return index - start > 1 || Parse(plain[start]) is not null;
    }

    private static bool JoinsTwoNames(int index, string[] plain, int start)
    {
        if (index < 2 || plain[index - 1] != ByLanguage("e", "and") || !NounLikeVerbs.Contains(plain[index])) return false;
        if (index - 2 > start && Pairs.Contains((plain[index - 2], plain[index]))) return true;
        var isSeeking = Enumerable.Range(start, index - start).Any(place => SeekingVerbs.Contains(plain[place]) && (place == start || !NeverBeforeRequest.Contains(plain[place - 1])));
        return isSeeking && !(plain[(index + 1)..] is [var next, ..] && Doubt.Determiners.Contains(next) && !Insides.Contains(next));
    }

    /// <summary>O primeiro pedido da fala, se já dá para saber que ele acabou.</summary>
    internal Heard? FirstClosedPiece(Heard heard)
    {
        string? sentence = ClosedPiece(heard.Sentence.Text), dictation = ClosedPiece(heard.Dictation.Text);
        (sentence, dictation) = (FirstField(sentence, dictation), FirstField(dictation, sentence));
        if (sentence is null && dictation is null) return null;
        if ((sentence is null || dictation is null) && TextSoFar(sentence ?? dictation!) is not null) return null;
        if (sentence is not null && Contradicts(sentence, heard.Dictation.Text)) return null;
        if (dictation is not null && Contradicts(dictation, heard.Sentence.Text)) return null;
        // Um dos dois costuma estar atrasado, e o que ele já ouviu deste pedido ainda pode ser o certo.
        return Sides(heard, sentence ?? Counterpart(dictation!, heard.Sentence.Text), dictation ?? Counterpart(sentence!, heard.Dictation.Text));
    }

    private static string? FirstField(string? piece, string? other)
    {
        if (piece is null || other is null || FieldOrder(other) is null) return piece;
        string[] whole = Words(piece), start = Words(other);
        return whole.Length > start.Length && whole.Take(start.Length).SequenceEqual(start) ? Counterpart(other, piece) : piece;
    }

    /// <summary>A outra leitura já passou deste ponto e quase nada combina: uma das duas perdeu um pedaço, e só a frase inteira diz qual.</summary>
    private static bool Contradicts(string piece, string text)
    {
        string[] order = Words(piece), other = Words(WithoutOpening(text));
        if (other.Length < order.Length) return false;
        var near = other.Take(order.Length + 2).ToArray();
        return order.Count(word => near.Any(one => Snapshot.IsSameWord(one, word))) * 2 < order.Length;
    }

    /// <summary>O começo da outra leitura que acaba na mesma palavra que este pedido. Vazio se elas não se parecem.</summary>
    private static string Counterpart(string piece, string text)
    {
        var spoken = SplitAtSpaces(WithoutOpening(text));
        if (Words(piece) is not [.., var last] words) return "";
        int[] ends = [words.Length, words.Length + 1, words.Length - 1];
        var end = ends.FirstOrDefault(end => end >= 1 && end <= spoken.Length && PlainWord(spoken[end - 1]) == last);
        return string.Join(' ', spoken[..end]).Trim(EdgePunctuation);
    }

    private static Heard Sides(Heard heard, string? sentence, string? dictation) =>
        new(new Reading(sentence ?? "", heard.Sentence.Confidence), new Reading(dictation ?? "", heard.Dictation.Confidence));

    private string? ClosedPiece(string text)
    {
        string[] pieces = [.. Orders(text, hasEnded: false).SelectMany(EachField)];
        if (pieces.Length > 1) return pieces[0];
        if (Opening(text) is var (app, _)) return ByLanguage("abre ", "open ") + app;
        // "Rola para baixo e…": nenhum nome na tela muda o sentido destes.
        if (SplitAtSpaces(text) is not [.., var last] || !IsLink(last) || WaitsForSomething(Words(text))) return null;
        var piece = text[..^last.Length].Trim(EdgePunctuation);
        return Parse(piece) is Step.OpenApp or Step.Scroll or Step.Key ? piece : null;
    }

    /// <summary>O que falta da fala depois dos pedidos já entregues. null quando ela não começa por eles: o reconhecedor mudou de ideia.</summary>
    internal Heard? Rest(Heard heard, IReadOnlyList<Heard> done)
    {
        if (done.Count == 0) return heard;
        string? sentence = Rest(heard.Sentence.Text, done), dictation = Rest(heard.Dictation.Text, done);
        if (sentence is null && dictation is null) return null;
        return Sides(heard, sentence ?? RestAfterTheWords(heard.Sentence.Text, done), dictation ?? RestAfterTheWords(heard.Dictation.Text, done));
    }

    private static string? RestAfterTheWords(string text, IReadOnlyList<Heard> done)
    {
        var spoken = SplitAtSpaces(WithoutOpening(text));
        foreach (var order in done)
        {
            spoken = [.. spoken.SkipWhile(IsLink)];
            var said = order.Readings.Select(reading => Words(reading.Text)).FirstOrDefault(said => said.Length > 0 && spoken.Take(said.Length).Select(PlainWord).SequenceEqual(said));
            if (said is null) return null;
            spoken = spoken[said.Length..];
        }
        return string.Join(' ', spoken.SkipWhile(IsLink));
    }

    private string? Rest(string text, IReadOnlyList<Heard> done)
    {
        Stack<(string Whole, string[] Fields)> left = new(Orders(text).Select(order => (order, EachField(order))).Reverse());
        foreach (var order in done)
        {
            if (!left.TryPop(out var next)) return null;
            if (IsDone(next.Whole)) continue;
            if (Opening(next.Whole) is var (app, rest) && order.Readings.Any(reading => Parse(reading.Text) == new Step.OpenApp(app)))
            {
                left.Push((rest, [rest]));
                continue;
            }
            if (!IsDone(next.Fields[0])) return null;
            if (next.Fields[1..] is { Length: > 0 } others) left.Push((string.Join(", ", others), others));

            bool IsDone(string piece) => order.Readings.Any(reading => IsSameOrder(piece, reading.Text)) || OpensSameApp(piece, order);
        }
        return string.Join(", ", left.SelectMany(order => order.Fields));
    }

    private bool OpensSameApp(string piece, Heard done) => Parse(piece) is Step.OpenApp app && done.Readings.Any(reading => Parse(reading.Text) == app);

    /// <summary>O reconhecedor ainda troca "preenchi um nome" por "preenche o nome", e é o mesmo pedido. "Ana" por "Eva" não é.</summary>
    private static bool IsSameOrder(string first, string second)
    {
        if (Words(first) is not [var verb, .. var said] || Words(second) is not [var other, .. var otherSaid]) return false;
        return EditDistance(verb, other) <= 2 && said.Where(HasMeaning).SequenceEqual(otherSaid.Where(HasMeaning));
        static bool HasMeaning(string word) => !EmptyWords.Contains(word);
    }

    /// <summary>O texto a digitar e a tecla dita depois dele, quando a fala é só isso, sem o que já foi digitado. null se o começo não for o mesmo.</summary>
    internal (string Text, Step? Key)? TextToType(Heard heard, string typed, bool hasEnded = true)
    {
        if (heard.OrEnter is not null) return null;
        var left = heard.Readings.Select(reading => Pieces(reading.Text)).Where(pieces => pieces.Count > 0)
            .Select(pieces => (Text: Dictated(pieces[0]) is { } text ? TextLeft(text, typed) : null, Key: pieces is [_, .., var last] ? Parse(last) : null))
            .Where(said => said.Text is not null).Select(said => (Text: said.Text!, said.Key)).ToArray();
        if (!hasEnded && left.Any(said => Words(said.Text) is [.., var last] && Insides.Contains(last))) return null;
        if (left.Length == 0 || !left.All(said => IsOnlyText(said.Text, typed) && (hasEnded || IsOnlyText(WithoutLooseEnd(said.Text), typed)))) return null;
        var best = left.FirstOrDefault(said => said.Key is not null, left[0]);
        return hasEnded ? best : (WithoutLooseEnd(best.Text), best.Key);
    }

    private static string? TextLeft(string text, string typed)
    {
        var place = 0;
        foreach (var next in Words(typed))
        {
            var start = place;
            while (start < text.Length && !IsSpoken(text[start])) start++;
            var end = start;
            while (end < text.Length && IsSpoken(text[end])) end++;
            if (Words(text[start..end]) is not [var word] || word != next) return null;
            place = end;
        }
        return text[place..];
        // Um acento pode vir solto, depois da letra.
        static bool IsSpoken(char letter) => char.IsLetter(letter) || char.IsNumber(letter) || char.IsSurrogate(letter)
            || char.GetUnicodeCategory(letter) == System.Globalization.UnicodeCategory.NonSpacingMark;
    }

    private static bool IsDictation(string[] piece) =>
        piece.FirstOrDefault(word => !Links.Contains(word)) is { } verb && DictationVerbs.Contains(verb) || piece.Any(DictationWords.Contains);

    private static readonly Worded FieldVerbs = new(
        ["preenche", "preencha", "preenchi", "coloca", "coloque", "bota", "bote", "poe", "ponha", "troca", "troque", "muda", "mude"],
        ["fill", "put", "enter", "change", "set", "replace", "update"]);
    private static readonly Worded FormFields = new(
    [
        "nome", "sobrenome", "cidade", "bairro", "rua", "estado", "pais", "endereco", "numero", "complemento", "cep", "telefone", "celular", "email", "cpf", "cnpj",
        "data", "assunto", "titulo", "cargo", "empresa", "quantidade", "valor", "preco", "idade", "profissao", "observacao", "recado",
    ],
    [
        "name", "surname", "lastname", "city", "neighborhood", "street", "state", "country", "address", "number", "zip", "zipcode", "postcode", "phone", "telephone", "cell", "mobile",
        "email", "date", "subject", "title", "role", "company", "quantity", "amount", "price", "age", "profession", "occupation", "job", "note", "notes", "message",
    ]);
    private static readonly Worded NoteFields = new(["observacao", "recado"], ["note", "notes", "message"]);
    private const int LongestPlace = 4;
    internal static readonly Worded PlacingVerbs = new(["coloca", "coloque", "bota", "bote", "poe", "ponha", "escreve", "escreva", "digita", "digite"], ["put", "enter", "write", "type"]);
    private static readonly Worded FieldArticles = new(["o", "a", "os", "as"], ["the", "my", "a"]);
    private static readonly Worded FieldLinks = new(["com", "para", "pra", "por"], ["with", "to"]);

    /// <summary>A palavra como ela é comparada, sem a pontuação em volta.</summary>
    internal static string PlainWord(string word) => Fold(word).Trim(EdgePunctuation);

    internal static readonly Worded RequestVerbs = new(
    [
        "clica", "clique", "aperta", "aperte", "abre", "abra", "abri", "rola", "role", "vola", "enrola", "desce", "desca", "sobe", "suba", "salva", "salve",
        "desfaz", "desfaca", "digita", "digite", "escreve", "escreva", "preenche", "preencha", "coloca", "coloque", "bota", "bote", "poe", "ponha",
        "escolhe", "escolha", "escolho", "escolhi", "preenchi", "seleciona", "selecione", "marque", "desmarca", "desmarque", "aumenta", "aumente", "diminui", "diminua",
        "fecha", "feche", "manda", "mande", "envia", "envie", "responde", "responda", "vai", "apaga", "apague", "exclui", "exclua", "troque", "mude",
        "explica", "explique",
    ],
    [
        "click", "press", "tap", "hit", "push", "open", "launch", "scroll", "save", "undo", "type", "write", "fill", "put", "enter", "choose", "select", "pick", "tick", "check", "uncheck",
        "untick", "close", "send", "submit", "reply", "respond", "go", "delete", "erase", "remove", "increase", "decrease", "switch", "change", "set", "replace", "update", "explain",
        "bring", "add",
    ]);
    /// <summary>Também são nomes: "a marca", "a busca", "uma volta". Só valem como verbo depois de "e", "depois" ou vírgula.</summary>
    internal static readonly Worded NounLikeVerbs = new(
    [
        "marca", "busca", "busque", "procura", "procure", "pesquisa", "pesquise", "troca", "muda", "volta", "volte", "cola", "cole", "copia", "copie",
        "cria", "crie", "liga", "ligue", "desliga", "desligue", "toca", "toque", "tira", "tire", "va",
    ],
    [
        "search", "find", "look", "copy", "paste", "cut", "mark", "call", "turn", "create", "make", "play", "start", "move", "drag", "show", "email", "message", "text", "print", "share",
        "back",
    ]);
    private static readonly HashSet<(string, string)> Pairs = [("ida", "volta"), ("copia", "cola"), ("corta", "cola"), ("liga", "desliga"), ("copy", "paste"), ("cut", "paste"), ("back", "forth"), ("save", "close"), ("save", "exit")];
    private static readonly Worded SeekingVerbs = new(["busca", "busque", "procura", "procure", "pesquisa", "pesquise"], ["search", "find", "look"]);
    private static readonly Worded NeverBeforeRequest = new(
    [
        "o", "a", "os", "as", "um", "uma", "em", "no", "na", "nos", "nas", "de", "do", "da", "dos", "das", "para", "pra", "pro", "com", "por", "ou",
        "meu", "minha", "nao", "nem", "se", "quando", "botao", "link", "aba", "opcao", "menu", "campo", "eu", "ele", "ela", "voce", "gente",
    ],
    [
        "the", "a", "an", "to", "of", "for", "in", "on", "at", "with", "from", "by", "or", "my", "your", "his", "her", "their", "not", "nor", "if", "when", "button", "link", "tab",
        "option", "menu", "field", "i", "he", "she", "it", "you", "we", "they", "people",
    ]);
    private static readonly Worded DictationVerbs = new(
    [
        "digita", "digite", "digitar", "escreve", "escreva", "manda", "mande", "envia", "envie", "responde", "responda", "anota", "anote",
        "fala", "fale", "diz", "diga", "avisa", "avise", "pergunta", "pergunte", "cria", "crie",
    ],
    [
        "type", "write", "send", "email", "text", "message", "reply", "respond", "answer", "say", "tell", "ask", "note", "notify", "create", "draft", "jot",
    ]);
    private static readonly Worded DictationWords = new(["que", "dizendo", "escrito", "falando", "perguntando"], ["saying", "asking", "telling"]);
    /// <summary>O que muda de uma leitura para a outra sem mudar o pedido.</summary>
    private static readonly Worded EmptyWords = new(
        ["o", "a", "os", "as", "um", "uma", "em", "no", "na", "nos", "nas", "de", "do", "da", "com", "para", "pra", "ai", "e", "campo", "canto", "tanto"],
        ["the", "a", "an", "in", "on", "into", "to", "of", "with", "for", "at", "and", "field", "box", "button"]);
}
