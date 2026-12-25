namespace Rasante.Core;

/// <summary>
/// Transforma o que você vai falando em pedidos, um de cada vez, e adianta o que dá com a frase ainda no meio.
/// Supõe que tudo é chamado e retomado na mesma thread, a da interface: quem cria precisa ter um SynchronizationContext.
/// </summary>
public sealed class Conversation : ICompanion
{
    /// <summary>Ninguém lê a pergunta e começa a responder antes disto: um "sim" mais cedo era para outra pessoa.</summary>
    private static readonly TimeSpan QuickestReply = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan Memory = TimeSpan.FromSeconds(180);
    private const int MostRemembered = 5;

    /// <summary>As mãos pararam: o pedido acabou ou há uma pergunta na tela.</summary>
    public Action OnRest { get; set; } = () => { };
    /// <summary>Com a escuta ligada, dá para responder falando.</summary>
    public bool IsListening { get; set; }
    /// <summary>Se só atende quem começa pelo nome.</summary>
    public Func<bool> NeedsName { get; set; } = () => false;

    /// <summary>O que dá para clicar e preencher na tela, na última leitura. Vazio se não se sabe.</summary>
    public Func<IReadOnlyList<string>> Labels { get; set; } = () => [];
    public Func<IReadOnlyList<LabelCorrection>> Corrections { get; set; } = () => [];
    public Func<IReadOnlyList<Routine>> Routines { get; set; } = () => [];
    public Action<string> OnLocalStep { get; set; } = _ => { };
    public Action<Measure> OnMeasure { get; set; } = _ => { };
    public Action<Moment> OnMoment { get; set; } = _ => { };

    private readonly ReflexParser parser;
    private readonly IDisplay display;
    private readonly TimeSpan answerLimit;
    /// <summary>Depois de atender, por quanto tempo não é preciso repetir o nome.</summary>
    private readonly TimeSpan attention;
    private readonly Engine engine;
    private TimeSpan attentiveUntil = Clock.Now;

    private TimeSpan voiceSince = Clock.Now;
    private TimeSpan askedAt = Clock.Now;
    private string ActiveQuestion { get; set { field = value; OnMoment(Moment); } } = "";
    /// <summary>O que já foi adiantado da frase que ainda está sendo dita.</summary>
    private Engine.HeadStart? headStart;
    /// <summary>O que está sendo feito dela agora, para a legenda.</summary>
    private string? doing;
    private string hearing = "";
    private Engine.EarlyRequest? early;
    private readonly List<Request> waiting = [];
    private CancellationTokenSource? Running { get; set { field = value; OnMoment(Moment); } }
    /// <summary>O pedido que está sendo feito, como foi ouvido.</summary>
    private string current = "";
    /// <summary>Só existe enquanto o modelo cuida do pedido: o que você disser entra nele.</summary>
    private FollowUps? followUps;
    private bool isPausedByGuess;
    private Trace trace = new(MeasureMode.Voice);
    private readonly List<(string Text, TimeSpan At)> recent = [];
    /// <summary>O pedido que ficou esperando uma resposta sua.</summary>
    private OpenQuestion? openQuestion;
    /// <summary>O que está sendo vigiado, do mais antigo ao mais novo.</summary>
    private readonly List<(Watch Watch, CancellationTokenSource Stop)> watches = [];
    private const int MostWatches = 3;
    private (Heard Said, TimeSpan At)? openText;
    private readonly TimeSpan breath;

    private sealed class Request(Heard heard, Engine.HeadStart? headStart = null, Engine.EarlyRequest? early = null, Trace? trace = null, bool isWritten = false, bool goesOn = false)
    {
        public Heard Heard { get; } = heard;
        public bool GoesOn { get; } = goesOn;
        public bool IsWritten { get; } = isWritten;
        public Engine.HeadStart? HeadStart { get; } = headStart;
        public Engine.EarlyRequest? Early { get; } = early;
        public Trace? Trace { get; } = trace;
    }

