using System.Drawing;
using Rasante.Core;

namespace Rasante.Hands;

/// <summary>Um item listado, com o que é preciso para agir nele depois.</summary>
/// <param name="Visible">A parte da tela em que ele pode aparecer.</param>
internal sealed record Listed(ITreeNode Node, string Role, Rectangle Visible, bool IsInPage);

/// <summary>Transforma a árvore de uma janela na lista de itens que o modelo vê.</summary>
internal sealed class TreeReader(int firstRef, int maxListed, Func<bool> isOutOfTime)
{
    public const int MaxListed = 400, MaxVisited = 4000;
    private const int MaxDepth = 60;

    private int visited;
    private Rectangle window;

    /// <summary>Se há uma página da web na janela.</summary>
    public bool HasPage { get; private set; }
    /// <summary>Se parou antes do fim, por tamanho ou por tempo.</summary>
    public bool IsCut { get; private set; }
    public List<ScreenElement> Elements { get; } = [];
    public Dictionary<int, Listed> Found { get; } = [];
    /// <summary>Onde há texto, botão, campo ou figura.</summary>
    public List<Rectangle> Areas { get; } = [];
    public List<ScrollPane> Panes { get; } = [];
    public IEnumerable<ScrollDirection> GoesOn => Panes.SelectMany(pane => pane.GoesOn);

    /// <summary>Pode ser chamado mais de uma vez, como para um menu aberto e a janela dele.</summary>
    public void Read(ITreeNode root, Rectangle frame)
    {
        window = frame;
        Visit(root, new(frame, frame, frame, IsInPage: false, HidesText: false), 0);
    }

    /// <param name="Clip">Fora daqui, nada é lido.</param>
    /// <param name="Page">A parte da janela em que a página aparece: o clique cai dentro dela.</param>
    /// <param name="HidesText">Dentro de um item, o texto já é o nome dele.</param>
    private readonly record struct Place(Rectangle Clip, Rectangle Page, Rectangle Pane, bool IsInPage, bool HidesText);

    private void Visit(ITreeNode node, Place place, int depth)
    {
        if (++visited >= MaxVisited || Elements.Count >= maxListed || isOutOfTime())
        {
            IsCut = true;
            return;
        }
        // A barra de rolagem traz botões de "linha acima" que só atrapalham.
        if (depth >= MaxDepth || node.Kind is Kind.ScrollBar or Kind.Thumb || TreeRules.IsOutside(node.Area, place.Clip)) return;
        place = NotePane(node, place);
        var role = TreeRules.RoleOf(node);
        if (TreeRules.ShowsSomething(node, role, window)) Areas.Add(Rectangle.Intersect(node.Area, place.Clip));

        if (role is not null)
        {
            if (!TreeRules.IsShown(node)) return;
            var mark = TreeRules.MarkOf(node);
            List(node, role, TreeRules.LabelOrInnerText(node), mark != "" ? mark : role == "slider" ? node.Value : "", place);
            if (role == "menu") VisitOpenMenu(node, place, depth);
        }
        else if (node.Kind == Kind.ComboBox) VisitComboBox(node, place, depth);
        else if (node.Kind == Kind.Edit)
        {
            // No Explorador, cada coluna de um arquivo se diz um campo, mas não dá para escrever nela.
            if (TreeRules.IsShown(node) && (!place.HidesText || node.IsFocusable)) List(node, "field", TreeRules.LabelOf(node), node.Value, place);
        }
        else if (TreeRules.IsItem(node.Kind)) VisitItem(node, place, depth);
        else if (node.Kind == Kind.Text)
        {
            var label = node.Name != "" ? node.Name : node.Value;
            if (label != "" && !place.HidesText && TreeRules.IsShown(node)) List(node, "text", label, "", place);
            // O título de uma notícia é um texto com um link dentro.
            VisitChildren(node, place with { HidesText = place.HidesText || label != "" }, depth);
        }
        else if (node.Kind == Kind.Document) VisitDocument(node, place, depth);
        else VisitChildren(node, place, depth);
    }

