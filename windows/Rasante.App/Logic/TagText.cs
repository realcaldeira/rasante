using Rasante.Core;

namespace Rasante.App;

/// <summary>As contas da etiqueta do topo: o pedaço do texto que aparece, a altura das barrinhas e o lugar.</summary>
public static class TagText
{
    public const int MostBars = 12;
    public const double HeardWidth = 320, PartWidth = 420;
    /// <summary>Quanto tempo cada parte de um recado comprido fica no topo.</summary>
    public static readonly TimeSpan PartTime = TimeSpan.FromMilliseconds(2200);

    private static readonly double[] Shares = [0.6, 1, 0.75];
    public static int BarCount => Shares.Length;

    public static int Bars(double voice) => (int)Math.Round(Math.Clamp(voice, 0, 1) * MostBars);
    public static double BarHeight(int index, int bars) => 3 + 9 * Shares[index] * bars / MostBars;

    /// <summary>Um recado comprido passa em partes.</summary>
    public static List<string> Parts(string text, double width, Func<string, double> measure)
    {
        List<string> parts = [""];
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = parts[^1].Length == 0 ? word : $"{parts[^1]} {word}";
            if (parts[^1].Length == 0 || measure(longer) <= width) parts[^1] = longer; else parts.Add(word);
        }
        return parts;
    }

    public static int PartAt(TimeSpan time, int count) => (int)(Math.Max(0, time.Ticks) / PartTime.Ticks % count);

    /// <summary>Enquanto você fala, o que não cabe some do começo.</summary>
    public static string Ending(string text, double width, Func<string, double> measure)
    {
        if (measure(text) <= width) return text;
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var first = 1; first < words.Length; first++)
        {
            var end = "… " + string.Join(' ', words[first..]);
            if (measure(end) <= width) return end;
        }
        return "… " + words[^1];
    }

    /// <summary>Longe dos botões de fechar e minimizar da janela que estiver embaixo.</summary>
    private const double LeftEdge = 12, RightEdge = 150, Step = 8;

    /// <summary>O começo da etiqueta, no topo: onde já está, se não cobre texto, ou o vão mais perto do meio.</summary>
    public static double Left(Area room, double width, double height, IEnumerable<Area> texts, double? now)
    {
        var strip = new Area(room.X, room.MaxY - height, room.Width, height);
        Area[] near = [.. texts.Where(strip.Intersects)];
        bool IsFree(double left) => !near.Any(new Area(left, strip.Y, width, height).Intersects);
        double middle = room.X + (room.Width - width) / 2, first = room.X + LeftEdge, last = room.MaxX - RightEdge - width;
        if (now is { } old && old >= first && old <= last && IsFree(old)) return old;
        for (var away = 0.0; middle - away >= first || middle + away <= last; away += Step)
        {
            if (middle + away <= last && IsFree(middle + away)) return middle + away;
            if (middle - away >= first && IsFree(middle - away)) return middle - away;
        }
        return middle;
    }
}