    public Conversation(ReflexParser parser, IHands hands, IBrain brain, IDisplay display, TimeSpan? patience = null, TimeSpan? answerLimit = null, TimeSpan? attention = null, TimeSpan? breath = null)
    {
        this.parser = parser;
        this.display = display;
        this.answerLimit = answerLimit ?? OpenQuestion.Lifetime;
        this.attention = attention ?? TimeSpan.FromSeconds(10);
        this.breath = breath ?? TimeSpan.FromMilliseconds(1500);
        engine = new(parser, hands, brain, this, patience);
    }

    /// <summary>Adiantar algo só faz sentido se a frase vai virar um pedido novo.</summary>
    private bool IsFree => Running is null && !IsWaitingForAnswer && !display.IsAsking && !display.IsTyping;
    internal bool IsWorking => Running is not null;
    private Moment Moment => ActiveQuestion != "" ? Moment.Asking : IsWorking ? Moment.Working : Moment.Idle;
    private bool IsWaitingForAnswer => openQuestion?.IsOpen() ?? false;

    /// <summary>Conversa na sala não aparece na tela nem vai para o modelo. Com um pedido em andamento, o que se diz é sobre ele.</summary>
    private bool IsForMe(Heard heard) =>
        !NeedsName() || heard.IsCalled || Running is not null || IsWaitingForAnswer || display.IsAsking || voiceSince < attentiveUntil || parser.Stops(heard);

    public void VoiceBegan()
    {
        voiceSince = Clock.Now;
        trace = new(MeasureMode.Voice);
    }

    public void Preview(Heard heard)
    {
        if (!IsForMe(heard)) return;
        trace.Heard();
        if (followUps is { IsPaused: false } && (SpokenControls.MayBePausing(heard) || IsStop(heard)))
        {
            isPausedByGuess = true;
            followUps.Hold();
            return;
        }
        hearing = Best(heard);
        ShowHearing();
        Advance(GoingOn(heard) ?? heard);
    }

    private Heard? GoingOn(Heard heard)
    {
        if (!IsFree || openText is not var (said, at) || voiceSince - at >= breath) return null;
        if (IsStop(heard) || HandsFree.SoundsLikeStop(heard) || SpokenControls.In(heard) is not null || HandsFree.SpokenAnswer(heard) is not null || Routine.Trigger(heard) is not null) return null;
        return parser.Joined(said, heard);
    }

    private void ShowHearing() =>
        display.Caption(doing is null ? hearing : $"{hearing}\n{doing}…", doing is null ? CaptionKind.Heard : CaptionKind.Working, TimeSpan.FromSeconds(4));

    /// <summary>Faz os pedidos que já fecharam, com a frase ainda no meio.</summary>
    private void Advance(Heard heard, bool hasPaused = false)
    {
        if (!IsFree || Routine.Trigger(heard) is not null) return;
        var next = Trace.With(trace, () => engine.HeadStartOn(heard, headStart, early, hasPaused, Remembered));
        if (next is null || next == headStart) return;
        headStart = next;
        early = null;
        RestAfter(next);
    }

    private async void RestAfter(Engine.HeadStart start)
    {
        await start.Finished();
        if (headStart == start && Running is null) OnRest();
    }

    /// <summary>
    /// A frase parece ter acabado: digita o que foi ditado e pede o plano do resto, sem agir ainda. Se ela continuar, este
    /// pedido só serve para o pedaço que fechou.
    /// </summary>
    public void MayHaveEnded(Heard heard)
    {
        if (!IsFree || !IsForMe(heard) || HandsFree.SpokenAnswer(heard) is not null || Routine.Trigger(heard) is not null) return;
        var whole = GoingOn(heard);
        heard = whole ?? heard;
        Advance(heard, hasPaused: true);
        var labels = Labels();
        if (headStart is null && (parser.RecoveredLabel(heard, labels) is not null || HasCorrection(heard))) return;
        early?.Dispose();
        early = Trace.With(trace, () => engine.Anticipate(headStart is null ? parser.VisualReading(heard, labels) : heard, headStart, whole is null ? Remembered : [.. Remembered.SkipLast(1)], labels));
    }

