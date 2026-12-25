using System.Text.RegularExpressions;

namespace Rasante.Core;

public sealed partial class ReflexParser
{
    private static string? Literal(string value, string[] field)
    {
        var whole = Words(value);
        var isNote = !ProperFields.Overlaps(field);
        if (whole.Length > LongestValue || DateFields.Overlaps(field) && value.Any(char.IsLetter)) return null;
        var bare = WithoutArticle(value);
        if (isNote && whole.Contains(ByLanguage("eu", "i"))) return bare;
        var hasRemark = whole.Where(word => !Articles.Contains(word)).Take(1).Concat(whole.TakeLast(1)).Any(RemarkWords.Contains);
        var text = hasRemark ? WithoutRemarks(bare) : bare;
        string[] spoken = SplitAtSpaces(text), said = Words(text);
        if (said is not [var start, ..]) return null;
        var first = spoken[0][0];
        if (text != bare && text.Any(char.IsLetter) && (isNote || !char.IsUpper(first))) return null;
        if (bare != value && char.IsLower(first) || Marks.Overlaps(said) || said.All(Days.Contains) && !TextFields.Overlaps(field)) return null;
        if (isNote) return IsUnclearAlone(start) ? null : text;
        var hasNameInside = char.IsLower(first) && spoken.Skip(1).Any(word => char.IsUpper(word[0]));
        return !said.Any(IsUnclearAlone) && (!hasNameInside || Titles.Contains(start)) ? text : null;
    }

    internal static bool StandsForAnother(string value) => Words(value) is [var first, ..] && (ValueNouns.Contains(first) || Pointing.Contains(first));

    private static bool IsOnlyText(string text, string typed = "")
    {
        var spoken = SplitAtSpaces(WithoutTail(text));
        string[] said = [.. spoken.Select(word => PlainWord(word).Replace("e-mail", "email"))];
        var isStatement = spoken.Any(word => Statements.Contains(word.Normalize().ToLowerInvariant()));
        var isNamed = text.Contains('@') || spoken is [[var first, ..], ..] && (char.IsUpper(first) || char.IsNumber(first));
        if (!IsEnglish && said.Contains("arroba") || SpellsASite(said) || EndsInEnter(said) || typed == "" && ByLanguage(SaidElsewhere, EnglishSaidElsewhere).Any(start => said.Take(start.Length).SequenceEqual(start))) return false;
        return !GivesAnOrder(said) && (isStatement || !IsReference(said)) && !said.Index().Any(item => NamesAPlace(said, item.Index, isNamed));
    }

    internal IEnumerable<string[]> Places(Heard heard) => Dictations(heard).SelectMany(text =>
    {
        var said = Numerals.WordsWithDigits(WithoutLooseEnd(WithoutTail(text)));
        return said.Index().Skip(1).Where(item => Insides.Contains(item.Item) && !Talking.Overlaps(said[..item.Index]))
            .Select(item => FieldName(said[(item.Index + 1)..])).SelectMany(place => new[] { place, [.. place.TakeWhile(word => !Links.Contains(word))] }).Where(place => place.Length is >= 1 and <= LongValue);
    });

    private static string[] FieldName(string[] said)
    {
        if (!IsEnglish) return said;
        string[] name = [.. said.SkipWhile(FieldArticles.Contains)];
        return name.Length > 1 && FieldNouns.Contains(name[^1]) ? name[..^1] : name;
    }

    internal static bool IsNamed(string[] field, string[] place) =>
        Enumerable.Range(0, field.Length).Any(start => field.Skip(start).Take(place.Length).SequenceEqual(place) && (start == 0 || !BeforeComplements.Contains(field[start - 1])));

    private static string[]? FreeText(string order) => FreeText(PlainWords(order));
    private static string[]? TextSoFar(string order) => TextSoFar(PlainWords(order));
    private static string[] PlainWords(string text) => [.. SplitAtSpaces(text).Select(PlainWord)];

