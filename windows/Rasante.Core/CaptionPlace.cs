namespace Rasante.Core;

/// <summary>
/// Um retângulo da tela. Para a legenda, o Y cresce para cima, como no Mac; no Windows ele cresce para baixo, e quem chama inverte.
/// Para a foto e o mouse, o Y é o do Windows mesmo.
/// </summary>
public readonly record struct Area(double X, double Y, double Width, double Height)
{
    public double MaxX => X + Width;
    public double MaxY => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(Area other) => other.X >= X && other.MaxX <= MaxX && other.Y >= Y && other.MaxY <= MaxY;

    public bool Intersects(Area other) => !Intersection(other).IsEmpty;

    /// <summary>Vazia quando as duas não se encontram.</summary>
    public Area Intersection(Area other)
    {
        double left = Math.Max(X, other.X), bottom = Math.Max(Y, other.Y);
        return new(left, bottom, Math.Min(MaxX, other.MaxX) - left, Math.Min(MaxY, other.MaxY) - bottom);
    }

    internal bool IsAlmost(Area other) => Intersection(other) is { IsEmpty: false } shared && shared.Width * shared.Height * 3 >= Width * Height + other.Width * other.Height;

    public Area Inset(double by) => new(X + by, Y + by, Width - 2 * by, Height - 2 * by);
}

/// <summary>Uma janela e onde há texto nela.</summary>
public sealed record TextLayer(Area Frame, IReadOnlyList<Area> Texts);

/// <summary>Onde a tela tem texto, em quadradinhos, para a legenda achar um lugar que não cubra nenhum.</summary>
public sealed class TextMap
{
    private const double Cell = 8, Edge = 12;

    private readonly Area screen;
    private readonly int columns, rows;
    /// <summary>Quantos quadradinhos com texto há acima e à esquerda de cada ponto. Com isto, conferir um lugar são quatro leituras.</summary>
    private readonly int[] sums;

    /// <summary>layers vem da frente para trás: uma janela esconde o texto das que estão atrás dela.</summary>
    public TextMap(Area screen, IReadOnlyList<TextLayer> layers)
    {
        this.screen = screen;
        columns = Math.Max(1, (int)Math.Ceiling(screen.Width / Cell));
        rows = Math.Max(1, (int)Math.Ceiling(screen.Height / Cell));
        var hasText = new bool[columns * rows];
        foreach (var layer in layers.Reverse())
        {
            Paint(hasText, layer.Frame, false);
            foreach (var text in layer.Texts) Paint(hasText, text.Intersection(layer.Frame), true);
        }
        sums = new int[(columns + 1) * (rows + 1)];
        for (var row = 0; row < rows; row++)
        {
            var line = 0;
            for (var column = 0; column < columns; column++)
            {
                line += hasText[row * columns + column] ? 1 : 0;
                sums[(row + 1) * (columns + 1) + column + 1] = sums[row * (columns + 1) + column + 1] + line;
            }
        }
    }

    /// <summary>O primeiro canto livre ou, sem nenhum, o vão mais perto do canto de cima à direita. null se não couber sem cobrir texto.</summary>
    public Area? Place(double width, double height)
    {
        foreach (var corner in Corners(width, height)) if (IsFree(corner)) return corner;
        return Spots(width, height).Where(IsFree).Select(spot => (Area?)spot).MinBy(spot => Distance(spot!.Value));
    }

    /// <summary>Onde menos texto fica coberto.</summary>
    public Area LeastCovered(double width, double height) =>
        Corners(width, height).Concat(Spots(width, height)).MinBy(place => (Covered(place), Distance(place)));

    public bool IsFree(Area place) => screen.Contains(place) && Covered(place) == 0;

    private Area[] Corners(double width, double height)
    {
        var area = screen.Inset(Edge);
        double right = area.MaxX - width, top = area.MaxY - height;
        return [new(right, top, width, height), new(right, area.Y, width, height), new(area.X, top, width, height), new(area.X, area.Y, width, height)];
    }

    private IEnumerable<Area> Spots(double width, double height)
    {
        var area = screen.Inset(Edge);
        const double step = Cell * 2;
        for (var y = area.Y; y <= area.MaxY - height; y += step)
            for (var x = area.X; x <= area.MaxX - width; x += step)
                yield return new(x, y, width, height);
    }

    private double Distance(Area place) => double.Hypot(screen.MaxX - place.MaxX, screen.MaxY - place.MaxY);

    /// <summary>Quanto texto um lugar cobriria.</summary>
    public double Cover(Area place) => Covered(place);

    private int Covered(Area place)
    {
        if (Cells(place, touching: true) is not var (left, bottom, right, top)) return 0;
        int Sum(int column, int row) => sums[row * (columns + 1) + column];
        return Sum(right, top) - Sum(left, top) - Sum(right, bottom) + Sum(left, bottom);
    }

    private void Paint(bool[] map, Area area, bool hasText)
    {
        if (Cells(area, touching: hasText) is not var (left, bottom, right, top)) return;
        for (var row = bottom; row < top; row++) map.AsSpan(row * columns + left, right - left).Fill(hasText);
    }

    /// <summary>Os quadradinhos de uma área: com touching, também os que ela só encosta; sem ele, só os inteiros.</summary>
    private (int Left, int Bottom, int Right, int Top)? Cells(Area whole, bool touching)
    {
        var area = whole.Intersection(screen);
        if (area.IsEmpty) return null;
        int Start(double length, int most) => Math.Clamp((int)(touching ? Math.Floor(length / Cell) : Math.Ceiling(length / Cell)), 0, most);
        int End(double length, int most) => Math.Clamp((int)(touching ? Math.Ceiling(length / Cell) : Math.Floor(length / Cell)), 0, most);
        int left = Start(area.X - screen.X, columns), right = End(area.MaxX - screen.X, columns);
        int bottom = Start(area.Y - screen.Y, rows), top = End(area.MaxY - screen.Y, rows);
        return left < right && bottom < top ? (left, bottom, right, top) : null;
    }
}