    private bool HasCorrection(Heard heard) =>
        heard.Readings.Any(reading => parser.Parse(reading.Text) is Step.Click(var name) && Corrections().Any(saved => Words(saved.Spoken).SequenceEqual(Words(name))));

    private void DropGuess()
    {
        if (isPausedByGuess) followUps?.Resume();
        isPausedByGuess = false;
    }

    public void Ended(Heard heard, TimeSpan silence = default)
    {
        if (SpokenControls.In(heard) is null) DropGuess(); else isPausedByGuess = false;
        var whole = GoingOn(heard);
        var request = new Request(whole ?? heard, headStart, early, trace, goesOn: whole is not null);
        trace.Begin(silence);
        trace = new(MeasureMode.Voice);
        (headStart, early, doing) = (null, null, null);
        Receive(request, heard);
        // Só quem entrou na fila ainda precisa do pedido adiantado.
        if (!waiting.Contains(request)) request.Early?.Dispose();
    }

    private void Receive(Request request, Heard heard)
    {
        if (!IsForMe(heard)) return;
        if (display.IsAsking)
        {
            Reply(heard);
            return;
        }
        openText = parser.OpenText(request.Heard) is { } text ? (text, Clock.Now) : null;
        // Quem está escrevendo não está falando com o Rasante. Só "para" vale sempre.
        if (!display.IsTyping || parser.Stops(heard)) Handle(request);
    }

    /// <summary>Só o nome, sem pedido nenhum.</summary>
    public void Called()
    {
        attentiveUntil = Clock.Now + attention;
        if (IsFree) display.Show(Tr("Pode falar.", "Go ahead, I'm listening."), TimeSpan.FromSeconds(2));
    }

    public void Wrote(string text)
    {
        var written = new Trace(MeasureMode.Text);
        written.Begin();
        Handle(new(new(text), trace: written, isWritten: true));
    }

    /// <summary>Era barulho, ou você desistiu da frase no meio.</summary>
    public void Forget()
    {
        DropGuess();
        headStart?.Cancel();
        early?.Dispose();
        (headStart, early, doing) = (null, null, null);
    }

    public void Interrupt()
    {
        foreach (var request in waiting) request.Early?.Dispose();
        waiting.Clear();
        // O que você disser daqui em diante é outro pedido, mesmo que este ainda esteja parando.
        followUps = null;
        openQuestion = null;
        openText = null;
        Forget();
        Running?.Cancel();
        display.AnswerQuestion(false);
    }

    /// <summary>Na dúvida, não: qualquer "não" ou "para" recusa.</summary>
    private void Reply(Heard heard)
    {
        var isRefusal = heard.Readings.Any(reading => reading.HasNo) || IsStop(heard);
        var answer = isRefusal ? false : HandsFree.SpokenAnswer(heard, ActiveQuestion);
        if (answer == false || answer == true && voiceSince - askedAt > QuickestReply) display.AnswerQuestion(answer == true);
        else if (ActiveQuestion != "") display.RepeatQuestion(Tr($"Não entendi. {ActiveQuestion} Diga “sim, pode” ou “não”.", $"I didn't get that. {ActiveQuestion} Say “yes, go ahead” or “no”."));
    }

    private bool IsStop(Heard heard) => parser.Stops(heard) || IsWorking && HandsFree.SoundsLikeStop(heard);