    private static string[]? FreeText(string[] order)
    {
        if (order.SkipWhile(Links.Contains).ToArray() is not [var verb, .. var rest] || FieldAndText(rest, verb) is not var (place, words)) return null;
        string[] field = [.. place.Where(word => !AroundAField.Contains(word))], text = [.. words.Where(word => !Links.Contains(word))];
        if (field is not [var noun, .. var others] || IsExact(noun) && (noun != ByLanguage("nome", "name") || others is [])) return null;
        return text is [] || text.Any(word => word.Any(char.IsLetter)) ? text : null;
    }

    private static (string[] Field, string[] Text)? FieldAndText(string[] rest, string verb)
    {
        if (BeforePlaces.Contains(verb)) return HalvesAt(PlacingVerbs.Words);
        if (ChangeVerbs.Contains(verb) || RenamingVerbs.Contains(verb)) return HalvesAt(ChangeLinks);
        var isFilling = FillVerbs.Contains(verb) || LeavingVerbs.Contains(verb);
        if (isFilling && HalvesAt(ValueLinks) is { } parts) return parts;
        if (!isFilling && !(AddingVerbs.Contains(verb) && rest is [var start, ..] && Insides.Contains(start))) return null;
        var noun = Array.FindIndex(rest, word => !AroundAField.Contains(word));
        return noun >= 0 && (TextFields.Contains(rest[noun]) || FormFields.Contains(rest[noun])) ? (rest[..(noun + 1)], rest[(noun + 1)..]) : null;

        (string[], string[])? HalvesAt(IEnumerable<string> links) => Array.FindIndex(rest, links.Contains) is var link and >= 0 ? (rest[..link], rest[(link + 1)..]) : null;
    }

    private static string[]? TextSoFar(string[] order)
    {
        if (order.SkipWhile(Links.Contains).ToArray() is not [var verb, .. var rest] || !AddingVerbs.Contains(verb) || rest.Any(Insides.Contains)) return FreeText(order);
        string[] text = [.. rest.Where(word => !Links.Contains(word))];
        return text.Any(word => word.Any(char.IsLetter)) ? text : null;
    }

    internal Heard? OpenText(Heard heard)
    {
        Reading sentence = OpenEnd(heard.Sentence), dictation = OpenEnd(heard.Dictation);
        return sentence.Length > 0 && dictation.Length > 0 ? new(sentence, dictation) : null;

        Reading OpenEnd(Reading side) => side with { Text = Pieces(side.Text) is [.., var last] && FreeText(last) is not null && Replaces(PlainWords(last)) ? last : "" };
        static bool Replaces(string[] order) => order.FirstOrDefault(word => !Links.Contains(word)) is { } verb
            && (BeforePlaces.Contains(verb) || PlacingVerbs.Contains(verb) || FillVerbs.Contains(verb) || ChangeVerbs.Contains(verb));
    }

    internal Heard? Joined(Heard text, Heard rest)
    {
        if (!rest.Readings.Any(reading => Words(reading.Text) is [var first, ..] && Links.Contains(first) && reading.Text.Normalize().ToLowerInvariant()[0] != 'é')) return null;
        var sides = new[] { (Before: text.Sentence, Next: rest.Sentence), (Before: text.Dictation, Next: rest.Dictation) }.Where(side => side.Next.Length > 0);
        if (sides.All(side => IsAClearOrder([.. SplitAtSpaces(side.Next.Text).SkipWhile(IsLink)], FreeText(side.Before.Text) ?? []))) return null;
        return new(Whole(text.Sentence, rest.Sentence), Whole(text.Dictation, rest.Dictation));

        static Reading Whole(Reading text, Reading rest) =>
            new($"{text.Text} {(rest.Text is [var first, ..] ? char.ToLowerInvariant(first) + rest.Text[1..] : "")}", Math.Min(text.Confidence, rest.Confidence));
    }

