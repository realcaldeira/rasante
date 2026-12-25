using Rasante.Core;

namespace Rasante.Hands;

public sealed class Accounts(Route? route = null, Shelf? shelf = null, Func<Provider, string?>? readKey = null) : IDisposable
{
    private readonly BrowserSignIn claude = new();
    private readonly Func<Provider, string?> readKey = readKey ?? KeyVault.Read;
    private readonly Task<string> owner = Task.Run(() => Account.Name);

    public ChatGPTSignIn ChatGPT { get; } = new(shelf ?? SealedFile.SignIn);

    public async Task<Credential?> CredentialFor(Provider provider)
    {
        if (readKey(provider) is { } key) return new Credential.ApiKey(key);
        var token = provider switch
        {
            // Procura o programa em várias pastas e o abre: não pode ser na thread da tela.
            Provider.Claude => await Task.Run(claude.Token).ConfigureAwait(false),
            Provider.ChatGPT => await Task.Run(ChatGPT.Token).ConfigureAwait(false),
            _ => null,
        };
        return token is null ? null : new Credential.Token(token);
    }

    /// <summary>O modelo com este acesso. Um acesso recusado não fica guardado: depois de um login novo, vale o novo na hora.</summary>
    public ModelBrain BrainFor(ModelChoice choice) => new(() => CredentialFor(choice.Provider), onRejected: () => Reject(choice.Provider),
        owner: () => owner.IsCompletedSuccessfully ? owner.Result : "", route: route, provider: choice.Provider, chosen: choice.Model?.Id);

    public Task Reject(Provider provider) => provider switch
    {
        Provider.Claude => claude.Forget(),
        Provider.ChatGPT => ChatGPT.Reject(),
        _ => Task.CompletedTask,
    };

    public void Dispose()
    {
        claude.Dispose();
        ChatGPT.Dispose();
    }
}
