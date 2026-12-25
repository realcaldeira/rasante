namespace Rasante.Core;

[Flags]
public enum Tones { None = 0, Red = 1, Orange = 2, Yellow = 4, Green = 8, Blue = 16, Purple = 32, Pink = 64, Black = 128, White = 256, Gray = 512 }

public static class Paint
{
    private static readonly (double End, Tones Tones)[] Hues =
    [
        (12, Tones.Red), (18, Tones.Red | Tones.Orange), (34, Tones.Orange), (44, Tones.Orange | Tones.Yellow), (66, Tones.Yellow), (80, Tones.Yellow | Tones.Green),
        (165, Tones.Green), (195, Tones.Green | Tones.Blue), (238, Tones.Blue), (268, Tones.Blue | Tones.Purple), (295, Tones.Purple), (318, Tones.Purple | Tones.Pink),
        (342, Tones.Pink), (351, Tones.Pink | Tones.Red), (361, Tones.Red),
    ];

    public static IReadOnlyList<Tones> Each { get; } = [.. Enum.GetValues<Tones>().Where(tone => tone != Tones.None)];

    public static Tones TonesOf(byte red, byte green, byte blue)
    {
        double r = red / 255.0, g = green / 255.0, b = blue / 255.0, high = Math.Max(r, Math.Max(g, b)), spread = high - Math.Min(r, Math.Min(g, b));
        var saturation = high == 0 ? 0 : spread / high;
        if (high < 0.17) return Tones.Black;
        if (saturation < 0.1) return high > 0.95 ? Tones.White : high > 0.88 ? Tones.White | Tones.Gray : high < 0.26 ? Tones.Black | Tones.Gray : Tones.Gray;
        if (saturation < 0.35) return high < 0.26 ? Tones.Black | Tones.Gray : Tones.None;
        var turn = high == r ? (g - b) / spread : high == g ? (b - r) / spread + 2 : (r - g) / spread + 4;
        var hue = (turn < 0 ? turn + 6 : turn) * 60;
        var at = 0;
        while (hue >= Hues[at].End) at++;
        return high < 0.35 ? Hues[at].Tones | Tones.Black : Hues[at].Tones;
    }
}

public sealed record PaintedItem(int Ref, Area Area, Tones Tones);

internal enum PaintedSide { Left, Right, Top, Bottom }

internal sealed record PaintedName(Tones Tones, PaintedSide? Side, ShapeName? Shape)
{
    private static readonly Dictionary<string, Tones> Colors = new()
    {
        ["azul"] = Tones.Blue, ["vermelho"] = Tones.Red, ["vermelha"] = Tones.Red, ["verde"] = Tones.Green, ["amarelo"] = Tones.Yellow, ["amarela"] = Tones.Yellow,
        ["laranja"] = Tones.Orange, ["roxo"] = Tones.Purple, ["roxa"] = Tones.Purple, ["preto"] = Tones.Black, ["branco"] = Tones.White, ["cinza"] = Tones.Gray,
    };
    private static readonly Dictionary<string, PaintedSide> Sides = new()
    {
        ["baixo"] = PaintedSide.Bottom, ["embaixo"] = PaintedSide.Bottom, ["cima"] = PaintedSide.Top, ["topo"] = PaintedSide.Top,
        ["direita"] = PaintedSide.Right, ["direito"] = PaintedSide.Right, ["esquerda"] = PaintedSide.Left, ["esquerdo"] = PaintedSide.Left,
    };
    private static readonly Dictionary<string, Tones> EnglishColors = new()
    {
        ["blue"] = Tones.Blue, ["red"] = Tones.Red, ["green"] = Tones.Green, ["yellow"] = Tones.Yellow, ["orange"] = Tones.Orange, ["purple"] = Tones.Purple, ["pink"] = Tones.Pink,
        ["black"] = Tones.Black, ["white"] = Tones.White, ["gray"] = Tones.Gray, ["grey"] = Tones.Gray,
    };
    private static readonly Dictionary<string, PaintedSide> EnglishSides = new()
    {
        ["bottom"] = PaintedSide.Bottom, ["below"] = PaintedSide.Bottom, ["top"] = PaintedSide.Top, ["above"] = PaintedSide.Top, ["right"] = PaintedSide.Right, ["left"] = PaintedSide.Left,
    };
    private static readonly Worded Shapes = new(["circulo", "bola", "bolinha", "quadrado", "quadradinho"], ["circle", "ball", "dot", "square"]);
    private static readonly Worded Fillers = new(
        ["o", "a", "no", "na", "em", "de", "do", "da", "que", "ta", "esta", "fica", "aquele", "aquela", "naquele", "naquela", "ali", "la", "botao", "botaozinho", "lado", "canto", "parte"],
        ["the", "a", "an", "on", "in", "at", "of", "that", "is", "this", "one", "over", "there", "here", "button", "little", "side", "corner", "part", "to", "s", "small", "big"]);

