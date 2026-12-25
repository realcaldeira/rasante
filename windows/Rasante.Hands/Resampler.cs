namespace Rasante.Hands;

/// <summary>
/// Muda a taxa do som, como de 48 kHz para os 16 kHz que o reconhecedor ouve. Antes de jogar amostras fora, tira os agudos que
/// a taxa nova não comporta: eles voltariam como um chiado por cima da voz. Guarda o fim de cada pedaço para emendar com o
/// próximo, sem estalo.
/// </summary>
public sealed class Resampler
{
    /// <summary>Quantas ondas do filtro de cada lado. Mais ondas cortam mais perto do limite e atrasam mais: estas dão 1,5 ms.</summary>
    private const int Lobes = 24;
    /// <summary>Quanto da faixa fica. O resto é a rampa em que o filtro desce.</summary>
    private const double Kept = 0.92;
    /// <summary>A forma da janela de Kaiser: esta deixa passar menos de um milésimo do que devia ficar de fora.</summary>
    private const double Shape = 7;

    private readonly int up, down, reach;
    /// <summary>Um filtro pronto para cada posição possível entre duas amostras.</summary>
    private readonly float[][] phases;
    private float[] pending;
    private int filled;
    /// <summary>A próxima amostra de saída, contada em amostras de entrada e na fração delas.</summary>
    private int position, phase;

    public Resampler(int from, int to = 16_000)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(from);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(to);
        var divisor = Divisor(from, to);
        up = to / divisor;
        down = from / divisor;
        var cutoff = up == down ? 1 : Math.Min(1, (double)to / from) * Kept;
        reach = up == down ? 0 : (int)Math.Ceiling(Lobes / cutoff);
        phases = [.. Enumerable.Range(0, up).Select(index => Filter((double)index / up, cutoff))];
        pending = new float[4 * reach + 1024];
        Reset();
    }

    /// <summary>Começa de novo, como depois de trocar de microfone.</summary>
    public void Reset()
    {
        // O silêncio de antes do começo dá ao filtro o lado esquerdo que ainda não existe.
        Array.Clear(pending);
        filled = reach;
        position = reach;
        phase = 0;
    }

    public float[] Process(ReadOnlySpan<float> input)
    {
        if (filled + input.Length > pending.Length) Array.Resize(ref pending, Math.Max(pending.Length * 2, filled + input.Length));
        input.CopyTo(pending.AsSpan(filled));
        filled += input.Length;
        var ready = filled - reach - position;
        if (ready <= 0) return [];
        var output = new float[(int)(((long)ready * up - phase + down - 1) / down)];
        for (var index = 0; index < output.Length; index++)
        {
            output[index] = Sum(pending.AsSpan(position - reach, 2 * reach + 1), phases[phase]);
            phase += down;
            position += phase / up;
            phase %= up;
        }
        var used = Math.Min(position - reach, filled);
        pending.AsSpan(used, filled - used).CopyTo(pending);
        filled -= used;
        position -= used;
        return output;
    }

    private static float Sum(ReadOnlySpan<float> samples, ReadOnlySpan<float> filter)
    {
        float sum = 0;
        for (var index = 0; index < filter.Length; index++) sum += samples[index] * filter[index];
        return sum;
    }

    private float[] Filter(double offset, double cutoff)
    {
        var filter = new double[2 * reach + 1];
        for (var index = 0; index < filter.Length; index++)
        {
            var distance = index - reach - offset;
            filter[index] = Sinc(distance * cutoff) * Window(distance / (reach + 1));
        }
        // Soma 1 em todas as posições: um som constante sai do mesmo tamanho, sem ondular de uma amostra para outra.
        var sum = filter.Sum();
        return [.. filter.Select(value => (float)(value / sum))];
    }

    private static double Sinc(double x) => Math.Abs(x) < 1e-9 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);

    private static double Window(double x) => Math.Abs(x) >= 1 ? 0 : Bessel(Shape * Math.Sqrt(1 - x * x)) / Bessel(Shape);

    private static double Bessel(double x)
    {
        double sum = 1, term = 1;
        for (var step = 1; term > sum * 1e-12; step++)
        {
            term *= x / (2 * step) * (x / (2 * step));
            sum += term;
        }
        return sum;
    }

    private static int Divisor(int one, int other) => other == 0 ? one : Divisor(other, one % other);
}
