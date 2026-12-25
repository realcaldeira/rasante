using System.Runtime.CompilerServices;

namespace Rasante.Core;

public sealed class BrainRequest(string utterance, Snapshot snapshot, IReadOnlyList<string> history, string? otherReading = null, int failures = 0,
    IReadOnlyList<string>? later = null, IReadOnlyList<string>? recent = null, PendingQuestion? pending = null, int screens = 0, bool isInDoubt = false, bool hasPageToFinish = false, string? claim = null,
    IReadOnlyList<string>? earlier = null, IReadOnlyList<ScreenPhoto>? photos = null, IReadOnlyList<Frame>? frames = null, Pointer? pointer = null,
    IReadOnlyList<Sketch>? drawn = null, Watch? watching = null, string? left = null, string? otherLeft = null)
{
    public string Utterance { get; } = utterance.WithLostComma(snapshot);
    /// <summary>Como o outro reconhecedor entendeu a mesma fala, quando os dois discordam.</summary>
    public string? OtherReading { get; } = otherReading?.WithLostComma(snapshot);
    public Snapshot Snapshot { get; } = snapshot;
    /// <summary>O que já foi feito neste pedido, em ordem.</summary>
    public IReadOnlyList<string> History { get; } = history;
    public string? Left { get; } = left?.WithLostComma(snapshot);
    public string? OtherLeft { get; } = otherLeft?.WithLostComma(snapshot);
    /// <summary>Quantas vezes a tela não era a que o plano supunha.</summary>
    public int Failures { get; } = failures;
    /// <summary>Por quantas telas este pedido já passou, mexendo em cada uma.</summary>
    public int Screens { get; } = screens;
    public bool IsInDoubt { get; private set; } = isInDoubt;
    public bool HasPageToFinish { get; } = hasPageToFinish;
    /// <summary>O que ele acabou de dizer que terminou, para conferir antes de você ouvir.</summary>
    public string? Claim { get; } = claim;
    /// <summary>O que foi dito depois, com o pedido já em andamento.</summary>
    public IReadOnlyList<string> Later { get; } = [.. (later ?? []).Select(said => said.WithLostComma(snapshot))];
    /// <summary>Os últimos pedidos e como terminaram.</summary>
    public IReadOnlyList<string> Recent { get; } = recent ?? [];
    /// <summary>O que tinha sido perguntado antes disto.</summary>
    public PendingQuestion? Pending { get; } = pending;
    /// <summary>O que foi lido nas telas anteriores deste pedido e já não está à vista.</summary>
    public IReadOnlyList<string> Earlier { get; } = earlier ?? [];
    /// <summary>Uma foto de cada tela. Quase sempre vazio: só vai quando o pedido precisa.</summary>
    public IReadOnlyList<ScreenPhoto> Photos { get; private set; } = photos ?? [];
    /// <summary>O que se passou na tela um pouco antes delas, da mais antiga à mais nova.</summary>
    public IReadOnlyList<Frame> Frames { get; private set; } = frames ?? [];
    /// <summary>Onde o mouse está, quando se falou em "isso" ou "aqui".</summary>
    public Pointer? Pointer { get; } = pointer;
    /// <summary>O que já está desenhado por cima da tela.</summary>
    public IReadOnlyList<Sketch> Drawn { get; } = drawn ?? [];
    /// <summary>O que está sendo vigiado. Nesse caso, só se quer saber se já aconteceu.</summary>
    public Watch? Watching { get; } = watching;

    internal BrainRequest InDoubt()
    {
        var copy = (BrainRequest)MemberwiseClone();
        copy.IsInDoubt = true;
        return copy;
    }

    internal BrainRequest InThousandths()
    {
        var copy = (BrainRequest)MemberwiseClone();
        copy.Photos = [.. Photos.Select(photo => photo.InThousandths)];
        copy.Frames = [.. Frames.Select(frame => frame with { Photo = frame.Photo.InThousandths })];
        return copy;
    }
}

public interface IBrain
{
    /// <summary>
    /// Começa a pedir já na chamada, antes da primeira leitura: o pedido adiantado depende disso. Para quando quem lê vai
    /// embora ou quando cancel é acionado.
    /// </summary>
    IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default);
}

public interface ICompanion
{
    Task<bool> Confirm(string question, CancellationToken cancel = default);
    /// <summary>O que está acontecendo agora, para a tela não ficar muda num pedido longo.</summary>
    Task Tell(string progress) => Task.CompletedTask;
    /// <summary>Uma foto da tela vai para o modelo agora.</summary>
    Task Saw() => Task.CompletedTask;
    /// <summary>Numa aula, o próximo passo é da pessoa.</summary>
    Task YourTurn() => Task.CompletedTask;
    Task StopWatching() => Task.CompletedTask;
    Task Paused() => Task.CompletedTask;
}

/// <summary>O que você vai dizendo com um pedido em andamento. O plano para no passo em que está e é refeito com isto.</summary>
public sealed class FollowUps
{
    private readonly Lock guard = new();
    private List<Heard> waiting = [];
    private bool isHolding, hasPaused, isNewPause;

    public bool IsPaused { get { lock (guard) return isHolding; } }
    internal bool HasPaused { get { lock (guard) return hasPaused; } }
    public void Pause() { lock (guard) isHolding = hasPaused = isNewPause = true; }
    internal void Hold() { lock (guard) isHolding = true; }
    public void Resume() { lock (guard) isHolding = false; }

    internal bool TakePause()
    {
        lock (guard)
        {
            var isNew = isNewPause;
            isNewPause = false;
            return isNew;
        }
    }

    public bool IsEmpty { get { lock (guard) return waiting.Count == 0; } }
    internal bool IsQuiet => IsEmpty && !IsPaused;

    public void Add(Heard heard) { lock (guard) waiting.Add(heard); }

    internal IReadOnlyList<Heard> Take()
    {
        lock (guard)
        {
            var taken = waiting;
            waiting = [];
            return taken;
        }
    }
}

public abstract record Outcome
{
    public sealed record Done(string Summary) : Outcome;
    public sealed record Asked(string Question) : Outcome;
    public sealed record Declined : Outcome;
    public sealed record Ignored : Outcome;
    public sealed record Blocked : Outcome;
    public sealed record Cancelled : Outcome;
    public sealed record Failed(string Reason) : Outcome;
    /// <summary>Fica de olho na tela, e o pedido acaba aqui.</summary>
    public sealed record Watching(Watch Watch) : Outcome;

    /// <summary>O tipo do resultado, sem o texto: pode ir para o registro do sistema.</summary>
    public string Kind => Log.KindOf(this);
}

/// <summary>Como terminou uma vigia.</summary>
public abstract record WatchEnding
{
    public sealed record Happened(string News) : WatchEnding;
    public sealed record Failed(string Reason) : WatchEnding;
    public sealed record Expired : WatchEnding;
    public sealed record Stopped : WatchEnding;
}

/// <param name="patience">Quanto esperar um app reagir a um passo.</param>
public sealed partial class Engine(ReflexParser parser, IHands hands, IBrain brain, ICompanion companion, TimeSpan? patience = null)
{
    /// <summary>Uma tarefa longa passa por muitas telas. O que a encerra antes são as tentativas que não dão certo.</summary>
    public const int MaxRounds = 40;
    internal const int MaxFailures = 10;
    internal const int MostDrops = 2;
    private const int MostMoves = 2;
    private static readonly TimeSpan WatchPause = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan LookInterval = TimeSpan.FromMilliseconds(36);
    private static readonly TimeSpan ShortestRest = TimeSpan.FromMilliseconds(6);
    /// <summary>Olhar sem fazer nada custa uns dois segundos. Na segunda vez seguida entra o modelo mais forte, e nesta ele pergunta.</summary>
    internal const int MaxIdleLooks = 4;
    /// <summary>Cliques seguidos numa resposta só, antes de perguntar se é isso mesmo.</summary>
    internal const int ManyClicks = 20;
    /// <summary>Quantas vezes ele confere uma tarefa longa antes de dizer que terminou.</summary>
    internal const int MostChecks = 2;
    /// <summary>Cliques pela foto sem efeito nenhum, antes de contar a você.</summary>
    private const int MostMisses = 2;
    /// <summary>Quantas vezes ele pode olhar mais de perto ou filmar num pedido só.</summary>
    private const int MostPeeks = 4;
    private const int MostCloseLooks = 3;
    /// <summary>Quanto esperar a pessoa fazer um passo da aula.</summary>
    private static readonly TimeSpan LongestTurn = TimeSpan.FromSeconds(180);
    /// <summary>Depois disto, ninguém mais lembra do que pediu para vigiar.</summary>
    private static readonly TimeSpan LongestWatch = TimeSpan.FromHours(2);
    private const int MostStumbles = 5;
    internal const int SameFailures = 3;
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(600);
    private static readonly TimeSpan LongestSeek = TimeSpan.FromSeconds(20);
    private const string IdleLook = "falhou: olhar de novo sem fazer nada. Role a tela, use um atalho ou pergunte.";
    private const string IdleSight = "falhou: pedir a foto. As fotos de agora já estão aqui: aponte nelas com at";
    private static string SightQuestion => Tr("Para isso eu preciso ver a tela. Posso? Uma foto dela vai para a IA só em pedidos assim.", "I need to see the screen for that. May I? A picture of it goes to the AI only for requests like this one.");
    /// <summary>Sem "falhou": salvar ou tocar um vídeo também pode não mudar nada do que se lê na tela.</summary>
    private const string Filmed = "já filmei: as fotos seguidas estão aqui, da mais antiga para a de agora. Compare o lugar das coisas nelas e responda com done, sem filmar de novo";
    private const string Unseen = ": nada mudou na tela. Se o lugar certo é outro, clique nele. Se era esse mesmo e não falta nada do pedido, termine com done e diga que não viu mudança, sem repetir";
    private const string MayBeWrong = "Se não era isso, corrija";
    private const int LongestSight = 400;
    private const string NoChange = "a tela não mudou depois disso. Se era para abrir ou trocar algo, tente outro caminho, sem repetir. Se foi um botão como Salvar, nada mostra que gravou: confira abrindo o item de novo, se isso for um ou dois cliques, e salve outra vez só se não gravou. Se não der para conferir assim, termine com done, sem perguntar";

    private readonly IHands hands = MeasuredHands.Of(hands);
    private readonly IBrain brain = MeasuredBrain.Of(brain);
    private readonly SafetyPolicy policy = new();
    private readonly TimeSpan patience = patience ?? TimeSpan.FromMilliseconds(600);
    /// <summary>Se a frase ainda está sendo dita.</summary>
    private bool IsEarly { get; init; }

    /// <summary>
    /// O primeiro pedido ao modelo, feito antes de se saber se a frase acabou. Nenhum passo dele roda antes do Run. No Swift,
    /// soltar o objeto desfaz o pedido; aqui, quem o larga chama Dispose. Entregue ao Run, é ele quem chama.
    /// </summary>
    public sealed class EarlyRequest : IDisposable
    {
        private readonly CancellationTokenSource stop = new();
        internal Heard Heard { get; }
        internal Task<Plan?> Plan { get; }

        internal EarlyRequest(Heard heard, Func<CancellationToken, Task<Plan?>> ask)
        {
            Heard = heard;
            Plan = ask(stop.Token);
        }

        public void Dispose() => stop.Cancel();
    }

    /// <summary>
    /// Os pedidos de uma frase comprida que já fecharam, feitos enquanto o resto dela ainda está sendo dito: um por vez, na
    /// ordem, e parando no primeiro que não der ou que precise de uma pergunta.
    /// </summary>
    public sealed class HeadStart
    {
        private readonly CancellationTokenSource stop = new();
        private readonly Task<Progress> work;
        /// <summary>O que já foi entregue para fazer.</summary>
        internal IReadOnlyList<Heard> Handed { get; }
        internal string Typed { get; }

        internal HeadStart(IReadOnlyList<Heard> handed, string typed, Func<CancellationToken, Task<Progress>> perform)
        {
            (Handed, Typed) = (handed, typed);
            work = perform(stop.Token);
        }

        public void Cancel() => stop.Cancel();

        /// <summary>Espera o que foi entregue terminar. Quem desiste de esperar também o interrompe.</summary>
        public async Task<Progress> Finished(CancellationToken cancel = default)
        {
            using var _ = cancel.Register(Cancel);
            return await work;
        }
    }

    public sealed record Progress
    {
        internal IReadOnlyList<Heard> Done { get; init; } = [];
        /// <summary>O que já foi digitado do ditado que ainda está sendo dito.</summary>
        internal string Typed { get; init; } = "";
        internal IReadOnlyList<string> History { get; init; } = [];
        internal Snapshot? Before { get; init => (field, HasSettled) = (value, false); }
        internal bool IsHeld { get; init; }
        internal IReadOnlyList<Snapshot> Seen { get; init; } = [];
        internal int Screens { get; init; }
        internal Snapshot? Home { get; init; }
        internal bool IsAway { get; init; }
        internal OpenEnd OpenEnd { get; init; } = new();

        internal IReadOnlyList<Snapshot> Passed => [.. new[] { Home, Before }.OfType<Snapshot>(), .. Seen];

        internal bool HasSettled { get; init; }
        internal bool IsReady => History.Count == 0 || HasSettled;

