using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using Rasante.Core;
using Rasante.Ears;
using Rasante.Hands;

namespace Rasante.App;

/// <summary>
/// Com a escuta ligada, faz o que você vai falando. O ícone na bandeja liga e desliga; "para", Esc ou a sua mão no mouse
/// interrompem. Um toque no Ctrl direito abre a caixa para escrever. Tudo na thread da interface.
/// </summary>
internal sealed class Assistant : IDisposable
{
    private static readonly TimeSpan WarmFor = TimeSpan.FromSeconds(30);

    private readonly Preferences preferences = new();
    private readonly SettingsModel settings;
    private readonly SettingsWindow settingsWindow;
    private readonly Bubble bubble;
    private readonly TopTag tag;
    private readonly Guide guide = new();
    private readonly BoardWindows board = new();
    private readonly TrayIcon tray = new();
    private readonly UserInput input = new();
    private readonly SignIn signIn = new(new Route());
    private readonly HttpClient http = new();
    private readonly Microphone microphone = new();
    private readonly SpeechModels models = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rasante", "voz"));
    private readonly ReflexParser parser;
    private readonly WindowsHands hands;
    private readonly Conversation conversation;

    /// <summary>O que estava escrito na tela quando você começou a falar.</summary>
    private volatile IReadOnlyList<string> labels = [];
    private volatile Moment moment;
    /// <summary>A escuta que está de pé. null com ela desligada.</summary>
    private CancellationTokenSource? hearing;
    /// <summary>A escuta mais recente, com o que ela ainda tem para terminar. Nunca falha.</summary>
    private Task listening = Task.CompletedTask;
    /// <summary>Os modelos ficam na memória com a escuta desligada: ligar de novo tem de ser na hora.</summary>
    private Task<Ear>? ear;
    private Listener? listener;
    private bool hasHeardVoice;
    /// <summary>O que está sendo vigiado na tela.</summary>
    private IReadOnlyList<string> watched = [];
    private long? warmAt;

    /// <param name="apps">Listar os apps instalados demora: faça antes, fora da thread da interface.</param>
    public Assistant(InstalledApps apps)
    {
        settings = new(preferences);
        settingsWindow = new(settings);
        bubble = new(settings.Level);
        tag = new(settings.Level) { ShowsListening = preferences.ShowsTag };
        parser = new(apps.Names);
        hands = new(apps, willTouch: () => OnInterface(() => input.IsWatchingMouse = true),
            willPoint: async (point, isBrief) =>
            {
                await OnInterface(() => bubble.Avoid(point.X, point.Y));
                if (preferences.ShowsCursor) await guide.Point(point.X, point.Y, isBrief);
            },
            canvas: board,
            sight: new(() => preferences.SeesScreen, () => OnInterface(() => preferences.SeesScreen = true), PhotoPress.Compress, Drawn));
        conversation = new(parser, hands, signIn.Brain, bubble)
        {
            NeedsName = () => preferences.NeedsName,
            Labels = () => labels,
            OnRest = Rest,
            OnMeasure = new MeasureLog(Diary.Folder).Add,
            OnMoment = now => moment = now,
            Routines = () => settings.Commands.Routines,
            Corrections = () => settings.Commands.Corrections,
            OnLocalStep = settings.Commands.Remember,
        };
        Connect();
    }

    private static Task OnInterface(Action work) => Application.Current.Dispatcher.InvokeAsync(work).Task;

    private static async Task<IReadOnlyList<System.Drawing.Rectangle>> Drawn()
    {
        var places = await Application.Current.Dispatcher.InvokeAsync(Overlay.Drawn);
        return [.. places.Select(place => new System.Drawing.Rectangle(place.X, place.Y, place.Width, place.Height))];
    }

