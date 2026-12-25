using Rasante.Core;

namespace Rasante.App;

/// <summary>Uma cor, de 0 a 255, e quanto ela cobre.</summary>
public readonly record struct Tone(byte Red, byte Green, byte Blue, double Alpha = 1);

/// <summary>As cores do que é desenhado por cima da tela.</summary>
public static class Tones
{
    /// <summary>Tons que aparecem sobre claro e escuro, com o fio de contraste em volta.</summary>
    public static Tone Color(this Core.Ink ink) => ink switch
    {
        Core.Ink.Red => new(217, 41, 33),
        Core.Ink.Green => new(20, 122, 54),
        Core.Ink.Blue => new(10, 102, 217),
        Core.Ink.Yellow => new(255, 214, 26),
        Core.Ink.Purple => new(128, 51, 199),
        Core.Ink.Black => new(20, 20, 23),
        Core.Ink.White => new(255, 255, 255),
        _ => new(255, 148, 0),
    };

    /// <summary>O que se lê em cima desta cor.</summary>
    public static Tone Text(this Core.Ink ink) => ink is Core.Ink.Orange or Core.Ink.Yellow or Core.Ink.White ? new(31, 18, 0) : new(255, 255, 255);

    /// <summary>O fio em volta do traço, para ele não sumir num fundo da mesma cor.</summary>
    public static Tone Halo(this Core.Ink ink) => ink == Core.Ink.White ? new(0, 0, 0, 0.75) : new(255, 255, 255, 0.9);
}

/// <summary>
/// As formas, em pixels da tela, contados de cima para baixo. Todas viram linhas de pontos bem próximos: assim a mesma conta serve
/// para desenhar, para saber se o mouse está em cima e para dizer o que está pintado. scale é o zoom da tela.
/// </summary>
public static class Figures
{
    public const double Stroke = 4;
    private const double Margin = 6, HeadLength = 20, HeadAngle = 0.5;
    private const int RoundSteps = 128, CornerSteps = 10;

    public static IReadOnlyList<Place[]> Around(Area area, MarkShape shape, double scale)
    {
        if (shape == MarkShape.Box) return [Box(area.Inset(-Margin * scale), 10 * scale)];
        // A elipse que passa pelos cantos do item, sem cortar o que está escrito.
        var extra = Math.Sqrt(2) - 1;
        double wide = area.Width * extra / 2 + Margin * scale, tall = area.Height * extra / 2 + Margin * scale;
        return [Circle(new(area.X - wide, area.Y - tall, area.Width + 2 * wide, area.Height + 2 * tall))];
    }

    /// <summary>Vazio para o texto, que é só a nota.</summary>
    public static IReadOnlyList<Place[]> Of(Sketch sketch, double scale)
    {
        switch (sketch.Shape)
        {
            case SketchShape.Text: return [];
            case SketchShape.Box: return [Box(sketch.Area, 8 * scale)];
            case SketchShape.Circle: return [Circle(sketch.Area)];
            case SketchShape.Line: return [[.. sketch.Path]];
        }
        // A direção é a do fim do traço, e não a do último pontinho dele.
        double longest = HeadLength * scale;
        var tip = sketch.Path[^1];
        var tail = sketch.Path[0];
        foreach (var place in sketch.Path) if (Distance(place, tip) >= longest / 2) tail = place;
        double angle = Math.Atan2(tip.Y - tail.Y, tip.X - tail.X), length = Math.Min(longest, Math.Max(8 * scale, Distance(tip, tail) / 2));
        Place Side(double turn) => new(tip.X - length * Math.Cos(angle + turn), tip.Y - length * Math.Sin(angle + turn));
        return [[.. sketch.Path], [Side(-HeadAngle), tip], [Side(HeadAngle), tip]];
    }

    private static Place[] Circle(Area area) => [.. Enumerable.Range(0, RoundSteps + 1).Select(step => On(area, 2 * Math.PI * step / RoundSteps))];

    /// <summary>Um ponto da elipse que cabe na área.</summary>
    private static Place On(Area area, double angle) =>
        new(area.X + area.Width / 2 * (1 + Math.Cos(angle)), area.Y + area.Height / 2 * (1 + Math.Sin(angle)));

    private static Place[] Box(Area area, double corner)
    {
        corner = Math.Min(corner, Math.Min(area.Width, area.Height) / 2);
        var side = 2 * corner;
        // A partir do lado direito, no sentido do relógio.
        Area[] corners = [new(area.MaxX - side, area.MaxY - side, side, side), new(area.X, area.MaxY - side, side, side), new(area.X, area.Y, side, side), new(area.MaxX - side, area.Y, side, side)];
        List<Place> path = [];
        for (var turn = 0; turn < corners.Length; turn++)
            for (var step = 0; step <= CornerSteps; step++) path.Add(On(corners[turn], Math.PI / 2 * (turn + (double)step / CornerSteps)));
        path.Add(path[0]);
        return [.. path];
    }

