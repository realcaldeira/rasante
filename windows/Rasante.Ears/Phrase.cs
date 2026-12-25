using Rasante.Core;

namespace Rasante.Ears;

/// <summary>
/// O som de uma frase, relido inteiro várias vezes enquanto ela é dita: cada leitura corrige a anterior. O som entra por uma
/// thread e as leituras correm em outras.
/// </summary>
/// <param name="run">Onde uma leitura corre: fora da thread do som, menos nos testes.</param>
internal sealed class Phrase(IEar ear, Func<Func<Heard>, Task<Heard>> run, Action<Heard> onPreview)
{
    /// <summary>O começo fraco de uma palavra vem antes de o volume mostrar que é voz.</summary>
    private const int Lead = Ear.SampleRate * 3 / 10;
    /// <summary>De quanto em quanto som novo vale reler.</summary>
    private const int Step = Ear.SampleRate / 5;
    /// <summary>
    /// Com este silêncio já se lê o que pode ser a frase inteira, sem esperar a pausa se confirmar: quando ela se confirma, o
    /// texto está pronto ou quase.
    /// </summary>
    private const int Ending = Ear.SampleRate / 10;
    /// <summary>Um ditado longo é fechado em partes, nas pausas. Reler tudo a cada vez ficaria cada vez mais lento.</summary>
    private const int Longest = Ear.SampleRate * 10;

    private sealed record Reading(int UpTo, Task<Heard> Heard);

    private readonly Lock gate = new();
    private readonly List<float> sound = [];
    private bool hasVoice;
    /// <summary>Até onde vai a última voz.</summary>
    private int voiceEnd;
    /// <summary>Até onde já foi lido, ou onde a voz começou.</summary>
    private int readUpTo;
    private Reading? last;
    private Heard? closed;
    private bool isOver;

    public void Append(float[] samples, bool isVoice)
    {
        lock (gate)
        {
            if (isOver) return;
            sound.AddRange(samples);
            if (isVoice)
            {
                if (!hasVoice) (hasVoice, readUpTo) = (true, sound.Count);
                voiceEnd = sound.Count;
            }
            if (!hasVoice)
            {
                if (sound.Count > Lead) sound.RemoveRange(0, sound.Count - Lead);
                return;
            }
            // Entre uma coisa e outra, a pausa pode estar começando: uma leitura agora atrasaria a do fim.
            var isWorthReading = isVoice ? last is not { Heard.IsCompleted: false } && sound.Count - readUpTo >= Step
                : sound.Count - voiceEnd >= Ending && (last is null || !CoversTheEnd(last));
            if (isWorthReading) Read();
        }
    }

    /// <summary>Tudo que foi dito até aqui.</summary>
    public async Task<Heard> SettleAsync()
    {
        Reading reading;
        lock (gate) reading = last is not null && CoversTheEnd(last) ? last : Read();
        var heard = await reading.Heard.ConfigureAwait(false);
        lock (gate)
        {
            // Se a voz já voltou, o que veio depois desta leitura não pode se perder.
            if (reading.UpTo < Longest || !ReferenceEquals(reading, last) || voiceEnd > reading.UpTo) return heard;
            closed = heard;
            sound.RemoveRange(0, reading.UpTo);
            (hasVoice, voiceEnd, last) = (false, 0, null);
            return heard;
        }
    }

    /// <summary>Ninguém mais quer saber dela.</summary>
    public void Cancel()
    {
        lock (gate) isOver = true;
    }

    private bool CoversTheEnd(Reading reading) => reading.UpTo >= voiceEnd + Ending;

    private Reading Read()
    {
        var (samples, before) = (sound.ToArray(), closed);
        readUpTo = samples.Length;
        return last = new(samples.Length, run(() =>
        {
            var heard = Joined(before, ear.Listen(samples));
            bool isWanted;
            lock (gate) isWanted = !isOver;
            if (isWanted) onPreview(heard);
            return heard;
        }));
    }

    private static Heard Joined(Heard? before, Heard heard) =>
        before is null ? heard : new(Joined(before.Sentence, heard.Sentence), Joined(before.Dictation, heard.Dictation));

    private static Core.Reading Joined(Core.Reading before, Core.Reading after) =>
        after.Text.Length == 0 ? before : new($"{before.Text} {after.Text}".Trim(), Math.Min(before.Confidence, after.Confidence));
}
