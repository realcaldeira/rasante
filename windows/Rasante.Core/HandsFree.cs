using System.Text.RegularExpressions;

namespace Rasante.Core;

/// <summary>
/// Separa voz de ruído de fundo pelo volume, aprendendo o ruído da sala. Supõe uma sala quieta até ouvir o contrário,
/// senão a primeira palavra passaria por ruído.
/// </summary>
public sealed class VoiceMeter
{
    private const double Margin = 12;
    private const double FaintestVoice = -55;
    private const double QuietRoom = -65;
    /// <summary>Com a frase já começada, uma sílaba fraca ainda é voz. Sem isto, quem fala baixo é cortado no meio.</summary>
    private const double MarginWhileSpeaking = 6;
    private const double FaintestWhileSpeaking = -62;
    private static readonly TimeSpan SpeechMemory = TimeSpan.FromMilliseconds(300);
    /// <summary>O ruído aprendido desce na hora e sobe devagar: as quedas entre as sílabas o seguram durante a fala. Em decibéis por segundo.</summary>
    private const double Rise = 3;
    /// <summary>Clique de teclado e estalo duram menos que isto.</summary>
    private static readonly TimeSpan ShortestVoice = TimeSpan.FromMilliseconds(80);

    private double noise = QuietRoom;
    private TimeSpan loudFor;
    private TimeSpan sinceVoice = SpeechMemory;

    public bool IsVoice(double decibels, TimeSpan lasting)
    {
        noise = Math.Max(QuietRoom, Math.Min(decibels, noise + Rise * lasting.TotalSeconds));
        var isSpeaking = sinceVoice < SpeechMemory;
        var isLoud = isSpeaking ? decibels > Math.Max(noise + MarginWhileSpeaking, FaintestWhileSpeaking)
            : decibels > Math.Max(noise + Margin, FaintestVoice);
        loudFor = isLoud ? loudFor + lasting : TimeSpan.Zero;
        var isVoice = loudFor >= ShortestVoice;
        sinceVoice = isVoice ? TimeSpan.Zero : sinceVoice + lasting;
        return isVoice;
    }
}

/// <summary>Decide quando uma frase acabou, pelo silêncio no som. As palavras chegam em blocos atrasados e não servem para isso.</summary>
/// <param name="neededPause">Quanto silêncio encerra o que foi ouvido, ou null se aquilo não foi fala.</param>
public sealed class PauseDetector(Func<Heard, TimeSpan?> neededPause)
{
    internal static readonly TimeSpan SettlingPause = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan LongestPause = TimeSpan.FromMilliseconds(800);
    /// <summary>Depois de uma frase que não vale, a próxima já pode começar.</summary>
    private static readonly TimeSpan DroppedPause = TimeSpan.FromMilliseconds(500);
    /// <summary>Quem espera o "Pode falar" não começa antes disto.</summary>
    private static readonly TimeSpan QuickestStart = TimeSpan.FromMilliseconds(500);

    public enum Move
    {
        /// <summary>Pedir ao reconhecedor o texto de tudo que já foi dito.</summary>
        Settle,
        /// <summary>A frase talvez tenha acabado: dá para adiantar o que não tem efeito. Sai uma vez por pausa.</summary>
        MayHaveEnded,
        Finish,
        /// <summary>Era só barulho, ou uma frase esquecida.</summary>
        Discard,
        /// <summary>A voz já vinha no primeiro som: falta o começo da frase, e o resto sozinho pode dizer o contrário.</summary>
        LostStart,
    }

    private enum Text { Partial, Settling, Settled, Announced }

    private TimeSpan? lastVoice;
    private Text state = Text.Partial;
    private TimeSpan? soundSince;
    private bool isForgotten;
    private bool lacksStart;

    public Heard Heard { get; private set; } = new("");
    /// <summary>A frase que está sendo dita não será entregue.</summary>
    public bool IsDropped => isForgotten || lacksStart;
    public bool IsQuiet => lastVoice is null;

    /// <summary>O microfone abriu agora. Voz que já vem no primeiro som é de uma frase que começou antes dele.</summary>
    public void SoundBegan(TimeSpan time) => soundSince = time;

    public void Voice(TimeSpan time)
    {
        if (IsQuiet && soundSince is { } since) lacksStart = time - since < QuickestStart;
        lastVoice = time;
        state = Text.Partial;
    }

