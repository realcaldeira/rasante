using Rasante.Core;

namespace Rasante.App;

public sealed record MenuLine(string Title, Action? Press = null, bool IsChosen = false, IReadOnlyList<MenuLine>? Inside = null)
{
    public static readonly MenuLine Divider = new("");
}

public static class ModelMenu
{
    public static IReadOnlyList<MenuLine> Lines(ModelChoice current, Func<Provider, AccountState> accounts, Action<ModelChoice> pick)
    {
        List<MenuLine> lines = [];
        foreach (var provider in Providers.All)
        {
            if (lines.Count > 0) lines.Add(MenuLine.Divider);
            lines.Add(new(provider.Name));
            lines.AddRange(accounts(provider) == AccountState.None ? [new(Tr("Entrar…", "Sign in…"), () => pick(new(provider)))] : Choices(provider, current, pick));
        }
        return lines;
    }

    public static IEnumerable<MenuLine> Choices(Provider provider, ModelChoice current, Action<ModelChoice> pick, bool isDetailed = false)
    {
        ModelChoice[] choices = [new(provider), .. provider.Models.Select(model => new ModelChoice(provider, model.Id))];
        return choices.Select(choice => new MenuLine(Title(choice, isDetailed), () => pick(choice), choice == current));
    }

    public static string Title(ModelChoice choice, bool isDetailed) => choice.Model switch
    {
        null => isDetailed ? Tr("Automático (recomendado)", "Automatic (recommended)") : Tr("Automático", "Automatic"),
        var model => isDetailed ? $"{model.Name}, {model.Detail}" : model.Name,
    };
}
