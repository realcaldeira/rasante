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

    private readonly Preferences preferences;
    private readonly SettingsModel settings;
    private readonly SettingsWindow settingsWindow;
    private readonly Bubble bubble;
    private readonly TopTag tag;
    private readonly Guide guide = new();
    private readonly BoardWindows board = new();
    private readonly TrayIcon tray = new();
    private readonly UserInput input = new();
    private readonly Accounts accounts = new(new Route());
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
    public Assistant(InstalledApps apps, Preferences preferences)
    {
        this.preferences = preferences;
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
        conversation = new(parser, hands, new ChosenBrain(() => accounts.BrainFor(preferences.Choice)), bubble)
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
        preferences.Changed += FollowLanguage;
        settings.OnSwitch = SetListening;
        settings.Parser = parser;
        settings.ReadOpenApps = hands.OpenApps;
        settings.ReadAccount = accounts.CredentialFor;
        settings.SignIn = Enter;
        settings.SignOut = Leave;
        settings.SaveKey = KeyVault.Save;
        settings.OnChoose = Use;
        tray.Models = () => ModelMenu.Lines(settings.Choice, settings.AccountOf, choice =>
        {
            settings.Choose(choice);
            if (settings.Account == AccountState.None) ShowSettings();
        });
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

    private void FollowLanguage()
    {
        if (Current == preferences.Language) return;
        Current = preferences.Language;
        Interrupt();
        Application.Current.Dispatcher.BeginInvoke(Surroundings.Renew);
        if (hearing is not null) RestartListening();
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
        settings.RefreshAccounts();
        if (preferences.Listens) StartListening();
        if (showsSettings || !models.AreReady) ShowSettings();
    }

    public void ShowSettings() => settingsWindow.Present();

    public void Dispose()
    {
        hearing?.Cancel();
        input.Dispose();
        tray.Dispose();
        accounts.Dispose();
        http.Dispose();
    }

    private void Use(ModelChoice choice)
    {
        warmAt = null;
        if (settings.Account != AccountState.None) bubble.Show(Tr($"Agora eu uso o {choice.Name}.", $"I'm using {choice.Name} now."), TimeSpan.FromSeconds(3));
    }

    private async Task Enter(Provider provider, CancellationToken cancel)
    {
        string? problem = null;
        try
        {
            if (provider == Provider.Claude)
            {
                var isIn = await LoginProgram.SignIn(http, cancel);
                await accounts.Reject(provider);
                if (!isIn) problem = new SignInException(SignInProblem.GaveUp).Message;
            }
            else if (provider == Provider.ChatGPT)
            {
                await accounts.ChatGPT.SignIn(page => System.Diagnostics.Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true })?.Dispose(), cancel);
                KeyVault.Remove(provider);
            }
        }
        catch (SignInException error) { problem = error.Message; }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or InvalidDataException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception
            or System.Net.Sockets.SocketException)
        {
            Log.Sink?.Invoke("login", $"não abriu: {error.GetType().Name}");
            problem = Tr("Não consegui abrir o login. Confira a internet e tente de novo.", "I couldn't open the sign-in. Check your internet and try again.");
        }
        if (cancel.IsCancellationRequested) return;
        bubble.Show(problem ?? Tr("Pronto, você entrou.", "Done, you're signed in."), TimeSpan.FromSeconds(problem is null ? 4 : 6));
        if (problem is null) ShowSettings();
    }

    private async Task Leave(Provider provider)
    {
        if (KeyVault.Read(provider) is not null)
        {
            KeyVault.Remove(provider);
            return;
        }
        if (provider != Provider.ChatGPT) return;
        var isOver = await accounts.ChatGPT.SignOut();
        bubble.Show(isOver ? Tr("Pronto, você saiu do ChatGPT.", "Done, you're signed out of ChatGPT.")
            : Tr("Você saiu, mas não consegui avisar o ChatGPT. Desconecte o Rasante nos ajustes dele.", "You're signed out, but I couldn't tell ChatGPT. Disconnect Rasante in its settings."), TimeSpan.FromSeconds(isOver ? 3 : 8));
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
        bubble.Show(Tr("Escuta desligada.", "Listening is off."), TimeSpan.FromSeconds(1));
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
            await Task.Run(ready.Prepare);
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
            bubble.Show(Tr("Não consegui começar a ouvir. Ligue a escuta de novo; se repetir, reinicie o Rasante.", "I couldn't start listening. Turn listening on again; if it keeps happening, restart Rasante."), TimeSpan.FromSeconds(8));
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
                HttpRequestException => Tr("A internet falhou.", "The internet connection failed."),
                InvalidDataException => Tr("O arquivo veio com defeito.", "The file arrived damaged."),
                _ => Tr("Não consegui gravar no disco. Veja se há 1 GB livre.", "I couldn't write to the disk. Check that 1 GB is free."),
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
            bubble.Show(Tr("Perdi o começo da frase. Pode repetir.", "I missed the start of that. Please say it again."), TimeSpan.FromSeconds(4));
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
                bubble.Show(Tr("Pode falar.", "Go ahead, I'm listening."), TimeSpan.FromSeconds(2));
                HintIfMuted(mine);
                break;
            case not Microphone.State.Opening when microphone.IsDenied:
                bubble.Show(Tr("O Windows está bloqueando o microfone. Libere nos Ajustes.", "Windows is blocking the microphone. Allow it in Settings."), TimeSpan.FromSeconds(8));
                break;
            case Microphone.State.Missing: bubble.Show(Tr("Sem microfone. Ligue o fone e eu começo a ouvir.", "No microphone. Turn on your headset and I'll start listening."), TimeSpan.FromSeconds(6)); break;
            case Microphone.State.Silent: bubble.Show(Tr("O microfone abriu, mas não manda som. Desligue e ligue o fone.", "The microphone opened but sends no sound. Turn your headset off and on."), TimeSpan.FromSeconds(8)); break;
        }
    }

    /// <summary>Um microfone no mudo manda som, só que sem voz: sem este aviso, pareceria defeito.</summary>
    private async void HintIfMuted(CancellationTokenSource mine)
    {
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (hearing == mine && settings.Microphone == MicrophoneStatus.Hearing && !hasHeardVoice)
            bubble.Show(Tr("Ainda não ouvi a sua voz. Veja se o microfone está no mudo.", "I haven't heard your voice yet. Check if the microphone is muted."), TimeSpan.FromSeconds(6));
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
        var provider = settings.Choice.Provider;
        _ = ModelBrain.WarmUp(provider);
        _ = accounts.CredentialFor(provider);
    }

    private async void AskInWriting()
    {
        if (bubble.IsTyping || bubble.IsAsking) return;
        GetReady();
        if (await bubble.ReadRequest(Tr("O que você quer fazer?", "What do you want to do?")) is { Length: > 0 } request) conversation.Wrote(request);
    }
}
