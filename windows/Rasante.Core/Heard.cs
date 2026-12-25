using System.Text.RegularExpressions;

namespace Rasante.Core;

/// <summary>O que um reconhecedor ouviu, e a certeza que ele declara, de 0 a 1.</summary>
public sealed partial record Reading(string Text, double Confidence = 1)
{
    internal int Length => Words(Text).Length;
    internal int Span => new Numerals(Text).Span;
    internal string Digits => new Numerals(Text).Digits;

    internal Reading WithDigitsFrom(Reading other)
    {
        Numerals mine = new(Text), theirs = new(other.Text);
        if (Text == other.Text || mine.Runs.Count != theirs.Runs.Count) return this;
        List<string> tokens = [.. mine.Tokens];
        foreach (var (run, written) in mine.Runs.Zip(theirs.Runs).Reverse())
        {
            if (!mine.IsSpelled(run) || theirs.IsSpelled(written) || mine.Value(run) != theirs.Value(written)) continue;
            var last = mine.Tokens[run.End.Value - 1];
            tokens.RemoveRange(run.Start.Value, run.End.Value - run.Start.Value);
            tokens.Insert(run.Start.Value, theirs.TextOf(written).TrimEnd(Marks) + last[last.TrimEnd(Marks).Length..]);
        }
        return this with { Text = string.Join(' ', tokens) };
    }

    private static readonly char[] Marks = [',', '.', ';', '?', '!'];

    internal bool HasNo => IsEnglish ? HasEnglishNo : Words(Text).Contains("nao");

    /// <summary>"Campo nome" às vezes vira "campo não me", e esse "não" que ninguém disse seguraria o pedido inteiro.</summary>
    internal Reading WithFieldName => IsEnglish ? this : this with { Text = MisheardFieldName.Replace(Text, "$1 nome") };

