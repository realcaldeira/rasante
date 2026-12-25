using System.Buffers.Binary;

namespace Rasante.Hands;

/// <summary>Como as amostras vêm do microfone.</summary>
internal enum SampleKind { Unknown, Float32, Int16, Int24, Int32 }

internal static class SoundFormat
{
    /// <summary>Junta os canais num só, com as amostras de -1 a 1.</summary>
    public static float[] ToMono(ReadOnlySpan<byte> bytes, SampleKind kind, int channels)
    {
        var size = kind switch { SampleKind.Int16 => 2, SampleKind.Int24 => 3, SampleKind.Float32 or SampleKind.Int32 => 4, _ => 0 };
        if (size == 0 || channels <= 0) return [];
        var mono = new float[bytes.Length / (size * channels)];
        for (var frame = 0; frame < mono.Length; frame++)
        {
            float sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                var sample = bytes.Slice((frame * channels + channel) * size, size);
                sum += kind switch
                {
                    SampleKind.Float32 => BinaryPrimitives.ReadSingleLittleEndian(sample),
                    SampleKind.Int16 => BinaryPrimitives.ReadInt16LittleEndian(sample) / 32768f,
                    // Os três bytes vão para o alto de um inteiro, que assim já sai com o sinal certo.
                    SampleKind.Int24 => (sample[0] << 8 | sample[1] << 16 | sample[2] << 24) / 2147483648f,
                    _ => BinaryPrimitives.ReadInt32LittleEndian(sample) / 2147483648f,
                };
            }
            mono[frame] = sum / channels;
        }
        return mono;
    }

    /// <summary>Pedaços curtos dão resposta rápida.</summary>
    public static IEnumerable<float[]> Split(float[] samples, int longest)
    {
        if (samples.Length == 0) return [];
        return samples.Length <= longest ? [samples] : samples.Chunk(longest);
    }
}
