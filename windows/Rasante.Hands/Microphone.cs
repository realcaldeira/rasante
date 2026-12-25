using System.Diagnostics;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using Rasante.Core;

namespace Rasante.Hands;

/// <summary>O microfone padrão do Windows, em mono de 16 kHz.</summary>
public sealed class Microphone
{
    public enum State
    {
        Opening, Hearing,
        /// <summary>Nenhum conectado. A escuta começa sozinha quando um aparecer.</summary>
        Missing,
        /// <summary>Aberto mais de uma vez, sem mandar som. De tempos em tempos há outra tentativa.</summary>
        Silent,
    }

    public const int SampleRate = 16_000;
    private const int Slice = SampleRate / 50;
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(250);
    /// <summary>O Windows avisa quando o aparelho muda. A consulta de tempos em tempos é para o caso de um aviso se perder.</summary>
    private static readonly TimeSpan QueryInterval = TimeSpan.FromSeconds(2);

    private volatile bool isDenied;

    /// <summary>O Windows está com o microfone fechado para os apps, em Configurações › Privacidade e segurança › Microfone.</summary>
    public bool IsDenied => isDenied;

    /// <summary>O nome do microfone padrão, como o Windows o mostra. null sem nenhum. Chame fora da thread da interface.</summary>
    public static string? DefaultName => Default(device => device.FriendlyName);

    /// <summary>
    /// Ouve até o cancelamento: segue a pessoa para outro aparelho, espera quando não há nenhum e reabre o que emudeceu. Os dois
    /// avisos chegam fora da thread da interface, e onAudio, em pedaços de até 20 ms, na do som: ele não pode demorar.
    /// </summary>
    public Task Listen(Action<State> onState, Action<float[]> onAudio, CancellationToken cancel) =>
        Task.Run(() => Follow(onState, onAudio, cancel), CancellationToken.None);

    private async Task Follow(Action<State> onState, Action<float[]> onAudio, CancellationToken cancel)
    {
        MicrophoneWatch watch = new();
        using Notices notices = new();
        var start = Stopwatch.GetTimestamp();
        Capture? capture = null;
        State? state = null;
        string? device = null;
        TimeSpan? queriedAt = null;

        void Change(State next)
        {
            if (state == next) return;
            state = next;
            Log.Sink?.Invoke("microfone", $"{next} aos {Stopwatch.GetElapsedTime(start).TotalSeconds:0.0} s");
            onState(next);
        }

        try
        {
            while (!cancel.IsCancellationRequested)
            {
                var now = Stopwatch.GetElapsedTime(start);
                if (capture?.TakeArrival() == true)
                {
                    isDenied = false;
                    watch.Sound(now);
                    Change(State.Hearing);
                }
                if (notices.TakeChange() || queriedAt is not { } last || now - last > QueryInterval)
                {
                    queriedAt = now;
                    device = DefaultDevice();
                }
                MicrophoneWatch.Move?[] moves = [watch.Connected(device, now), watch.Next(now)];
                foreach (var move in moves)
                {
                    if (move is null) continue;
                    capture?.Stop();
                    capture = null;
                    switch (move)
                    {
                        case MicrophoneWatch.Move.Close: Change(State.Missing); break;
                        case MicrophoneWatch.Move.GiveUp: Change(State.Silent); break;
                        default:
                            if (move == MicrophoneWatch.Move.Open) Change(State.Opening);
                            capture = new(device!, onAudio, () => isDenied = true);
                            break;
                    }
                }
                await notices.Wait(CheckInterval).ConfigureAwait(false);
            }
        }
        finally { capture?.Stop(); }
    }

    /// <summary>O identificador do microfone padrão. null quando não há nenhum, ou quando o serviço de som está parado.</summary>
    private static string? DefaultDevice() => Default(device => device.ID);

    private static string? Default(Func<MMDevice, string> read)
    {
        try
        {
            using MMDeviceEnumerator devices = new();
            if (!devices.HasDefaultAudioEndpoint(DataFlow.Capture, Role.Console)) return null;
            using var device = devices.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            return read(device);
        }
        catch (Exception error)
        {
            Log.Sink?.Invoke("microfone", $"não achei o padrão: 0x{error.HResult:X8}");
            return null;
        }
    }

    /// <summary>
    /// Um microfone aberto. Lê direto do AudioClient do NAudio, e não do WasapiCapture: ele para o som fora de qualquer proteção
    /// quando o aparelho some, e um erro ali, ao desligar o fone, fecharia o app inteiro.
    /// </summary>
    private sealed class Capture
    {
        /// <summary>A folga se o computador se atrasar, em centésimos de microssegundo. A entrega continua a cada 10 ms.</summary>
        private const long Slack = 200 * 10_000;
        private const int AccessDenied = unchecked((int)0x80070005);