    /// <summary>Tudo que foi dito até upTo. Se a voz voltou depois disso, falta o fim, e não vale.</summary>
    public void DidSettle(Heard heard, TimeSpan upTo)
    {
        if (state != Text.Settling || lastVoice is not { } last || last > upTo) return;
        state = Text.Settled;
        Heard = heard;
    }

    /// <summary>Esquece a frase que está sendo dita, inteira: quem aperta Esc no meio não quer nem o começo nem o resto.</summary>
    public void Forget() => isForgotten = !IsQuiet;

    public Move? Next(TimeSpan time)
    {
        if (lastVoice is not { } last) return null;
        var silence = time - last;
        switch (state)
        {
            case Text.Settling: return null;
            case Text.Partial:
                if (silence < SettlingPause) return null;
                state = Text.Settling;
                return Move.Settle;
            default:
                if (isForgotten) return silence >= DroppedPause ? Move.Discard : null;
                if (neededPause(Heard) is not { } needed) return silence >= LongestPause ? Move.Discard : null;
                if (lacksStart) return silence >= DroppedPause ? Move.LostStart : null;
                if (silence >= needed) return Move.Finish;
                if (state != Text.Settled) return null;
                state = Text.Announced;
                return Move.MayHaveEnded;
        }
    }

    public void Reset()
    {
        lastVoice = null;
        state = Text.Partial;
        Heard = new("");
        isForgotten = false;
        lacksStart = false;
    }
}

public static class HandsFree
{
    /// <summary>
    /// A resposta falada a uma pergunta, quando ela é a frase inteira. "Pode fazer" e "confirma" não autorizam nada: são o que
    /// sobra de "não pode fazer" quando o reconhecedor perde o "não".
    /// </summary>
    public static bool? SpokenAnswer(Heard heard, string question = "")
    {
        if (heard.WholeReadings.Any(reading => Refusals.Contains(string.Join(' ', Words(reading.Text))))) return false;
        var isYes = heard.Readings.Select(reading => Words(reading.Text)).All(said => !IsEnglish && said is ["claro", "que", "sim"] || Agrees(said, question));
        // Uma batida na mesa ou um "assim" às vezes viram "sim": ele só vale com certeza e sem outra leitura.
        return isYes && heard.Readings.Any(reading => reading.Confidence >= 0.7) ? true : null;
    }

    private static bool Agrees(string[] said, string question)
    {
        var asked = question.Split('?')[0];
        string[] opening = [.. said.TakeWhile(YesWords.Contains)], closing = Assents.Overlaps(Words(asked)) ? [] : [.. said.Reverse().TakeWhile(YesWords.Contains)];
        if (!Assents.Overlaps(opening) && !Assents.Overlaps(closing)) return false;
        if (said.Skip(opening.Length).SkipLast(closing.Length).ToArray() is not [var verb, .. var rest] repeated) return true;
        return !ChangesOfMind.Overlaps(repeated) && ActStarts.Matches(asked).Any(start =>
            Words(asked[(start.Index + start.Length)..]).SkipWhile(YesWords.Contains).ToArray() is [var first, .. var others] && IsOrder(verb, first) && others.Take(rest.Length).SequenceEqual(rest));
    }

    private static bool IsOrder(string word, string verb)
    {
        if (IsEnglish || word == verb || !verb.EndsWith('r')) return word == verb;
        var root = verb[..^2];
        return word == root + "a" || word == root + "e" || word == root + "ue" || word == root + "i" && root is [.., 'a' or 'e' or 'o' or 'u'];
    }

    public static bool SoundsLikeStop(Heard heard) => heard.Readings.Any(reading =>
    {
        var said = Words(reading.Text);
        if (said is [var first, _, ..] && BeforeAStop.Contains(first)) said = said[1..];
        if (said is [_, .., var last] && AfterAStop.Contains(last)) said = said[..^1];
        return said.Length is >= 1 and <= 3 && said.All(StopSounds.Contains);
    });

