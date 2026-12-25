using Rasante.Core;

namespace Rasante.App;

public enum AccountState { Checking, Browser, Key, None }

public sealed record KeyGuide(string Place, Uri Page, string Entry, string Note);

public static class AccountText
{
    public static readonly Uri PlanUsage = new("https://chatgpt.com/settings/usage");

    public static string Detail(Provider provider, AccountState state, bool isSigningIn) => isSigningIn ? Tr("Termine no navegador", "Finish in the browser") : state switch
    {
        AccountState.Checking => Tr("Conferindo…", "Checking…"),
        AccountState.Browser when provider == Provider.ChatGPT => Tr("Usando o plano do ChatGPT", "Using ChatGPT plan"),
        AccountState.Browser => Tr("Login do navegador", "Browser sign-in"),
        AccountState.Key => Tr("Chave da API", "API key"),
        _ => Tr("Sem login", "Not signed in"),
    };

    public static string Note(Provider provider, AccountState state) => (provider, state) switch
    {
        (Provider.Claude, AccountState.None) => Tr("O uso é cobrado na conta do Claude Console, à parte da assinatura. Os planos Max, Ultra e Team têm créditos mensais para isso.",
            "Use is billed to your Claude Console account, separate from your subscription. Max, Ultra and Team plans include monthly credits for this."),
        (Provider.ChatGPT, AccountState.None) => Tr("Entre com a sua conta e use o plano que você já tem. Os pedidos contam no limite dele.",
            "Sign in with your account and use the plan you already have. Requests count toward its limit."),
        (Provider.Gemini, AccountState.None) => Tr("O Google dá uma chave grátis, com limite por dia. Eu mostro o caminho.", "Google gives you a free key with a daily limit. I'll show you how."),
        (Provider.Gemini, _) => Tr("Na faixa grátis, o Google pode usar o que o Rasante envia, como o texto da tela, e pessoas podem ler.",
            "On the free tier, Google may use what Rasante sends, such as the text on your screen, and people may read it."),
        _ => Tr("No automático, um modelo leve cuida dos pedidos simples, e um mais forte entra quando precisa.", "On automatic, a light model handles simple requests and a stronger one steps in when needed."),
    };

    public static string Enter(Provider provider) => provider switch
    {
        Provider.Claude => Tr("Entrar", "Sign in"),
        Provider.ChatGPT => Tr("Continuar com o ChatGPT", "Continue with ChatGPT"),
        _ => Tr("Pegar a chave grátis", "Get the free key"),
    };

    public static KeyGuide Guide(Provider provider) => provider switch
    {
        Provider.Claude => new("Claude Console", new("https://platform.claude.com/settings/keys"), Tr("Entre com a sua conta do Claude Console.", "Sign in with your Claude Console account."),
            Tr("Os pedidos são cobrados por uso na conta do Claude Console.", "Requests are billed by use to your Claude Console account.")),
        Provider.ChatGPT => new("OpenAI Platform", new("https://platform.openai.com/api-keys"), Tr("Entre com a sua conta da OpenAI.", "Sign in with your OpenAI account."),
            Tr("Os pedidos são cobrados por uso, à parte da assinatura do ChatGPT.", "Requests are billed by use, separate from your ChatGPT subscription.")),
        _ => new("Google AI Studio", new("https://aistudio.google.com/apikey"), Tr("Entre com a sua conta do Google.", "Sign in with your Google account."),
            Tr("Na faixa grátis, o Google pode usar o que o Rasante envia, como o texto da tela, e pessoas podem ler. Com a cobrança ativada na conta do Google, não.",
                "On the free tier, Google may use what Rasante sends, such as the text on your screen, and people may read it. With billing turned on in your Google account, it doesn't.")),
    };

    public static string Rejected(Provider provider) =>
        Tr($"O {provider.Name} não aceitou essa chave. Confira se você copiou inteira.", $"{provider.Name} didn't accept this key. Check that you copied all of it.");
}