        internal Progress Hearing(Snapshot screen)
        {
            var (next, refusal) = OpenEnd.Listen(screen, Passed, History);
            return refusal is var (line, told) ? this with { OpenEnd = next, History = [.. History.Take(line), told, .. History.Skip(line + 1)], IsHeld = true } : this with { OpenEnd = next };
        }

        internal Progress Leaving(Snapshot? screen) => this with { Home = IsAway ? Home : Home ?? screen, IsAway = true, Before = screen ?? Before };
    }

    /// <summary>
    /// Entrega o que fechou desde previous. Devolve o próprio previous se não houver nada novo, e null se nada começou ainda.
    /// Quando devolve uma largada nova, early passa a ser dela, que o desfaz quando não precisar mais.
    /// </summary>
    /// <param name="early">O plano pedido na última pausa.</param>
    /// <param name="hasPaused">A pessoa parou um instante, e o ditado até aqui já pode ser digitado.</param>
    public HeadStart? HeadStartOn(Heard heard, HeadStart? previous = null, EarlyRequest? early = null, bool hasPaused = false, IReadOnlyList<string>? recent = null)
    {
        // Um "não" muda o que veio antes dele, então só a frase inteira decide.
        if (!IsSettled(heard) || parser.Rest(heard, previous?.Handed ?? []) is not { } rest) return previous;
        var current = previous;
        var usesEarly = false;
        if (previous is null or { Typed: "" })
            while (parser.FirstClosedPiece(rest) is { } piece && parser.Rest(rest, [piece]) is { } next)
            {
                var plan = early is not null && early.Heard.SharesReading(piece) ? early : null;
                usesEarly |= plan is not null;
                current = Hand(piece, "", current, plan, (progress, cancel) => Perform(piece, progress, plan, recent ?? [], cancel));
                rest = next;
            }
        if (hasPaused && parser.TextToType(rest, current?.Typed ?? "", hasEnded: false) is ({ Length: > 0 } text, _))
            current = Hand(null, (current?.Typed ?? "") + text, current, null, async (progress, cancel) =>
                await EndsInAField(rest, progress.IsReady, progress.Before, cancel) ? null : await Type(text, progress, cancel));
        if (current != previous && !usesEarly) early?.Dispose();
        return current;
    }

    private static bool IsSettled(Heard heard) =>
        !heard.Readings.Any(reading => reading.HasNo) && !heard.HasRestrictions && !heard.Readings.Any(reading => ReflexParser.WaitsForSomething(Words(reading.Text)));

    private static readonly Worded Reordering = new(["antes", "primeiro"], ["before", "first"]);

    private HeadStart? LocalStart(Heard heard, FollowUps followUps)
    {
        if (heard.Pending is not null || parser.Chase(heard) is not null || !IsSettled(heard) || heard.Readings.Any(reading => Reordering.Overlaps(Words(reading.Text)))) return null;
        HeadStart? current = null;
        var rest = heard;
        while (parser.FirstClosedPiece(rest) is { } piece && parser.Rest(rest, [piece]) is { Readings.Count: > 0 } next)
        {
            current = Hand(piece, "", current, null, async (progress, cancel) =>
            {
                await WaitOut(followUps, cancel);
                return followUps.IsEmpty && await ReadingOf(piece, progress, null, cancel) is PieceReading.Direct(var step, var screen) && followUps.IsQuiet
                    ? await Take(step, piece, screen, progress, cancel) : null;
            });
            rest = next;
        }
        return current;
    }

    private static HeadStart Hand(Heard? piece, string typed, HeadStart? previous, EarlyRequest? plan, Func<Progress, CancellationToken, Task<Progress?>> perform) =>
        new(piece is null ? previous?.Handed ?? [] : [.. previous?.Handed ?? [], piece], typed, async cancel =>
        {
            // Só começa depois que quem chamou terminar, como a Task do Swift: ele ainda vai guardar esta largada.
            await Task.Yield();
            var progress = previous is null ? new Progress() : await previous.Finished(cancel);
            try
            {
                if (progress.IsHeld || cancel.IsCancellationRequested) return progress;
                return await perform(progress, cancel) ?? progress with { IsHeld = true };
            }
            catch { return progress with { IsHeld = true }; }
            finally { plan?.Dispose(); }
        });