    private void Handle(Request request)
    {
        if (request.IsWritten ? parser.Stops(request.Heard) : IsStop(request.Heard))
        {
            if (Running is null && headStart is null && !IsWaitingForAnswer && watches.Count > 0)
            {
                ForgetWatches();
                display.Show(Tr("Parei de olhar.", "I stopped watching."), TimeSpan.FromSeconds(2));
            }
            Interrupt();
            return;
        }
        if (SpokenControls.In(request.Heard) is { } control)
        {
            if (followUps is not null)
            {
                if (control == SpokenControl.Pause) followUps.Pause(); else followUps.Resume();
                return;
            }
            if (control == SpokenControl.Pause && Running is not null)
            {
                Interrupt();
                return;
            }
            if (control == SpokenControl.Pause && !SpokenControls.IsForThePlayer(request.Heard)) return;
        }
        // Um "sim" solto, sem pergunta, é conversa.
        if (HandsFree.SpokenAnswer(request.Heard) is not null && !IsWaitingForAnswer) return;
        if (followUps is not null)
        {
            followUps.Add(request.Heard);
            current += $" · {Best(request.Heard)}";
            if (followUps.IsPaused) ShowPaused(); else Tell(Tr("Ajustando", "Adjusting"));
            return;
        }
        Enqueue(request);
    }

    private void Enqueue(Request request)
    {
        waiting.Add(request);
        if (Running is null) RunWaiting();
    }

    /// <summary>async void de propósito: um erro inesperado aparece na thread da interface, em vez de deixar o app surdo e calado.</summary>
    private async void RunWaiting()
    {
        Running = new();
        var cancel = Running.Token;
        // Só começa depois que quem chamou terminar, como a Task do Swift: duas frases na mesma vez são dois pedidos.
        await Task.Yield();
        while (waiting.Count > 0 && !cancel.IsCancellationRequested)
        {
            var request = waiting[0];
            waiting.RemoveAt(0);
            var measured = request.Trace ?? new(MeasureMode.Voice);
            if (request.Trace is null) measured.Begin();
            if (Routine.Trigger(request.Heard) is { } name)
            {
                request.HeadStart?.Cancel();
                request.Early?.Dispose();
                openQuestion = null;
                current = Best(request.Heard);
                var ending = Routines().Where(routine => routine.Key == name).ToArray() is [var routine] && name != ""
                    ? await Trace.With(measured, () => engine.RunRoutine(routine, cancel)) : new Outcome.Failed(Tr("Não reconheci a rotina. Confira o nome nos ajustes.", "I didn't recognize that routine. Check its name in the settings."));
                OnMeasure(measured.Finish(ending));
                OnRest();
                Report(ending, request.Heard);
                attentiveUntil = Clock.Now + attention;
                Remember(ending);
                continue;
            }
            var labels = Labels();
            var heard = parser.Request(request.Heard, openQuestion);
            var canCorrect = !request.IsWritten && request.HeadStart is null && openQuestion is null;
            if (canCorrect) heard = parser.VisualReading(heard, labels);
            openQuestion = null;
            if (request.GoesOn && recent.Count > 0) recent.RemoveAt(recent.Count - 1);
            current = Best(request.Heard);
            display.Caption(current, CaptionKind.Heard, null);
            display.TurnPage();
            var start = Clock.Now;
            var said = new FollowUps();
            var isChase = parser.EndsInAChase(heard);
            if (isChase || parser.NeedsModel(heard, labels)) followUps = said;
            canCorrect &= !isChase && (parser.RecoveredLabel(heard, labels) is not null
                || labels.Count > 0 && heard.Readings.All(reading => parser.IsUnseenClick(reading, labels)) && !parser.NeedsEyes(heard));
            var correction = canCorrect ? await Trace.With(measured, () => engine.CorrectedClick(heard, request.Early, Corrections(), cancel)) : null;
            if (correction is not null) request.Early?.Dispose();
            var outcome = correction ?? await Trace.With(measured, () => engine.Run(heard, request.HeadStart, request.Early, Remembered, said, cancel));
            OnMeasure(measured.Finish(outcome));
            followUps = null;
            // O que foi dito no último instante, tarde demais para entrar neste pedido, vira o próximo.
            if (!cancel.IsCancellationRequested) waiting.InsertRange(0, said.Take().Select(late => new Request(late)));
            OnRest();
            Log.Write("pedido", $"{outcome.Kind} em {Log.Milliseconds(Clock.Now - start)}");
            Report(outcome, heard);
            if (outcome is Outcome.Done && correction is null && !cancel.IsCancellationRequested) KeepLocalStep(heard);
            attentiveUntil = outcome is Outcome.Ignored ? Clock.Now : Clock.Now + attention;
            Remember(outcome);
        }
        Running = null;
        if (waiting.Count > 0) RunWaiting();
    }