    private bool IsAClearOrder(string[] next, string[] text, bool hasEnded = true)
    {
        string[] plain = [.. next.Select(PlainWord)];
        if (plain is not [var verb, ..] || HasAnOrder(GoingToDo.Replace(string.Join(' ', text), ""))) return false;
        if (ClearVerbs.Contains(verb)) return true;
        var start = BeforePlaces.Contains(verb) ? Math.Max(Array.FindIndex(plain, PlacingVerbs.Contains), 0) : 0;
        var end = Enumerable.Range(start + 1, plain.Length - start - 1).FirstOrDefault(index => Links.Contains(plain[index]) || EndsAClause(next[index - 1]), plain.Length);
        var isClosed = hasEnded || end < plain.Length;
        return Parse(string.Join(' ', next[..end])) switch
        {
            Step.Key => KeyVerbs.Contains(verb) || SavingVerbs.Contains(verb) && isClosed,
            Step.OpenApp => isClosed,
            Step.Scroll => ScrolledThings.Overlaps(plain),
            Step.FillField(var name, var value, _) => SurePlaces.Overlaps(plain) || Words(name) is [var noun, ..] && FormFields.Contains(noun) || !value.Any(char.IsLetter),
            _ => Opening(string.Join(' ', next)) is not null,
        };
    }

    internal static string WithoutLooseEnd(string text) =>
        Located(text).LastOrDefault(spoken => !IsLoose(PlainWord(spoken.Word))) is ({ } word, var start) ? text[..(start + word.Length)].TrimEnd(EdgePunctuation) : "";

    private static int? KeyAtTheEnd(string[] spoken, int start)
    {
        string[] said = [.. spoken[start..].Select(PlainWord)];
        var verb = Array.FindLastIndex(said, KeyVerbs.Contains);
        if (verb < 1 || said[..verb].All(Links.Contains)) return null;
        var isLinked = Links.Contains(said[verb - 1]) || spoken[start + verb - 1].EndsWith(',');
        return isLinked && KeyIn(WithoutTail(string.Join(' ', spoken[(start + verb)..]))) is not null ? start + verb : null;
    }

    private static bool EndsInEnter(string[] said) => said is [.. var before, var last] && EnterNames.Contains(last) && before.LastOrDefault(word => !KeyFillers.Contains(word)) is { } verb && KeyVerbs.Contains(verb);

    private static bool IsAside(string word) => Articles.Contains(word) || RemarkWords.Contains(word);

    private static bool SpellsASite(string[] said) => said.Contains("www") || said.Zip(said.Skip(1)).Any(pair => pair.First == ByLanguage("ponto", "dot") && SiteEndings.Contains(pair.Second));

    private static string WithoutRemarks(string value)
    {
        while (value is [var first, ..] && char.IsLower(first) && (Remainder(value, Articles) ?? Remainder(value, OpeningRemarks)) is { } rest) value = rest;
        return WithoutEnd(ByLanguage(ClosingRemarks, EnglishClosingRemarks), value);
    }

    private static bool IsReference(string[] said)
    {
        var again = ByLanguage(Again, EnglishAgain);
        if (again.Any(said.SequenceEqual) || said is [var start, ..] && Spots.Contains(start)) return true;
        string[] named = [.. said.SkipWhile(word => Articles.Contains(word) || Pointing.Contains(word))];
        var isPointed = said is [var first, ..] && Pointing.Contains(first);
        if (named is not [var noun, ..] || named.Length == said.Length) return isPointed;
        return isPointed && (Insides.Contains(noun) || Spots.Contains(noun) || again.Any(named.SequenceEqual)) || said.Length <= ShortReference && ValueNouns.Contains(noun);
    }

    private static bool GivesAnOrder(string[] said) => said.Index().Skip(1).Any(item => ScreenVerbs.Contains(item.Item)
        || item.Index == said.Length - 1 && Links.Contains(said[item.Index - 1]) && (RequestVerbs.Contains(item.Item) || NounLikeVerbs.Contains(item.Item) || GoingOn.Contains(item.Item)));

