using Rasante.Core;

namespace Rasante.Ears;

/// <summary>
/// Separa o som contínuo em frases, uma a cada pausa. Os avisos chegam na thread de quem criou, que precisa ter um
/// SynchronizationContext.
/// </summary>
/// <param name="neededPause">Quanto silêncio encerra o que foi ouvido, ou null se aquilo não foi fala.</param>
/// <param name="run">Só os testes trocam.</param>
public sealed class Listener(IEar ear, Func<Heard, TimeSpan?> neededPause, Func<Func<Heard>, Task<Heard>>? run = null)
{
    /// <summary>Alguém começou a falar depois de um silêncio.</summary>
    public Action OnVoice { get; set; } = () => { };
    /// <summary>O que foi entendido até agora, com a pessoa ainda falando.</summary>
    public Action<Heard> OnPreview { get; set; } = _ => { };
    /// <summary>A frase talvez tenha acabado. Ainda não vale como pedido.</summary>
    public Action<Heard> OnPause { get; set; } = _ => { };
    public Action<Heard> OnUtterance { get; set; } = _ => { };
    /// <summary>O que parecia voz era barulho, ou a frase foi esquecida.</summary>
    public Action<Heard> OnNoise { get; set; } = _ => { };
    /// <summary>O microfone abriu com a frase já no meio, e ela foi largada.</summary>
    public Action OnLostStart { get; set; } = () => { };

    private readonly SynchronizationContext home = SynchronizationContext.Current ?? throw new InvalidOperationException("Crie o Listener na thread da interface.");
    private readonly PauseDetector pause = new(neededPause);

    // O tempo é contado pelo som recebido, não pelo relógio: se o som engasga, isso não vira pausa na fala.
    private readonly Lock gate = new();
    private VoiceMeter meter = new();
    private TimeSpan now;
    private TimeSpan? voice;
    private Phrase? phrase;
    private bool isCheckComing;
    private TimeSpan lastVoice;

    public TimeSpan Silence { get; private set; }

    private bool IsOn => phrase is not null;

    public void Start()
    {
        Stop();
        lock (gate) meter = new();
        Begin();
        pause.SoundBegan(now);
    }

    public void Stop()
    {
        lock (gate)
        {
            phrase?.Cancel();
            (phrase, voice) = (null, null);
        }
        pause.Reset();
    }

    /// <summary>Esquece a frase que está sendo dita, até a próxima pausa.</summary>
    public void Forget() => pause.Forget();

    /// <summary>Por onde o som entra, de qualquer thread: pedaços curtos, de 10 a 30 milésimos de segundo.</summary>
    public void Hear(float[] samples)
    {
        if (samples.Length == 0) return;
        lock (gate)
        {
            if (phrase is null) return;
            var length = TimeSpan.FromSeconds((double)samples.Length / Ear.SampleRate);
            now += length;
            var isVoice = meter.IsVoice(Decibels(samples), length);
            if (isVoice) voice = now;
            phrase.Append(samples, isVoice);
            if (isCheckComing) return;
            isCheckComing = true;
        }
        home.Post(_ => Check(), null);
    }

    public static double Decibels(ReadOnlySpan<float> samples)
    {
        var energy = 0.0;
        foreach (var sample in samples) energy += (double)sample * sample;
        return 10 * Math.Log10(Math.Max(energy / samples.Length, 1e-16));
    }

    private void Check()
    {
        TimeSpan time;
        TimeSpan? heardVoice;
        lock (gate)
        {
            (time, heardVoice) = (now, voice);
            (voice, isCheckComing) = (null, false);
        }
        if (!IsOn) return;
        if (heardVoice is { } at)
        {
            if (pause.IsQuiet) OnVoice();
            pause.Voice(at);
            lastVoice = at;
        }
        switch (pause.Next(time))
        {
            case PauseDetector.Move.Settle: _ = SettleAsync(phrase!, time); break;
            case PauseDetector.Move.MayHaveEnded: OnPause(pause.Heard); break;
            case PauseDetector.Move.Finish:
                var heard = pause.Heard;
                Silence = time - lastVoice;
                Begin();
                OnUtterance(heard);
                break;
            case PauseDetector.Move.Discard:
                OnNoise(pause.Heard);
                Begin();
                break;
            case PauseDetector.Move.LostStart:
                OnLostStart();
                Begin();
                break;
        }
    }

    private async Task SettleAsync(Phrase settling, TimeSpan upTo)
    {
        var heard = await settling.SettleAsync();
        if (!ReferenceEquals(settling, phrase)) return;
        pause.DidSettle(heard, upTo);
        Check();
    }

    private void Begin()
    {
        pause.Reset();
        Phrase? next = null;
        next = new(ear, run ?? Task.Run, heard => home.Post(_ =>
        {
            // O que o modelo imagina ter ouvido num barulho não aparece na tela.
            if (ReferenceEquals(next, phrase) && !pause.IsDropped && neededPause(heard) is not null) OnPreview(heard);
        }, null));
        lock (gate)
        {
            phrase?.Cancel();
            (phrase, voice) = (next, null);
        }
    }
}
