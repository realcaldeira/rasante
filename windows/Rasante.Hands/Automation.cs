using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>A Automação de Interface do Windows. Tudo aqui pode esperar por outro app: só roda na thread de AutomationThread.</summary>
internal sealed class Automation
{
    public const int NotAvailable = unchecked((int)0x80040201), NotEnabled = unchecked((int)0x80040200), TimedOut = unchecked((int)0x80131505);

    /// <summary>Um app travado não pode segurar o pedido.</summary>
    private const uint ConnectionLimit = 500, TransactionLimit = 600;
    private const int MostParents = 12;
    /// <summary>Um botão pode ter um desenho e um texto dentro, e o mouse bate neles.</summary>
    public const int NearParents = 4;

    private static readonly Guid Factory = new("E22AD333-B25F-460C-83D0-0581107395C9");

    private readonly IUIAutomation2 core;
    private readonly IUIAutomationTreeWalker walker, controls;
    private readonly IUIAutomationCondition visible, any;
    private readonly IUIAutomationCacheRequest wholeWithLinks, whole, partsWithLinks, parts, ends;

    public Automation()
    {
        core = Ole.Create<IUIAutomation2>(Factory) ?? throw Unavailable();
        // Sem estes limites ainda funciona, só espera mais por um app travado.
        core.SetConnectionTimeout(ConnectionLimit);
        core.SetTransactionTimeout(TransactionLimit);
        walker = Need(core.RawViewWalker(out var found), found);
        controls = Need(core.ControlViewWalker(out var known), known);
        any = Need(core.ControlViewCondition(out var control), control);
        visible = Need(core.CreateAndCondition(any, OnScreen(), out var both), both);
        wholeWithLinks = Request(TreeScope.Subtree, visible, AutomationElementMode.Full);
        whole = Request(TreeScope.Subtree, visible, AutomationElementMode.None);
        partsWithLinks = Request(TreeScope.Element | TreeScope.Children, any, AutomationElementMode.Full);
        // Aos pedaços, cada um é buscado a partir do anterior, e por isso a ligação com ele é sempre precisa.
        parts = partsWithLinks;
        ends = Request(TreeScope.Element, any, AutomationElementMode.None);
    }

    private IUIAutomationCondition OnScreen()
    {
        using var no = ComVariant.Create(false);
        return Need(core.CreatePropertyCondition(Property.IsOffscreen, no, out var condition), condition);
    }

    private IUIAutomationCacheRequest Request(TreeScope scope, IUIAutomationCondition filter, AutomationElementMode mode)
    {
        var request = Need(core.CreateCacheRequest(out var created), created);
        foreach (var property in mode == AutomationElementMode.Full ? [.. Property.All, .. Property.Scroll] : Property.All) Check(request.AddProperty(property));
        Check(request.SetTreeScope(scope));
        Check(request.SetTreeFilter(filter));
        Check(request.SetAutomationElementMode(mode));
        return request;
    }

    private static T Need<T>(int result, T? value) where T : class => result == Ole.Ok && value is not null ? value : throw Unavailable();

    private static void Check(int result)
    {
        if (result != Ole.Ok) throw Unavailable();
    }

    private static HandsException Unavailable() => new(Tr("O Windows não deixou ler a tela agora.", "Windows didn't let me read the screen just now."));

    /// <summary>A janela com tudo que está à vista dentro dela, numa ida só.</summary>
    public int ReadWhole(nint window, bool keepsLinks, out IUIAutomationElement? root) =>
        core.ElementFromHandleBuildCache(window, keepsLinks ? wholeWithLinks : whole, out root);

    /// <summary>Só a janela e o primeiro nível dela.</summary>
    public int ReadPart(nint window, out IUIAutomationElement? root) => core.ElementFromHandleBuildCache(window, parts, out root);

    /// <summary>Os filhos de um elemento, cada um já com os seus.</summary>
    public IUIAutomationElementArray? ReadChildren(IUIAutomationElement element) =>
        element.FindAllBuildCache(TreeScope.Children, any, parts, out var found) == Ole.Ok ? found : null;