    public static PaintedName? Of(string name)
    {
        var (named, placed) = (ByLanguage(Colors, EnglishColors), ByLanguage(Sides, EnglishSides));
        var said = Words(name);
        Tones[] colors = [.. said.Where(named.ContainsKey).Select(word => named[word])];
        PaintedSide?[] sides = [.. said.Where(placed.ContainsKey).Select(word => (PaintedSide?)placed[word]).Distinct()];
        if (colors.Length != 1 || sides.Length > 1) return null;
        if (!said.All(word => named.ContainsKey(word) || placed.ContainsKey(word) || Shapes.Contains(word) || Fillers.Contains(word))) return null;
        var isShape = Shapes.Overlaps(said);
        var shape = isShape ? ShapeName.Of(name) : null;
        return isShape && shape is null ? null : new(colors[0], sides.FirstOrDefault(), shape);
    }

    public PaintedItem? Only(IReadOnlyList<PaintedItem> items)
    {
        PaintedItem[] possible = [.. items.Where(item => (item.Tones & Tones) != 0)];
        return Chosen([.. possible.Select(item => item.Area)], [.. items.Select(item => item.Area)]) is { } index && possible[index].Tones == Tones ? possible[index] : null;
    }

    public Area? Only(IReadOnlyList<Area> areas) => Chosen(areas, areas) is { } index ? areas[index] : null;

    private int? Chosen(IReadOnlyList<Area> areas, IReadOnlyList<Area> all)
    {
        if (Side is not { } side) return areas.Count == 1 ? 0 : null;
        if (areas.Count == 0) return null;
        double Place(Area area) => side switch
        {
            PaintedSide.Left => -(area.X + area.Width / 2),
            PaintedSide.Right => area.X + area.Width / 2,
            PaintedSide.Top => -(area.Y + area.Height / 2),
            _ => area.Y + area.Height / 2,
        };
        int[] order = [.. Enumerable.Range(0, areas.Count).OrderByDescending(index => Place(areas[index]))];
        var first = areas[order[0]];
        if (order.Length == 1)
        {
            double left = all.Min(area => area.X), top = all.Min(area => area.Y);
            Area whole = new(left, top, all.Max(area => area.MaxX) - left, all.Max(area => area.MaxY) - top);
            return all.Count == 1 || Place(first) >= Place(whole) ? order[0] : null;
        }
        var size = side is PaintedSide.Left or PaintedSide.Right ? first.Width : first.Height;
        return Place(first) - Place(areas[order[1]]) >= size / 2 ? order[0] : null;
    }
}

public sealed partial class Snapshot
{
    private static readonly HashSet<string> Clickable = ["button", "link", "menu", "radio", "checkbox", "toggle"];

    internal IReadOnlyList<int> ClickableRefs => [.. Elements.Where(element => element.IsEnabled && Clickable.Contains(element.Role)).Select(element => element.Ref)];
}