    private void KeepLocalStep(Heard heard)
    {
        if (heard.Readings is not [{ Text: var command }, ..] || parser.Sequence(command).Count > 0) return;
        switch (parser.Parse(command))
        {
            case Step.OpenApp(var app): OnLocalStep(Tr($"Abre {app}", $"Open {app}")); break;
            case Step.Scroll: OnLocalStep(command); break;
        }
    }

    /// <summary>Quem cala não consente: sem resposta a tempo, um "sim" dito mais tarde, numa conversa, não vale.</summary>
    public async Task<bool> Confirm(string question, CancellationToken cancel = default)
    {
        // Interrompido um instante antes, o pedido não pergunta mais nada.
        if (cancel.IsCancellationRequested) return false;
        OnRest();
        using var answered = new CancellationTokenSource();
        _ = Expire(answered.Token);
        askedAt = Clock.Now;
        ActiveQuestion = question;
        var answer = await display.Ask(IsListening ? Tr($"{question} Diga “sim, pode” ou “não”.", $"{question} Say “yes, go ahead” or “no”.") : question);
        ActiveQuestion = "";
        answered.Cancel();
        Log.Write("pedido", $"pergunta respondida em {Log.Milliseconds(Clock.Now - askedAt)}: {(answer ? "true" : "false")}");
        return answer;
    }

    private async Task Expire(CancellationToken answered)
    {
        await Task.Delay(answerLimit, answered).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        if (!answered.IsCancellationRequested) display.AnswerQuestion(false);
    }

    private IReadOnlyList<string> Remembered => [.. recent.Where(request => Clock.Now - request.At < Memory).Select(request => request.Text)];

    private void Remember(Outcome outcome)
    {
        var ending = outcome switch
        {
            Outcome.Done(var summary) => summary == "" ? "feito" : summary,
            Outcome.Asked(var question) => $"perguntei: {question}",
            Outcome.Declined => "a pessoa não deixou",
            Outcome.Failed => "não deu certo",
            Outcome.Cancelled => "a pessoa interrompeu",
            Outcome.Watching(var watch) => $"fiquei de avisar quando {watch.Goal}",
            _ => null,
        };
        if (ending is null) return;
        recent.Add(($"“{Snapshot.Tamed(current)}” → {Snapshot.Tamed(ending)}", Clock.Now));
        if (recent.Count > MostRemembered) recent.RemoveAt(0);
    }

    /// <summary>Embaixo do que foi ouvido, para dar para ver na hora se ele entendeu errado.</summary>
    public Task Tell(string progress)
    {
        if (Running is not null) display.Caption($"{current}\n{progress}…", CaptionKind.Working, null);
        else if (headStart is not null)
        {
            doing = progress;
            ShowHearing();
        }
        return Task.CompletedTask;
    }

    public Task Saw()
    {
        display.Flash();
        return Task.CompletedTask;
    }

    public Task Paused()
    {
        OnRest();
        ShowPaused();
        return Task.CompletedTask;
    }

    private void ShowPaused() => display.Caption(Tr($"{current}\nPausado. Diga “continua” ou “para”.", $"{current}\nPaused. Say “continue” or “stop”."), CaptionKind.Working, null);