    private static bool NamesAPlace(string[] said, int place, bool isNamed)
    {
        if (!Insides.Contains(said[place]) || said[(place + 1)..] is not [var noun, .. var after]) return false;
        if (IsEnglish) return NamesAnEnglishPlace(said, place, isNamed);
        if (Containers.Contains(noun)) return true;
        var mayBeAField = FormFields.Contains(noun) && place <= (isNamed ? LongValue : ShortValue) && !Talking.Overlaps(said[..place]);
        if (!TextFields.Contains(noun) && !mayBeAField) return false;
        if (place == 0 || after is not [var next, ..] || Links.Contains(next)) return true;
        return Complements.Contains(next) && after.Length <= ShortValue + 1;
    }

    private static bool IsLoose(string word) => DanglingWords.Contains(word) || Links.Contains(word) || KeyVerbs.Contains(word) || LooseWords.Contains(word);

    private static bool IsExact(string word) => ProperFields.Contains(word) || DateFields.Contains(word) || CodeNouns.Contains(word);

    private static bool IsUnclearAlone(string word) => ValueNouns.Contains(word) || Pointing.Contains(word) || Remarks.Contains(word) || Things.Contains(word);

    private const int ShortValue = 3, LongValue = 6, LongestValue = 8, ShortReference = 6;
    private static readonly string[][] Again = [["de", "novo"], ["novamente"], ["outra", "vez"]], EnglishAgain = [["again"], ["once", "more"], ["one", "more", "time"]];
    private static readonly Worded Statements = new(["é"], ["is", "are", "was", "were"]), ClearVerbs = new(["clica", "clique"], ["click"]), SavingVerbs = new(["salva", "salve"], ["save"]);
    private static readonly Worded ScrolledThings = new(["pagina", "tela"], ["page", "screen"]), EnterNames = new(["enter"], ["enter", "return"]);
    private static readonly Worded SiteEndings = new(["com", "br"], ["com", "org", "net", "io", "co"]), LooseWords = new(["tecla", "ponto"], ["key", "period"]);
    private static readonly Worded Spots = new(["ai", "ali", "la", "aqui"], ["there", "here"]);
    internal static readonly Worded Insides = new(["no", "na", "nos", "nas", "em"], ["in", "into", "on", "inside"]);
    private static readonly Worded Complements = new(["de", "do", "da", "dos", "das"], ["of"]), BeforeComplements = Insides.Union(Complements);
    private static readonly Worded Containers = new(["campo", "canto", "caixa", "barra", "coluna", "celula"], ["field", "box", "bar", "column", "cell", "textbox"]);
    private static readonly Worded Talking = new(["eu", "te", "me", "voce", "voces", "estou", "vou"], ["i", "you", "me", "we", "he", "she", "they", "am", "will", "ll", "m"]);
    private static readonly Worded TextFields = new(
    [
        "nome", "sobrenome", "cep", "cpf", "cnpj", "assunto", "titulo", "quantidade", "observacao", "recado", "mensagem", "descricao", "comentario", "destinatario", "senha", "login", "usuario", "busca", "pesquisa",
        "google", "youtube", "navegador",
    ],
    [
        "name", "surname", "lastname", "zip", "zipcode", "subject", "title", "quantity", "note", "notes", "message", "description", "comment", "comments", "recipient", "password", "login",
        "username", "user", "search", "google", "youtube", "browser", "chat", "reply", "caption",
    ]);
    private static readonly Worded ScreenVerbs = new(
        ["clica", "clique", "aperta", "aperte", "pressiona", "pressione", "escolhe", "escolha", "seleciona", "selecione", "preenche", "preencha", "digita", "digite", "desmarca", "desmarque"],
        ["click", "press", "tap", "hit", "choose", "select", "fill", "type", "uncheck", "untick", "scroll"]);
    private static readonly Worded GoingOn = new(["confirma", "confirme", "continua", "continue", "avanca", "avance"], ["confirm", "continue", "proceed"]);
    private static readonly Phrases OpeningRemarks = new(
        ["tambem", "so", "somente", "apenas", "de novo", "novamente", "primeiro", "entao", "ja", "logo", "tipo", "assim", "ali", "la", "aqui"],
        ["also", "just", "only", "again", "first", "then", "like", "there", "here"]);
    private static readonly string[][] EnglishClosingRemarks =
    [
        ["also"], ["again"], ["too"], ["only"], ["first"], ["then"], ["already"], ["directly"], ["there"], ["here"], ["right"], ["okay"], ["ok"],
    ];
    private static readonly string[][] ClosingRemarks =
    [
        ["tambem"], ["de", "novo"], ["novamente"], ["so"], ["somente"], ["apenas"], ["primeiro"], ["entao"], ["ja"], ["logo"], ["antes"], ["depois"], ["direto"], ["ali"], ["la"], ["aqui"], ["ne"], ["ta"],
    ];
    private static readonly Worded RemarkWords = new(
        [.. OpeningRemarks.Portuguese.SelectMany(Words), .. ClosingRemarks.SelectMany(words => words)],
        [.. OpeningRemarks.English.SelectMany(Words), .. EnglishClosingRemarks.SelectMany(words => words)]);
    private static readonly Worded ValueNouns = new(
    [
        "nome", "nomes", "sobrenome", "apelido", "telefone", "telefones", "celular", "whatsapp", "email", "emails", "mail", "valor", "valores", "numero", "numeros", "data", "datas", "cidade", "endereco", "bairro", "estado", "pais",
        "cep", "cpf", "cnpj", "rg", "texto", "palavra", "frase", "conteudo", "titulo", "assunto", "recado", "mensagem", "observacao", "descricao", "comentario", "preco", "quantidade", "horario", "hora", "link", "codigo", "senha",
        "login", "usuario", "resposta", "resultado", "total", "soma", "media", "saldo", "diferenca", "resto", "restante", "metade", "dobro", "triplo", "maximo", "minimo", "maior", "menor", "coisa",
    ],
    [
        "name", "names", "surname", "nickname", "phone", "telephone", "cell", "mobile", "email", "emails", "mail", "value", "values", "amount", "number", "numbers", "date", "dates", "city",
        "address", "neighborhood", "state", "country", "zip", "text", "word", "words", "sentence", "phrase", "content", "contents", "title", "subject", "message", "note", "notes",
        "description", "comment", "price", "quantity", "time", "hour", "link", "code", "password", "login", "username", "answer", "result", "total", "sum", "average", "balance",
        "difference", "rest", "remainder", "half", "double", "triple", "maximum", "minimum", "highest", "lowest", "biggest", "smallest", "thing",
    ]);
    private static readonly Worded Pointing = new(
    [
        "meu", "minha", "meus", "minhas", "seu", "sua", "seus", "suas", "nosso", "nossa", "nossos", "nossas", "teu", "tua", "dele", "dela", "deles", "delas", "isso", "isto", "aquilo", "ele", "ela", "mesmo", "mesma",
        "esse", "essa", "esses", "essas", "este", "esta", "estes", "estas", "aquele", "aquela", "aqueles", "aquelas", "desse", "dessa", "deste", "desta", "daquele", "daquela",
        "qualquer", "outro", "outra", "outros", "outras", "algum", "alguma", "alguns", "algumas", "tudo", "nada", "todo", "toda", "todos", "todas", "algo", "alguem", "ninguem", "nenhum", "nenhuma", "cada",
        "proximo", "proxima", "anterior", "seguinte", "ultimo", "ultima", "primeiro", "primeira", "segundo", "terceiro", "terceira",
    ],
    [
        "my", "your", "his", "her", "hers", "its", "our", "their", "this", "that", "these", "those", "it", "he", "she", "they", "them", "him", "same", "any", "other", "another", "others",
        "some", "something", "everything", "nothing", "all", "every", "each", "someone", "everyone", "nobody", "none", "next", "previous", "following", "last", "first", "second", "third",
        "whatever",
    ]);
    private static readonly Worded Remarks = new(
    [
        "tambem", "depois", "entao", "so", "somente", "apenas", "antes", "ja", "ainda", "logo", "direto", "assim", "tipo", "novamente", "enquanto", "favor", "la", "ali", "aqui", "ah", "ahn", "hum", "eh", "ne", "ta", "opa", "olha",
    ],
    [
        "also", "then", "just", "only", "before", "after", "already", "still", "right", "directly", "like", "again", "while", "please", "there", "here", "uh", "um", "hmm", "huh", "well",
        "okay", "ok", "oh", "look",
    ]);
    private static readonly Worded Things = new(
        ["vazio", "vazia", "cursor", "foco", "mouse", "foto", "imagem", "figurinha", "meio"],
        ["empty", "blank", "cursor", "focus", "mouse", "photo", "picture", "image", "sticker", "middle"]);
    private static readonly Worded Marks = new(
    [
        "maiuscula", "maiusculas", "maiusculo", "maiusculos", "minuscula", "minusculas", "minusculo", "minusculos", "acento", "acentos", "aspas", "negrito", "italico", "sublinhado", "espaco", "espacos", "letra", "letras", "emoji",
        "emojis", "virgula", "parenteses", "asterisco", "hashtag", "cifrao", "interrogacao", "exclamacao", "underscore",
    ],
    [
        "uppercase", "lowercase", "capital", "capitals", "caps", "accent", "accents", "quotes", "quote", "bold", "italic", "italics", "underlined", "space", "spaces", "letter", "letters",
        "emoji", "emojis", "comma", "parentheses", "brackets", "asterisk", "hashtag", "underscore", "exclamation",
    ]);
    private static readonly Worded Days = new(
        ["segunda", "terca", "quarta", "quinta", "sexta", "sabado", "domingo", "feira", "ontem", "anteontem"],
        ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday", "yesterday", "today", "tomorrow"]);
    private static readonly Worded DateFields = new(
        ["data", "dia", "prazo", "entrega", "vencimento", "validade", "nascimento"],
        ["date", "day", "deadline", "due", "delivery", "birth", "birthday", "expiration", "expiry"]);
    private static readonly Worded CodeNouns = new(
        ["numero", "cep", "telefone", "celular", "email", "e-mail", "cpf", "cnpj", "quantidade", "valor", "preco", "idade"],
        ["number", "zip", "zipcode", "postcode", "phone", "telephone", "mobile", "cell", "email", "e-mail", "quantity", "amount", "price", "age"]);
    private static readonly Worded SurePlaces = new(["campo", "celula", "coluna", "linha"], ["field", "box", "cell", "column", "row"]);
    private static readonly Worded AroundAField = Insides.Union(new Worded(
        ["o", "a", "os", "as", "um", "uma", "de", "do", "da", "campo", "canto", "tanto", "voce"],
        ["the", "a", "an", "of", "my", "field", "box", "you"]));
    private static readonly Worded RenamingVerbs = new(["renomeia", "renomeie", "altera", "altere", "substitui", "substitua"], ["rename", "alter", "replace"]), LeavingVerbs = new(["deixa", "deixe"], ["leave"]);
    private static readonly Worded AddingVerbs = new(
        ["coloca", "coloque", "bota", "bote", "poe", "ponha", "adiciona", "adicione", "acrescenta", "acrescente", "inclui", "inclua", "insere", "insira"],
        ["put", "add", "include", "insert", "append"]);
    private static readonly Regex GoingToDo = new(@"\bvai (?=\w+r\b)", RegexOptions.CultureInvariant);
    private static readonly string[][] SaidElsewhere = [["o", "que"], ["aquilo", "que"]], EnglishSaidElsewhere = [["what"], ["whatever"]];
    private static readonly Worded Titles = new(
        ["rua", "avenida", "av", "travessa", "praca", "alameda", "rodovia", "estrada", "largo", "vila", "dona", "doutor", "doutora", "dr", "dra", "sao", "santa", "santo"],
        ["street", "avenue", "road", "saint", "st", "mr", "mrs", "ms", "dr", "doctor", "san", "santa", "new", "north", "south", "east", "west", "port", "fort", "mount", "lake", "los", "las"]);
}
