using Rasante.Core;

namespace Rasante.App;

/// <summary>O que a janela de Ajustes mostra e o que ela pede. Tudo na thread da interface.</summary>
public sealed class SettingsModel(Preferences preferences)
{
    private readonly Dictionary<Provider, AccountState> accounts = [];
    private bool isRefreshing;
    private CancellationTokenSource? entering;

    public Preferences Preferences { get; } = preferences;
    public LocalCommands Commands { get; } = new(preferences);
    public ReflexParser Parser { get; set; } = new([]);
    public Func<Task<IReadOnlyList<(string Id, string Name)>>> ReadOpenApps { get; set; } = () => Task.FromResult<IReadOnlyList<(string, string)>>([]);
    public VoiceLevel Level { get; } = new();

    /// <summary>Liga e desliga a escuta. Quem liga atualiza IsOn.</summary>
    public Action<bool> OnSwitch { get; set; } = _ => { };
    public Action<ModelChoice> OnChoose { get; set; } = _ => { };
    /// <summary>A chave guardada ou o login do navegador, ou null.</summary>
    public Func<Provider, Task<Credential?>> ReadAccount { get; set; } = _ => Task.FromResult<Credential?>(null);
    /// <summary>Abre o login no navegador e termina quando ele acaba, com ou sem sucesso.</summary>
    public Func<Provider, CancellationToken, Task> SignIn { get; set; } = (_, _) => Task.CompletedTask;
    public Func<Provider, Task> SignOut { get; set; } = _ => Task.CompletedTask;
    public Func<string, Provider, Task<bool>> CheckKey { get; set; } = (key, provider) => provider.Accepts(key);
    /// <summary>Guarda a chave no Gerenciador de Credenciais do Windows. false se não conseguiu.</summary>
    public Func<string, Provider, bool> SaveKey { get; set; } = (_, _) => false;
    /// <summary>O nome do microfone padrão, ou null. Roda fora da thread da interface, a cada segundo com a janela aberta.</summary>
    public Func<string?> ReadMicrophoneName { get; set; } = () => null;
    /// <summary>Roda fora da thread da interface.</summary>
    public Func<bool> ReadMicrophoneDenied { get; set; } = MicrophoneConsent.IsDenied;
    public Action RetryDownload { get; set; } = () => { };

    public event Action? Changed;
    public event Action? PlanUseBegan;

    public bool IsOn { get; set => Set(ref field, value); }
    /// <summary>null com a escuta desligada.</summary>
    public MicrophoneStatus? Microphone { get; set => Set(ref field, value); }
    public string? MicrophoneName { get; private set => Set(ref field, value); }
    public bool IsMicrophoneDenied { get; private set => Set(ref field, value); }
    /// <summary>Quanto já baixou do reconhecimento de voz, de 0 a 1. null quando não está baixando.</summary>
    public double? Download { get; set => Set(ref field, value); }
    /// <summary>Por que o reconhecimento de voz não baixou, numa frase curta. null quando está tudo bem.</summary>
    public string? DownloadProblem { get; set => Set(ref field, value); }
    public ModelChoice Choice => Preferences.Choice;
    public AccountState Account => AccountOf(Choice.Provider);
    public AccountState AccountOf(Provider provider) => accounts.GetValueOrDefault(provider, AccountState.Checking);
    public bool IsSigningIn { get; private set => Set(ref field, value); }
    public bool OpensAtLogin { get; private set => Set(ref field, value); }
    public string? LoginProblem { get; private set => Set(ref field, value); }

    /// <summary>A escuta em palavras, para a etiqueta do topo e a bandeja.</summary>
    public ListeningState State => new(IsOn, Microphone, IsMicrophoneDenied, Download, DownloadProblem);

    public string AccountDetail => AccountText.Detail(Choice.Provider, Account, IsSigningIn);

    private void Set<T>(ref T place, T value)
    {
        if (EqualityComparer<T>.Default.Equals(place, value)) return;
        place = value;
        Changed?.Invoke();
    }

