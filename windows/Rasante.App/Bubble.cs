using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
using Rasante.Core;

namespace Rasante.App;

/// <summary>
/// A legenda do que foi ouvido, que também recebe pedidos escritos e pede confirmação. O app em uso continua sendo o seu: ela fica
/// onde não há texto e só recebe cliques quando pergunta algo. Com a tela cheia de texto, vai para a etiqueta do topo. Tudo na
/// thread da interface; as posições que entram são em pixels físicos do desktop virtual, com o Y para baixo.
/// </summary>
public sealed class Bubble : IDisplay
{
    /// <summary>A troca de canto é uma saída e uma entrada: atravessar a tela chamaria a atenção.</summary>
    private static readonly TimeSpan Leaving = TimeSpan.FromMilliseconds(140), Fading = TimeSpan.FromMilliseconds(250);
    /// <summary>Depois disto a tela pode ser outra.</summary>
    private static readonly TimeSpan Freshness = TimeSpan.FromMilliseconds(1500);
    /// <summary>Um app travado não pode segurar a legenda: passado este tempo, a tela conta como cheia.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(800), ReadLimit = TimeSpan.FromSeconds(4);
    /// <summary>Uma página que rola muda os desenhos de lugar a cada quadro, e a legenda não precisa ir junto a cada um.</summary>
    private static readonly TimeSpan Unrest = TimeSpan.FromMilliseconds(100), AlertTime = TimeSpan.FromSeconds(20);
    private static readonly Area Everywhere = new(-1e6, -1e6, 2e6, 2e6);

    private readonly CaptionCard card;
    private readonly Overlay window;
    private readonly Later hiding = new(), moving = new(), givingUp = new(), resettling = new();
    private Message message = new();
    private TaskCompletionSource<bool>? answer;
    private TaskCompletionSource<string?>? typed;
    /// <summary>A janela que estava em uso antes de a legenda pedir o teclado.</summary>
    private nint before;

    /// <summary>null enquanto não se sabe.</summary>
    private IReadOnlyList<Area>? texts;
    private long? seenAt;
    private Area? target;
    private (ScreenInfo Screen, TextMap Texts)? map;
    private bool isLooking, mustLook, isShown, isOnTag;
    /// <summary>Onde o cartão está, ou para onde está indo.</summary>
    private Spot spot;
    private PixelRect stage, nextStage;

    public Bubble(VoiceLevel level)
    {
        card = new(level);
        card.Answered += Resolve;
        card.Written += FinishTyping;
        window = new(() => Tr("Legenda do Rasante", "Rasante captions"), card) { Painted = _ => [card.Place] };
        window.PreviewKeyDown += (_, key) =>
        {
            if (key.Key != Key.Escape || !IsAsking) return;
            key.Handled = true;
            Resolve(false);
        };
        // Alt+F4 com o teclado aqui é desistir.
        window.Closing += (_, _) =>
        {
            FinishTyping(null);
            Resolve(false);
        };
    }

    /// <summary>Diz onde há texto à vista: de janelas empilhadas, use VisibleTexts. Roda fora da thread da interface. Sem isto, a tela conta como vazia.</summary>
    public Func<Task<IReadOnlyList<Area>>>? ReadTexts { get; set; }
    /// <summary>O que está desenhado por cima da tela, em pixels.</summary>
    public Func<IReadOnlyList<Area>> Drawn { get; set; } = () => [];
    public Action Ring { get; set; } = Native.Ring;
    public Func<bool> ShowsCaptions { get; set; } = () => true;
    /// <summary>
    /// Se uma pergunta puxa o teclado para "Não fazer". Desligado, como no Mac: a pessoa pode estar digitando, um espaço no meio da
    /// frase viraria resposta, e é no app em uso que a ação confirmada acontece. O clique nos botões vale sempre.
    /// </summary>
    public bool QuestionTakesFocus { get; set; }

    /// <summary>O que vai para a etiqueta do topo quando não há espaço livre. null quando a legenda coube, ou saiu.</summary>
    public event Action<Message?>? OnTag;
    /// <summary>Os textos da tela, a cada leitura, para a etiqueta também desviar deles.</summary>
    public event Action<IReadOnlyList<Area>>? OnTexts;
    /// <summary>Uma foto das telas acabou de ir para a IA.</summary>
    public event Action? OnFlash;
    /// <summary>O que está sendo vigiado na tela.</summary>
    public event Action<IReadOnlyList<string>>? OnWatching;
    public event Action? OnPage;

    public bool IsAsking => answer is not null;
    public bool IsTyping => typed is not null;

    /// <summary>Onde o Rasante vai clicar agora.</summary>
    public void Avoid(double x, double y)
    {
        var scale = Native.ScreenAt(x, y).Scale;
        Avoid(new Area(x - 60 * scale, y - 40 * scale, 120 * scale, 80 * scale));
    }