    private Place NotePane(ITreeNode node, Place place)
    {
        var area = Rectangle.Intersect(node.Area, place.Pane);
        if (area is not { Width: > 0, Height: > 0 } || TreeRules.GoesOn(node, area, place.IsInPage) is not { Count: > 0 } sides) return place;
        Panes.Add(new(area, sides));
        return place with { Pane = area };
    }

    private void VisitChildren(ITreeNode node, Place place, int depth)
    {
        foreach (var child in node.Children) Visit(child, place, depth + 1);
    }

    private void VisitDocument(ITreeNode node, Place place, int depth)
    {
        if (TreeRules.IsPage(node))
        {
            HasPage = true;
            var page = Rectangle.Intersect(node.Area, place.Page);
            place = place with { IsInPage = true, Page = page.IsEmpty ? place.Page : page };
        }
        // Fora de uma página, é onde se escreve em apps como o Bloco de Notas e o Word.
        else if (!place.IsInPage && node.IsFocusable && TreeRules.IsShown(node)) List(node, "field", TreeRules.LabelOf(node), node.Value, place);
        VisitChildren(node, place, depth);
    }

    /// <summary>Numa página, qualquer linha de uma lista se diz um item. Só o que se escolhe é um; o resto é texto e links comuns.</summary>
    private void VisitItem(ITreeNode node, Place place, int depth)
    {
        var label = TreeRules.LabelOf(node);
        var isChoice = !place.IsInPage || node.Kind is Kind.MenuItem or Kind.TabItem or Kind.TreeItem || node.IsSelected is not null;
        var isListed = isChoice && label != "" && TreeRules.IsShown(node);
        var before = Elements.Count;
        if (isListed) List(node, "item", label, "", place);
        // Dentro de uma aba há o botão de fechar; dentro de um galho aberto, os outros galhos.
        VisitChildren(node, place with { HidesText = place.HidesText || isListed }, depth);
        if (Elements.Count > before || place.HidesText || !TreeRules.IsShown(node)) return;
        // Uma linha de lista que é só texto: o Chrome põe o texto no nome dela e esconde o de dentro.
        var text = TreeRules.LabelOrInnerText(node);
        if (text != "") List(node, isChoice ? "item" : "text", text, "", place);
    }

    private void VisitComboBox(ITreeNode node, Place place, int depth)
    {
        if (!TreeRules.IsShown(node)) return;
        var label = TreeRules.LabelOf(node);
        if (node.Children.FirstOrDefault(child => child.Kind == Kind.Edit && TreeRules.IsShown(child)) is { } edit)
        {
            var own = TreeRules.LabelOf(edit);
            List(edit, "field", own != "" ? own : label, edit.Value, place);
        }
        else if (place.IsInPage && node.IsWritableComboBox) List(node, "field", label, node.Value, place);
        else List(node, "menu", label, node.Value != "" ? node.Value : TreeRules.InnerText(node), place);
        VisitOpenMenu(node, place, depth);
    }

    /// <summary>As opções de um menu aberto ficam dentro do botão dele, e podem passar da borda da janela.</summary>
    private void VisitOpenMenu(ITreeNode node, Place place, int depth)
    {
        if (node.Expansion is not (1 or 2)) return;
        foreach (var menu in node.Children)
            if (menu.Kind is Kind.Menu or Kind.List && TreeRules.IsShown(menu)) VisitChildren(menu, NotePane(menu, place with { Clip = menu.Area, Page = menu.Area, Pane = menu.Area }), depth + 1);
    }

    private void List(ITreeNode node, string role, string label, string value, Place place)
    {
        var reference = firstRef + Elements.Count;
        var isSecure = node.IsPassword;
        Elements.Add(new(reference, role, label, isSecure ? "" : value, node.IsEnabled, isSecure));
        Found[reference] = new(node, role, place.Page, place.IsInPage);
    }
}