    /// <summary>O que muda fora do app, conferido enquanto a janela está aberta.</summary>
    public async void Refresh()
    {
        if (isRefreshing) return;
        isRefreshing = true;
        try
        {
            (MicrophoneName, IsMicrophoneDenied) = await Task.Run(() => (ReadMicrophoneName(), ReadMicrophoneDenied()));
            OpensAtLogin = StartWithWindows.IsOn;
        }
        catch (Exception error) { Log.Sink?.Invoke("ajustes", $"não conferiu o microfone: {error.GetType().Name}"); }
        finally { isRefreshing = false; }
    }

    public async void RefreshAccounts() => await Task.WhenAll(Providers.All.Select(RefreshAccount));

    private async Task RefreshAccount(Provider provider)
    {
        var state = AccountState.None;
        try
        {
            state = await ReadAccount(provider) switch
            {
                Credential.ApiKey => AccountState.Key,
                Credential.Token => AccountState.Browser,
                _ => AccountState.None,
            };
        }
        catch (Exception error) { Log.Sink?.Invoke("ajustes", $"não conferiu a conta: {error.GetType().Name}"); }
        if (accounts.TryGetValue(provider, out var known) && known == state) return;
        accounts[provider] = state;
        Changed?.Invoke();
    }

    public void Choose(Provider provider) => Choose(Preferences.ChoiceOf(provider));

    public void Choose(ModelChoice choice)
    {
        var before = Choice;
        if (choice == before) return;
        if (choice.Provider != before.Provider) CancelSignIn();
        Preferences.Choice = choice;
        Changed?.Invoke();
        OnChoose(choice);
    }

    public async Task<IReadOnlyList<(string Id, string Name)>> OpenApps()
    {
        try { return await ReadOpenApps(); }
        catch (Exception error)
        {
            Log.Sink?.Invoke("ajustes", $"não listou os apps abertos: {error.GetType().Name}");
            return [];
        }
    }

    public async void EnterAccount()
    {
        if (IsSigningIn) return;
        var provider = Choice.Provider;
        using CancellationTokenSource mine = new();
        entering = mine;
        IsSigningIn = true;
        try { await SignIn(provider, mine.Token); }
        catch (Exception error) { Log.Sink?.Invoke("ajustes", $"o login falhou: {error.GetType().Name}"); }
        if (mine.IsCancellationRequested) return;
        entering = null;
        IsSigningIn = false;
        await RefreshAccount(provider);
        if (provider == Provider.ChatGPT && AccountOf(provider) == AccountState.Browser && !Preferences.KnowsPlanUse) PlanUseBegan?.Invoke();
    }

    public void CancelSignIn()
    {
        entering?.Cancel();
        entering = null;
        IsSigningIn = false;
    }

    public async void LeaveAccount()
    {
        var provider = Choice.Provider;
        try { await SignOut(provider); }
        catch (Exception error) { Log.Sink?.Invoke("ajustes", $"não saiu da conta: {error.GetType().Name}"); }
        await RefreshAccount(provider);
    }

    public async Task<string?> Connect(string key, Provider provider)
    {
        try
        {
            if (!await CheckKey(key, provider)) return AccountText.Rejected(provider);
        }
        catch (Exception error)
        {
            Log.Sink?.Invoke("ajustes", $"não conferiu a chave: {error.GetType().Name}");
            return Tr("Não consegui conferir a chave. Veja a internet e tente de novo.", "I couldn't check the key. Check your internet and try again.");
        }
        if (!SaveKey(key, provider)) return Tr("Não consegui guardar a chave no Gerenciador de Credenciais do Windows.", "I couldn't save the key in Windows Credential Manager.");
        await RefreshAccount(provider);
        return null;
    }

    public void SetOpensAtLogin(bool isOn)
    {
        LoginProblem = StartWithWindows.Set(isOn);
        OpensAtLogin = StartWithWindows.IsOn;
    }
}