    private static readonly Regex MisheardFieldName = new(@"(campo) n(?:ã|a\u0303?)o me\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"Quantos clientes" onde o ouvido entendeu "quando os clientes". null se a frase não começa assim.</summary>
    internal string? AsCount => !IsEnglish && MisheardCount.Match(Text) is { Success: true } match
        ? $"{match.Groups[1].Value}t{match.Groups[2].Value}{Text[match.Length..]}" : null;

    private static readonly Regex MisheardCount = new(@"^(quan)[td]o ([oa]s)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"Desenha uma seta" chega como "dizem é uma seta" ou "dizer uma seta". Só com algo que se desenha logo depois.
    /// E "preenche o nome com Ana", como "preenchi o nome com Ana".</summary>
    internal Reading WithOrder => IsEnglish ? this : MisheardFilling.IsMatch(Text) ? this with { Text = "Preenche" + Text["Preenchi".Length..] }
        : MisheardDrawing.Match(Text) is { Success: true } match
        ? this with { Text = $"Desenha {match.Groups[1].Value.ToLowerInvariant()} {Text[match.Length..]}" } : this;

    internal Reading WithoutEcho(Reading other)
    {
        if (IsEnglish) return this;
        string[] spoken = SplitAtSpaces(Text), said = [.. spoken.Select(ReflexParser.PlainWord)], others = [.. SplitAtSpaces(other.Text).Select(ReflexParser.PlainWord)];
        string[] written = [.. others.Zip(others.Skip(1)).Where(pair => ReflexParser.PlacingVerbs.Contains(pair.First)).Select(pair => pair.Second)];
        var echo = Enumerable.Range(1, Math.Max(0, spoken.Length - 2)).FirstOrDefault(index => spoken[index] == "e" && said[index - 1] is [.., 'e'] && ReflexParser.PlacingVerbs.Contains(said[index - 1])
            && said[index + 1] is ['e', ..] && written.Contains(said[index + 1]));
        return echo == 0 ? this : this with { Text = string.Join(' ', [.. spoken[..echo], .. spoken[(echo + 1)..]]) };
    }

    private static readonly Regex MisheardFilling = new("^preenchi [oa] .+? com ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Cada acento pode vir numa letra só ou separado dela.</summary>
    private static readonly Regex MisheardDrawing = new(
        @"^(?:dizem|dizer|dizerem|disser|disserem|dizendo)(?: (?:é|e\u0301))? (uma?) (?=(?:seta|setinha|linha|c(?:í|i\u0301?)rculo|quadrado|ret(?:â|a\u0302)ngulo|tri(?:â|a\u0302)ngulo|estrela|cora(?:ç|c\u0327)(?:ã|a\u0303)o|caixa|bolinha|casa|casinha|carinha)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>O pedido que vem depois do nome do app. null se não começa por ele, que o reconhecedor também escreve "Rrazante".</summary>
    internal Reading? AfterTheName
    {
        get
        {
            var spoken = SplitAtSpaces(Text);
            var place = spoken is [var first, ..] && Greetings.Contains(Letters(first)) ? 1 : 0;
            if (spoken.Length <= place || !IsName(Letters(spoken[place]))) return null;
            return new(string.Join(' ', spoken[(place + 1)..]), Confidence);
        }
    }

    /// <summary>O reconhecedor daqui escreve "Rrazante" e "Razate". "Restante" é outra palavra.</summary>
    private static bool IsName(string word)
    {
        var single = word.StartsWith("rr") ? word[1..] : word;
        return EditDistance(single, "rasante") < ByLanguage(2, 3) || EditDistance(single, "razante") < 2;
    }

    private static readonly Worded Greetings = new(["o", "oi", "ei", "ola", "ok", "hei"], ["hey", "hi", "hello", "ok", "okay", "oh", "yo"]);
}

/// <summary>
/// A mesma fala em dois reconhecedores. O de frases entende melhor um pedido longo; o de ditado acerta mais os comandos
/// curtos e quase nunca tira palavra de um barulho.
/// </summary>
public sealed record Heard
{
    public Reading Sentence { get; }
    public Reading Dictation { get; }
    /// <summary>A pergunta que estava na tela quando isto foi dito. Pode ser a resposta dela ou outro assunto.</summary>
    internal PendingQuestion? Pending { get; init; }
    /// <summary>Se começou pelo nome do app. As leituras já vêm sem ele.</summary>
    public bool IsCalled { get; }

    public Heard(Reading sentence, Reading dictation)
    {
        (sentence, dictation) = (sentence.WithFieldName.WithOrder, dictation.WithFieldName.WithOrder);
        (sentence, dictation) = (sentence.WithoutEcho(dictation), dictation.WithoutEcho(sentence));
        Reading? sentenceRest = sentence.AfterTheName, dictationRest = dictation.AfterTheName;
        (sentence, dictation) = (sentenceRest ?? sentence, dictationRest ?? dictation);
        EnterKey?[] keys = sentence.Confidence == 1 && dictation.Confidence == 1 ? [null, null] : [EnterKey.In(sentence.Text), EnterKey.In(dictation.Text)];
        var isKey = keys.Any(key => key is { IsCertain: true });
        Sentence = WithKey(sentence, keys[0]);
        Dictation = WithKey(dictation, keys[1]);
        IsCalled = sentenceRest is not null || dictationRest is not null;

        Reading WithKey(Reading side, EnterKey? key) =>
            isKey && (key ?? keys.FirstOrDefault(known => known?.IsWhatWasLost(side.Text) == true)) is { } known ? side with { Text = known.Text } : side;
    }

    /// <summary>Um texto sem dúvida, como o que foi escrito.</summary>
    public Heard(string text) : this(new Reading(text), new Reading(text)) { }

    /// <summary>As leituras diferentes entre si, da melhor para a pior.</summary>
    public IReadOnlyList<Reading> Readings
    {
        get
        {
            if (AreEqual) return Sentence.Length == 0 ? [] : [new(Sentence.Text, Math.Max(Sentence.Confidence, Dictation.Confidence))];
            var isSentenceBetter = Math.Abs(Sentence.Span - Dictation.Span) < MissingWords
                ? Sentence.Confidence >= SureSentence || Sentence.Digits != "" && Sentence.Digits != Dictation.Digits
                : Sentence.Span > Dictation.Span;
            Reading[] both = isSentenceBetter ? [Sentence, Dictation] : [Dictation, Sentence];
            return [.. both.Where(reading => reading.Length > 0)];
        }
    }

    /// <summary>O que mais a fala pode ter sido, para a IA escolher.</summary>
    public string? OtherReading
    {
        get
        {
            var readings = Readings;
            var count = readings.Select(reading => reading.AsCount).OfType<string>().FirstOrDefault(count => !readings.Any(reading => Words(reading.Text).SequenceEqual(Words(count))));
            string[] others = [.. readings.Skip(1).Select(reading => reading.Text), .. new[] { count, OrEnter }.OfType<string>()];
            return others.Length == 0 ? null : string.Join('\n', others);
        }
    }

    internal string? OrEnter
    {
        get
        {
            var isWritten = Sentence.Confidence == 1 && Dictation.Confidence == 1;
            return Readings.Select(reading => EnterKey.In(reading.Text)).FirstOrDefault(key => key is { IsCertain: false } && (key.IsExact || !isWritten))?.Text;
        }
    }

    /// <summary>As que dá para obedecer direto. Uma leitura mais curta que a outra perdeu um pedaço, e segui-la faria meio pedido.</summary>
    internal IReadOnlyList<Reading> WholeReadings =>
        [.. Readings.Where(reading => Math.Max(Sentence.Span, Dictation.Span) - reading.Span < MissingWords).Select(reading => reading.WithDigitsFrom(reading == Sentence ? Dictation : Sentence))];

    /// <summary>Só um dos dois ouviu um "não". Ele se perde fácil, e sem ele o pedido vira o contrário.</summary>
    internal bool DisagreesOnNo => Readings.Select(reading => reading.HasNo).Distinct().Count() > 1;

    internal string? SafestText => (DisagreesOnNo ? Readings.FirstOrDefault(reading => reading.HasNo) : Readings.FirstOrDefault())?.Text;

    internal bool HasRestrictions => Readings.Any(reading => !new Restrictions([reading.Text]).IsEmpty);

    private static readonly Worded OtherKinds = new(["link", "links", "aba", "abas", "opcao", "opcoes", "menu", "menus"], ["link", "links", "tab", "tabs", "option", "options", "menu", "menus"]);

    internal bool MentionsAnotherKind => Readings.Any(reading => OtherKinds.Overlaps(Words(reading.Text)));

    internal bool AreEqual => Words(Sentence.Text).SequenceEqual(Words(Dictation.Text));

    private const int MissingWords = 2;
    /// <summary>Abaixo disto o reconhecedor de frases costuma ter trocado palavras, e o de ditado acerta mais.</summary>
    internal const double SureSentence = 0.85;

    /// <summary>Um dos dois reconhecedores ouviu, nas duas vezes, exatamente as mesmas palavras.</summary>
    internal bool SharesReading(Heard other) => Readings.Any(one => other.Readings.Any(another => Words(another.Text).SequenceEqual(Words(one.Text))));

    internal bool SaysTheSame(Heard other) =>
        Readings.Select(reading => string.Join(' ', Words(reading.Text))).SequenceEqual(other.Readings.Select(reading => string.Join(' ', Words(reading.Text))));

    /// <summary>
    /// "Bota quatro na quantidade não bota dois": sem a vírgula, que o reconhecedor perde, o modelo lia "e não dois". O mesmo
    /// verbo repetido depois do "não" mostra que é uma correção. "Clica em Salvar, não clica em Cancelar" pode ser um aviso e
    /// fica como foi dito.
    /// </summary>
    internal (string First, string Then)? Correction
    {
        get
        {
            foreach (var reading in Readings)
            {
                var spoken = SplitAtSpaces(reading.Text);
                var plain = spoken.Select(word => string.Concat(Words(word))).ToArray();
                if (plain is not [var verb, ..] || !ValueVerbs.Contains(verb)) continue;
                for (var no = 1; no + 2 < plain.Length; no++)
                    if (plain[no] == ByLanguage("nao", "no") && RepeatsVerb(plain, no + 1))
                        return (string.Join(' ', spoken[..no]), ByLanguage("não, ", "no, ") + $"{spoken[0].ToLowerInvariant()} {string.Join(' ', spoken[(no + 2)..])}");
            }
            return null;
        }
    }

    /// <summary>
    /// "Não, bota dois" às vezes vira "não vota dois" ou "não volta dois". Só de número para número: "bota no recado que ele não
    /// volta hoje" fica como foi dito.
    /// </summary>
    private static bool RepeatsVerb(string[] plain, int place)
    {
        static bool IsNumber(string word) => int.TryParse(word, out _) || ReflexParser.NumberWords.Contains(word);
        return plain[place] == plain[0]
            || plain[0] == "bota" && plain[place] is "vota" or "volta" && IsNumber(plain[1]) && IsNumber(plain[place + 1]);
    }

    private static readonly Worded ValueVerbs = new(
        ["bota", "poe", "coloca", "coloque", "escreve", "escreva", "muda", "troca", "deixa", "preenche", "marca", "escolhe"],
        ["put", "write", "enter", "set", "change", "choose", "select", "pick", "fill", "mark", "leave"]);
}

public sealed partial class ReflexParser
{
    /// <summary>Vários comandos diretos numa frase só, em ordem. Vazio quando não é o caso.</summary>
    public IReadOnlyList<Step> Sequence(Heard heard)
    {
        if (heard.DisagreesOnNo || heard.HasRestrictions) return [];
        IReadOnlyList<Step>[] each = [.. heard.WholeReadings.Select(reading => Sequence(reading.Text))];
        var steps = each.FirstOrDefault(steps => steps.Count > 0) ?? [];
        var isAgreed = each.All(other => other.Count == steps.Count && other.Zip(steps).All(pair => HaveSameValue(pair.First, pair.Second)));
        if (steps.Any(step => step is Step.Type) && !IsOnlyDictation(heard)) return [];
        if (each.Length < heard.Readings.Count && heard.WholeReadings.Any(reading => Pieces(reading.Text).Any(piece => FreeText(piece) is not null))) return [];
        return isAgreed || !steps.Any(step => step is Step.FillField) ? steps : [];
    }

    private IEnumerable<string> Dictations(Heard heard) => heard.WholeReadings.SelectMany(reading => Pieces(reading.Text)).Select(Dictated).OfType<string>();

    private bool IsOnlyDictation(Heard heard) => heard.OrEnter is null && Dictations(heard).All(text => IsOnlyText(text));

    private static bool HaveSameValue(Step one, Step other) => one is Step.FillField(var name, var text, _)
        ? other is Step.FillField(var otherName, var value, _) && name == otherName && Words(text).SequenceEqual(Words(value)) : other is not Step.FillField;

    /// <summary>Dá para fazer sem o modelo.</summary>
    public bool IsDirect(Heard heard) => Commands(heard).Count > 0 || Sequence(heard).Count > 0;

    /// <summary>
    /// Os comandos diretos que a fala pode ser. São dois quando as leituras discordam ("clica em celular", "clica em salvar"):
    /// vale o que der para fazer na tela.
    /// </summary>
    public IReadOnlyList<Step> Commands(Heard heard)
    {
        string[] orEnter = heard.OrEnter is { } other ? [other] : [];
        var steps = heard.WholeReadings.Select(reading => reading.Text).Concat(orEnter).Select(Parse).OfType<Step>().ToArray();
        // "Não salva" não pode virar "salva". Já parar, na dúvida, nunca faz mal.
        if (heard.DisagreesOnNo || heard.HasRestrictions) return Stops(steps) ? [new Step.Stop()] : [];
        if (steps.Any(step => step is Step.FillField)) return AgreedField(heard) is { } field ? [field] : [];
        if (steps.Any(step => step is Step.Type) && !IsOnlyDictation(heard)) return [];
        return steps is [var first, var second] && first == second ? [first] : steps;
    }

    /// <summary>
    /// Um valor errado entra no campo sem ninguém notar: ele só vai direto se os dois ouviram o mesmo, ou se o único que ouviu
    /// tem certeza.
    /// </summary>
    private Step? AgreedField(Heard heard)
    {
        var whole = heard.WholeReadings;
        if (whole is not [var one, var two])
            return whole is [var only, ..] && (heard.AreEqual || whole.Any(reading => reading.Confidence >= Heard.SureSentence)) ? Parse(only.Text) : null;
        return Parse(RestoringStart(one.Text, two.Text)) is Step.FillField first && Parse(RestoringStart(two.Text, one.Text)) is Step.FillField second
            && first.Name == second.Name && Words(first.Text).SequenceEqual(Words(second.Text))
            ? first with { Replaces = first.Replaces || second.Replaces } : null;
    }

    /// <summary>"Coloca Ana" soa "coloca na": o fim de uma palavra engole a primeira letra da outra. Vale o reconhecedor que a ouviu.</summary>
    private static string RestoringStart(string text, string from)
    {
        string[] spoken = text.Split(' ', StringSplitOptions.RemoveEmptyEntries), others = from.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (spoken.Length != others.Length) return text;
        for (var index = 1; index < spoken.Length; index++)
        {
            var whole = Letters(others[index]);
            if (whole != "" && Letters(spoken[index]) == whole[1..] && Letters(spoken[index - 1]).EndsWith(whole[0])) spoken[index] = others[index];
        }
        return string.Join(' ', spoken);
    }

    /// <summary>Se a fala pode ser "para", "cancela" ou outra que interrompe.</summary>
    internal bool Stops(Heard heard) => Stops(Commands(heard));

    private static bool Stops(IReadOnlyList<Step> steps) => steps.Any(step => step is Step.Stop);
}
