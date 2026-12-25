using System.Drawing;
using Rasante.Core;

namespace Rasante.Hands;

/// <summary>Os tipos de controle do Windows que interessam, com os números de UIAutomationClient.h.</summary>
internal static class Kind
{
    public const int Button = 50000, CheckBox = 50002, ComboBox = 50003, Edit = 50004, Hyperlink = 50005, Image = 50006, ListItem = 50007,
        List = 50008, Menu = 50009, MenuItem = 50011, RadioButton = 50013, ScrollBar = 50014, Slider = 50015, TabItem = 50019, Text = 50020,
        Tree = 50023, TreeItem = 50024, Custom = 50025, Thumb = 50027, DataGrid = 50028, DataItem = 50029, Document = 50030, SplitButton = 50031,
        HeaderItem = 50035, Table = 50036;
}

/// <summary>Um elemento da janela, como veio na leitura. O que custa uma ida ao outro app só é buscado quando alguém pede.</summary>
internal interface ITreeNode
{
    int Kind { get; }
    string Name { get; }
    /// <summary>A dica do elemento. É também onde o Chrome põe o texto cinza de um campo vazio.</summary>
    string Help { get; }
    string Value { get; }
    /// <summary>Quem desenhou o elemento, como "Chrome" ou "WPF".</summary>
    string Framework { get; }
    bool IsEnabled { get; }
    bool IsPassword { get; }
    bool IsOffscreen { get; }
    bool IsFocusable { get; }
    bool IsInvokable { get; }
    Rectangle Area { get; }
    /// <summary>0 desligado, 1 ligado, 2 meio-termo. null se não for de ligar.</summary>
    int? Toggle { get; }
    /// <summary>null se não for uma opção entre várias.</summary>
    bool? IsSelected { get; }
    /// <summary>0 fechado, 1 aberto, 2 aberto em parte, 3 sem nada para abrir. null se não for de abrir.</summary>
    int? Expansion { get; }
    /// <summary>Se dá para escrever numa caixa de opções de uma página, como na busca do Google.</summary>
    bool IsWritableComboBox { get; }
    bool KnowsScroll { get; }
    double? VerticalScroll { get; }
    double? HorizontalScroll { get; }
    IReadOnlyList<ITreeNode> Ends { get; }
    IReadOnlyList<ITreeNode> Children { get; }
}

/// <summary>As decisões da leitura que não dependem do Windows.</summary>
internal static class TreeRules
{
    /// <summary>Uma imagem maior que esta parte da janela é fundo, não um desenho com texto.</summary>
    private const double Background = 0.5;
    private const int InnerDepth = 4, InnerWidth = 8, Border = 4;
    private const double SmallestScroll = 0.01;
    private static readonly HashSet<string> Browsers = ["Chrome", "Gecko", "MicrosoftEdge", "InternetExplorer"];

    /// <summary>O papel de um elemento em que se clica e que vale por si. null para os outros.</summary>
    public static string? RoleOf(ITreeNode node) => node.Kind switch
    {
        // Um botão que fica ligado ou desligado é uma caixa de marcar com outro desenho, como as chaves das Configurações.
        Kind.Button when node.Toggle is not null => "checkbox",
        Kind.Button when node.Expansion is 0 or 1 or 2 => "menu",
        Kind.Button or Kind.SplitButton or Kind.HeaderItem => "button",
        Kind.Hyperlink => "link",
        Kind.CheckBox => "checkbox",
        Kind.RadioButton => "radio",
        Kind.Slider => "slider",
        Kind.Custom or Kind.Image when node.IsInvokable && LabelOf(node) != "" => "button",
        _ => null,
    };

    /// <summary>O nome do botão, link ou caixa. null se não for nada em que se clica.</summary>
    public static string? NameOf(ITreeNode node) =>
        RoleOf(node) is not null || node.Kind is Kind.MenuItem or Kind.TabItem or Kind.ComboBox ? LabelOrInnerText(node) : null;

    /// <summary>Se uma caixa ou opção está marcada. Nos outros, vazio.</summary>
    public static string MarkOf(ITreeNode node) => node.Kind == Kind.RadioButton
        ? node.IsSelected switch { true => "checked", false => "unchecked", null => "" }
        : node.Toggle switch { 0 => "unchecked", 1 => "checked", 2 => "mixed", _ => "" };