    public IEnumerable<IUIAutomationElement> EndsOf(IUIAutomationElement element)
    {
        if (controls.GetFirstChildElementBuildCache(element, ends, out var first) == Ole.Ok && first is not null) yield return first;
        if (controls.GetLastChildElementBuildCache(element, ends, out var last) == Ole.Ok && last is not null) yield return last;
    }

    public IUIAutomationElement? ElementAt(Point point) => core.ElementFromPoint(point, out var element) == Ole.Ok ? element : null;

    public static bool IsOurs(IUIAutomationElement element) => element.CurrentProcessId(out var process) == Ole.Ok && process == Environment.ProcessId;

    /// <summary>O que contém este elemento. null no topo.</summary>
    public IUIAutomationElement? ParentOf(IUIAutomationElement element) => walker.GetParentElement(element, out var parent) == Ole.Ok ? parent : null;

    /// <summary>As áreas de rolagem em volta dele: o que rola para fora de uma some, mesmo com a janela inteira à vista.</summary>
    public List<IUIAutomationElement> ScrollersAround(IUIAutomationElement element, int most)
    {
        List<IUIAutomationElement> found = [];
        var next = ParentOf(element);
        for (var step = 0; step < most && next is not null; step++)
        {
            var current = next;
            next = ParentOf(current);
            if (IsScrollable(current)) found.Add(current); else Ole.Release(current);
        }
        return found;
    }

    private static bool IsScrollable(IUIAutomationElement element)
    {
        if (element.GetCurrentPropertyValueEx(Property.IsScrollable, 1, out var value) != Ole.Ok) return false;
        using (value) return value.VarType == VarEnum.VT_BOOL && value.As<bool>();
    }

    /// <summary>O nome do botão que está neste ponto. Vazio quando não há nenhum, ou quando o que está lá é do próprio Rasante. null se não deu para ler.</summary>
    public string? NameAt(Point point)
    {
        List<object> created = [];
        try
        {
            if (core.ElementFromPointBuildCache(point, parts, out var element) != Ole.Ok) return null;
            for (var step = 0; step < NearParents && element is not null; step++)
            {
                created.Add(element);
                if (IsOurs(element)) return "";
                if (TreeRules.NameOf(new AutomationNode(this, element, isWhole: false, hasLink: false, created.Add)) is { } name) return name;
                if (walker.GetParentElementBuildCache(element, parts, out element) != Ole.Ok) return "";
            }
            return "";
        }
        finally { created.ForEach(Ole.Release); }
    }

    public IUIAutomationElement? Focused => core.GetFocusedElement(out var element) == Ole.Ok ? element : null;

    /// <summary>Se o texto digitado agora cairia num campo de senha.</summary>
    public bool IsPasswordFocused
    {
        get
        {
            var result = core.GetFocusedElement(out var element);
            return IsAnswered(result) && element is not null && IsPassword(element);
        }
    }

    public static bool IsPassword(IUIAutomationElement element) => IsAnswered(element.CurrentIsPassword(out var yes)) && yes != 0;

    /// <summary>Um app que não respondeu a tempo não disse que não é senha: melhor não digitar.</summary>
    private static bool IsAnswered(int result) => result != TimedOut ? result == Ole.Ok : throw new TimeoutException();

    public bool AreSame(IUIAutomationElement one, IUIAutomationElement other) => core.CompareElements(one, other, out var same) == Ole.Ok && same != 0;

    public bool IsInside(IUIAutomationElement element, IUIAutomationElement container)
    {
        var next = element;
        for (var step = 0; step < MostParents && next is not null; step++)
        {
            if (AreSame(next, container)) return true;
            next = ParentOf(next);
        }
        return false;
    }

    /// <summary>Onde ele está agora. Vazio se sumiu.</summary>
    public static Rectangle AreaOf(IUIAutomationElement element) =>
        element.CurrentBoundingRectangle(out var area) == Ole.Ok ? area : Rectangle.Empty;

    /// <summary>null se o elemento não souber fazer isso.</summary>
    public static T? PatternOf<T>(IUIAutomationElement element, int pattern) where T : class =>
        element.GetCurrentPattern(pattern, out var provider) == Ole.Ok ? provider as T : null;
}

