namespace Rasante.App;

/// <summary>As contas do que se mexe: a seta, as barrinhas e a água. Y para baixo, ângulos em radianos.</summary>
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

    /// <summary>A altura da onda. Parada, a água só está ali; ouvindo, ela sobe e desce com a voz.</summary>
    public static double Swell(bool isHearing, double voice) => isHearing ? 1.5 + voice * 13 : 0;

    /// <summary>O nível da água em cada x, contado do alto do desenho.</summary>
    public static double Water(double x, double time, double swell, double height)
    {
        double far = Math.Sin(x / 46 - time * 2.6), near = Math.Sin(x / 21 - time * 4.1 + 1.3);
        return height - 46 - swell * (far * 0.7 + near * 0.3);
    }

    /// <summary>A seta voando rente à água, e o reflexo dela.</summary>
    public static ((double X, double Y)[] Arrow, (double X, double Y)[] Reflection) LowFlight(double width, double height, double time, double swell, double altitude)
    {
        const double turn = 108 * Math.PI / 180, size = 1.35;
        double x = width * 0.7, before = Water(x - 26, time, swell, height), after = Water(x + 26, time, swell, height);
        double level = (before + after) / 2, slope = Math.Atan2(after - before, 52) * 0.6, flight = level - altitude;
        return (ArrowAt(x + 26, flight, size, size, slope + turn), ArrowAt(x + 26, 2 * level - flight, size, -size, turn - slope));
    }
}