    private static double Distance(Place one, Place other) => double.Hypot(one.X - other.X, one.Y - other.Y);

    /// <summary>null quando não há traço.</summary>
    public static Area? Bounds(IReadOnlyList<Place[]> lines)
    {
        if (lines.Count == 0) return null;
        var all = lines.SelectMany(line => line).ToArray();
        double left = all.Min(place => place.X), top = all.Min(place => place.Y);
        return new(left, top, all.Max(place => place.X) - left, all.Max(place => place.Y) - top);
    }

    /// <summary>O traço pela metade, para ele se desenhar aos poucos. share vai de 0 a 1.</summary>
    public static IReadOnlyList<Place[]> Upto(IReadOnlyList<Place[]> lines, double share)
    {
        if (share >= 1) return lines;
        var left = share * lines.Sum(line => line.Zip(line.Skip(1), Distance).Sum());
        List<Place[]> drawn = [];
        foreach (var line in lines)
        {
            List<Place> part = [line[0]];
            for (var at = 1; at < line.Length && left > 0; at++)
            {
                var length = Distance(line[at - 1], line[at]);
                var piece = length <= left ? 1 : left / length;
                part.Add(new(line[at - 1].X + (line[at].X - line[at - 1].X) * piece, line[at - 1].Y + (line[at].Y - line[at - 1].Y) * piece));
                left -= length;
            }
            if (part.Count > 1) drawn.Add([.. part]);
            if (left <= 0) break;
        }
        return drawn;
    }

    /// <summary>O que resta do traço quando ele se apaga pelo mesmo caminho em que foi feito. share vai de 0 a 1.</summary>
    public static IReadOnlyList<Place[]> After(IReadOnlyList<Place[]> lines, double share) =>
        Upto([.. lines.Reverse().Select(line => line.Reverse().ToArray())], 1 - share);

    /// <summary>Por onde a caneta passa. Vazio para o texto.</summary>
    public static Place[] Route(Sketch sketch) => Of(sketch, 1) is [var line, ..] ? line : [];

    /// <summary>Se o ponto está a até reach do traço.</summary>
    public static bool Touches(IReadOnlyList<Place[]> lines, Place point, double reach) => lines.Any(line =>
        line.Zip(line.Skip(1), (start, end) => ToSegment(point, start, end)).Any(distance => distance <= reach));

    private static double ToSegment(Place point, Place start, Place end)
    {
        double wide = end.X - start.X, tall = end.Y - start.Y, square = wide * wide + tall * tall;
        var share = square == 0 ? 0 : Math.Clamp(((point.X - start.X) * wide + (point.Y - start.Y) * tall) / square, 0, 1);
        return Distance(point, new(start.X + share * wide, start.Y + share * tall));
    }

    /// <summary>Os quadradinhos por onde o traço passa. O que está no meio de um círculo continua à vista, e não conta como pintado.</summary>
    /// <param name="reach">Metade da grossura do traço.</param>
    /// <param name="side">O maior lado de cada pedaço, sem a grossura.</param>
    public static IEnumerable<Area> Pieces(IReadOnlyList<Place[]> lines, double reach, double side)
    {
        foreach (var line in lines)
        {
            Area? piece = null;
            for (var at = 1; at < line.Length; at++)
            {
                var count = Math.Max(1, (int)Math.Ceiling(Distance(line[at - 1], line[at]) / side));
                for (var step = 0; step < count; step++)
                {
                    Place Along(int part) => new(line[at - 1].X + (line[at].X - line[at - 1].X) * part / count, line[at - 1].Y + (line[at].Y - line[at - 1].Y) * part / count);
                    var next = Between(Along(step), Along(step + 1));
                    var both = piece is { } last ? last.Union(next) : next;
                    // Pontinhos vizinhos cabem num pedaço só.
                    if (piece is { } full && Math.Max(both.Width, both.Height) > side)
                    {
                        yield return full.Inset(-reach);
                        both = next;
                    }
                    piece = both;
                }
            }
            if (piece is { } rest) yield return rest.Inset(-reach);
        }
    }

    private static Area Between(Place one, Place other) =>
        new(Math.Min(one.X, other.X), Math.Min(one.Y, other.Y), Math.Abs(one.X - other.X), Math.Abs(one.Y - other.Y));

    /// <summary>A menor área com as duas, mesmo quando uma delas é só uma linha.</summary>
    public static Area Union(this Area one, Area other)
    {
        double left = Math.Min(one.X, other.X), top = Math.Min(one.Y, other.Y);
        return new(left, top, Math.Max(one.MaxX, other.MaxX) - left, Math.Max(one.MaxY, other.MaxY) - top);
    }

    public static bool Holds(this Area area, Place point) => point.X >= area.X && point.X < area.MaxX && point.Y >= area.Y && point.Y < area.MaxY;
}