    private static readonly Worded StopSounds = new(
    [
        "par", "para", "paraes", "parai", "paras", "parasi", "pare", "parece", "parei", "parem", "paris", "paro", "parou", "pra",
        "chegam", "pada", "pana", "param", "parane", "parange", "parapare", "parari", "parase", "pareze", "pari",
        "пада", "пара", "параді", "паражь", "параи", "парась", "паре", "пари", "париж", "пару",
    ],
    [
        "stop", "stops", "stopped", "stopping", "stopp",
    ]);
    private static readonly Worded BeforeAStop = new(["a", "ah", "ai", "ei", "e", "o", "oh"], ["oh", "hey", "ah", "no", "just", "please", "and", "ok", "okay"]);
    private static readonly Worded AfterAStop = new(["ai", "ir", "ja"], ["now", "it", "that", "please", "there"]);
    private static readonly Regex ActStarts = new("“|Posso |dizer |^(?=Executar)|May I |mean |^(?=Run)", RegexOptions.CultureInvariant);
    private static readonly Worded Assents = new(["sim"], ["yes", "yeah", "yep"]);
    private static readonly Worded YesWords = new(["sim", "pode", "fazer", "confirmo", "claro"], ["yes", "yeah", "yep", "sure", "please", "go", "ahead", "do", "it", "okay", "ok", "confirm"]);
    private static readonly Worded ChangesOfMind = new(
    [
        "aguarda", "aguarde", "ainda", "amanha", "calma", "cancela", "cancelar", "cancele", "chega", "deixa", "deixe", "depois", "desiste", "espera", "esperar", "espere", "esquece", "logo", "mas", "nao", "nem", "nunca",
        "para", "parar", "pare", "pera", "perai", "porem", "tarde", "volta",
    ],
    [
        "wait", "hold", "hang", "later", "tomorrow", "cancel", "stop", "never", "not", "no", "don", "t", "dont", "but", "forget", "back", "leave", "actually", "instead", "yet", "nevermind",
        "except", "unless",
    ]);
    private static readonly Worded Refusals = new(
    [
        "nao", "nao faz", "nao faca", "nao pode", "nao pode fazer", "nao confirma", "nao confirmo", "nao quero", "agora nao",
        "cancela", "cancelar", "para", "pare",
    ],
    [
        "no", "nope", "nah", "no thanks", "no thank you", "no don t", "don t", "don t do it", "don t do that", "do not", "do not do it", "no way", "not now", "not yet", "no not now",
        "cancel", "stop", "never mind", "nevermind",
    ]);
}

public enum Moment { Idle, Working, Asking }

public sealed partial class ReflexParser
{
    /// <summary>
    /// Quanto silêncio encerra a frase, ou null se era só barulho. Um comando inteiro quase não espera; o resto precisa
    /// de folga para respirar no meio.
    /// </summary>
    /// <param name="labels">O que está escrito na tela.</param>
    public TimeSpan? NeededPause(Heard heard, Pace pace, IReadOnlyList<string>? labels = null, Moment moment = Moment.Idle)
    {
        if (moment == Moment.Working && HandsFree.SoundsLikeStop(heard)) return TimeSpan.FromMilliseconds(200);
        if (NeededPause(heard, labels) is not { } pause) return moment == Moment.Asking && heard.Readings.Count > 0 ? TimeSpan.FromMilliseconds(500) : null;
        if (moment != Moment.Asking && pause < PlacePause && heard.Readings.Any(reading => IsOnlyAPlace(reading.Text))) pause = PlacePause;
        return Stops(heard) || SpokenControls.In(heard) is not null ? pause : pause + pace.ExtraPause();
    }

    private static readonly TimeSpan PlacePause = TimeSpan.FromMilliseconds(1000);

    public TimeSpan? NeededPause(Heard heard, IReadOnlyList<string>? labels = null)
    {
        if (SpokenControls.In(heard) is not null) return TimeSpan.FromMilliseconds(300);
        // Com vários pedidos numa frase, quem diz se ela acabou é o último.
        Reading sentence = Last(heard.Sentence), dictation = Last(heard.Dictation);
        if (sentence == heard.Sentence && dictation == heard.Dictation) return PauseAfter(heard, labels ?? []);
        return PauseAfter(new(sentence, dictation), labels ?? []) ?? TimeSpan.FromMilliseconds(600);

        Reading Last(Reading side) => Pieces(side.Text) is [_, .., var last] ? side with { Text = last } : side;
    }

