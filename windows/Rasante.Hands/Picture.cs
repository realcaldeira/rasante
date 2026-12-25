using System.Drawing;
using Rasante.Core;

namespace Rasante.Hands;

/// <summary>Uma imagem já no tamanho em que vai ser usada.</summary>
/// <param name="Pixels">Azul, verde, vermelho e um byte sem uso por ponto, da linha de cima para a de baixo.</param>
public sealed record Picture(byte[] Pixels, int Width, int Height)
{
    /// <summary>
    /// Copia e encolhe. Cada ponto novo é a média de tudo que ele cobre: pegar um ponto e pular outro deixaria as letras pequenas
    /// quebradas. pixels é o endereço do primeiro ponto, no mesmo formato e com a linha de cima primeiro.
    /// </summary>
    internal static unsafe Picture Shrink(nint pixels, int width, int height, int newWidth, int newHeight, int? pixelsPerRow = null)
    {
        var stride = pixelsPerRow ?? width;
        var small = new byte[newWidth * newHeight * 4];
        Cover[] across = Covers(width, newWidth), down = Covers(height, newHeight);
        Parallel.For(0, newHeight, row =>
        {
            var rows = down[row];
            fixed (byte* line = &small[row * newWidth * 4])
            {
                var to = (uint*)line;
                for (var column = 0; column < newWidth; column++)
                {
                    var columns = across[column];
                    ulong sum = 0;
                    for (var y = 0; y < rows.Shares.Length; y++)
                    {
                        var from = (uint*)pixels + (long)(rows.First + y) * stride + columns.First;
                        for (var x = 0; x < columns.Shares.Length; x++) sum += Spread(from[x]) * (ulong)(rows.Shares[y] * columns.Shares[x]);
                    }
                    to[column] = Gather(sum);
                }
            }
        });
        return new(small, newWidth, newHeight);
    }

    /// <summary>Quais pontos antigos um novo cobre, e quanto de cada um.</summary>
    private readonly record struct Cover(int First, int[] Shares);

    /// <summary>As partes somam sempre isto. Nos dois sentidos dá 4096, o que cabe nos 20 bits de cada cor em Spread.</summary>
    private const int Whole = 64;

    private static Cover[] Covers(int from, int to)
    {
        var covers = new Cover[to];
        for (var index = 0; index < to; index++)
        {
            // As contas são em partes de "to": assim todas as bordas são números inteiros.
            long start = (long)index * from, end = start + from;
            int first = (int)(start / to), last = (int)((end - 1) / to);
            var shares = new int[last - first + 1];
            var given = 0;
            for (var at = first; at <= last; at++)
            {
                // O que já foi coberto até o fim deste ponto, menos o que já foi dado: a soma fecha sem erro de arredondamento.
                var covered = Math.Min(end, (long)(at + 1) * to) - start;
                var upTo = (int)((covered * Whole + from / 2) / from);
                (shares[at - first], given) = (upTo - given, upTo);
            }
            covers[index] = new(first, shares);
        }
        return covers;
    }

    /// <summary>As três cores num número só, com folga entre elas, para somar as três de uma vez.</summary>
    private static ulong Spread(uint pixel) => pixel & 0xFF | (ulong)(pixel & 0xFF00) << 12 | (ulong)(pixel & 0xFF0000) << 24;

    private static uint Gather(ulong sum)
    {
        const ulong half = Whole * Whole / 2, mask = 0xFFFFF;
        static uint Color(ulong part) => (uint)((part + half) / (Whole * Whole));
        return Color(sum & mask) | Color(sum >> 20 & mask) << 8 | Color(sum >> 40 & mask) << 16;
    }

    /// <summary>A imagem em cinza e bem pequena: cada número é a média de um quadradinho.</summary>
    internal short[] Grays(int cell)
    {
        int across = Math.Max(1, Width / cell), down = Math.Max(1, Height / cell);
        var grays = new short[across * down];
        Parallel.For(0, down, row =>
        {
            for (var column = 0; column < across; column++)
            {
                int sum = 0, count = 0;
                for (var y = row * cell; y < Math.Min(Height, (row + 1) * cell); y++)
                    for (var x = column * cell; x < Math.Min(Width, (column + 1) * cell); x++)
                    {
                        var at = (y * Width + x) * 4;
                        sum += Pixels[at] * 29 + Pixels[at + 1] * 150 + Pixels[at + 2] * 77;
                        count++;
                    }
                grays[row * across + column] = (short)(sum / count >> 8);
            }
        });
        return grays;
    }

    /// <summary>Um anel magenta de borda branca em volta de um lugar, para dar para ver o que há dentro dele.</summary>
    /// <param name="scale">Quantos pontos da imagem há em cada ponto da tela como a pessoa a vê.</param>
    internal void Ring(double x, double y, double scale)
    {
        const double radius = 14, border = 5, line = 3;
        var reach = (radius + border / 2) * scale + 1;
        for (var row = Math.Max(0, (int)(y - reach)); row < Math.Min(Height, y + reach); row++)
            for (var column = Math.Max(0, (int)(x - reach)); column < Math.Min(Width, x + reach); column++)
            {
                var away = Math.Abs(double.Hypot(column + 0.5 - x, row + 0.5 - y) - radius * scale);
                // Na beirada, o ponto fica misturado com o que há embaixo.
                double white = Math.Clamp(border / 2 * scale - away + 0.5, 0, 1), magenta = Math.Clamp(line / 2 * scale - away + 0.5, 0, 1);
                for (var color = 0; color < 3; color++)
                {
                    ref var part = ref Pixels[(row * Width + column) * 4 + color];
                    var bordered = part + (255 - part) * white;
                    part = (byte)Math.Round(bordered + ((color == 1 ? 0 : 255) - bordered) * magenta);
                }
            }
    }

    /// <summary>Marca o que o próprio Rasante desenhou por cima da tela: a legenda mudar de texto não é a tela mudar.</summary>
    /// <param name="screen">A tela inteira, nas mesmas medidas de drawn.</param>
    internal static void Exclude(short[] grays, int width, int height, int cell, Rectangle screen, IEnumerable<Rectangle> drawn)
    {
        int across = Math.Max(1, width / cell), down = Math.Max(1, height / cell);
        // Cada quadradinho tem cell pontos da foto; o que sobra na borda não é de nenhum.
        double wide = screen.Width * (double)cell / width, tall = screen.Height * (double)cell / height;
        foreach (var area in drawn)
        {
            var seen = Rectangle.Intersect(area, screen);
            if (seen.IsEmpty) continue;
            int left = (int)((seen.Left - screen.Left) / wide), right = (int)Math.Ceiling((seen.Right - screen.Left) / wide);
            int top = (int)((seen.Top - screen.Top) / tall), bottom = (int)Math.Ceiling((seen.Bottom - screen.Top) / tall);
            for (var row = top; row < Math.Min(bottom, down); row++)
                for (var column = left; column < Math.Min(right, across); column++) grays[row * across + column] = ScreenPhoto.Own;
        }
    }
}