    public Task StopWatching()
    {
        ForgetWatches();
        return Task.CompletedTask;
    }

    /// <summary>Para tudo que está sendo vigiado.</summary>
    public void ForgetWatches()
    {
        foreach (var (_, stop) in watches) stop.Cancel();
        watches.Clear();
        ShowWatches();
    }

    private void ShowWatches() => display.Watching([.. watches.Select(one => one.Watch.Goal)]);

    public Task YourTurn()
    {
        // A mão da pessoa no mouse agora faz parte.
        OnRest();
        Tell(Tr("Sua vez. Eu espero", "Your turn. I'll wait"));
        display.TurnPage();
        return Task.CompletedTask;
    }

    /// <summary>Vigiar não ocupa: outros pedidos seguem enquanto isso.</summary>
    private async void Begin(Watch watch)
    {
        if (watches.Count == MostWatches)
        {
            watches[0].Stop.Cancel();
            watches.RemoveAt(0);
        }
        var stop = new CancellationTokenSource();
        watches.Add((watch, stop));
        ShowWatches();
        display.Show(Tr($"De olho. Aviso quando {watch.Goal}.", $"Watching. I'll tell you when {watch.Goal}."), TimeSpan.FromSeconds(4));
        await Task.Yield();
        var ending = await engine.KeepWatch(watch, stop.Token);
        if (watches.RemoveAll(one => one.Stop == stop) == 0) return;
        ShowWatches();
        switch (ending)
        {
            case WatchEnding.Happened(var news):
                display.Alert(news);
                if (watch.Then != "") Enqueue(new(new(watch.Then)));
                break;
            case WatchEnding.Failed(var reason): display.Alert(Tr($"Parei de olhar. {reason}", $"I stopped watching. {reason}")); break;
            case WatchEnding.Expired: display.Alert(Tr($"Parei de olhar: passaram duas horas sem {watch.Goal}.", $"I stopped watching: two hours went by without {watch.Goal}.")); break;
        }
    }

    /// <summary>O tempo de ler a resposta.</summary>
    private static TimeSpan ReadingTime(string text) => TimeSpan.FromMilliseconds(Math.Max(4000, text.Length * 70));

    private void Report(Outcome outcome, Heard request)
    {
        switch (outcome)
        {
            case Outcome.Done(""): display.Caption(Tr("Feito.", "Done."), CaptionKind.Done, TimeSpan.FromSeconds(1)); break;
            case Outcome.Done(var summary): display.Show(summary, ReadingTime(summary)); break;
            case Outcome.Asked(var question):
                // Com a caixa de escrever aberta, a pergunta não aparece, e o que você escreve ali é outro assunto.
                if (!display.IsTyping) openQuestion = new(question, request);
                display.Show(question, OpenQuestion.Lifetime);
                break;
            case Outcome.Ignored: display.Caption(Tr("Não era comigo.", "That wasn't for me."), CaptionKind.Done, TimeSpan.FromSeconds(1)); break;
            case Outcome.Declined: display.Caption(Tr("Certo, não fiz.", "OK, I didn't do it."), CaptionKind.Done, TimeSpan.FromSeconds(2)); break;
            case Outcome.Blocked: display.Show(Tr("Nisso eu não mexo: envolve senha.", "I don't touch that: it involves a password."), TimeSpan.FromSeconds(4)); break;
            case Outcome.Cancelled: display.Caption(Tr("Parei.", "Stopped."), CaptionKind.Done, TimeSpan.FromSeconds(1)); break;
            case Outcome.Watching(var watch): Begin(watch); break;
            case Outcome.Failed(var reason): display.Show(reason, TimeSpan.FromSeconds(8)); break;
        }
    }

    /// <summary>A melhor leitura, ou nada se não se ouviu palavra nenhuma.</summary>
    private static string Best(Heard heard) => heard.Readings is [var first, ..] ? first.Text : "";
}
