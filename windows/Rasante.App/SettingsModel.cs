using Rasante.Core;

namespace Rasante.App;

public enum AccountState { Checking, Browser, Key, None }

/// <summary>O que a janela de Ajustes mostra e o que ela pede. Tudo na thread da interface.</summary>
public sealed class SettingsModel(Preferences preferences)
{
    private bool isRefreshing;

    public Preferences Preferences { get; } = preferences;
    public LocalCommands Commands { get; } = new(preferences);
    public ReflexParser Parser { get; set; } = new([]);
    public Func<Task<IReadOnlyList<(string Id, string Name)>>> ReadOpenApps { get; set; } = () => Task.FromResult<IReadOnlyList<(string, string)>>([]);
    public VoiceLevel Level { get; } = new();

    /// <summary>Liga e desliga a escuta. Quem liga atualiza IsOn.</summary>
    public Action<bool> OnSwitch { get; set; } = _ => { };
    /// <summary>A chave guardada ou o login do navegador, ou null.</summary>
    public Func<Task<Credential?>> ReadAccount { get; set; } = () => Task.FromResult<Credential?>(null);
    /// <summary>Abre o login no navegador e termina quando ele acaba, com ou sem sucesso. Sem isto, o botão Entrar não aparece.</summary>
    public Func<Task>? SignIn { get; set; }
    /// <summary>Guarda a chave no Gerenciador de Credenciais do Windows. false se não conseguiu.</summary>
    public Func<string, bool> SaveKey { get; set; } = _ => false;
    public Action RemoveKey { get; set; } = () => { };
    /// <summary>O nome do microfone padrão, ou null. Roda fora da thread da interface, a cada segundo com a janela aberta.</summary>
    public Func<string?> ReadMicrophoneName { get; set; } = () => null;
    /// <summary>Roda fora da thread da interface.</summary>
    public Func<bool> ReadMicrophoneDenied { get; set; } = MicrophoneConsent.IsDenied;
    public Action RetryDownload { get; set; } = () => { };

    public event Action? Changed;

    public bool IsOn { get; set => Set(ref field, value); }
    /// <summary>null com a escuta desligada.</summary>
    public MicrophoneStatus? Microphone { get; set => Set(ref field, value); }
    public string? MicrophoneName { get; private set => Set(ref field, value); }
    public bool IsMicrophoneDenied { get; private set => Set(ref field, value); }
    /// <summary>Quanto já baixou do reconhecimento de voz, de 0 a 1. null quando não está baixando.</summary>
    public double? Download { get; set => Set(ref field, value); }
    /// <summary>Por que o reconhecimento de voz não baixou, numa frase curta. null quando está tudo bem.</summary>
    public string? DownloadProblem { get; set => Set(ref field, value); }
    public AccountState Account { get; private set => Set(ref field, value); }
    public bool IsSigningIn { get; private set => Set(ref field, value); }
    public bool OpensAtLogin { get; private set => Set(ref field, value); }
    public string? LoginProblem { get; private set => Set(ref field, value); }

    /// <summary>A escuta em palavras, para a etiqueta do topo e a bandeja.</summary>
    public ListeningState State => new(IsOn, Microphone, IsMicrophoneDenied, Download, DownloadProblem);

    public string AccountDetail => IsSigningIn ? "Termine no navegador…" : Account switch
    {
        AccountState.Checking => "Conferindo…",
        AccountState.Browser => "Login do navegador",
        AccountState.Key => "Chave da API",
        _ => "Sem login",
    };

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

    public async void RefreshAccount()
    {
        try
        {
            Account = await ReadAccount() switch
            {
                Credential.ApiKey => AccountState.Key,
                Credential.Token => AccountState.Browser,
                _ => AccountState.None,
            };
        }
        catch (Exception error)
        {
            Log.Sink?.Invoke("ajustes", $"não conferiu a conta: {error.GetType().Name}");
            Account = AccountState.None;
        }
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
        if (IsSigningIn || SignIn is not { } signIn) return;
        IsSigningIn = true;
        try { await signIn(); }
        catch (Exception error) { Log.Sink?.Invoke("ajustes", $"o login falhou: {error.GetType().Name}"); }
        IsSigningIn = false;
        RefreshAccount();
    }

    public void ForgetKey()
    {
        RemoveKey();
        RefreshAccount();
    }

    public void SetOpensAtLogin(bool isOn)
    {
        LoginProblem = StartWithWindows.Set(isOn);
        OpensAtLogin = StartWithWindows.IsOn;
    }
}
