using Rasante.Core;
using Rasante.Ears;
using Xunit;

namespace Rasante.Core.Tests;

public sealed class ListenerTests : IDisposable
{
    /// <summary>Entende o som pelo valor das amostras: cada "palavra" é um trecho com um valor só.</summary>
    private sealed class FakeEar : IEar
    {
        public List<double> Lengths { get; } = [];
        public Dictionary<float, string> Words { get; } = new() { [0.5f] = "rola", [0.4f] = "para baixo", [0.3f] = "tosse", [0.6f] = "bom dia" };

        public Heard Listen(float[] sound)
        {
            Lengths.Add((double)sound.Length / Ear.SampleRate);
            var said = sound.Aggregate(new List<float>(), (found, sample) => { if (Words.ContainsKey(sample) && (found.Count == 0 || found[^1] != sample)) found.Add(sample); return found; });
            return new(string.Join(' ', said.Select(sample => Words[sample])));
        }
    }

    /// <summary>A thread da interface de mentira: o que foi postado roda quando o teste manda.</summary>
    private sealed class Queue : SynchronizationContext
    {
        private readonly Queue<Action> waiting = new();
        public override void Post(SendOrPostCallback work, object? state) => waiting.Enqueue(() => work(state));
        public void Run() { while (waiting.TryDequeue(out var next)) next(); }
    }

    private readonly SynchronizationContext? before = SynchronizationContext.Current;
    private readonly Queue queue = new();
    private readonly FakeEar ear = new();
    private readonly List<string> events = [];
    private readonly Listener listener;

    public ListenerTests()
    {
        SynchronizationContext.SetSynchronizationContext(queue);
        listener = new(ear, heard => heard.Sentence.Text is "" or "tosse" ? null : TimeSpan.FromMilliseconds(400), work => Task.FromResult(work()))
        {
            OnVoice = () => events.Add("voz"),
            OnPreview = heard => events.Add($"parcial {heard.Sentence.Text}"),
            OnPause = heard => events.Add($"talvez {heard.Sentence.Text}"),
            OnUtterance = heard => events.Add($"frase {heard.Sentence.Text}"),
            OnNoise = _ => events.Add("barulho"),
            OnLostStart = () => events.Add("sem começo"),
        };
        listener.Start();
    }

    public void Dispose() => SynchronizationContext.SetSynchronizationContext(before);

    private void Hear(float value, int milliseconds)
    {
        for (var passed = 0; passed < milliseconds; passed += 20)
        {
            listener.Hear(Enumerable.Repeat(value, Ear.SampleRate / 50).ToArray());
            queue.Run();
        }
    }

    private void Silence(int milliseconds) => Hear(0, milliseconds);

    [Fact]
    public void AnnouncesTheWordsWhileTheyAreSaidAndTheSentenceOnlyOnce()
    {
        Silence(1000);
        Hear(0.5f, 500);
        Assert.Equal(["voz", "parcial rola"], events.Distinct());
        Hear(0.4f, 500);
        Silence(2000);
        Assert.Equal(["voz", "parcial rola", "parcial rola para baixo", "talvez rola para baixo", "frase rola para baixo"], events.Distinct());
        Assert.Single(events, "frase rola para baixo");
        Assert.Single(events, "voz");
    }

    /// <summary>O texto final já começa a ser lido antes de a pausa se confirmar, e uma leitura só serve.</summary>
    [Fact]
    public void TheEndIsReadOnceBeforeThePauseIsConfirmed()
    {
        Silence(1000);
        Hear(0.5f, 600);
        var before = ear.Lengths.Count;
        Silence(80);
        Assert.Equal(before, ear.Lengths.Count);
        Silence(40);
        Assert.Equal(before + 1, ear.Lengths.Count);
        Silence(1000);
        Assert.Equal(before + 1, ear.Lengths.Count);
        Assert.Contains("frase rola", events);
    }

    [Fact]
    public void KnowsHowLongAgoTheVoiceEnded()
    {
        var silence = TimeSpan.Zero;
        listener.OnUtterance = _ => silence = listener.Silence;
        Silence(1000);
        Hear(0.5f, 600);
        Silence(1000);
        Assert.InRange(silence.TotalMilliseconds, 400, 460);
    }

    /// <summary>Uma hora de silêncio antes da frase não vai para o modelo.</summary>
    [Fact]
    public void SilenceIsNotKept()
    {
        Silence(20_000);
        Hear(0.5f, 400);
        Silence(1000);
        Assert.All(ear.Lengths, length => Assert.InRange(length, 0.2, 1.0));
    }

    [Fact]
    public void NoiseIsNeitherShownNorDelivered()
    {
        Silence(1000);
        Hear(0.3f, 200);
        Silence(2000);
        Assert.Equal(["voz", "barulho"], events);
    }

    /// <summary>Num ditado longo, o que já foi dito antes de uma pausa não é relido, e nada se perde na emenda.</summary>
    [Fact]
    public void ALongDictationIsReadInParts()
    {
        Silence(1000);
        Hear(0.6f, 11_000);
        Silence(240);
        Hear(0.5f, 1000);
        Silence(1000);
        Assert.Equal("frase bom dia rola", events[^1]);
        Assert.InRange(ear.Lengths[^1], 0.5, 2);
    }

    [Fact]
    public void WhatWasForgottenIsNotDelivered()
    {
        Silence(1000);
        Hear(0.5f, 400);
        listener.Forget();
        Hear(0.4f, 400);
        Silence(2000);
        Assert.DoesNotContain(events, name => name.StartsWith("frase"));
        Hear(0.4f, 400);
        Silence(1000);
        Assert.Equal("frase para baixo", events[^1]);
    }

    [Fact]
    public void ASentenceThatWasAlreadyGoingWhenTheMicrophoneOpenedIsDropped()
    {
        Hear(0.4f, 600);
        Silence(1000);
        Assert.Contains("sem começo", events);
        Assert.DoesNotContain(events, name => name.StartsWith("frase") || name.StartsWith("parcial"));
    }

    [Fact]
    public void NothingComesAfterItStops()
    {
        Silence(1000);
        Hear(0.5f, 400);
        listener.Stop();
        events.Clear();
        Silence(1000);
        Assert.Empty(events);
    }

    [Theory]
    [InlineData("Escreve no CP01310100.", "Escreve no CP 01310100.")]
    [InlineData("Escreve no CP50030-230.", "Escreve no CP 50030-230.")]
    [InlineData("Entra na BR101", "Entra na BR 101")]
    [InlineData("Abre o pedido 302.", "Abre o pedido 302.")]
    [InlineData("as 14h30", "as 14h30")]
    [InlineData("Escreve no CP50 e 3020-140.", "Escreve no CP50 e 3020-140.")]
    [InlineData("H2O", "H2O")]
    [InlineData("o MP3", "o MP3")]
    [InlineData("sala B204", "sala B204")]
    public void ANumberGluedToTheWordBeforeItIsReadApart(string text, string whole) => Assert.Equal(whole, Ear.Apart(text));

    [Fact] public void WhatWasTypedKeepsItsCode() => Assert.Equal("Escreve ABC1234 no código", new Heard("Escreve ABC1234 no código").Sentence.Text);
}