    /// <summary>O que está sendo mostrado agora, ou onde vai ser o clique.</summary>
    public void Avoid(Area area)
    {
        (target, map) = (area, null);
        mustLook = true;
        if (isShown && !IsTyping) Settle();
    }

    /// <summary>Os desenhos mudaram de lugar.</summary>
    public void DrawingsChanged()
    {
        map = null;
        if (isShown && !IsTyping && !resettling.IsPending) resettling.Start(Unrest, () => { if (isShown && !IsTyping) Settle(); });
    }

    /// <summary>A pessoa começou a digitar: a legenda sai da frente. Uma pergunta fica.</summary>
    public void StepAside()
    {
        if (!IsAsking && !IsTyping) Hide();
    }

    /// <summary>Procura onde há texto, e continua olhando enquanto a legenda estiver à vista: a página rola, a janela muda.</summary>
    public async void LookAround()
    {
        if (isLooking || ReadTexts is not { } read) return;
        isLooking = true;
        try
        {
            do
            {
                var start = Stopwatch.GetTimestamp();
                Learn(await Read(read));
                // Ler custa trabalho ao app em uso, então a pausa cresce com a demora.
                var took = Stopwatch.GetElapsedTime(start);
                var end = Stopwatch.GetTimestamp();
                var pause = TimeSpan.FromMilliseconds(Math.Clamp(took.TotalMilliseconds * 4, 500, 1000));
                while (Stopwatch.GetElapsedTime(end) < (mustLook ? TimeSpan.FromMilliseconds(150) : pause)) await Task.Delay(30);
            }
            while (isShown);
        }
        finally { isLooking = false; }
    }

    /// <summary>null quando não deu para saber.</summary>
    private static async Task<IReadOnlyList<Area>?> Read(Func<Task<IReadOnlyList<Area>>> read)
    {
        try { return await Task.Run(read).WaitAsync(ReadLimit); }
        catch (Exception error)
        {
            Log.Sink?.Invoke("legenda", $"não leu a tela: {error.GetType().Name}");
            return null;
        }
    }

    private void Learn(IReadOnlyList<Area>? found)
    {
        (texts, map) = (found ?? [Everywhere], null);
        seenAt = Stopwatch.GetTimestamp();
        mustLook = false;
        givingUp.Cancel();
        if (found is not null) OnTexts?.Invoke(found);
        // Quem está escrevendo não pode ver a caixa fugir, mas ela precisa ter aparecido.
        if (isShown && (!IsTyping || !card.IsRevealed && !moving.IsPending)) Settle();
    }

    private Spot? Find(double width, double height, ScreenInfo screen)
    {
        if (ReadTexts is not null && texts is null) return null;
        if (map is not { } known || known.Screen != screen)
            map = known = (screen, Spot.Map(screen.Room, (texts ?? []).Select(screen.ToRoom), (target is { } aim ? Drawn().Append(aim) : Drawn()).Select(screen.ToRoom)));
        Spot? now = card.IsRevealed || moving.IsPending ? spot : null;
        return Spot.Find(known.Texts, screen.Room, width, height, now, isOnTag, message.NeedsYou);
    }

    /// <summary>Leva o cartão para o lugar certo. Se só o tamanho mudou, o canto fica parado e o cartão cresce dali.</summary>
    private void Settle()
    {
        var screen = Native.ScreenInUse;
        var wasVisible = card.IsRevealed || moving.IsPending;
        var size = card.Say(message);
        card.Fit(size);
        card.Announce(message);
        var found = Find(size.Width, size.Height, screen);
        var wasOnTag = isOnTag;
        isOnTag = found is null && texts is not null;
        if (isOnTag != wasOnTag) Log.Sink?.Invoke("legenda", isOnTag ? "no topo, sem espaço livre" : "na tela");
        OnTag?.Invoke(isOnTag ? message : null);
        if (found is not { } next)
        {
            moving.Cancel();
            card.Reveal(false);
            return;
        }
        (spot, nextStage) = (next, StageFor(next, screen));
        // Já está de saída: chega ao lugar novo no tempo já marcado. Recomeçar a cada palavra ouvida a deixaria sempre escondida.
        if (moving.IsPending) return;
        if (!wasVisible || nextStage == stage && next.Corner == card.Corner)
        {
            Arrive();
            return;
        }
        card.Reveal(false);
        moving.Start(Leaving, Arrive);
    }

    private void Arrive()
    {
        stage = nextStage;
        card.Corner = spot.Corner;
        window.ShowAt(stage);
        card.Reveal(isShown);
    }

    private static PixelRect StageFor(Spot spot, ScreenInfo screen) =>
        screen.ToPixels(spot.Stage(CaptionCard.StageWidth, CaptionCard.StageHeight, CaptionCard.Edge));