    /// <summary>Ninguém responde a uma pergunta no meio da própria frase: o que precisar de uma espera a frase inteira.</summary>
    private sealed class QuietCompanion(ICompanion companion) : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
        public Task Tell(string progress) => companion.Tell(progress);
        public Task Saw() => companion.Saw();
        public Task StopWatching() => companion.StopWatching();
        public Task Paused() => companion.Paused();
    }

    private Engine Quiet => new(parser, hands, brain, new QuietCompanion(companion), patience) { IsEarly = true };

    private async Task<Progress?> Perform(Heard piece, Progress progress, EarlyRequest? early, IReadOnlyList<string> recent, CancellationToken cancel) =>
        await ReadingOf(piece, progress, early, cancel) switch
        {
            PieceReading.Direct(var step, var screen) => await Take(step, piece, screen, progress, cancel),
            PieceReading.ForTheModel => await Ask(piece, progress, early, recent, cancel),
            _ => null,
        };

    private abstract record PieceReading
    {
        public sealed record Direct(Step Step, Snapshot? Screen) : PieceReading;
        public sealed record Unclear : PieceReading;
        public sealed record ForTheModel : PieceReading;
    }

    private async Task<PieceReading> ReadingOf(Heard piece, Progress progress, EarlyRequest? early, CancellationToken cancel)
    {
        var steps = parser.Commands(piece);
        var namings = parser.Namings(piece);
        var plain = steps is [{ NeedsScreen: false } first, ..] ? first : null;
        if (namings.Count == 0 && plain is not null)
            return plain is Step.Type && await EndsInAField(piece, progress.IsReady, progress.Before, cancel) ? new PieceReading.ForTheModel() : new PieceReading.Direct(plain, null);
        if (namings.Count == 0 && steps.Count == 0) return new PieceReading.ForTheModel();
        var screen = await Screen(progress.IsReady, progress.Before, early, cancel);
        string[] labels = [.. screen.Elements.Where(element => element.IsEnabled && element.Role != "text").Select(element => element.Label)];
        // "Salvar" pode ser o começo de "Salvar e fechar".
        if (steps.FirstOrDefault(step => ReflexParser.IsComplete(step, labels)) is { } whole) return new PieceReading.Direct(whole, screen);
        if (screen.ItemFor(namings) is { } item && ReflexParser.IsComplete(new Step.Click(item.Label), labels)) return new PieceReading.Direct(new Step.ClickRef(item.Ref), screen);
        if (ReflexParser.GoesBack(piece) && WayBack(screen) is { } back) return new PieceReading.Direct(back, screen);
        var isSaving = steps is [Step.Key("ctrl+s")];
        if (isSaving && screen.SaveButton is { } button) return new PieceReading.Direct(new Step.ClickRef(button.Ref), screen);
        if (isSaving && screen.SaveButtons.Count > 1) return new PieceReading.ForTheModel();
        if (plain is not null) return new PieceReading.Direct(plain, isSaving ? screen : null);
        if (await ByColor(steps, piece, screen, cancel) is { } painted) return new PieceReading.Direct(painted, screen);
        return parser.NeedsModel(piece, labels is [] ? [""] : labels) ? new PieceReading.ForTheModel() : new PieceReading.Unclear();
    }

    private async Task<Progress?> Take(Step step, Heard piece, Snapshot? screen, Progress progress, CancellationToken cancel)
    {
        if (step.MayMove(screen)) progress = progress.Leaving(screen);
        var description = Describe(step, screen);
        switch (await Quiet.Attempt(step, screen, null, cancel))
        {
            case Attempted.Performed:
                progress = progress with { History = [.. progress.History, description], Done = [.. progress.Done, piece], OpenEnd = progress.OpenEnd.Hear(step, screen, progress.History.Count) };
                return await ScreenAfterSaving(progress.OpenEnd, cancel) is { } now ? progress.Hearing(now) with { HasSettled = true } : progress with { HasSettled = false };
            case Attempted.Different(var found): return progress with { History = [.. progress.History, Kept(found, description)], Done = [.. progress.Done, piece], IsHeld = true };
            default: return null;
        }
    }

    private async Task<Snapshot?> ScreenAfterSaving(OpenEnd openEnd, CancellationToken cancel) =>
        openEnd.Unanswered is { } before ? await Trace.Timing(MeasureStage.Settle, () => SettledScreen(before, patience / 3, cancel)) : null;

    /// <summary>Uma resposta só do modelo. Se ele quiser olhar de novo ou perguntar, o resto fica para a frase inteira.</summary>
    private async Task<Progress?> Ask(Heard piece, Progress progress, EarlyRequest? early, IReadOnlyList<string> recent, CancellationToken cancel)
    {
        if (!piece.Readings.Any(reading => reading.Length > 2) || piece.Readings.Any(reading => Showing.SpeaksOfShowing(reading.Text))) return null;
        var talk = TalkAfter(progress, piece, progress.History.Count == 0 ? null : piece);
        if ((early is null ? await Quiet.Ask(piece, [], recent, talk, null, progress.Before, cancel) : await early.Plan) is not { } plan) return null;
        talk.Seen.Add(plan.Snapshot);
        Outcome? outcome = null;
        // O que ele chegou a fazer antes de falhar continua contando.
        try { outcome = await Quiet.CarryOut(plan, talk, new(), cancel); } catch { }
        progress = progress with
        {
            History = talk.History, Seen = talk.Seen, Screens = talk.Screens, Home = talk.Home, OpenEnd = talk.OpenEnd, Before = talk.IsSettled ? null : talk.Before ?? talk.Seen[^1],
        };
        return outcome is Outcome.Done ? progress with { Done = [.. progress.Done, piece] } : progress with { IsHeld = true };
    }

    private async Task<Progress?> Type(string text, Progress progress, CancellationToken cancel)
    {
        var attempted = await Quiet.Attempt(new Step.Type(text), null, null, cancel);
        if (attempted is not (Attempted.Performed or Attempted.Different)) return null;
        var typed = progress.Typed + text;
        var description = Describe(new Step.Type(typed), null);
        var others = progress.History.Where(done => !done.StartsWith("digitar ", StringComparison.Ordinal));
        return attempted is Attempted.Different(var found)
            ? progress with { Typed = typed, History = [.. others, Kept(found, description)], IsHeld = true }
            : progress with { Typed = typed, History = [.. others, description] };
    }

    private async Task<bool> EndsInAField(Heard heard, bool isReady, Snapshot? before, CancellationToken cancel)
    {
        string[][] places = [.. parser.Places(heard)];
        if (places.Length == 0) return false;
        Snapshot screen;
        try { screen = await Screen(isReady, before, null, cancel); }
        catch when (!cancel.IsCancellationRequested) { return false; }
        string[][] fields = [.. screen.Elements.Where(element => element is { Role: "field", IsEnabled: true }).Select(element => Numerals.WordsWithDigits(element.Label))];
        return places.Any(place => fields.Any(field => ReflexParser.IsNamed(field, place)));
    }

    /// <summary>
    /// Depois de um passo, o app leva um instante para reagir. Se um pedido adiantado já olhou a tela, vale essa leitura: outra
    /// daria números novos aos itens, e o plano dele citaria os antigos.
    /// </summary>
    private async Task<Snapshot> Screen(bool isReady, Snapshot? before, EarlyRequest? early, CancellationToken cancel)
    {
        if (early is not null && await early.Plan is { } plan) return plan.Snapshot;
        return isReady ? await hands.Snapshot(cancel) : await Trace.Timing(MeasureStage.Settle, () => SettledScreen(before, patience / 3, cancel));
    }

    /// <summary>Na pausa, o reconhecedor fecha o texto com um ponto que a frase ainda pode desmentir.</summary>
    private static string WithoutLastPoint(string text) => text.EndsWith('.') ? text[..^1] : text;

    /// <summary>null quando o que falta da frase não precisa do modelo.</summary>
    /// <param name="labels">O que dá para clicar e preencher na tela, se já se sabe.</param>
    public EarlyRequest? Anticipate(Heard heard, HeadStart? headStart = null, IReadOnlyList<string>? recent = null, IReadOnlyList<string>? labels = null)
    {
        if (parser.Rest(heard, headStart?.Handed ?? []) is { } rest && (parser.Chase(rest) is not null || !parser.NeedsModel(rest, labels) || rest.Readings.Any(reading => parser.IsOnlyAPlace(reading.Text)))) return null;
        return new(heard, async cancel =>
        {
            var progress = headStart is null ? new Progress() : await ProgressOf(headStart, cancel);
            return await Ask(heard, [], recent ?? [], TalkAfter(progress, heard, LeftOf(heard, progress)), null, progress.Before, cancel);
        });
    }

    private static Talk TalkAfter(Progress progress, Heard heard, Heard? left)
    {
        Talk talk = new(progress.History)
        {
            Left = left, Start = progress.Home, IsAway = progress.IsAway, Last = progress.Before, Sees = IsUnseen(progress.History), Screens = progress.Screens,
            Restrictions = new(heard), OpenEnd = progress.OpenEnd, HasSettled = progress.HasSettled,
        };
        talk.Seen.AddRange(progress.Seen);
        return talk;
    }

    private Heard? LeftOf(Heard heard, Progress progress) => progress.Done.Count == 0 || progress.OpenEnd.WasRefused || IsUnsure(progress.History) ? null
        : parser.Rest(heard.Correction is { } said ? new(said.First) : heard, progress.Done);

    /// <summary>Se este plano for dispensado, o que já está sendo feito continua: por isso Finished não recebe o cancelamento.</summary>
    private static async Task<Progress> ProgressOf(HeadStart headStart, CancellationToken cancel)
    {
        var progress = await headStart.Finished();
        cancel.ThrowIfCancellationRequested();
        return progress;
    }

    /// <summary>early só é usado se a frase terminou igual ao que foi pedido antes. De um jeito ou de outro, termina aqui.</summary>
    public async Task<Outcome> Run(Heard heard, HeadStart? headStart = null, EarlyRequest? early = null, IReadOnlyList<string>? recent = null,
        FollowUps? followUps = null, CancellationToken cancel = default)
    {
        try
        {
            followUps ??= new();
            var begun = headStart ?? (early is null ? LocalStart(heard, followUps) : null);
            var progress = begun is null ? new Progress() : await begun.Finished(cancel);
            cancel.ThrowIfCancellationRequested();
            var talk = TalkAfter(progress, heard, LeftOf(heard, progress));
            if ((talk.History.Count == 0 || progress.Done.Count > 0) && progress.Typed == "" && !IsUnsure(talk)
                && parser.Rest(heard, progress.Done) is { } rest && parser.Chase(rest) is { } chase)
            {
                if (progress.Done.Count > 0) await Screen(progress.IsReady, progress.Before, null, cancel);
                if (await Pursue(chase, talk.History, followUps, cancel) is { } ending) return ending;
            }
            Snapshot? seen = null;
            if (followUps.IsEmpty && !IsUnsure(talk))
            {
                await WaitOut(followUps, cancel);
                (var steps, seen) = await WhatIsLeft(heard, progress, followUps.HasPaused ? null : early, cancel);
                if (await RunDirectly(steps, heard, seen, early, talk, followUps, cancel) is { } outcome) return outcome;
            }
            var isUntouched = talk.History.Count == progress.History.Count && !IsUnsure(talk);
            return await RunWithModel(heard, talk, isUntouched ? seen : null, isUntouched ? early : null, recent ?? [], followUps, cancel);
        }
        catch (Exception error)
        {
            return cancel.IsCancellationRequested ? new Outcome.Cancelled() : new Outcome.Failed(error.Message);
        }
        finally { early?.Dispose(); }
    }

    /// <summary>O que um pedido já fez, de uma resposta do modelo para a outra.</summary>
    private sealed class Talk(IEnumerable<string> done)
    {
        public List<string> History { get; } = [.. done];
        public Heard? Left { get; init; }
        public Snapshot? Start { get; set; }
        public bool IsAway { get; set; }
        public Snapshot? Last { get; set => (field, HasSettled) = (value, false); }
        /// <summary>As telas já lidas, na ordem.</summary>
        public List<Snapshot> Seen { get; } = [];
        public Snapshot? Before { get; set; }
        public int Moves { get; set; }
        /// <summary>Quantas vezes a tela não era a esperada.</summary>
        public int Failures { get; set; }
        public bool IsInDoubt { get; set; }
        public bool MayBeOverheard { get; set; }
        /// <summary>Se a próxima resposta precisa da foto.</summary>
        public bool Sees { get; set; }
        /// <summary>O que ele quer ver de perto, ou se mexendo.</summary>
        public Area? CloseUp { get; set; }
        public Area? LastCloseUp { get; set; }
        public Film? Film { get; set; }
        public int Peeks { get; set; }
        /// <summary>Se já se sabe que a tela parou, e não é preciso esperar por ela.</summary>
        public bool IsSettled { get; set; }
        /// <summary>Se a última resposta mexeu na tela sem nenhum tropeço.</summary>
        public bool IsGoingWell { get; set; }
        /// <summary>Por quantas telas já passou.</summary>
        public int Screens { get; set; }
        public string? Claim { get; set; }
        public int Checks { get; set; }
        public int IdleLooks { get; set; }
        public int Misses { get; set; }
        public Restrictions Restrictions { get; set; } = new([]);
        public OpenEnd OpenEnd { get; set; } = new();
        public List<(Snapshot Screen, IReadOnlyList<ScreenPhoto> Photos, string[] Steps)> Rounds { get; } = [];
        public List<Listing> Lists { get; } = [];
        public bool HasSettled { get; set; }

        public bool IsReady => History.Count == 0 || HasSettled;
        public Snapshot? Home => Start ?? (IsAway ? null : Seen.FirstOrDefault());
        public IReadOnlyList<Snapshot> Passed => [.. new[] { Start, Last }.OfType<Snapshot>(), .. Seen];

        public bool HearsRefusal(Snapshot screen)
        {
            (OpenEnd, var refusal) = OpenEnd.Listen(screen, Passed, History);
            if (refusal is not var (line, told)) return false;
            History[line] = told;
            return true;
        }

        public IEnumerable<ScreenElement> LastButtons(Snapshot screen)
        {
            var passed = Passed;
            return screen.Elements.Where(item => OpenEnd.IsLast(item) && Restrictions.Forbids(new Step.Click(item.Label)) is null
                && (passed.Count == 0 ? IsAway : !passed.All(other => other.Elements.Any(element => OpenEnd.Name(element.Label) == OpenEnd.Name(item.Label)))));
        }

        public bool IsLeftUnsaved(Snapshot screen) => OpenEnd is { IsUnsaved: true, IsSent: false } && screen.SaveButtons is { Count: > 0 } buttons
            && buttons.All(button => Restrictions.Forbids(new Step.Click(button.Label)) is null);

        public void Leave(Snapshot? screen)
        {
            if (!IsAway) Start ??= screen;
            (IsAway, Last) = (true, screen ?? Last);
        }

        public void NoticeCircles(BrainRequest request, int known)
        {
            string[] steps = [.. History.Skip(known).WhatWasTried()];
            var times = Rounds.Count(round => round.Steps.SequenceEqual(steps) && round.Screen.LooksLike(request.Snapshot) && !Differ(round.Photos, request.Photos));
            Rounds.Add((request.Snapshot, request.Photos, steps));
            if (steps is [] || times <= 1) return;
            History.Add($"é a {times + 1}ª vez que faço estes mesmos passos nesta mesma tela");
            Failures++;
            IsGoingWell = false;
        }
    }

    private sealed class ScreenMovedException : Exception;

    private static bool IsUnseen(IReadOnlyList<string> history) => EndsWith(history, Unseen);

    private static bool IsUnsure(Talk talk) => talk.OpenEnd.WasRefused || IsUnsure(talk.History);

    private static bool HasReasonToDoubt(Talk talk) => talk.IsInDoubt || talk.Claim is not null || talk.Failures > 0 || IsUnsure(talk);

    private static bool IsUnsure(IReadOnlyList<string> history) => IsUnseen(history) || EndsWith(history, MayBeWrong);

    private static bool EndsWith(IReadOnlyList<string> history, string ending) => history is [.., var last] && last.EndsWith(ending, StringComparison.Ordinal);

    /// <summary>Os passos que faltam. null quando só o modelo resolve. Onde a mesma fala pode ser duas coisas, vale a que der na tela.</summary>
    private async Task<(IReadOnlyList<IReadOnlyList<Step>>? Steps, Snapshot? Screen)> WhatIsLeft(Heard heard, Progress progress, EarlyRequest? early, CancellationToken cancel)
    {
        if (parser.Rest(heard, progress.Done) is not { } rest) return (null, null);
        if (progress.Typed != "")
        {
            if (parser.TextToType(rest, progress.Typed) is not var (said, key)) return (null, null);
            IReadOnlyList<Step>[] text = WithoutLastPoint(said) is var last and not "" ? [[new Step.Type(last)]] : [];
            return (key is null ? text : [.. text, [key]], null);
        }
        if (rest.Readings.Count == 0 && progress.Done.Count > 0) return ([], null);
        if (parser.Sequence(rest) is { Count: > 0 } sequence) return ([.. sequence.Select(step => new[] { step })], null);
        var commands = parser.Commands(rest);
        var namings = parser.Namings(rest);
        if (namings.Count == 0) return (commands.Count == 0 ? null : [commands], null);
        var screen = await Screen(progress.IsReady, progress.Before, early, cancel);
        var isSaving = commands is [Step.Key("ctrl+s")];
        if (isSaving && screen.SaveButtons.Count > 1) return (null, screen);
        var button = isSaving ? screen.SaveButton : null;
        var named = (screen.ItemFor(namings) ?? button) is { } item ? new Step.ClickRef(item.Ref) : ReflexParser.GoesBack(rest) ? WayBack(screen) : null;
        IReadOnlyList<Step> choices = named is null ? commands : commands is [{ NeedsScreen: false }, ..] ? [named, .. commands] : [.. commands, named];
        return (choices.Count == 0 ? null : [choices], screen);
    }

    /// <summary>null quando um passo não deu, como um botão que não está na tela, e o modelo continua dali.</summary>
    private async Task<Outcome?> RunDirectly(IReadOnlyList<IReadOnlyList<Step>>? steps, Heard heard, Snapshot? screen, EarlyRequest? early, Talk talk, FollowUps followUps, CancellationToken cancel)
    {
        if (steps is null) return null;
        var alreadyDone = talk.History.Count;
        foreach (var choices in steps)
        {
            cancel.ThrowIfCancellationRequested();
            if (choices is [Step.Stop]) return new Outcome.Cancelled();
            var snapshot = await WaitOut(followUps, cancel) ? null : screen;
            var isSaving = choices is [Step.Key("ctrl+s")];
            if (snapshot is null && (isSaving || choices.Any(step => step.NeedsScreen)))
                snapshot = await Screen(talk.IsReady, talk.Last, talk.History.Count == alreadyDone && !followUps.HasPaused ? early : null, cancel);
            if (isSaving && snapshot?.SaveButtons.Count > 1) return null;
            if (choices is [Step.Type, ..] && await EndsInAField(heard, talk.IsReady, talk.Last, cancel)) return null;
            IReadOnlyList<Step> options = await ByColor(choices, heard, snapshot, cancel) is { } painted ? [painted]
                : isSaving && snapshot?.SaveButton is { } button ? [new Step.ClickRef(button.Ref), .. choices] : choices;
            if (!followUps.IsQuiet) return null;
            var hasPerformed = false;
            foreach (var step in options)
            {
                var attempted = await Attempt(step, snapshot, null, cancel);
                if (attempted is Attempted.Ended(var outcome)) return outcome;
                if (attempted is Attempted.Different(var found))
                {
                    talk.History.Add(Kept(found, Describe(step, snapshot)));
                    return null;
                }
                if (attempted is not Attempted.Performed) continue;
                talk.History.Add(Describe(step, snapshot));
                talk.OpenEnd = talk.OpenEnd.Hear(step, snapshot, talk.History.Count - 1);
                if (step.MayMove(snapshot)) talk.Leave(snapshot);
                var answer = await ScreenAfterSaving(talk.OpenEnd, cancel);
                talk.HasSettled = answer is not null;
                if (answer is not null && talk.HearsRefusal(answer)) return null;
                hasPerformed = true;
                break;
            }
            if (!hasPerformed) return null;
        }
        return new Outcome.Done("");
    }

    private async Task<Outcome> RunWithModel(Heard heard, Talk talk, Snapshot? screen, EarlyRequest? early, IReadOnlyList<string> recent, FollowUps followUps, CancellationToken cancel)
    {
        List<Heard> later = [];
        var hasGarbled = false;
        var drops = 0;
        var lastScreen = talk.Last;
        var round = 0;
        for (; round < MaxRounds && talk.Failures < MaxFailures; round++)
        {
            cancel.ThrowIfCancellationRequested();
            await WaitOut(followUps, cancel);
            later.AddRange(followUps.Take());
            talk.Restrictions = new(heard, later);
            await companion.Tell(round == 0 ? Tr("Pensando", "Thinking") : Tr("Olhando o que mudou", "Looking at what changed"));
            var isFresh = round == 0 && !followUps.HasPaused;
            var plan = isFresh && later.Count == 0 && early is not null && early.Heard.SaysTheSame(heard)
                ? await early.Plan
                : await Ask(heard, [.. later.Select(more => more.SafestText).OfType<string>()], recent, talk, isFresh ? screen : null, lastScreen, cancel);
            if (plan is null) return new Outcome.Blocked();
            talk.Seen.Add(plan.Snapshot);
            talk.IsInDoubt = plan.Request.IsInDoubt && (HasReasonToDoubt(talk) || !talk.OpenEnd.IsUntouched);
            var known = talk.History.Count;
            try
            {
                if (await CarryOut(plan, talk, followUps, cancel) is { } outcome) return outcome;
                talk.NoticeCircles(plan.Request, known);
            }
            // Uma resposta torta não derruba o pedido: o modelo mais forte tenta uma vez.
            catch (InvalidPlanLineException) when (!hasGarbled)
            {
                hasGarbled = true;
                Log.Write("plano", "resposta fora do formato");
                talk.Failures++;
            }
            catch (ScreenMovedException)
            {
                talk.Moves++;
                talk.Claim = plan.Request.Claim;
                lastScreen = null;
                continue;
            }
            catch (BrainException error) when (!hasGarbled && error.Error is BrainError.Truncated)
            {
                hasGarbled = true;
                talk.Failures++;
            }
            catch (Exception error) when (error.IsPassing() && drops < MostDrops)
            {
                cancel.ThrowIfCancellationRequested();
                drops++;
                await companion.Tell(Tr("A conexão falhou. Tentando de novo", "The connection failed. Trying again"));
                await Task.Delay(patience * drops, cancel);
                continue;
            }
            drops = 0;
            // Quem acabou de falar não espera a tela mudar, nem quem já viu na foto que ela mudou.
            lastScreen = followUps.IsEmpty && !talk.IsSettled ? talk.Before ?? talk.Seen[^1] : null;
        }
        return new Outcome.Failed(Tr($"Tentei {round} vezes e não consegui terminar.", $"I tried {round} times and couldn't finish."));
    }

    internal sealed record Plan(BrainRequest Request, bool CanSee, IAsyncEnumerable<PlanLine> Lines)
    {
        public Snapshot Snapshot => Request.Snapshot;
    }

    /// <summary>
    /// Vigia a tela até acontecer o que se pediu. A comparação é feita aqui mesmo: a IA só recebe uma foto quando algo mudou, e
    /// cada vez mais espaçado.
    /// </summary>
    public async Task<WatchEnding> KeepWatch(Watch watch, CancellationToken cancel = default)
    {
        TimeSpan start = Clock.Now, shortest = patience * 4, longest = patience * 50, askedAt = start, gap = shortest;
        IReadOnlyList<ScreenPhoto> known = [];
        var stumbles = 0;
        try
        {
            while (Clock.Now - start < LongestWatch)
            {
                // Com um app de senhas à vista não há foto, e a vigia só espera.
                if (await TryLook(cancel) is { } now && (known.Count == 0 || Clock.Now - askedAt >= gap && Differ(now, known)))
                {
                    cancel.ThrowIfCancellationRequested();
                    gap = Clock.Now - askedAt > gap * 4 ? shortest : Shorter(gap * 1.5, longest);
                    (known, askedAt) = (now, Clock.Now);
                    await companion.Saw();
                    try
                    {
                        if (await NewsOf(watch, now, cancel) is { } news) return new WatchEnding.Happened(news == "" ? Tr($"Aconteceu: {watch.Goal}.", $"It happened: {watch.Goal}.") : news);
                        stumbles = 0;
                    }
                    catch (Exception error) when (!cancel.IsCancellationRequested)
                    {
                        if (++stumbles == MostStumbles) return new WatchEnding.Failed(error.Message);
                        // A mesma tela ainda não foi vista por ninguém.
                        known = [];
                        gap = Shorter(gap * 2, longest);
                        await Task.Delay(gap, cancel);
                    }
                }
                await Task.Delay(Pause(patience * 1.5), cancel);
            }
            return new WatchEnding.Expired();
        }
        catch when (cancel.IsCancellationRequested) { return new WatchEnding.Stopped(); }

        static TimeSpan Shorter(TimeSpan one, TimeSpan other) => one < other ? one : other;
    }

    /// <summary>Sem paciência nenhuma, como nos testes, ainda é preciso deixar o resto do app andar.</summary>
    private static TimeSpan Pause(TimeSpan length) => length < ShortestPause ? ShortestPause : length;
    private static readonly TimeSpan ShortestPause = TimeSpan.FromMilliseconds(2);

    /// <summary>O que aconteceu, ou null se ainda não.</summary>
    private async Task<string?> NewsOf(Watch watch, IReadOnlyList<ScreenPhoto> photos, CancellationToken cancel)
    {
        var request = new BrainRequest(watch.Goal, new Snapshot("", ""), [], photos: photos, watching: watch);
        await foreach (var line in brain.Plan(request, cancel).WithCancellation(cancel))
            if (line is PlanLine.Done(var news)) return news;
        return null;
    }

    private static bool HasMoved(IReadOnlyList<ScreenPhoto> now, IReadOnlyList<ScreenPhoto> before)
    {
        ScreenPhoto[] shown = [.. now.Where(photo => !photo.IsCloseUp)], known = [.. before.Where(photo => !photo.IsCloseUp)];
        return shown is not [] && known is not [] && Differ(shown, known);
    }

    private static bool Differ(IReadOnlyList<ScreenPhoto> now, IReadOnlyList<ScreenPhoto> before) =>
        now.Count != before.Count || now.Zip(before).Any(pair => pair.First.HasChanged(pair.Second));

    private static string Kept(string found, string description) => $"{description}: o campo ficou com “{Snapshot.ShortName(found)}”. {MayBeWrong}";

    private async Task<bool> WaitOut(FollowUps followUps, CancellationToken cancel)
    {
        if (!followUps.IsPaused) return followUps.TakePause();
        await companion.Paused();
        var start = Clock.Now;
        while (followUps.IsPaused)
        {
            if (Clock.Now - start > LongestPause) throw new PausedTooLongException();
            await Task.Delay(20, cancel);
        }
        followUps.TakePause();
        await companion.Tell(Tr("Continuando", "Continuing"));
        return true;
    }

    /// <summary>Olha a tela e pede o plano. null num app em que o Rasante não mexe: o conteúdo dele nunca vai para o modelo.</summary>
    private async Task<Plan?> Ask(Heard heard, IReadOnlyList<string> later, IReadOnlyList<string> recent, Talk talk, Snapshot? screen, Snapshot? lastScreen, CancellationToken cancel)
    {
        var isFirstLook = talk.History.Count == 0 && lastScreen is null;
        var snapshot = screen ?? (isFirstLook ? await hands.Snapshot(cancel) : await Trace.Timing(MeasureStage.Settle, () => SettledScreen(lastScreen, patience, cancel)));
        if (policy.Blocks(snapshot.AppId)) return null;
        talk.HearsRefusal(snapshot);
        var canSee = await hands.CanSee();
        var pointer = parser.PointsWithMouse(heard) ? await hands.Pointer() : null;
        IReadOnlyList<ScreenPhoto> photos = [];
        IReadOnlyList<Frame> frames = [];
        if (canSee)
        {
            if (talk.Film is { } film) (frames, photos) = await Shoot(film, cancel);
            else photos = await PhotosFor(heard, isNeeded: talk.Sees, isUseful: pointer is { Ref: null }, cancel);
            if (talk.CloseUp is { } area) photos = [.. photos, await hands.LookAt(area, cancel)];
            else if (pointer is { Place: var place } && photos.Count > 0 && await TryLookAround(place, cancel) is { } near) photos = [.. photos, near];
        }
        cancel.ThrowIfCancellationRequested();
        if (photos.Count > 0) await companion.Saw();
        var isStill = lastScreen is not null && snapshot.LooksLike(lastScreen) && !(talk.Rounds is [.., var latest] && HasMoved(photos, latest.Photos));
        var isInDoubt = isStill || HasReasonToDoubt(talk);
        var isExplained = talk.Claim is not null || talk.History is not [.., var done] || done.StartsWith("falhou", StringComparison.Ordinal) || talk.OpenEnd.WasRefusedAt(talk.History.Count - 1);
        var tellsNoChange = isStill && !isExplained;
        // O modelo forte tira do tropeço. Se a tela andou, o rápido segue dali.
        var failures = talk.IsGoingWell && !isStill ? 0 : talk.Failures;
        var correction = heard.Correction;
        var left = talk.OpenEnd.WasRefused ? null : talk.Left;
        // As listas vão copiadas: as daqui continuam crescendo.
        var request = new BrainRequest(correction?.First ?? heard.Readings.FirstOrDefault()?.Text ?? "", snapshot, [.. talk.History, .. tellsNoChange ? [NoChange] : Array.Empty<string>(), .. frames.Count > 0 ? [Filmed] : Array.Empty<string>()],
            correction is null ? heard.OtherReading : null, failures, correction is { } said ? [said.Then, .. later] : [.. later], recent, heard.Pending,
            talk.Screens, isInDoubt, !IsEarly && !talk.OpenEnd.IsKept && talk.LastButtons(snapshot).Any(), talk.Claim, snapshot.Memory(talk.Passed, talk.Home), photos,
            frames, pointer, photos.Count == 0 ? [] : await hands.Drawings(), left: left?.Readings.FirstOrDefault()?.Text, otherLeft: left?.OtherReading);
        var lines = brain.Plan(request, cancel);
        return new(request, canSee, isStill && talk.Moves < MostMoves ? UntilItMoves(lines, snapshot, cancel) : lines);
    }

    private async IAsyncEnumerable<PlanLine> UntilItMoves(IAsyncEnumerable<PlanLine> lines, Snapshot screen, [EnumeratorCancellation] CancellationToken cancel)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        await using var plan = lines.GetAsyncEnumerator(stop.Token);
        List<PlanLine> talk = [];
        var first = HasPlan(plan, talk);
        try { await WatchUntil(first, screen, cancel); }
        catch
        {
            stop.Cancel();
            await ((Task)first).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw;
        }
        var hasLine = await first;
        foreach (var line in talk) yield return line;
        for (; hasLine; hasLine = await plan.MoveNextAsync()) yield return plan.Current;
    }

    private static async Task<bool> HasPlan(IAsyncEnumerator<PlanLine> plan, List<PlanLine> talk)
    {
        while (await plan.MoveNextAsync())
        {
            if (plan.Current is not PlanLine.Sight) return true;
            talk.Add(plan.Current);
        }
        return false;
    }

    private async Task WatchUntil(Task first, Snapshot screen, CancellationToken cancel)
    {
        while (await Task.WhenAny(first, Task.Delay(WatchPause, cancel)) != first)
        {
            var peek = hands.Peek(cancel);
            if (await Task.WhenAny(first, peek) == first || await peek is not { } now) return;
            if (!now.LooksLike(screen)) throw new ScreenMovedException();
        }
    }

    /// <summary>Num pedido que só parece precisar da foto, ficar sem ela não é o fim: o que está escrito ainda pode bastar.</summary>
    private async Task<IReadOnlyList<ScreenPhoto>> PhotosFor(Heard heard, bool isNeeded, bool isUseful, CancellationToken cancel)
    {
        if (isNeeded) return await hands.Look(cancel);
        return isUseful || parser.NeedsEyes(heard) ? await TryLook(cancel) ?? [] : [];
    }

    /// <summary>As fotos seguidas de uma tela e, no fim, a de todas, que é a de agora.</summary>
    private async Task<(IReadOnlyList<Frame> Frames, IReadOnlyList<ScreenPhoto> Photos)> Shoot(Film film, CancellationToken cancel)
    {
        await companion.Tell(Tr($"Olhando por {Math.Round(film.Seconds, MidpointRounding.AwayFromZero)} segundos", $"Watching for {Math.Round(film.Seconds, MidpointRounding.AwayFromZero)} seconds"));
        TimeSpan start = Clock.Now, pause = TimeSpan.FromSeconds(film.Seconds / (Film.Frames - 1));
        var shots = new List<(IReadOnlyList<ScreenPhoto> Photos, TimeSpan At)>();
        for (var index = 0; index < Film.Frames; index++)
        {
            if (start + pause * index - Clock.Now is var wait && wait > TimeSpan.Zero) await Task.Delay(wait, cancel);
            shots.Add((await hands.Look(cancel), Clock.Now));
        }
        var last = shots[^1];
        return ([.. shots.SkipLast(1).Where(shot => shot.Photos.Count > 0)
            .Select(shot => new Frame(shot.Photos[Math.Min(film.Screen, shot.Photos.Count - 1)], (last.At - shot.At).TotalSeconds))], last.Photos);
    }

    /// <summary>Espera a pessoa mexer na tela e a tela parar. false se ela demorar demais.</summary>
    private async Task<bool> PersonActs(Snapshot screen, IReadOnlyList<ScreenPhoto> photos, FollowUps followUps, CancellationToken cancel)
    {
        var start = Clock.Now;
        var (first, last) = ((Screen: screen, Photos: photos), (Screen: screen, Photos: photos));
        while (Clock.Now - start < LongestTurn)
        {
            if (!followUps.IsEmpty) return true;
            await Task.Delay(Pause(patience), cancel);
            Snapshot read;
            try { read = await hands.Snapshot(cancel); }
            catch when (!cancel.IsCancellationRequested) { continue; }
            var now = (Screen: read, Photos: photos.Count == 0 ? [] : await TryLook(cancel) ?? last.Photos);
            if (!IsSame(now, first) && IsSame(now, last)) return true;
            last = now;
        }
        return false;

        static bool IsSame((Snapshot Screen, IReadOnlyList<ScreenPhoto> Photos) one, (Snapshot Screen, IReadOnlyList<ScreenPhoto> Photos) other) =>
            one.Screen.LooksLike(other.Screen) && !Differ(one.Photos, other.Photos);
    }

    private async Task<IReadOnlyList<ScreenPhoto>?> TryLook(CancellationToken cancel)
    {
        try { return await hands.Look(cancel); }
        catch when (!cancel.IsCancellationRequested) { return null; }
    }

    private async Task<ScreenPhoto?> TryLookAt(Area area, CancellationToken cancel)
    {
        try { return await hands.LookAt(area, cancel); }
        catch when (!cancel.IsCancellationRequested) { return null; }
    }

    private async Task<ScreenPhoto?> TryLookAround(Place mouse, CancellationToken cancel)
    {
        try { return await hands.LookAround(mouse, cancel); }
        catch when (!cancel.IsCancellationRequested) { return null; }
    }

    /// <summary>A tela depois de um clique feito pela foto, assim que algo mudar nela. null se nada mudou.</summary>
    private async Task<IReadOnlyList<ScreenPhoto>?> Reaction(IReadOnlyList<ScreenPhoto> before, ScreenPhoto? region, CancellationToken cancel)
    {
        var start = Clock.Now;
        var closeLooks = 0;
        var hasSeenAll = false;
        do
        {
            await Task.Delay(60, cancel);
            if (region is not null && closeLooks < MostCloseLooks)
            {
                closeLooks++;
                if (await TryLookAt(region.Frame, cancel) is not { } near || near.Frame == region.Frame && near.HasChanged(region)) return before;
                continue;
            }
            // Sem como comparar, vale o que a mão disse.
            if (await TryLook(cancel) is not { } now) return before;
            if (Differ(now, before)) return now;
            hasSeenAll = true;
        } while (!hasSeenAll || Clock.Now - start < patience * 1.5);
        return null;
    }

    private async Task<(Step Step, ScreenPhoto? Region, Attempted? Refused)> UpClose(Step step, CancellationToken cancel)
    {
        try
        {
            switch (step)
            {
                case Step.ClickAt(var spot):
                    var (found, region) = await hands.Inspect(spot, cancel);
                    return (new Step.ClickAt(found), region, null);
                case Step.Drag(var thing, var goal):
                    var (from, _) = await hands.Inspect(thing, cancel);
                    var (to, end) = await hands.Inspect(goal, cancel);
                    return (new Step.Drag(from, to), end, from.Center == to.Center ? new Attempted.Ended(new Outcome.Failed(Tr("Origem e destino coincidem.", "The start and the end are the same place."))) : null);
                case Step.PointAt(var place, var style): return (new Step.PointAt((await hands.Inspect(place, cancel)).Spot, style), null, null);
                default: return (step, null, null);
            }
        }
        catch (SecureFieldRefusedException) { return (step, null, new Attempted.Ended(new Outcome.Blocked())); }
        catch (Exception error) when (error is not SightRefusedException)
        {
            cancel.ThrowIfCancellationRequested();
            return (step, null, new Attempted.Stale(error is HandsException or ElementGoneException ? $" {error.Message}" : ""));
        }
    }

    /// <summary>Um app leva um instante para reagir. Espera a tela mudar e parar de mudar; se ela não mudar, segue com a que está.</summary>
    private async Task<Snapshot> SettledScreen(Snapshot? lastScreen, TimeSpan limit, CancellationToken cancel)
    {
        TimeSpan start = Clock.Now, looked = start;
        var screen = await hands.Snapshot(cancel);
        while (true)
        {
            var hasChanged = lastScreen is null || !screen.LooksLike(lastScreen);
            if (Clock.Now - start >= (hasChanged ? limit * 2 : limit)) return screen;
            var rest = LookInterval - (Clock.Now - looked);
            await Task.Delay(rest > ShortestRest ? rest : ShortestRest, cancel);
            looked = Clock.Now;
            var next = await hands.Snapshot(cancel);
            if (hasChanged && next.LooksLike(screen)) return next;
            screen = next;
        }
    }

    /// <summary>A tela que o passo anterior abriu, assim que o item do próximo aparece nela.</summary>
    private async Task<Snapshot> NextScreen(Snapshot last, TimeSpan limit, Func<Snapshot, bool> isReady, CancellationToken cancel, Func<Snapshot, bool>? isEnough = null)
    {
        var start = Clock.Now;
        var screen = await SettledScreen(last, limit, cancel);
        while (!policy.Blocks(screen.AppId) && !isReady(screen) && Clock.Now - start < (isEnough?.Invoke(screen) == true ? patience : patience * 3))
        {
            await Task.Delay(60, cancel);
            screen = await hands.Snapshot(cancel);
        }
        return screen;
    }

    /// <summary>Executa cada passo assim que ele chega. null quando é preciso olhar a tela de novo.</summary>
    private async Task<Outcome?> CarryOut(Plan plan, Talk talk, FollowUps followUps, CancellationToken cancel)
    {
        var app = new FrontApp(plan.Snapshot.AppId, plan.Snapshot.AppName);
        TimeSpan start = Clock.Now;
        int failuresBefore = talk.Failures, clicksInARow = 0;
        IReadOnlyList<ScreenPhoto> photos = [.. plan.Request.Photos.Where(photo => !photo.IsCloseUp)];
        Snapshot[] shown = [.. talk.Seen];
        // A tela em que o próximo passo acontece. Depois de um botão, ela pode já ser outra que não a do plano.
        var screen = plan.Snapshot;
        (Step Planned, Step Done)? last = null;
        bool hasActed = false, hasDone = false, hasReturned = false, hasRolled = false, hasTouched = false, hasMoved = false, mayHaveMoved = false, needsPhoto = false, arePhotosOld = false, isInterrupted = false;
        List<string> sight = [];
        IReadOnlyList<string> sought = [];
        talk.Claim = null;
        talk.Before = null;
        talk.CloseUp = null;
        talk.Film = null;
        talk.IsSettled = talk.IsGoingWell = false;
        try
        {
            await foreach (var line in plan.Lines.WithCancellation(cancel))
            {
                cancel.ThrowIfCancellationRequested();
                Log.Write("plano", $"{line.Kind} aos {Log.Milliseconds(Clock.Now - start)}, {plan.Snapshot.Elements.Count} elementos, {failuresBefore} falhas");
                if (!followUps.IsEmpty || line is PlanLine.Step && await WaitOut(followUps, cancel))
                {
                    isInterrupted = true;
                    return null;
                }
                if (hasRolled && !(line is PlanLine.Step(var next) && next.Names(sought))) return null;
                if (plan.Request.IsForTheStrongModel(line, hasActed))
                {
                    talk.Failures++;
                    talk.MayBeOverheard = line.IsAct && plan.Request.SoundsLikeTalk();
                    talk.IsGoingWell = false;
                    talk.IsSettled = !hasDone;
                    return null;
                }
                if (line.IsAct && talk.MayBeOverheard)
                {
                    talk.MayBeOverheard = talk.IsInDoubt = false;
                    talk.Failures--;
                }
                if (line.IsAct && sight.Count > 0)
                {
                    talk.History.Add($"na imagem desta tela, vi: “{Beginning(string.Join(' ', sight), LongestSight)}”");
                    sight.Clear();
                }
                switch (line)
                {
                    case PlanLine.See when photos.Count == 0:
                    case PlanLine.Zoom or PlanLine.Film when talk.Peeks < MostPeeks:
                    case PlanLine.Watch:
                        if (!plan.CanSee)
                        {
                            if (!await companion.Confirm(SightQuestion, cancel))
                            {
                                cancel.ThrowIfCancellationRequested();
                                return new Outcome.Declined();
                            }
                            await hands.AllowSight();
                        }
                        switch (line)
                        {
                            case PlanLine.Watch(var watch): return new Outcome.Watching(watch);
                            case PlanLine.Zoom(var area):
                                if (talk.LastCloseUp?.IsAlmost(area) == true) talk.Failures++;
                                (talk.CloseUp, talk.LastCloseUp, talk.Peeks) = (area, area, talk.Peeks + 1);
                                break;
                            case PlanLine.Film(var film): (talk.Film, talk.Peeks) = (film, talk.Peeks + 1); break;
                        }
                        needsPhoto = true;
                        talk.IsSettled = !hasDone;
                        return null;
                    case PlanLine.Look or PlanLine.See or PlanLine.Zoom or PlanLine.Film:
                        if (hasActed)
                        {
                            needsPhoto |= line is PlanLine.See;
                            return null;
                        }
                        talk.History.Add(line is PlanLine.Look ? IdleLook : IdleSight);
                        if (++talk.IdleLooks > 1) talk.Failures++;
                        return talk.IdleLooks < MaxIdleLooks ? null : new Outcome.Asked(Tr("Não achei isso na tela. Pode dizer de outro jeito?", "I couldn't find that on the screen. Can you say it another way?"));
                    case PlanLine.YourTurn(var lessonStep):
                        // Ninguém aprende no meio da própria frase.
                        if (IsEarly) return new Outcome.Declined();
                        var lesson = Describe(lessonStep, screen);
                        switch (await Attempt(lessonStep, screen, app, cancel))
                        {
                            case Attempted.Performed or Attempted.Different:
                                await companion.YourTurn();
                                if (!await PersonActs(screen, photos, followUps, cancel)) return new Outcome.Asked(Tr("Quando terminar esse passo, me diga “pronto”.", "When you finish this step, tell me “done”."));
                                talk.History.Add($"mostrei à pessoa: {lesson}. {(followUps.IsEmpty ? "Ela mexeu, e a tela mudou" : "Ela falou antes de eu ver a tela mudar")}");
                                hasActed = hasDone = true;
                                needsPhoto = photos.Count > 0;
                                talk.IsSettled = talk.IsGoingWell = true;
                                talk.IdleLooks = 0;
                                break;
                            case Attempted.Stale(var reason):
                                talk.History.Add($"falhou: {lesson}.{reason}");
                                talk.Failures++;
                                break;
                            case Attempted.Ended(var refusal): return refusal;
                        }
                        return null;
                    case PlanLine.Tour(var names):
                        var list = screen;
                        if (hasActed)
                        {
                            screen = await Trace.Timing(MeasureStage.Settle, () => SettledScreen(talk.OpenEnd.Unanswered ?? list, patience, cancel));
                            if (policy.Blocks(screen.AppId)) return new Outcome.Blocked();
                            if (talk.HearsRefusal(screen)) return null;
                            talk.Seen.Add(screen);
                        }
                        var ending = await Tour(names, screen, !screen.LooksLike(list), app, talk, followUps, cancel);
                        hasActed = hasDone = true;
                        isInterrupted = !followUps.IsEmpty;
                        return ending;
                    case PlanLine.Seek(var direction, var texts):
                        if (hasActed) screen = await Trace.Timing(MeasureStage.Settle, () => SettledScreen(talk.OpenEnd.Unanswered ?? screen, patience, cancel));
                        if (policy.Blocks(screen.AppId)) return new Outcome.Blocked();
                        if (talk.HearsRefusal(screen)) return null;
                        (var stopped, screen) = await Seek(texts, direction, screen, app, talk, followUps, cancel);
                        (hasActed, hasDone) = (hasActed || talk.IsGoingWell, hasDone || talk.IsGoingWell);
                        isInterrupted = !followUps.IsEmpty;
                        if (stopped is not null || !talk.IsGoingWell || isInterrupted || screen.Mention(texts) is null) return stopped;
                        (hasMoved, hasRolled, sought, hasTouched, arePhotosOld) = (true, true, texts, false, true);
                        break;
                    case PlanLine.Note(var text):
                        sight.Clear();
                        talk.History.Add($"anotado: {text}");
                        break;
                    case PlanLine.Sight(var text): sight.Add(text); break;
                    case PlanLine.Ignore: return new Outcome.Ignored();
                    case PlanLine.Ask(var question): return new Outcome.Asked(question);
                    case PlanLine.Done(var summary):
                        // Quem passou por mais de uma tela e acabou de mexer confere antes de dizer que terminou.
                        var answer = await ScreenAfterSaving(talk.OpenEnd, cancel);
                        if (answer is not null && talk.HearsRefusal(answer)) return null;
                        var isOpen = talk.Checks == 0 && talk.LastButtons(screen).Any(talk.OpenEnd.Awaits);
                        var isForEach = plan.Request.IsForEach();
                        var listed = isForEach ? summary.WithAsides() : summary;
                        var isLacking = !plan.Request.IsAboutLacks() && summary.AdmitsALack(talk.Restrictions, talk.Passed) || talk.Checks == 0 && listed.ListsUntouched(talk.History, talk.Passed);
                        var hasOnlyRead = talk.Checks == 0 && talk.Failures == 0 && talk.History.TellsOnlyWhatWasRead() && plan.Request.AsksForAChange();
                        var isRefused = talk.Checks == 0 && talk.OpenEnd.WasRefused && !talk.OpenEnd.IsKept;
                        var isOffer = talk.Checks == 0 && (summary.Contains('?') || summary.HandsItBack()) && !talk.OpenEnd.IsKept && plan.Request.AsksForAChange();
                        var hasSkipped = talk.Checks == 0 && talk.Screens > 0 && plan.Request.SkipsThePlace(talk.History, [.. talk.Passed, screen]);
                        var hasNoWords = talk.Checks == 0 && plan.Request.AsksForWords() && !talk.History.HasWritten();
                        var forgotten = talk.Checks == 0 && isForEach ? listed.TellingWhoReceivedNoText(talk.History, talk.Passed) : null;
                        var unseen = talk.Checks == 0 ? plan.Request.UnseenRest(talk.History, [.. talk.Passed, screen]) : null;
                        var isShort = summary.PromisesMore() || hasOnlyRead || hasSkipped || hasNoWords || forgotten is not null || unseen is not null || isRefused || isOffer || talk.OpenEnd.HasChanged && isLacking;
                        var page = answer ?? screen;
                        var told = page.AppId == app.Id && talk.IsLeftUnsaved(page) ? summary.TellingItIsUnsaved() : summary;
                        if (!hasActed && !isShort && !isOpen || talk.Checks == MostChecks) return new Outcome.Done(told);
                        if (!isOpen && talk.Screens == 0 && !isShort && !plan.Request.LeansOnTheLast() && !await SpeaksOfWhatAppeared(summary, talk.Before, answer, cancel)) return new Outcome.Done(told);
                        talk.Checks++;
                        talk.Claim = summary;
                        talk.History.AddRange(new[] { forgotten, unseen }.OfType<string>());
                        await companion.Tell(Tr("Conferindo", "Checking"));
                        return null;
                    case PlanLine.Step(var planned):
                        bool isBlind = planned.IsByName && hasActed, isRepeated = planned == last?.Planned;
                        var intended = isRepeated ? last?.Done ?? planned : planned;
                        var close = UpClose(intended, cancel);
                        if (arePhotosOld && photos.Count > 0 && intended.TouchedPlace is not null && await TryLook(cancel) is { } latest) (photos, arePhotosOld) = (latest, false);
                        var (step, region, refused) = await close;
                        if (isBlind || planned.Number is not null && (hasMoved || mayHaveMoved) && !isRepeated)
                        {
                            var bearings = isBlind && !hasRolled ? BearingsTo(planned, plan.Snapshot, talk.Lists) : [];
                            var mayBeAnother = planned.Number is not null || isBlind && !OpenEnd.IsLast(planned, plan.Snapshot) && !IsWayBack(planned, plan.Snapshot);
                            bool HasItem(Snapshot now) => planned.Number is { } old ? now.NumberOf(old, plan.Snapshot) is not null : Resolve(planned, now, now.AppId) is not null;
                            bool IsMoved(Snapshot now) => mayBeAnother && HasMoved(planned, now, plan.Snapshot);
                            bool IsRight(Snapshot now) => HasItem(now) && !IsAnother(planned, now, bearings) && !IsMoved(now);
                            ScrollDirection? Way(Snapshot now) => WayFrom(now, bearings);
                            var left = screen;
                            var wasSeen = isBlind && talk.Passed.Any(earlier => earlier.AppId == left.AppId && HasItem(earlier));
                            bool isBehind = wasSeen && talk.OpenEnd.IsKept, isReturning = wasSeen && hasReturned && !talk.OpenEnd.HasLeftAChange;
                            bool IsReady(Snapshot now) => HasItem(now) || planned.Number is not null && now.HasOtherContent(plan.Snapshot) || !now.LooksLike(left) && (isReturning && talk.Passed.Any(now.LooksLike) || Way(now) is not null);
                            var unanswered = talk.OpenEnd.Unanswered;
                            if (!hasRolled || !HasItem(screen)) screen = await Trace.Timing(MeasureStage.Settle, () => NextScreen(unanswered ?? left, isBlind && unanswered is null ? patience : patience / 3, IsReady, cancel, now => isBehind && talk.OpenEnd.IsSaved(now, talk.Passed)));
                            hasRolled = false;
                            if (policy.Blocks(screen.AppId)) return new Outcome.Blocked();
                            if (talk.HearsRefusal(screen)) return null;
                            bool IsStillThere(Listing list) => list.ShiftOf(left) is not null && list.ShiftOf(screen) is not null;
                            if (!talk.Lists.Any(IsStillThere)) sought = [];
                            if (sought is [] ? bearings.Any(bearing => bearing.IsShared && IsStillThere(bearing.List)) : !planned.Names(sought)) return null;
                            var isSaved = isBehind && talk.OpenEnd.IsSaved(screen, talk.Passed);
                            talk.Seen.Add(screen);
                            if (isSaved || isReturning && !screen.LooksLike(left))
                            {
                                (var stop, screen) = await GoBack(screen, app, talk, followUps, now => HasItem(now) || Way(now) is not null, cancel);
                                if (stop is not null) return stop;
                            }
                            if (planned is Step.Click(var item))
                            {
                                (var stop, screen) = await Roll(item, screen, app, talk, followUps, Way, IsRight, cancel);
                                if (stop is not null) return stop;
                            }
                            if (IsAnother(planned, screen, bearings)) refused = new Attempted.Stale(SharedName);
                            else if (IsMoved(screen)) refused = new Attempted.Stale(MovedList);
                            hasMoved = true;
                            hasTouched = false;
                            step = planned.Number is { } number && screen.NumberOf(number, plan.Snapshot) is { } found ? planned.Pointed(found) : planned;
                        }
                        else if (await ScreenAfterSaving(talk.OpenEnd, cancel) is { } now)
                        {
                            if (policy.Blocks(now.AppId)) return new Outcome.Blocked();
                            if (talk.HearsRefusal(now)) return null;
                            screen = now;
                            talk.Seen.Add(screen);
                            if (planned.Number is { } number && screen.NumberOf(number, plan.Snapshot) is { } found) step = planned.Pointed(found);
                        }
                        var isFollowing = isBlind || hasMoved && planned.Number is not null;
                        var (asked, seen) = planned.Number is null ? (step, screen) : (planned, plan.Snapshot);
                        string description = Describe(asked, seen), readable = Told(asked, seen);
                        // Passar de tela em tela não é clicar sem parar no mesmo lugar.
                        clicksInARow = step.IsClick && (!isFollowing || isRepeated || planned.Number is not null) ? clicksInARow + 1 : 0;
                        if (clicksInARow == ManyClicks + 1 && !await companion.Confirm(Tr($"Já foram {ManyClicks} cliques seguidos. Posso continuar?", $"That's {ManyClicks} clicks in a row. May I continue?"), cancel))
                        {
                            cancel.ThrowIfCancellationRequested();
                            return new Outcome.Declined();
                        }
                        if (IsEarly && talk.OpenEnd.IsUnsaved && OpenEnd.IsLast(step, screen))
                        {
                            talk.IsSettled = true;
                            return new Outcome.Declined();
                        }
                        if (step.TouchedPlace is null && talk.History.Contains(description + Unseen)) return new Outcome.Asked(NoChangeSeen(readable));
                        var isMover = step.MayMove(screen) && step.TouchedPlace is null;
                        var before = !isMover ? null : hasTouched ? await hands.Peek(cancel) : screen;
                        if (await WaitOut(followUps, cancel) || !followUps.IsEmpty)
                        {
                            isInterrupted = true;
                            return null;
                        }
                        talk.Before = before;
                        var isUnseen = isBlind && IsUnseenSwitch(step, screen, plan.Snapshot) && !shown.Any(screen.LooksLike);
                        switch (isUnseen ? new Attempted.Stale(Tr(" Veja antes se já está marcado.", " First check if it's already selected.")) : refused ?? await Attempt(step, screen, app, cancel, talk.Restrictions))
                        {
                            case Attempted.Performed:
                                hasActed = hasTouched = true;
                                hasDone |= !step.OnlyShows;
                                hasReturned = IsWayBack(step, screen);
                                last = (planned, step);
                                mayHaveMoved |= step.MayMove(screen);
                                talk.IsSettled = !hasDone;
                                talk.IsGoingWell = true;
                                talk.IdleLooks = 0;
                                talk.History.Add(description);
                                talk.OpenEnd = talk.OpenEnd.Add(step, screen, talk.History.Count - 1, before);
                                if (step.TouchedPlace is null) arePhotosOld = true; else needsPhoto = true;
                                if (step.TouchedPlace is not null && photos.Count > 0)
                                {
                                    if (await Trace.Timing(MeasureStage.Settle, () => Reaction(photos, region, cancel)) is not { } after)
                                    {
                                        talk.History[^1] += Unseen;
                                        talk.Failures++;
                                        talk.IsSettled = true;
                                        talk.IsGoingWell = false;
                                        return ++talk.Misses < MostMisses ? null : new Outcome.Asked(NoChangeSeen(readable));
                                    }
                                    talk.History[^1] += ": deu certo, a tela mudou";
                                    arePhotosOld = ReferenceEquals(after, photos);
                                    photos = after;
                                    talk.IsSettled = true;
                                    // O clique pode ter trazido outra janela para a frente.
                                    app = app with { Id = await hands.FrontmostAppId() };
                                }
                                if (step is Step.OpenApp(var name)) app = new(await hands.FrontmostAppId(), name);
                                break;
                            case Attempted.Different(var found):
                                talk.History.Add(Kept(found, description));
                                talk.IsSettled = talk.IsGoingWell = true;
                                talk.IdleLooks = 0;
                                return null;
                            case Attempted.Stale(var reason):
                                var failure = $"falhou: {description}.{reason}";
                                var isFromTheScreenBefore = hasMoved && planned.Number is not null && reason == "" || (reason == SharedName || reason == MovedList);
                                talk.History.Add(failure);
                                if (!isFromTheScreenBefore) talk.Failures++;
                                if (Enumerable.Reverse(talk.History).TakeWhile(done => done.StartsWith("falhou", StringComparison.Ordinal)).Count(done => done == failure) == SameFailures)
                                    return new Outcome.Asked(Tr($"Tentei três vezes {readable} e não deu certo.{reason} Quer que eu tente de outro jeito?", $"I tried three times to {readable} and it didn't work.{reason} Want me to try another way?"));
                                // O caminho andou até aqui, e a espera pela tela já foi feita.
                                talk.IsGoingWell = talk.IsSettled = isFollowing;
                                talk.IdleLooks = 0;
                                return null;
                            case Attempted.Ended(var outcome): return outcome;
                        }
                        break;
                }
            }
            cancel.ThrowIfCancellationRequested();
            return null;
        }
        finally
        {
            // Uma foto não traz outras. Ela só volta para quem está clicando por ela ou ainda não fez nada com a que recebeu.
            talk.Sees = needsPhoto || !hasActed && photos.Count > 0;
            if (hasDone && talk.IsGoingWell && !isInterrupted) talk.Screens++;
        }
    }

    private async Task<bool> SpeaksOfWhatAppeared(string summary, Snapshot? before, Snapshot? after, CancellationToken cancel)
    {
        HashSet<string> said = [.. Words(summary)];
        if (before is null || said.Count == 0 || await hands.Peek(cancel) is null) return false;
        string[][] known = [.. before.Elements.Select(element => Words(element.Label))];
        var now = after ?? await SettledScreen(before, patience / 3, cancel);
        return now.Elements.Any(item => item.Role != "text" && item.IsEnabled && Words(item.Label) is var name && name.Any(word => word.Length > 2)
            && name.All(said.Contains) && !known.Any(label => label.Take(name.Length).SequenceEqual(name)));
    }

    private const int MostStepsBack = 3;
    internal static readonly HashSet<string> WaysBack = ["voltar", "back"];
    private static readonly HashSet<string> TopOfPage = ["topo", "inicio", "top"];
    private static readonly HashSet<string> Browsers = ["chrome", "msedge", "firefox", "brave", "opera", "explorer"];

    private static Step? WayBack(Snapshot screen)
    {
        ScreenElement[] buttons = [.. screen.Elements.Where(element => element.IsEnabled && element.Role != "text" && Words(element.Label) is [var first, ..] name && WaysBack.Contains(first) && !TopOfPage.Overlaps(name))];
        var button = buttons.FirstOrDefault(element => Words(element.Label).Length == 1) ?? buttons.FirstOrDefault();
        return button is not null ? new Step.ClickRef(button.Ref) : Browsers.Contains(screen.AppId) ? new Step.Key("alt+left") : null;
    }

    private static bool IsWayBack(Step step, Snapshot screen)
    {
        var label = step switch
        {
            Step.Click(var name) => name,
            Step.ClickRef(var number, _) => screen.Elements.FirstOrDefault(element => element.Ref == number)?.Label ?? "",
            _ => "",
        };
        return Words(label) is [var first, ..] && WaysBack.Contains(first);
    }

    private async Task<(Outcome? Ending, Snapshot Screen)> GoBack(Snapshot screen, FrontApp app, Talk talk, FollowUps followUps, Func<Snapshot, bool> isThere, CancellationToken cancel)
    {
        for (var count = 0; count < MostStepsBack; count++)
        {
            if (await WaitOut(followUps, cancel)) screen = await hands.Snapshot(cancel);
            if (policy.Blocks(screen.AppId)) return (new Outcome.Blocked(), screen);
            if (!followUps.IsEmpty || isThere(screen) || count > 0 && talk.OpenEnd.HasLeftAChange || !screen.Elements.Any(OpenEnd.IsLast) || WayBack(screen) is not Step.ClickRef back) return (null, screen);
            var left = screen;
            var attempted = await Attempt(back, left, app, cancel, talk.Restrictions);
            if (attempted is Attempted.Ended(var ending)) return (ending, screen);
            if (attempted is Attempted.Performed)
            {
                talk.History.Add(Describe(back, left));
                talk.OpenEnd = talk.OpenEnd.Add(back, left, talk.History.Count - 1);
            }
            screen = await Trace.Timing(MeasureStage.Settle, () => NextScreen(left, patience, isThere, cancel, now => !now.LooksLike(left)));
            if (policy.Blocks(screen.AppId)) return (new Outcome.Blocked(), screen);
            talk.Seen.Add(screen);
            if (attempted is not Attempted.Performed) break;
        }
        return (null, screen);
    }

    private async Task<Outcome?> Tour(IReadOnlyList<string> names, Snapshot list, bool isInside, FrontApp app, Talk talk, FollowUps followUps, CancellationToken cancel)
    {
        var screen = list;
        Listing[] lists = [.. talk.Lists];
        List<string> read = [];
        var (problem, isOpen) = ("", false);
        foreach (var name in names)
        {
            if (await WaitOut(followUps, cancel)) screen = await hands.Snapshot(cancel);
            if (!followUps.IsEmpty) break;
            if (!IsListed(screen) && (read.Count > 0 || isInside && !talk.OpenEnd.IsUnsaved && talk.Passed.Any(IsListed)))
            {
                if (WayBack(screen) is not { } back)
                {
                    problem = " Não achei como voltar à lista.";
                    break;
                }
                if (await Go(back) is Attempted.Ended(var refusal)) return refusal;
                isOpen = false;
                var bearings = BearingsTo(new Step.Click(name), list, lists);
                bool IsShared(Snapshot now) => IsAnother(new Step.Click(name), now, bearings);
                bool IsRight(Snapshot now) => IsListed(now) && !IsShared(now) && !HasMoved(new Step.Click(name), now, list);
                if (!IsListed(screen)) screen = await Trace.Timing(MeasureStage.Settle, () => NextScreen(screen, patience / 3, now => IsListed(now) || WayFrom(now, bearings) is not null, cancel));
                var known = talk.History.Count;
                (var stop, screen) = await Roll(name, screen, app, talk, followUps, now => WayFrom(now, bearings), IsRight, cancel);
                if (stop is not null) return stop;
                talk.History.RemoveRange(known, talk.History.Count - known);
                if (await WaitOut(followUps, cancel)) screen = await hands.Snapshot(cancel);
                if (!followUps.IsEmpty) break;
                if (IsListed(screen) && !IsRight(screen))
                {
                    problem = $" “{name}” não abriu.{(IsShared(screen) ? SharedName : MovedList)}.";
                    break;
                }
            }
            if (policy.Blocks(screen.AppId)) return new Outcome.Blocked();
            var before = screen;
            var opening = await Go(new Step.Click(name));
            if (opening is Attempted.Ended(var outcome)) return outcome;
            if (opening is not Attempted.Performed || screen.LooksLike(before))
            {
                problem = $" “{name}” não abriu.{(opening is Attempted.Stale(var reason) ? reason : "")}";
                break;
            }
            if (policy.Blocks(screen.AppId)) return new Outcome.Blocked();
            talk.Seen.Add(screen);
            read.Add(name);
            isOpen = true;

            bool IsListed(Snapshot now) => Resolve(new Step.Click(name), now, now.AppId) is not null;
        }
        string[] left = [.. names.Skip(read.Count)];
        var open = isOpen ? $". A tela de “{read[^1]}” ficou aberta" : "";
        var done = read.Count == 0 ? "falhou: percorrer a lista." : $"{Claimed.TourOpening}{Quoted(read)}{open}{(left.Length == 0 ? "" : ".")}";
        talk.History.Add(done + problem + (left.Length == 0 ? "" : $" Falta: {Quoted(left)}"));
        talk.IsSettled = true;
        talk.IsGoingWell = read.Count > 0;
        talk.IdleLooks = 0;
        talk.Screens += Math.Max(0, read.Count - 1);
        if (read.Count == 0) talk.Failures++;
        return null;

        static string Quoted(IEnumerable<string> names) => string.Join(", ", names.Select(name => $"“{name}”"));

        async Task<Attempted> Go(Step step)
        {
            var attempted = await Attempt(step, screen, app, cancel, talk.Restrictions);
            if (attempted is Attempted.Performed) screen = await Trace.Timing(MeasureStage.Settle, () => SettledScreen(screen, patience, cancel));
            return attempted;
        }
    }

    private static string SharedName => Tr(" Há mais de um com esse nome na lista", " There's more than one with that name in the list");
    private static string MovedList => Tr(" A lista mudou de lugar, e esse nome pode ser de outro item", " The list moved, and that name may belong to another item");

    private static Bearing[] BearingsTo(Step step, Snapshot screen, IEnumerable<Listing> lists) => step is not Step.Click(var name) ? [] : [.. lists.Reverse().Select(list => Target(name, list.Rows) switch
    {
        TargetMatch.Found(var item) => new Bearing(list, Array.IndexOf(list.Rows, item), false),
        TargetMatch.Ambiguous => new Bearing(list, Target(name, screen.Elements) is TargetMatch.Found(var item) ? list.IndexOf(item, screen) : null, true),
        _ => null,
    }).OfType<Bearing>()];

    private static bool IsAnother(Step step, Snapshot screen, Bearing[] bearings) =>
        step is Step.Click(var name) && Target(name, screen.Elements) is TargetMatch.Found(var item) && bearings.Any(bearing => bearing.IsAnother(item, screen));

    private static bool HasMoved(Step step, Snapshot screen, Snapshot before)
    {
        if (step is Step.Click(var name))
            return Target(name, before.Elements) is TargetMatch.Found(var then) && Target(name, screen.Elements) is TargetMatch.Found(var now) && !screen.IsInPlace(now, then, before);
        return before.Elements.FirstOrDefault(element => element.Ref == step.Number) is { } old && screen.TwinOf(old, before) is { } twin && !screen.IsInPlace(twin, old, before);
    }

    private static ScrollDirection? WayFrom(Snapshot screen, Bearing[] bearings) => bearings.Select(bearing => bearing.WayFrom(screen)).FirstOrDefault(way => way is not null);

    private async Task<(Outcome? Ending, Snapshot Screen)> Roll(string name, Snapshot screen, FrontApp app, Talk talk, FollowUps followUps, Func<Snapshot, ScrollDirection?> way, Func<Snapshot, bool> isThere, CancellationToken cancel) =>
        isThere(screen) || way(screen) is not { } direction ? (null, screen) : await Seek([name], direction, screen, app, talk, followUps, cancel, now => way(now) == direction, isThere);

    private async Task<(Outcome? Ending, Snapshot Screen)> Seek(IReadOnlyList<string> texts, ScrollDirection direction, Snapshot first, FrontApp app, Talk talk, FollowUps followUps, CancellationToken cancel,
        Func<Snapshot, bool>? isAhead = null, Func<Snapshot, bool>? isThere = null)
    {
        (string Text, string Label)? Mention(Snapshot now) => isThere is null ? now.Mention(texts) : isThere(now) ? (texts[0], texts[0]) : null;
        talk.IsSettled = true;
        if (Mention(first) is { } there)
        {
            talk.History.Add($"“{there.Text}” já está na tela, em “{Snapshot.ShortName(there.Label)}”");
            if (++talk.IdleLooks > 1) talk.Failures++;
            return (talk.IdleLooks < MaxIdleLooks ? null : new Outcome.Asked(Tr("Não achei isso na tela. Pode dizer de outro jeito?", "I couldn't find that on the screen. Can you say it another way?")), first);
        }
        var start = Clock.Now;
        string[] goal = [.. texts.Select(text => $"“{text}”")];
        var screen = first;
        List<Snapshot> pages = [first];
        Trail trail = new(direction, first, isWhole: texts.Count == 0);
        Clocks clocks = new();
        var turns = 0;
        string? problem = null;
        var isAtEnd = false;
        (string Text, string Label)? found = null;
        while (found is null && (texts.Count == 0 ? !trail.IsFull : Clock.Now - start < LongestSeek))
        {
            if (await WaitOut(followUps, cancel) && await hands.Snapshot(cancel) is var now && now.AppId == app.Id)
            {
                screen = now;
                trail.Add(screen);
                pages.Add(screen);
                if ((found = Mention(screen)) is not null) break;
            }
            if (!followUps.IsEmpty) break;
            var before = screen;
            var isStill = true;
            foreach (var pause in new[] { TimeSpan.Zero, patience })
            {
                if (!isStill || problem is not null || !followUps.IsQuiet) break;
                await Task.Delay(pause, cancel);
                if (!followUps.IsQuiet) break;
                switch (await Attempt(new Step.Scroll(direction), screen, app, cancel, talk.Restrictions))
                {
                    case Attempted.Ended(var outcome): return (outcome, screen);
                    case Attempted.Stale(var reason): problem = reason; break;
                    default:
                        screen = await Trace.Timing(MeasureStage.Settle, () => SettledScreen(before, patience / 3, cancel));
                        if (!policy.Blocks(screen.AppId)) (screen, isStill) = await clocks.Settle(screen, before, () => hands.Snapshot(cancel), cancel);
                        break;
                }
                if (policy.Blocks(screen.AppId)) return (new Outcome.Blocked(), screen);
            }
            if (isStill && problem is null && !followUps.IsQuiet) continue;
            isAtEnd = problem is null && isStill;
            if (isAtEnd || problem is not null) break;
            turns++;
            trail.Add(screen);
            pages.Add(screen);
            found = Mention(screen);
            if (found is null && isAhead?.Invoke(screen) == false) break;
        }

        string rolled = $"rolei {turns} {(turns == 1 ? "vez" : "vezes")}", missing = string.Join(" nem ", goal);
        if (found is { } reached)
            talk.History.Add($"{(turns == 0 ? "esperei" : rolled)} e achei “{reached.Text}”" + (Words(reached.Text).SequenceEqual(Words(reached.Label)) ? "" : $", em “{Snapshot.ShortName(reached.Label)}”"));
        else if (turns == 0 && (isAtEnd || problem is not null))
        {
            var isShort = texts.Count == 0 && isAtEnd;
            talk.History.Add(isShort ? Claimed.AtTheEnd : $"falhou: rolar até {(texts.Count == 0 ? "o fim" : string.Join(" ou ", goal))}.{problem ?? " A tela não se mexeu"}");
            if (!isShort) talk.Failures++;
        }
        else if (isAtEnd)
        {
            string[] edge = texts.Count > 0 ? [] : [.. screen.Edge(direction, first).Where(label => label != "").Select(label => $"“{Snapshot.ShortName(label)}”")];
            var place = edge is [] ? "" : $". A lista {(direction is ScrollDirection.Down or ScrollDirection.Right ? "termina" : "começa")} em {string.Join(", ", edge)}";
            talk.History.Add("rolei até o fim" + (texts.Count == 0 ? place : $" e não achei {missing}"));
        }
        else if (followUps.IsEmpty) talk.History.Add(texts.Count == 0 ? $"{rolled}.{problem ?? " A lista continua: anote o que importa antes de seguir"}" : $"{rolled} e ainda não achei {missing}.{problem ?? " A lista continua"}");
        else talk.History.Add(rolled);
        talk.IsGoingWell = turns > 0;
        talk.IdleLooks = 0;
        if (turns == 0) return (null, screen);
        if (talk.Seen is [.., var last] && last.LooksLike(first)) talk.Seen.RemoveAt(talk.Seen.Count - 1);
        Snapshot[] known = [.. talk.Seen.Where(seen => seen.AppId == first.AppId && seen.WindowTitle == first.WindowTitle)];
        talk.Seen.Add(new(first.AppId, first.AppName, first.WindowTitle, trail.Rows(known)));
        talk.Lists.Remember(pages, direction);
        return (null, screen);
    }

    private async Task<Step?> ByColor(IReadOnlyList<Step> choices, Heard heard, Snapshot? screen, CancellationToken cancel)
    {
        if (screen is null or { IsCut: true } || choices is not [Step.Click(var name), ..] || heard.MentionsAnotherKind) return null;
        PaintedName? Look(Step step) => step is Step.Click(var label) && Target(label, screen.Elements) is TargetMatch.Missing ? PaintedName.Of(label) : null;
        if (Look(choices[0]) is not { } look || choices.Any(step => Look(step) != look) || !await hands.CanSee()) return null;
        try
        {
            if (look.Shape is { } shape) return look.Only(await hands.Shapes(shape, cancel)) is { } area ? new Step.ClickAt(new(name, area)) : null;
            return look.Only(await hands.Painted(screen.ClickableRefs, cancel)) is { } item ? new Step.ClickRef(item.Ref) : null;
        }
        catch (Exception error) when (error is not OperationCanceledException) { return null; }
    }

    /// <summary>Uma caixa de marcar que ninguém viu ainda: o clique poderia desmarcar o que você quer marcado.</summary>
    private static string NoChangeSeen(string description) => Tr($"Tentei {description}, mas não vi nada mudar na tela. Era isso mesmo?", $"I tried to {description}, but I didn't see anything change on the screen. Was that right?");

    private static bool IsUnseenSwitch(Step step, Snapshot screen, Snapshot plan) =>
        step is Step.Click(var label) && Target(label, screen.Elements) is TargetMatch.Found({ Role: "checkbox" or "toggle" } target) && !screen.HasKept(target, plan);

    /// <summary>Entre um texto e um botão com o mesmo nome, é no botão que se clica.</summary>
    private static TargetMatch Target(string label, IReadOnlyList<ScreenElement> elements)
    {
        var match = ReflexParser.Labels(label).Select(name => TargetMatcher.MatchTarget(name, elements)).FirstOrDefault(match => match is not TargetMatch.Missing) ?? new TargetMatch.Missing();
        return match is TargetMatch.Ambiguous(var same) && same.Where(element => element.Role != "text").ToArray() is [var control] ? new TargetMatch.Found(control) : match;
    }

    private abstract record Attempted
    {
        public sealed record Performed : Attempted;
        public sealed record Different(string Found) : Attempted;
        /// <summary>A tela não é mais a que o passo supunha. O texto, se houver, conta ao modelo o que mudou.</summary>
        public sealed record Stale(string Reason = "") : Attempted;
        public sealed record Ended(Outcome Outcome) : Attempted;
    }

    private sealed record FrontApp(string Id, string Name);

    /// <summary>
    /// expected é o app em que o passo conta que está. Sem conferir, o texto de uma nota cairia na conversa que você abriu
    /// enquanto o modelo pensava.
    /// </summary>
    private async Task<Attempted> Attempt(Step step, Snapshot? snapshot, FrontApp? expected, CancellationToken cancel, Restrictions? restrictions = null, bool isRetry = false)
    {
        if (step is Step.StopWatching)
        {
            await companion.StopWatching();
            return new Attempted.Performed();
        }
        var app = await hands.FrontmostAppId();
        if (expected is not null && expected.Id != app && !step.OpensApp) return new Attempted.Stale(Tr($" O app da frente deixou de ser {expected.Name}.", $" {expected.Name} is no longer the front app."));
        if (step.PressesReturn && snapshot?.AppId != app && !policy.Blocks(app)) snapshot = await hands.Peek(cancel) ?? await hands.Snapshot(cancel);
        var under = step.TouchedPlace is { } place ? await hands.NameAt(place) : "";
        if (Resolve(step, snapshot, app, under) is not { } resolved) return new Attempted.Stale();
        if (resolved.IsSecure) return new Attempted.Ended(new Outcome.Blocked());
        // O plano pode ter aberto outro app ou trocado de aba depois da leitura, e o Enter dele cairia numa conversa.
        var readTitle = snapshot?.AppId == app ? snapshot.WindowTitle : "";
        var title = expected is null ? readTitle : $"{readTitle} {await hands.WindowTitle()}";
        if (restrictions?.Forbids(resolved.Judged, app, policy.EnterActs(app, title)) is { } forbidden) return new Attempted.Stale($" A pessoa pediu para não {forbidden}. Siga sem isso");
        switch (policy.VerdictFor(resolved.Judged, app, title, resolved.Replaced, resolved.Notices))
        {
            case Verdict.Block: return new Attempted.Ended(new Outcome.Blocked());
            case Verdict.Allow: break;
            case Verdict.Confirm:
                var loss = resolved.Replaced == "" ? "" : Tr(", no lugar do texto que já está lá", ", replacing the text that's already there");
                var notice = policy.Warning(resolved.Notices) is { } warning ? Tr($" A tela diz: “{Snapshot.ShortName(warning)}”", $" The screen says: “{Snapshot.ShortName(warning)}”") : "";
                var isFlagged = await FlagsOneOfMany(resolved.Action, snapshot, cancel);
                string act = Told(resolved.Judged, snapshot) + loss, marked = isFlagged ? Tr(" É o que marquei na tela.", " It's the one I marked on the screen.") : "";
                var isAllowed = await companion.Confirm(Tr($"Posso {act}?", $"May I {act}?") + marked + notice, cancel);
                if (isFlagged) await Tries(new HandAction.Unflag(), CancellationToken.None);
                if (!isAllowed)
                {
                    // Esc com a pergunta na tela larga o pedido inteiro. Não é uma recusa.
                    cancel.ThrowIfCancellationRequested();
                    return new Attempted.Ended(new Outcome.Declined());
                }
                if (await hands.FrontmostAppId() != app) return new Attempted.Stale();
                if (step.TouchedPlace is { } asked && await hands.NameAt(asked) != under) return new Attempted.Ended(new Outcome.Cancelled());
                break;
        }
        cancel.ThrowIfCancellationRequested();
        var progress = Told(resolved.Judged, snapshot);
        await companion.Tell(char.ToUpperInvariant(progress[0]) + progress[1..]);
        try
        {
            await hands.Perform(resolved.Action, cancel);
            return new Attempted.Performed();
        }
        catch (SecureFieldRefusedException) { return new Attempted.Ended(new Outcome.Blocked()); }
        catch (UnexpectedValueException error) { return new Attempted.Different(error.Found); }
        catch (ElementGoneException error) when (!isRetry && snapshot is not null)
        {
            var now = await hands.Snapshot(cancel);
            var found = step.Number is { } old ? now.NumberOf(old, snapshot) : null;
            if (now.AppId != snapshot.AppId || step.Number is not null && found is null) return new Attempted.Stale($" {error.Message}");
            Log.Write("plano", "a tela foi refeita, e o item foi achado de novo");
            return await Attempt(found is { } number ? step.Pointed(number) : step, now, expected, cancel, restrictions, isRetry: true);
        }
        catch (Exception error)
        {
            cancel.ThrowIfCancellationRequested();
            return new Attempted.Stale(error is HandsException or ElementGoneException or SightRefusedException ? $" {error.Message}" : "");
        }
    }

    private async Task<bool> FlagsOneOfMany(HandAction action, Snapshot? screen, CancellationToken cancel)
    {
        if (IsEarly || action is not HandAction.Press(var number, _) || screen?.Elements.FirstOrDefault(element => element.Ref == number) is not { } item) return false;
        return screen.Elements.Count(element => element.Role == item.Role && Words(element.Label).SequenceEqual(Words(item.Label))) > 1 && await Tries(new HandAction.Flag(number), cancel);
    }

    private async Task<bool> Tries(HandAction action, CancellationToken cancel)
    {
        try { await hands.Perform(action, cancel); }
        catch { return false; }
        return true;
    }

    /// <summary>Judged é o passo com o rótulo real do elemento: é por ele que a trava decide e pergunta, não pelo que foi dito.</summary>
    private sealed record Resolved(HandAction Action, Step Judged)
    {
        /// <summary>O texto que some do campo com este passo.</summary>
        public string Replaced { get; init; } = "";
        public bool IsSecure { get; init; }
        /// <summary>Os textos perto do botão, que dizem o que um "OK" vai fazer.</summary>
        public IReadOnlyList<string> Notices { get; init; } = [];
    }

    /// <summary>O texto de um aviso fica a poucos itens do botão dele. Mais longe, já é outro assunto.</summary>
    private const int NoticeReach = 8;
    private const int LongestNotice = 30;
    private static readonly HashSet<string> Options = ["radio", "checkbox", "toggle", "item"];

    /// <param name="under">O nome do que está mesmo embaixo do ponto em que o passo mexe.</param>
    private Resolved? Resolve(Step step, Snapshot? snapshot, string frontmostApp, string under = "")
    {
        IReadOnlyList<ScreenElement> elements = snapshot?.AppId == frontmostApp ? snapshot.Elements : [];
        ScreenElement? Element(int number) => elements.FirstOrDefault(element => element.Ref == number && element.IsEnabled);
        string[] Texts(IEnumerable<ScreenElement> some) => [.. some.Where(element => element.Role == "text").Select(element => element.Label)];
        string[] Around(int number)
        {
            var place = elements.TakeWhile(element => element.Ref != number).Count();
            return place == elements.Count ? [] : Texts(elements.Take(place + NoticeReach + 1).Skip(place - NoticeReach));
        }
        switch (step)
        {
            case Step.OpenApp(var name): return new(new HandAction.OpenApp(parser.Apps.Closest(name) ?? name), step);
            case Step.Type(var text): return new(new HandAction.Type(text), step);
            case Step.Key(var keys):
                return KeyCombo.Parse(keys) is null ? null : new(new HandAction.Key(keys), step) { Notices = elements.Count > LongestNotice ? [] : Texts(elements) };
            case Step.Scroll(var direction): return new(new HandAction.Scroll(direction), step);
            case Step.Click(var label):
                return Target(label, elements) is TargetMatch.Found(var found)
                    ? new(new HandAction.Press(found.Ref), new Step.Click(found.Label)) { Notices = Around(found.Ref) } : null;
            case Step.Choose(var label):
                // Clicar numa caixa marcada a desmarcaria.
                ScreenElement[] options = [.. elements.Where(element => Options.Contains(element.Role))];
                var chosen = ReflexParser.Labels(label).FirstOrDefault(name => options.Any(element => Words(element.Label).SequenceEqual(Words(name)))) ?? ReflexParser.WithoutTail(label);
                return TargetMatcher.MatchTarget(chosen, options) is TargetMatch.Found(var option)
                    && Words(option.Label).SequenceEqual(Words(chosen)) && option.Value != "checked"
                    ? new(new HandAction.Press(option.Ref), new Step.Click(option.Label)) { Notices = Around(option.Ref) } : null;
            case Step.FillField(var name, var text, var replaces):
                return elements.Where(element => element.Role == "field" && element.IsEnabled && Words(element.Label).SequenceEqual(Words(name))).ToArray() is [var only]
                    && (replaces || only.Value == "") ? Resolve(new Step.Fill(only.Ref, text), snapshot, frontmostApp) : null;
            case Step.ClickRef(var number, var button):
                return Element(number) is { } target ? new(new HandAction.Press(number, button), new Step.Click(target.Label)) { Notices = Around(number) } : null;
            case Step.ClickAt(var spot):
                // O nome que o modelo deu e o do botão de verdade embaixo do ponto: basta um dos dois ser perigoso.
                return new(new HandAction.ClickAt(spot.Center, spot.Button), new Step.Click(spot.FullName(under))) { Notices = elements.Count > LongestNotice ? [] : Texts(elements) };
            case Step.Drag(var thing, var goal):
                return new(new HandAction.Drag(thing.Center, goal.Center), new Step.Drag(thing, new(goal.FullName(under), goal.Area)));
            case Step.PointAt(var spot, var style): return new(new HandAction.Mark(spot.Outline, style), step);
            case Step.Draw(var sketch): return new(new HandAction.Draw(sketch), step);
            case Step.Clear: return new(new HandAction.Clear(), step);
            case Step.PointRef(var number, var style):
                return elements.Any(element => element.Ref == number) ? new(new HandAction.Point(number, style), step) : null;
            case Step.Fill(var number, var text):
                return Element(number) is { } field ? new(new HandAction.Fill(number, text), step) { Replaced = field.Value, IsSecure = field.IsSecure } : null;
            default: return null;
        }
    }

    private static string Describe(Step step, Snapshot? snapshot) => In(Language.Portuguese, () => Told(step, snapshot));

    private static string Told(Step step, Snapshot? snapshot)
    {
        string Label(int number) => snapshot?.Elements.FirstOrDefault(element => element.Ref == number)?.Label ?? Tr($"elemento {number}", $"item {number}");
        return step switch
        {
            Step.OpenApp(var name) => Tr($"abrir {name}", $"open {name}"),
            Step.Click("") => Tr("clicar num botão sem nome", "click a button with no name"),
            Step.Click(var label) => Tr($"clicar em “{Snapshot.ShortName(label)}”", $"click “{Snapshot.ShortName(label)}”"),
            Step.Choose(var label) => Told(new Step.Click(label), null),
            Step.FillField(var name, var text, _) =>
                Filling(snapshot?.Elements.FirstOrDefault(element => Words(element.Label).SequenceEqual(Words(name)))?.Label ?? name, text),
            Step.ClickRef(var number, _) => Told(new Step.Click(Label(number)), null),
            Step.ClickAt(var spot) => Told(new Step.Click(spot.Name), null),
            Step.Draw(var sketch) => Tr("desenhar", "draw") + (sketch.Note == "" ? "" : $" “{Snapshot.ShortName(sketch.Note)}”"),
            Step.Clear => Tr("limpar os desenhos", "clear the drawings"),
            Step.StopWatching => Tr("parar de olhar", "stop watching"),
            Step.PointAt(var spot, _) => Tr($"mostrar “{Snapshot.ShortName(spot.Name)}”", $"show “{Snapshot.ShortName(spot.Name)}”"),
            Step.Drag(var thing, var goal) => Tr($"arrastar “{Snapshot.ShortName(thing.Name)}” até “{Snapshot.ShortName(goal.Name)}”", $"drag “{Snapshot.ShortName(thing.Name)}” to “{Snapshot.ShortName(goal.Name)}”"),
            Step.PointRef(var number, _) => Tr($"mostrar “{Snapshot.ShortName(Label(number))}”", $"show “{Snapshot.ShortName(Label(number))}”"),
            Step.Fill(var number, var text) => Filling(Snapshot.ShortName(Label(number)), text),
            Step.Type(var text) => Tr($"digitar “{text}”", $"type “{text}”"),
            Step.Key(var keys) => Tr($"apertar {keys}", $"press {keys}"),
            Step.Scroll(var direction) => Tr($"rolar para {Name(direction)}", $"scroll {direction.ToString().ToLowerInvariant()}"),
            _ => Tr("parar", "stop"),
        };
    }

    private static string Filling(string name, string text) => Tr($"preencher “{name}” com “{text}”", $"fill “{name}” with “{text}”");

    private static string Name(ScrollDirection direction) => direction switch
    {
        ScrollDirection.Up => "cima",
        ScrollDirection.Down => "baixo",
        ScrollDirection.Left => "a esquerda",
        _ => "a direita",
    };
}
