namespace Rasante.App;

/// <summary>As contas do que se mexe: a seta, as barrinhas, a água da legenda e o respingo do clique. Y para baixo, ângulos em radianos.</summary>
public static class Motion
{
    /// <summary>A seta do cursor, com a ponta na origem.</summary>
    public static readonly (double X, double Y)[] Arrow = [(0, 0), (0, 32), (7.5, 25), (12.5, 37), (18.5, 34.5), (13.5, 23), (23, 22)];

    /// <summary>A seta girada, depois esticada e só então levada até o ponto.</summary>
    public static (double X, double Y)[] ArrowAt(double x, double y, double scaleX, double scaleY, double angle)
    {
        var (sin, cos) = Math.SinCos(angle);
        return [.. Arrow.Select(point => (x + scaleX * (point.X * cos - point.Y * sin), y + scaleY * (point.X * sin + point.Y * cos)))];
    }

    /// <summary>A seta em voo ao lado do pedido em andamento, num quadro de 26 por 26.</summary>
    public static (double X, double Y)[] FlyingArrow(double time)
    {
        const double middle = 13;
        var (sin, cos) = Math.SinCos(6 * Math.PI / 180 * Math.Sin(time * 3.4));
        double driftX = 2 * Math.Sin(time * 2.3), driftY = 2.5 * Math.Cos(time * 3.4);
        return [.. ArrowAt(25, 11, 0.68, 0.68, 1.75).Select(point =>
        {
            double x = point.X - middle, y = point.Y - middle;
            return (middle + x * cos - y * sin + driftX, middle + x * sin + y * cos + driftY);
        })];
    }

    /// <summary>A altura de cada barrinha da legenda.</summary>
    public static double VoiceBar(int index, double time, double voice) => 5 + 19 * voice * (0.72 + 0.28 * Math.Sin(time * 9 + index * 1.7));

    /// <summary>Curto, porque cada clique espera por ele.</summary>
    private const double ShortestGlide = 0.1, LongestGlide = 0.2;

    /// <summary>Quanto dura o voo da seta até o ponto, pela distância em unidades do desenho.</summary>
    public static TimeSpan Glide(double distance) =>
        distance < 2 ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Clamp(distance / 5000, ShortestGlide, LongestGlide));

    public static double Tide(double x, double time, double voice, bool isBack)
    {
        var (rest, reach, length, speed) = isBack ? (9.0, 13.0, 47.0, 1.5) : (5, 9, 33, 2.3);
        double sway = 0.7 * Math.Sin(x / length - time * speed) + 0.3 * Math.Sin(x / (length * 0.45) - time * speed * 1.7 + rest);
        return rest + reach * 0.7 * voice + (1.6 + reach * 0.42 * voice) * sway;
    }

    public const int SplashRays = 9;

    public static (double From, double To, double Strength) Splash(double share)
    {
        const double near = 21, far = 41;
        double Eased(double part) => 1 - Math.Pow(1 - Math.Clamp(part, 0, 1), 2);
        return (near + (far - near) * Eased(share), near + (far - near) * (0.1 + 0.9 * Eased(share / 0.62)), share < 0.5 ? 0.95 : 0.95 * 2 * (1 - share));
    }

    public static (double X, double Y)[] Part(IReadOnlyList<(double X, double Y)> line, double share)
    {
        var lengths = line.Zip(line.Skip(1), (start, end) => double.Hypot(end.X - start.X, end.Y - start.Y)).ToArray();
        var left = lengths.Sum() * Math.Clamp(share, 0, 1);
        List<(double, double)> part = [line[0]];
        for (var at = 0; at < lengths.Length && left > 0; at++)
        {
            var step = Math.Min(1, left / lengths[at]);
            part.Add((line[at].X + (line[at + 1].X - line[at].X) * step, line[at].Y + (line[at + 1].Y - line[at].Y) * step));
            left -= lengths[at];
        }
        return [.. part];
    }
}