    private void Connect()
    {
        bubble.ShowsCaptions = () => preferences.ShowsCaptions;
        bubble.ReadTexts = async () => VisibleTexts.In(await ScreenText.Read());
        bubble.OnTag += tag.Say;
        bubble.OnTexts += tag.Avoid;
        bubble.OnFlash += guide.Flash;
        bubble.OnPage += board.TurnPage;
        bubble.OnWatching += goals =>
        {
            watched = goals;
            ShowState();
        };
        bubble.Drawn = tag.Drawn = () => board.Occupied;
        board.ReadTexts = ScreenText.Read;
        board.Changed += bubble.DrawingsChanged;
        board.WillMark = area => preferences.ShowsCursor ? guide.Show(area) : Task.CompletedTask;
        board.WillDraw = start => preferences.ShowsCursor ? guide.Reach(start) : Task.CompletedTask;
        board.OnDraw = (line, time) => { if (preferences.ShowsCursor) guide.Trace(line, time); };
        preferences.Changed += () => tag.ShowsListening = preferences.ShowsTag;
        settings.OnSwitch = SetListening;
        settings.Parser = parser;
        settings.ReadOpenApps = hands.OpenApps;
        settings.ReadAccount = signIn.Credential;
        settings.SignIn = SignInWithBrowser;
        settings.SaveKey = KeyVault.Save;
        settings.RemoveKey = KeyVault.Remove;
        settings.ReadMicrophoneName = () => Microphone.DefaultName;
        settings.ReadMicrophoneDenied = () => microphone.IsDenied || MicrophoneConsent.IsDenied();
        settings.RetryDownload = () => { if (hearing is not null) RestartListening(); else StartListening(); };
        settings.Changed += ShowState;
        tray.Toggle += () => SetListening(hearing is null);
        tray.WriteRequest += AskInWriting;
        tray.OpenSettings += ShowSettings;
        tray.StopWatching += () => _ = conversation.StopWatching();
        tray.Quit += Application.Current.Shutdown;
        input.OnTap += AskInWriting;
        // Na caixa de escrever, Esc só fecha a caixa.
        input.OnInterrupt += () => { if (!bubble.IsTyping) Interrupt(); };
        input.OnTyping += bubble.StepAside;
        input.OnClick += point => board.Clicked(point.X, point.Y);
    }

    private void ShowState()
    {
        tag.State = settings.State;
        tag.IsWatching = watched.Count > 0;
        tray.Show(settings.State, watched);
    }

    public void Start(bool showsSettings)
    {
        ShowState();
        input.Start();
        settings.Refresh();
        settings.RefreshAccount();
        if (preferences.Listens) StartListening();
        if (showsSettings || !models.AreReady) ShowSettings();
    }

    public void ShowSettings() => settingsWindow.Present();

    public void Dispose()
    {
        hearing?.Cancel();
        input.Dispose();
        tray.Dispose();
        signIn.Dispose();
        http.Dispose();
    }

    private async Task SignInWithBrowser()
    {
        try
        {
            var isIn = await LoginProgram.SignIn(http);
            await signIn.Forget();
            bubble.Show(isIn ? "Pronto, você entrou." : "O login não terminou. Pode tentar de novo.", TimeSpan.FromSeconds(4));
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or InvalidDataException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Log.Sink?.Invoke("login", $"não abriu: {error.GetType().Name}");
            bubble.Show("Não consegui abrir o login. Confira a internet e tente de novo.", TimeSpan.FromSeconds(6));
        }
    }

    // Escuta

    private void SetListening(bool isOn)
    {
        if (isOn == hearing is not null) return;
        preferences.Listens = isOn;
        if (isOn)
        {
            StartListening();
            return;
        }
        StopListening();
        Interrupt();
        bubble.Show("Escuta desligada.", TimeSpan.FromSeconds(1));
    }

    private void RestartListening()
    {
        StopListening();
        StartListening();
    }

    private void StartListening()
    {
        if (hearing is not null) return;
        hearing = new();
        hasHeardVoice = false;
        (conversation.IsListening, settings.IsOn, settings.Microphone) = (true, true, MicrophoneStatus.Opening);
        listening = Hear(hearing, listening);
    }