    public void Caption(string text, CaptionKind kind, TimeSpan? hidingAfter)
    {
        if (ShowsCaptions()) Show(Message.From(text, kind), hidingAfter);
    }

    public void Flash() => OnFlash?.Invoke();
    public void Watching(IReadOnlyList<string> goals) => OnWatching?.Invoke(goals);
    public void TurnPage() => OnPage?.Invoke();

    /// <summary>Com som, porque você pode estar longe da tela. Não atropela uma pergunta nem o que você escreve, mas também não se perde.</summary>
    public async void Alert(string text)
    {
        while (IsAsking || IsTyping) await Task.Delay(200);
        Ring();
        Show(text, AlertTime);
    }

    public void Show(string text, TimeSpan? hidingAfter) => Show(new Message(text), hidingAfter);

    /// <summary>Um recado não atropela uma pergunta nem o que a pessoa está escrevendo.</summary>
    private void Show(Message next, TimeSpan? hidingAfter)
    {
        if (IsAsking || IsTyping) return;
        Present(next);
        if (hidingAfter is { } delay) hiding.Start(delay, Hide);
    }

    public Task<bool> Ask(string question)
    {
        FinishTyping(null);
        Resolve(false);
        answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = answer.Task;
        Present(new(question, Look.Question));
        if (QuestionTakesFocus && card.Refusal is { } refusal) TakeKeyboard(refusal);
        return waiting;
    }

    public void AnswerQuestion(bool isAccepted) => Resolve(isAccepted);

    public void RepeatQuestion(string question)
    {
        if (IsAsking && !IsTyping) Present(new(question, Look.Question));
    }

    /// <summary>Abre a caixa de escrever. null quando a pessoa desiste com Esc, ou quando já há uma pergunta ou outra caixa aberta.</summary>
    public Task<string?> ReadRequest(string prompt)
    {
        if (IsAsking || IsTyping) return Task.FromResult<string?>(null);
        typed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = typed.Task;
        card.Field.Clear();
        Present(new(prompt, Look.Writing));
        TakeKeyboard(card.Field);
        return waiting;
    }

    private void TakeKeyboard(System.Windows.UIElement element)
    {
        before = Native.WindowInUse;
        card.AllowFocus(true);
        window.TakesFocus = true;
        Native.BringToFront(window.Handle);
        Keyboard.Focus(element);
        // Na primeira vez a janela ainda está se arrumando, e o foco pode não pegar.
        window.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (window.TakesFocus && !element.IsKeyboardFocused) Keyboard.Focus(element);
        });
    }

    /// <summary>O teclado volta ao app em uso antes da resposta: é nele que o pedido vai ser feito.</summary>
    private void GiveKeyboardBack()
    {
        if (!window.TakesFocus) return;
        var isOurs = Native.GetForegroundWindow() == window.Handle;
        window.TakesFocus = false;
        card.AllowFocus(false);
        // Sem conseguir devolver, sumir de vez faz o Windows escolher a janela de baixo.
        if (isOurs && !Native.BringToFront(before)) window.Hide();
    }

    private void FinishTyping(string? text)
    {
        if (typed is not { } waiting) return;
        typed = null;
        Hide();
        GiveKeyboardBack();
        waiting.SetResult(text);
    }

    private void Resolve(bool isAccepted)
    {
        if (answer is not { } waiting) return;
        answer = null;
        Hide();
        GiveKeyboardBack();
        waiting.SetResult(isAccepted);
    }

    private void Present(Message next)
    {
        hiding.Cancel();
        if (message.Look != next.Look) mustLook = true;
        if (!isShown && ReadTexts is not null && (seenAt is not { } seen || Stopwatch.GetElapsedTime(seen) > Freshness)) (texts, map) = (null, null);
        if (texts is null && ReadTexts is not null && !givingUp.IsPending) givingUp.Start(Patience, () => Learn(null));
        message = next;
        isShown = true;
        window.TakesClicks = next.NeedsYou;
        // Antes de saber onde cabe, a janela já existe, transparente: é ela que vai receber o teclado.
        if (!window.IsVisible)
        {
            var screen = Native.ScreenInUse;
            var size = card.Say(next);
            stage = StageFor(Spot.In(screen.Room, Corner.TopRight, size.Width, size.Height), screen);
            window.ShowAt(stage);
        }
        Settle();
        LookAround();
    }

    private void Hide()
    {
        moving.Cancel();
        givingUp.Cancel();
        isShown = false;
        card.Reveal(false);
        isOnTag = false;
        (target, map) = (null, null);
        window.TakesClicks = false;
        OnTag?.Invoke(null);
        hiding.Start(Fading, window.Hide);
    }
}