internal static class Property
{
    public const int BoundingRectangle = 30001, ControlType = 30003, Name = 30005, IsKeyboardFocusable = 30009, IsEnabled = 30010, HelpText = 30013,
        IsPassword = 30019, IsOffscreen = 30022, FrameworkId = 30024, IsInvokable = 30031, IsScrollable = 30034, IsSelectionContainer = 30037, Value = 30045,
        HorizontalScrollPercent = 30053, VerticalScrollPercent = 30055, HorizontallyScrollable = 30057, VerticallyScrollable = 30058,
        ExpandCollapseState = 30070, IsSelected = 30079, ToggleState = 30086;

    /// <summary>
    /// O que vem na leitura. Ficam de fora os que fazem o Chrome montar uma árvore mais pesada, como os de texto e de faixa de
    /// valores: esses são perguntados só ao elemento que precisa.
    /// </summary>
    public static readonly int[] All =
    [
        BoundingRectangle, ControlType, Name, IsKeyboardFocusable, IsEnabled, HelpText, IsPassword, IsOffscreen, FrameworkId, IsInvokable, Value,
        ExpandCollapseState, IsSelected, ToggleState,
    ];

    public static readonly int[] Scroll = [HorizontalScrollPercent, VerticalScrollPercent, HorizontallyScrollable, VerticallyScrollable];
}

internal static class Pattern
{
    public const int Invoke = 10000, Value = 10002, RangeValue = 10003, ExpandCollapse = 10005, SelectionItem = 10010, Text = 10014, Toggle = 10015;
}

/// <summary>Um elemento já lido.</summary>
/// <param name="isWhole">Se os filhos vieram todos juntos ou são buscados aos poucos.</param>
/// <param name="hasLink">Se dá para perguntar mais coisas ao elemento de verdade.</param>
/// <param name="track">Recebe cada objeto criado, para quem lê soltar depois.</param>
internal sealed class AutomationNode(Automation automation, IUIAutomationElement element, bool isWhole, bool hasLink, Action<object> track) : ITreeNode
{
    private const int LongestValue = 5000;

    private IReadOnlyList<ITreeNode>? children, ends;
    private string? name, help, value;
    private Rectangle? area;
    private int? kind;

    public IUIAutomationElement Element => element;

    public int Kind => kind ??= element.CachedControlType(out var type) == Ole.Ok ? type : 0;
    public string Name => name ??= element.CachedName(out var text) == Ole.Ok ? text ?? "" : "";
    public string Help => help ??= element.CachedHelpText(out var text) == Ole.Ok ? text ?? "" : "";
    public string Framework => element.CachedFrameworkId(out var text) == Ole.Ok ? text ?? "" : "";
    public bool IsEnabled => element.CachedIsEnabled(out var yes) != Ole.Ok || yes != 0;
    /// <summary>Na dúvida, é senha: o valor de um campo assim nunca é lido.</summary>
    public bool IsPassword => element.CachedIsPassword(out var yes) != Ole.Ok || yes != 0;
    public bool IsOffscreen => element.CachedIsOffscreen(out var yes) == Ole.Ok && yes != 0;
    public bool IsFocusable => element.CachedIsKeyboardFocusable(out var yes) == Ole.Ok && yes != 0;
    public bool IsInvokable => Flag(Property.IsInvokable) == true;
    public Rectangle Area => area ??= element.CachedBoundingRectangle(out var found) == Ole.Ok ? found : Rectangle.Empty;
    public int? Toggle => Number(Property.ToggleState);
    public bool? IsSelected => Flag(Property.IsSelected);
    public int? Expansion => Number(Property.ExpandCollapseState);

    public bool KnowsScroll => Flag(Property.VerticallyScrollable) is not null;
    public double? VerticalScroll => ScrollIn(Property.VerticallyScrollable, Property.VerticalScrollPercent);
    public double? HorizontalScroll => ScrollIn(Property.HorizontallyScrollable, Property.HorizontalScrollPercent);

