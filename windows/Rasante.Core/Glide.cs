namespace Rasante.Core;

/// <summary>O caminho do cursor: uma curva leve, como a de uma mão, e não uma reta de máquina.</summary>
public static class Glide
{
    private const double Bend = 0.14, MostBend = 70;

    /// <summary>Sempre começa e termina nos pontos pedidos.</summary>
    /// <param name="count">Em quantos pedaços ela é cortada.</param>
    /// <param name="scale">O zoom da tela.</param>
    public static Place[] Curve(Place start, Place end, int count = 14, double scale = 1)
    {
        double wide = end.X - start.X, tall = end.Y - start.Y, length = double.Hypot(wide, tall);
        if (length <= 1 || count <= 1) return [start, end];
        // A curva passa por cima da reta, para os dois lados.
        double side = wide < 0 ? 1 : -1, rise = side * 2 * Math.Min(MostBend * scale, length * Bend);
        Place middle = new((start.X + end.X) / 2 - tall / length * rise, (start.Y + end.Y) / 2 + wide / length * rise);
        return [.. Enumerable.Range(0, count + 1).Select(step =>
        {
            double share = (double)step / count, rest = 1 - share;
            return new Place(rest * rest * start.X + 2 * rest * share * middle.X + share * share * end.X, rest * rest * start.Y + 2 * rest * share * middle.Y + share * share * end.Y);
        })];
    }

    /// <summary>Onde se está depois de andar esta parte do caminho, de 0 a 1.</summary>
    public static Place Along(IReadOnlyList<Place> path, double share)
    {
        if (path.Count == 0) return default;
        var left = path.Zip(path.Skip(1), Distance).Sum() * Math.Max(0, share);
        if (share >= 1) return path[^1];
        if (left <= 0) return path[0];
        for (var at = 1; at < path.Count; at++)
        {
            Place one = path[at - 1], other = path[at];
            var step = Distance(one, other);
            if (left <= step && step > 0) return new(one.X + (other.X - one.X) * left / step, one.Y + (other.Y - one.Y) * left / step);
            left -= step;
        }
        return path[^1];
    }

    /// <summary>Sai depressa e chega devagar.</summary>
    public static double Pace(double time) => 1 - Math.Pow(1 - Math.Clamp(time, 0, 1), 3);

    private static double Distance(Place one, Place other) => double.Hypot(one.X - other.X, one.Y - other.Y);
}