        private readonly Action<float[]> onAudio;
        private readonly Action onDenied;
        private readonly string device;
        private volatile bool isStopped;
        private int hasArrived;

        public Capture(string device, Action<float[]> onAudio, Action onDenied)
        {
            this.device = device;
            this.onAudio = onAudio;
            this.onDenied = onDenied;
            // Própria, porque abrir um fone Bluetooth pode segurar quem chama por mais de um segundo.
            Thread thread = new(Record) { IsBackground = true, Name = "Rasante: som", Priority = ThreadPriority.Highest };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public void Stop() => isStopped = true;

        /// <summary>Se chegou som desde a última consulta.</summary>
        public bool TakeArrival() => Interlocked.Exchange(ref hasArrived, 0) != 0;

        private void Record()
        {
            try
            {
                using AutoResetEvent isReady = new(false);
                using MMDeviceEnumerator devices = new();
                using var source = devices.GetDevice(device);
                using var client = source.AudioClient;
                var format = client.MixFormat;
                client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback, Slack, 0, format, Guid.Empty);
                client.SetEventHandle(isReady.SafeWaitHandle.DangerousGetHandle());
                var sound = client.AudioCaptureClient;
                client.Start();
                try { Deliver(sound, isReady, format); }
                finally
                {
                    try { client.Stop(); } catch (Exception) { }
                }
            }
            catch (Exception error)
            {
                if (error.HResult == AccessDenied) onDenied();
                // Sem som chegando, quem vigia abre de novo.
                Log.Sink?.Invoke("microfone", $"parou: 0x{error.HResult:X8}");
            }
        }

        private unsafe void Deliver(AudioCaptureClient sound, AutoResetEvent isReady, WaveFormat format)
        {
            var kind = KindOf(format);
            if (kind == SampleKind.Unknown) throw new NotSupportedException();
            Resampler resampler = new(format.SampleRate, SampleRate);
            while (!isStopped)
            {
                isReady.WaitOne(CheckInterval);
                while (!isStopped && sound.GetNextPacketSize() > 0)
                {
                    var data = sound.GetBuffer(out var frames, out var flags);
                    float[] mono;
                    // Com esta marca, o conteúdo pode ser lixo: vale por silêncio.
                    if (flags.HasFlag(AudioClientBufferFlags.Silent)) mono = new float[frames];
                    else mono = SoundFormat.ToMono(new((void*)data, frames * format.BlockAlign), kind, format.Channels);
                    sound.ReleaseBuffer(frames);
                    if (frames == 0) continue;
                    Interlocked.Exchange(ref hasArrived, 1);
                    foreach (var piece in SoundFormat.Split(resampler.Process(mono), Slice)) if (!isStopped) onAudio(piece);
                }
            }
        }

        private static SampleKind KindOf(WaveFormat format)
        {
            var plain = format is WaveFormatExtensible extensible ? extensible.ToStandardWaveFormat() : format;
            return (plain.Encoding, plain.BitsPerSample) switch
            {
                (WaveFormatEncoding.IeeeFloat, 32) => SampleKind.Float32,
                (WaveFormatEncoding.Pcm, 16) => SampleKind.Int16,
                (WaveFormatEncoding.Pcm, 24) => SampleKind.Int24,
                (WaveFormatEncoding.Pcm, 32) => SampleKind.Int32,
                _ => SampleKind.Unknown,
            };
        }
    }

    /// <summary>Os avisos do Windows de que um aparelho entrou, saiu ou virou o padrão. Aqui só se anota: a consulta vem depois.</summary>
    private sealed class Notices : IMMNotificationClient, IDisposable
    {
        private readonly SemaphoreSlim wake = new(0);
        private readonly MMDeviceEnumerator? devices;
        private int hasChanged;

        public Notices()
        {
            try
            {
                devices = new();
                devices.RegisterEndpointNotificationCallback(this);
            }
            catch (Exception error) { Log.Sink?.Invoke("microfone", $"sem avisos de troca: 0x{error.HResult:X8}"); }
        }

        public bool TakeChange() => Interlocked.Exchange(ref hasChanged, 0) != 0;

        public Task Wait(TimeSpan limit) => wake.WaitAsync(limit);

        public void Dispose()
        {
            try
            {
                devices?.UnregisterEndpointNotificationCallback(this);
                devices?.Dispose();
            }
            catch (Exception) { }
        }

        private void Tell()
        {
            Interlocked.Exchange(ref hasChanged, 1);
            if (wake.CurrentCount == 0) wake.Release();
        }

        public void OnDeviceStateChanged(string deviceId, DeviceState newState) => Tell();
        public void OnDeviceAdded(string pwstrDeviceId) => Tell();
        public void OnDeviceRemoved(string deviceId) => Tell();
        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId) => Tell();
        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key) { }
    }
}