    private TimeSpan? PauseAfter(Heard heard, IReadOnlyList<string> labels)
    {
        int? milliseconds;
        var commands = Commands(heard);
        // Um dos dois ouviu a frase parar no meio, como em "abre as notas e".
        if (commands is [not Step.Stop, ..] && heard.WholeReadings.Any(reading => IsUnfinished(reading.Text))) milliseconds = 600;
        else milliseconds = commands.FirstOrDefault() switch
        {
            Step.Scroll when heard.WholeReadings.All(reading => LacksASide(reading.Text)) => 500,
            Step.OpenApp or Step.Scroll or Step.Stop => 200,
            Step.Key or Step.Clear or Step.StopWatching => 300,
            Step.Click or Step.Choose => commands.Any(step => IsComplete(step, labels)) || IsWholeNaming(heard, labels) ? 200 : 500,
            // O nome do campo no fim fecha a frase. O valor no fim ainda pode continuar: "com João… Souza".
            Step.FillField(var name, var text, _) when labels.Any(label => IsNamed(label, name)) => heard.Readings.Any(reading => EndsWith(reading.Text, text)) ? 500 : 200,
            Step.FillField => 600,
            not null => 800,
            null when HandsFree.SpokenAnswer(heard) is not null => 500,
            null when !IsSpeech(heard) => null,
            null when IsWholeNaming(heard, labels) => 200,
            // Se a frase continuar depois disto, o resto entra no mesmo pedido.
            null => heard.Readings is [var best, ..] && IsUnfinished(best.Text) ? 1000 : 600,
        };
        return milliseconds is { } needed ? TimeSpan.FromMilliseconds(needed) : null;

        static bool EndsWith(string said, string text) => Words(text) is var wanted && Words(said).TakeLast(wanted.Length).SequenceEqual(wanted);
    }

    private static bool IsNamed(string label, string name) => Words(label).SequenceEqual(Words(name));

    /// <summary>Só com o modelo: não é um comando direto, ou é um que esta tela não tem como atender. Sem labels, na dúvida, é direto.</summary>
    internal bool NeedsModel(Heard heard, IReadOnlyList<string>? labels = null)
    {
        if (Sequence(heard).Count > 0 || Naming.OnlyPlace(Namings(heard), labels ?? []) is not null) return false;
        var steps = Commands(heard);
        if (steps.Count == 0) return true;
        if (labels is null or [] || !steps[0].NeedsScreen) return false;
        return !steps.Any(step => step switch
        {
            Step.Click(var name) => labels.Any(label => Holds(Words(label), Words(name)) || Labels(name).Any(said => IsNamed(label, said))),
            Step.Choose(var name) => labels.Any(label => Labels(name).Any(said => IsNamed(label, said))),
            Step.FillField(var name, _, _) => labels.Any(label => IsNamed(label, name)),
            _ => true,
        });
    }

    private bool IsWholeNaming(Heard heard, IReadOnlyList<string> labels) => Naming.OnlyPlace(Namings(heard), labels) is { } place
        && !heard.WholeReadings.Any(reading => IsUnfinished(reading.Text)) && IsComplete(new Step.Click(labels[place]), labels);

    /// <summary>O nome do botão já está inteiro: é o único na tela que começa com essas palavras.</summary>
    internal static bool IsComplete(Step step, IReadOnlyList<string> labels)
    {
        if (step is Step.FillField(var field, _, _)) return labels.Count(label => IsNamed(label, field)) == 1;
        if (step.AsClick is not Step.Click(var said)) return false;
        return Labels(said).Select(Words).Any(wanted =>
            labels.Select(Words).Where(label => label.Take(wanted.Length).SequenceEqual(wanted)).ToArray() is [var only] && only.Length == wanted.Length);
    }

    /// <summary>De chiados e batidas, o reconhecedor de frases tira uma ou duas palavras soltas, e o de ditado quase nunca tira nada.</summary>
    private static bool IsSpeech(Heard heard)
    {
        var length = Math.Max(heard.Sentence.Length, heard.Dictation.Length);
        return length > 2 || length > 0 && (heard.AreEqual || heard.Dictation.Confidence >= 0.6);
    }
}

/// <summary>Quanto tempo a mais esperar depois que você para de falar.</summary>
public enum Pace { Quick, Relaxed, Calm }

internal static class PaceTime
{
    public static TimeSpan ExtraPause(this Pace pace) => TimeSpan.FromMilliseconds(pace switch { Pace.Quick => 0, Pace.Relaxed => 300, _ => 700 });
}
