using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rasante.Core;
using SherpaOnnx;

namespace Rasante.Ears;

/// <summary>Entende um trecho de som: 16 mil amostras por segundo, de -1 a 1. Pode ser chamado de qualquer thread.</summary>
public interface IEar
{
    Heard Listen(float[] sound);
}

/// <summary>
/// Dois modelos ouvem a mesma frase, no próprio computador. O grande entende melhor frases compridas; o pequeno, só de
/// português, acerta comandos curtos que o grande às vezes escreve em outra língua.
/// </summary>
public sealed class Ear : IEar, IDisposable
{
    public const int SampleRate = 16_000;
    /// <summary>Sem silêncio em volta, os modelos perdem a primeira e a última palavra.</summary>
    private static readonly float[] Before = new float[SampleRate * 3 / 10];
    private static readonly float[] After = new float[SampleRate * 2 / 10];

    private static readonly Reading Unheard = new("", 0);

    private readonly string folder;
    private readonly Model sentence;
    private volatile Model? dictation;

    /// <summary>Leva alguns segundos: lê os modelos do disco.</summary>
    public Ear(string folder)
    {
        this.folder = folder;
        var small = Task.Run(OpenDictation);
        sentence = new(Path.Combine(folder, SpeechModels.Large), Math.Clamp(Environment.ProcessorCount / 2, 1, 4));
        small.GetAwaiter().GetResult();
        // A primeira leitura é bem mais lenta que as outras: que não seja a de um pedido seu.
        Listen(new float[SampleRate]);
    }

    public void Prepare()
    {
        if (OpenDictation()) Listen(new float[SampleRate]);
    }

    private bool OpenDictation()
    {
        if (IsEnglish || dictation is not null) return false;
        dictation = new(Path.Combine(folder, SpeechModels.Small), Math.Clamp(Environment.ProcessorCount / 4, 1, 2));
        return true;
    }

    public Heard Listen(float[] sound)
    {
        float[] padded = [.. Before, .. sound, .. After];
        if (IsEnglish || dictation is not { } brief) return new(Unheard, sentence.Read(padded));
        var small = Task.Run(() => brief.Read(padded));
        return new(sentence.Read(padded), small.GetAwaiter().GetResult());
    }

    public void Dispose()
    {
        sentence.Dispose();
        dictation?.Dispose();
    }

    private sealed class Model : IDisposable
    {
        private readonly OfflineRecognizer recognizer;

        public Model(string folder, int threads)
        {
            var config = new OfflineRecognizerConfig();
            config.FeatConfig.SampleRate = SampleRate;
            config.FeatConfig.FeatureDim = 80;
            config.ModelConfig.ModelType = "nemo_transducer";
            config.ModelConfig.NumThreads = threads;
            config.ModelConfig.Tokens = Path.Combine(folder, "tokens.txt");
            config.ModelConfig.Transducer.Encoder = Path.Combine(folder, "encoder.int8.onnx");
            config.ModelConfig.Transducer.Decoder = Path.Combine(folder, "decoder.int8.onnx");
            config.ModelConfig.Transducer.Joiner = Path.Combine(folder, "joiner.int8.onnx");
            recognizer = new(config);
            // A biblioteca não reclama de um modelo que não abriu, e a primeira leitura derrubaria o programa inteiro.
            using var stream = recognizer.CreateStream();
            if (stream.Handle == IntPtr.Zero) throw new IOException(Tr("Um modelo de voz não abriu.", "A speech model didn't open."));
        }

        public Reading Read(float[] sound)
        {
            using var stream = recognizer.CreateStream();
            stream.AcceptWaveform(SampleRate, sound);
            recognizer.Decode(stream);
            return Result(stream.Handle);
        }

        public void Dispose() => recognizer.Dispose();
    }

    /// <summary>A biblioteca só conta a certeza de cada pedaço de palavra neste formato.</summary>
    private static Reading Result(IntPtr stream)
    {
        var json = SherpaOnnxGetOfflineStreamResultAsJson(stream);
        try
        {
            using var result = JsonDocument.Parse(Marshal.PtrToStringUTF8(json) ?? "{}");
            var text = result.RootElement.TryGetProperty("text", out var said) ? said.GetString()?.Trim() ?? "" : "";
            double[] logs = result.RootElement.TryGetProperty("ys_log_probs", out var each) ? [.. each.EnumerateArray().Select(log => log.GetDouble())] : [];
            return new(Apart(text), text.Length == 0 || logs.Length == 0 ? 0 : Math.Exp(logs.Average()));
        }
        finally { SherpaOnnxDestroyOfflineStreamResultJson(json); }
    }

    internal static string Apart(string text) => GluedNumber.Replace(text, "$1 $2");

    private static readonly Regex GluedNumber = new(@"\b(\p{L}{2,})(\d{3,})", RegexOptions.CultureInvariant);

    [DllImport("sherpa-onnx-c-api")]
    private static extern IntPtr SherpaOnnxGetOfflineStreamResultAsJson(IntPtr stream);

    [DllImport("sherpa-onnx-c-api")]
    private static extern void SherpaOnnxDestroyOfflineStreamResultJson(IntPtr json);
}
