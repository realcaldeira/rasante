namespace Rasante.Core;

/// <summary>A cor do que é desenhado por cima da tela.</summary>
public enum Ink { Orange, Red, Green, Blue, Yellow, Purple, Black, White }

public enum MarkShape { Box, Circle }

/// <summary>Como um item é mostrado: o contorno, a cor e o que vai escrito ao lado. Sem nada, é a caixa laranja.</summary>
public readonly record struct Mark
{
    private const int LongestNote = 120;

    /// <summary>null quando não há nota, para duas marcas iguais serem sempre iguais.</summary>
    private readonly string? note;

    public MarkShape Shape { get; }
    public Ink Ink { get; }
    public string Note => note ?? "";

    public Mark(string note = "", MarkShape shape = MarkShape.Box, Ink ink = Ink.Orange)
    {
        this.note = note == "" ? null : Shortened(note);
        (Shape, Ink) = (shape, ink);
    }

    /// <summary>Conta o que se vê, para não cortar um emoji ao meio.</summary>
    internal static string Shortened(string note) => Beginning(note, LongestNote);
}

public enum SketchShape { Line, Arrow, Box, Circle, Text }

/// <summary>Um desenho por cima da tela. As medidas contam de cima para baixo, a partir da tela principal, como as do mouse.</summary>
public sealed class Sketch : IEquatable<Sketch>
{
    private const int MostPoints = 200;

    public SketchShape Shape { get; }
    /// <summary>A linha e a seta passam por todos. A caixa e o círculo cabem entre eles. O texto fica no primeiro.</summary>
    public IReadOnlyList<Place> Path { get; }
    public Ink Ink { get; }
    public string Note { get; }

    private Sketch(SketchShape shape, IReadOnlyList<Place> path, Ink ink, string note) => (Shape, Path, Ink, Note) = (shape, path, ink, note);

    /// <summary>null quando não há o que desenhar.</summary>
    public static Sketch? Of(SketchShape shape, IReadOnlyList<Place> path, Ink ink = Ink.Orange, string note = "") =>
        path.Count < (shape == SketchShape.Text ? 1 : 2) || path.Count > MostPoints || shape == SketchShape.Text && note == ""
            ? null : new(shape, [.. path], ink, Mark.Shortened(note));

    public Area Area
    {
        get
        {
            double left = Path.Min(place => place.X), top = Path.Min(place => place.Y);
            return new(left, top, Path.Max(place => place.X) - left, Path.Max(place => place.Y) - top);
        }
    }

    public bool Equals(Sketch? other) => other is not null && Shape == other.Shape && Ink == other.Ink && Note == other.Note && Path.SequenceEqual(other.Path);
    public override bool Equals(object? other) => Equals(other as Sketch);
    public override int GetHashCode() => HashCode.Combine(Shape, Ink, Note, Path.Count, Path[0]);
}

/// <summary>O que se pediu para vigiar na tela.</summary>
/// <param name="Then">O que fazer quando acontecer. Vazio se é só para avisar.</param>
public sealed record Watch(string Goal, string Then = "");

/// <summary>Umas fotos seguidas, para entender o que se mexe.</summary>
public sealed record Film
{
    internal const int Frames = 6;
    private const double Usual = 3, Longest = 10;

    public double Seconds { get; }
    /// <summary>De qual tela, contando de 0.</summary>
    public int Screen { get; }

    public Film(double seconds = Usual, int screen = 0) => (Seconds, Screen) = (double.IsFinite(seconds) ? Math.Clamp(seconds, 1, Longest) : Usual, screen);
}

/// <summary>Uma foto e quantos segundos antes de agora ela foi tirada.</summary>
public sealed record Frame(ScreenPhoto Photo, double Age);

/// <summary>Onde o mouse está parado, para entender "isso aqui".</summary>
/// <param name="Ref">O número do item embaixo dele, quando está entre os lidos.</param>
public sealed record Pointer(Place Place, int? Ref = null);

/// <summary>Onde escrever ao lado de um item. As medidas contam de cima para baixo.</summary>
public static class NotePlace
{
    /// <summary>Até três alturas da nota, de meia em meia.</summary>
    private const int Slides = 6;

    /// <summary>O primeiro lado livre, na ordem direita, esquerda, baixo e cima. Sem nenhum, desliza ao lado do item, sem ir longe. Se nem assim, o que cobre menos.</summary>
    /// <param name="covered">Quanto do que já está na tela um lugar cobriria.</param>
    /// <param name="scale">Quantos pontos da tela cabem em cada um dos do desenho.</param>
    public static Area Beside(Area area, double width, double height, Area screen, Func<Area, double> covered, double scale = 1)
    {
        var gap = 10 * scale;
        var left = Math.Min(Math.Max(area.X, screen.X), Math.Max(screen.X, screen.MaxX - width));
        var top = Math.Min(Math.Max(area.Y + area.Height / 2 - height / 2, screen.Y), Math.Max(screen.Y, screen.MaxY - height));
        Area[] sides =
        [
            new(area.MaxX + gap, top, width, height), new(area.X - gap - width, top, width, height),
            new(left, area.MaxY + gap, width, height), new(left, area.Y - gap - height, width, height),
        ];
        var fitting = sides.Where(screen.Contains).ToArray();
        // Um item do tamanho da tela não tem lado de fora.
        if (fitting.Length == 0) return new(screen.MaxX - width - gap, screen.Y + gap, width, height);
        var slid = from step in Enumerable.Range(1, Slides)
            from way in (int[])[1, -1]
            from side in sides.Take(2)
            select side with { Y = side.Y + way * step * height / 2 };
        foreach (var side in fitting.Concat(slid.Where(screen.Contains)))
            if (covered(side) == 0) return side;
        return fitting.MinBy(covered);
    }
}
