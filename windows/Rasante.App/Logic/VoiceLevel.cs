namespace Rasante.App;

/// <summary>O volume da sua voz agora, de 0 a 1. A thread de áudio escreve e as janelas leem.</summary>
public sealed class VoiceLevel
{
    private double value;

    public double Current => Volatile.Read(ref value);

    public void Set(double level) => Volatile.Write(ref value, level);

    /// <summary>Sobe na hora e desce aos poucos, como a água.</summary>
    public void Hear(double decibels)
    {
        // Um silêncio digital chega como menos infinito, e um defeito do driver, como NaN.
        var level = double.IsNaN(decibels) ? 0 : Math.Clamp((decibels + 58) / 34, 0, 1);
        Set(Math.Max(level, Current * 0.93));
    }
}