    public static string LabelOf(ITreeNode node) => FirstFilled(node.Name, () => node.Help);

    /// <summary>O nome ou, num botão que só tem um desenho e um texto dentro, esse texto.</summary>
    public static string LabelOrInnerText(ITreeNode node) => FirstFilled(LabelOf(node), () => InnerText(node));

    public static string InnerText(ITreeNode node, int depth = 0)
    {
        if (depth >= InnerDepth) return "";
        foreach (var child in node.Children.Take(InnerWidth))
        {
            var own = child.Kind == Kind.Text ? FirstFilled(child.Name, () => child.Value) : LabelOf(child);
            var text = FirstFilled(own, () => InnerText(child, depth + 1));
            if (text != "") return text;
        }
        return "";
    }

    private static string FirstFilled(string first, Func<string> second) => !string.IsNullOrWhiteSpace(first) ? first.Trim() : second().Trim();

    /// <summary>Um elemento sem tamanho ainda pode ter filhos à vista, então só o que tem tamanho e caiu fora é pulado.</summary>
    public static bool IsOutside(Rectangle area, Rectangle visible) => !area.IsEmpty && !area.IntersectsWith(visible);

    public static bool IsShown(ITreeNode node) => node.Area is { Width: > 0, Height: > 0 } && !node.IsOffscreen;

    /// <summary>O próprio navegador tem um Document em volta da página, sem nome nem endereço, que aparece antes dela.</summary>
    public static bool IsPage(ITreeNode node) =>
        node.Kind == Kind.Document && Browsers.Contains(node.Framework) && (node.Value != "" || node.Name != "");

    public static bool IsItem(int kind) => kind is Kind.MenuItem or Kind.TabItem or Kind.TreeItem or Kind.ListItem or Kind.DataItem;

    public static HashSet<ScrollDirection> GoesOn(ITreeNode node, Rectangle area, bool isInPage)
    {
        HashSet<ScrollDirection> sides = [];
        void Note(ScrollDirection side, bool goesOn) { if (goesOn) sides.Add(side); }
        if (node.KnowsScroll)
        {
            Note(ScrollDirection.Up, node.VerticalScroll > SmallestScroll);
            Note(ScrollDirection.Down, node.VerticalScroll < 100 - SmallestScroll);
            Note(ScrollDirection.Left, node.HorizontalScroll > SmallestScroll);
            Note(ScrollDirection.Right, node.HorizontalScroll < 100 - SmallestScroll);
        }
        else if (IsPage(node) || !isInPage && node.Kind is Kind.List or Kind.Tree or Kind.DataGrid or Kind.Table)
            foreach (var end in node.Ends.Select(end => end.Area).Where(end => !end.IsEmpty && end.Left < area.Right && end.Right > area.Left))
            {
                Note(ScrollDirection.Up, end.Top < area.Top - Border);
                Note(ScrollDirection.Down, end.Bottom > area.Bottom + Border);
            }
        return sides;
    }

    /// <summary>Se há algo escrito ou desenhado ali, para a legenda não ficar em cima.</summary>
    public static bool ShowsSomething(ITreeNode node, string? role, Rectangle window)
    {
        if (!IsShown(node)) return false;
        if (role is not null || node.Kind is Kind.Edit or Kind.ComboBox) return true;
        if (node.Kind == Kind.Image) return (double)node.Area.Width * node.Area.Height < (double)window.Width * window.Height * Background;
        return (node.Kind == Kind.Text || node.Children.Count == 0) && (node.Name != "" || node.Value != "");
    }

    /// <summary>Onde clicar: o meio da parte que aparece.</summary>
    public static Point? PressPoint(Rectangle area, Rectangle visible)
    {
        if (area.Width <= 0 || area.Height <= 0) return null;
        var seen = Rectangle.Intersect(area, visible);
        return (seen.IsEmpty ? area : seen).Center();
    }

    public static Point Center(this Rectangle area) => new(area.X + area.Width / 2, area.Y + area.Height / 2);

    public static Point Center(this Area area) => new((int)Math.Floor(area.X + area.Width / 2), (int)Math.Floor(area.Y + area.Height / 2));
}
