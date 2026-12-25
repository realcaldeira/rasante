using Rasante.Core;

namespace Rasante.Hands;

/// <summary>Como agir em cada tipo de elemento.</summary>
internal static class PressRules
{
    public const int IsOpen = 1, NothingToOpen = 3;

    /// <summary>Num arquivo, "invocar" é abrir, o que vale por dois cliques. "Clica nele" é um clique só, como o do mouse.</summary>
    public static bool PrefersMouse(int kind) => kind is Kind.ListItem or Kind.TreeItem or Kind.DataItem or Kind.Text;

    /// <summary>Os padrões da Automação a tentar, em ordem.</summary>
    public static int[] WaysFor(int kind) => kind switch
    {
        Kind.CheckBox => [Pattern.Toggle, Pattern.Invoke],
        Kind.RadioButton or Kind.TabItem or Kind.ListItem or Kind.TreeItem or Kind.DataItem => [Pattern.SelectionItem],
        Kind.ComboBox => [Pattern.ExpandCollapse],
        // Um texto não se aciona: o clique é na linha em que ele está.
        Kind.Text or Kind.Edit or Kind.Document => [],
        _ => [Pattern.Invoke, Pattern.Toggle, Pattern.SelectionItem, Pattern.ExpandCollapse],
    };

    /// <summary>No Office em português, Ctrl+A é "Abrir" e selecionar tudo é Ctrl+T. Ir ao começo e selecionar até o fim serve em qualquer idioma.</summary>
    private static readonly HashSet<string> Office = ["winword", "excel", "powerpnt", "outlook", "onenote", "mspub", "wordpad"];

    public static KeyCombo[] SelectAll(string app) => Office.Contains(app)
        ? [new(InputPlan.Home, KeyCombo.Modifier.Control), new(InputPlan.End, KeyCombo.Modifier.Control | KeyCombo.Modifier.Shift)]
        : [new(InputPlan.LetterA, KeyCombo.Modifier.Control)];

    /// <summary>Cada app guarda a quebra de linha do seu jeito, e alguns põem uma a mais no fim.</summary>
    public static bool IsSameText(string written, string asked) => Plain(written) == Plain(asked);

    private static string Plain(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
}