    private double? ScrollIn(int scrollable, int percent) =>
        Flag(scrollable) == true && Read<double?>(percent, item => item.VarType == VarEnum.VT_R8 ? item.As<double>() : null) is >= 0 and var place ? place : null;

    public string Value => value ??= IsPassword ? "" : Shortened(Read(Property.Value, item => item.VarType == VarEnum.VT_BSTR ? item.As<string>() : null) ?? LiveValue());

    /// <summary>Um controle deslizante e o texto de apps como o Word não têm valor pronto na leitura.</summary>
    private string? LiveValue()
    {
        if (!hasLink) return null;
        if (Kind == Hands.Kind.Slider)
        {
            return Automation.PatternOf<IUIAutomationRangeValuePattern>(element, Pattern.RangeValue)?.CurrentValue(out var number) == Ole.Ok
                ? number.ToString("0.##", CultureInfo.InvariantCulture) : null;
        }
        if (Kind is not (Hands.Kind.Edit or Hands.Kind.Document)) return null;
        // Sem saber o que já está escrito, trocar o texto todo passaria sem pergunta.
        if (Automation.PatternOf<IUIAutomationTextPattern>(element, Pattern.Text)?.DocumentRange(out var range) != Ole.Ok || range is null) return null;
        return range.GetText(LongestValue, out var text) == Ole.Ok ? text : null;
    }

    private static string Shortened(string? text) => text is null ? "" : text.Length <= LongestValue ? text : text[..LongestValue];

    /// <summary>
    /// Para o Chrome, a busca do Google e uma lista de estados são a mesma caixa de opções. A lista diz que abre um menu, e uma
    /// caixa montada pela página, que contém as opções; onde se escreve, nem uma coisa nem outra.
    /// </summary>
    public bool IsWritableComboBox
    {
        get
        {
            if (!hasLink || element.GetCurrentPropertyValueEx(Property.IsSelectionContainer, 1, out var contains) != Ole.Ok) return false;
            using (contains) if (contains.VarType == VarEnum.VT_BOOL && contains.As<bool>()) return false;
            return element.CurrentAriaProperties(out var properties) == Ole.Ok && properties?.Contains("haspopup=menu", StringComparison.Ordinal) != true;
        }
    }

    public IReadOnlyList<ITreeNode> Ends => ends ??= hasLink ? ReadEnds() : [];

    private List<ITreeNode> ReadEnds()
    {
        List<ITreeNode> nodes = [];
        foreach (var end in automation.EndsOf(element))
        {
            track(end);
            nodes.Add(new AutomationNode(automation, end, isWhole: true, hasLink: false, track));
        }
        return nodes;
    }

    public IReadOnlyList<ITreeNode> Children => children ??= ReadChildren();

    private List<ITreeNode> ReadChildren()
    {
        // Aos pedaços, a leitura já diz quem não tem filhos, o que poupa uma ida por folha.
        if (element.GetCachedChildren(out var found) != Ole.Ok || found is null) return [];
        track(found);
        if (!isWhole)
        {
            found = automation.ReadChildren(element);
            if (found is null) return [];
            track(found);
        }
        if (found.Length(out var length) != Ole.Ok) return [];
        List<ITreeNode> nodes = new(length);
        for (var index = 0; index < length; index++)
        {
            if (found.GetElement(index, out var child) != Ole.Ok || child is null) continue;
            track(child);
            nodes.Add(new AutomationNode(automation, child, isWhole, hasLink, track));
        }
        return nodes;
    }

    private int? Number(int property) => Read<int?>(property, value => value.VarType == VarEnum.VT_I4 ? value.As<int>() : null);
    private bool? Flag(int property) => Read<bool?>(property, value => value.VarType == VarEnum.VT_BOOL ? value.As<bool>() : null);

    /// <summary>Pede para saber quando o elemento não tem a propriedade, em vez de receber um valor de fábrica que parece resposta.</summary>
    private T? Read<T>(int property, Func<ComVariant, T?> convert)
    {
        if (element.GetCachedPropertyValueEx(property, 1, out var value) != Ole.Ok) return default;
        using (value) return convert(value);
    }
}