    /// <param name="before">A escuta anterior, que pode ainda estar fechando o microfone ou o arquivo que baixava.</param>
    private async Task Hear(CancellationTokenSource mine, Task before)
    {
        try
        {
            await before;
            if (!models.AreReady) await Download(mine.Token);
            var ready = await (ear ??= Task.Run(() => new Ear(models.Folder)));
            mine.Token.ThrowIfCancellationRequested();
            var current = listener ??= Listen(ready);
            current.Start();
            var home = SynchronizationContext.Current!;
            await microphone.Listen(state => home.Post(_ => MicrophoneChanged(state, mine), null), sound =>
            {
                settings.Level.Hear(Listener.Decibels(sound));
                current.Hear(sound);
            }, mine.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            Log.Sink?.Invoke("escuta", $"não começou: {error.GetType().Name}");
            if (ear is { IsFaulted: true }) ear = null;
            if (hearing != mine) return;
            StopListening();
            bubble.Show("Não consegui começar a ouvir. Ligue a escuta de novo; se repetir, reinicie o Rasante.", TimeSpan.FromSeconds(8));
        }
    }

    /// <summary>Só na primeira vez. Sem internet, a escuta fica esperando você tentar de novo nos Ajustes.</summary>
    private async Task Download(CancellationToken cancel)
    {
        (settings.DownloadProblem, settings.Download) = (null, 0);
        try { await models.DownloadAsync(http, new Progress<double>(share => { if (settings.Download is not null) settings.Download = share; }), cancel); }
        catch (Exception error) when (error is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Sink?.Invoke("escuta", $"não baixou: {error.GetType().Name}");
            settings.DownloadProblem = error switch
            {
                HttpRequestException => "A internet falhou.",
                InvalidDataException => "O arquivo veio com defeito.",
                _ => "Não consegui gravar no disco. Veja se há 1 GB livre.",
            };
            throw new OperationCanceledException();
        }
        finally { settings.Download = null; }
    }

    private Listener Listen(Ear ready) => new(ready, heard => parser.NeededPause(heard, preferences.Pace, labels, moment))
    {
        OnVoice = () =>
        {
            hasHeardVoice = true;
            conversation.VoiceBegan();
            GetReady();
        },
        OnPreview = conversation.Preview,
        OnPause = conversation.MayHaveEnded,
        OnUtterance = heard => conversation.Ended(heard, listener?.Silence ?? default),
        OnNoise = noise =>
        {
            conversation.Forget();
            if (noise.IsCalled) conversation.Called();
        },
        OnLostStart = () =>
        {
            conversation.Forget();
            bubble.Show("Perdi o começo da frase. Pode repetir.", TimeSpan.FromSeconds(4));
        },
    };

    private void StopListening()
    {
        hearing?.Cancel();
        hearing = null;
        listener?.Stop();
        settings.Level.Set(0);
        (conversation.IsListening, settings.IsOn, settings.Microphone) = (false, false, null);
    }

    private void MicrophoneChanged(Microphone.State state, CancellationTokenSource mine)
    {
        if (hearing != mine) return;
        settings.Microphone = state switch
        {
            Microphone.State.Hearing => MicrophoneStatus.Hearing,
            Microphone.State.Missing => MicrophoneStatus.Missing,
            Microphone.State.Silent => MicrophoneStatus.Silent,
            _ => MicrophoneStatus.Opening,
        };
        settings.Refresh();
        // O som parou de chegar. A frase cortada no meio não pode ser feita minutos depois, quando ele voltar.
        if (state != Microphone.State.Hearing)
        {
            listener?.Start();
            conversation.Forget();
        }
        switch (state)
        {
            case Microphone.State.Hearing:
                bubble.Show("Pode falar.", TimeSpan.FromSeconds(2));
                HintIfMuted(mine);
                break;
            case not Microphone.State.Opening when microphone.IsDenied:
                bubble.Show("O Windows está bloqueando o microfone. Libere nos Ajustes.", TimeSpan.FromSeconds(8));
                break;
            case Microphone.State.Missing: bubble.Show("Sem microfone. Ligue o fone e eu começo a ouvir.", TimeSpan.FromSeconds(6)); break;
            case Microphone.State.Silent: bubble.Show("O microfone abriu, mas não manda som. Desligue e ligue o fone.", TimeSpan.FromSeconds(8)); break;
        }
    }

    /// <summary>Um microfone no mudo manda som, só que sem voz: sem este aviso, pareceria defeito.</summary>
    private async void HintIfMuted(CancellationTokenSource mine)
    {
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (hearing == mine && settings.Microphone == MicrophoneStatus.Hearing && !hasHeardVoice)
            bubble.Show("Ainda não ouvi a sua voz. Veja se o microfone está no mudo.", TimeSpan.FromSeconds(6));
    }

    // Pedidos

    /// <summary>O que foi feito pode ter mudado a tela, e a frase talvez ainda esteja no meio.</summary>
    private void Rest()
    {
        input.IsWatchingMouse = false;
        ReadLabels();
    }

    private async void ReadLabels() => labels = await hands.GetReady();

    /// <summary>Esc ou a sua mão no mouse: larga tudo, até a frase que ainda está sendo dita.</summary>
    private void Interrupt()
    {
        listener?.Forget();
        board.ClearMarks();
        conversation.Interrupt();
    }

    /// <summary>Adianta a leitura da janela, a conexão e o login enquanto a pessoa ainda fala ou escreve.</summary>
    private void GetReady()
    {
        bubble.LookAround();
        ReadLabels();
        if (warmAt is { } at && Stopwatch.GetElapsedTime(at) < WarmFor) return;
        warmAt = Stopwatch.GetTimestamp();
        _ = ClaudeBrain.WarmUp();
        _ = signIn.Credential();
    }

    private async void AskInWriting()
    {
        if (bubble.IsTyping || bubble.IsAsking) return;
        GetReady();
        if (await bubble.ReadRequest("O que você quer fazer?") is { Length: > 0 } request) conversation.Wrote(request);
    }
}
