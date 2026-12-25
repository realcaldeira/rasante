using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Rasante.Ears;

/// <summary>Os dois modelos de voz, baixados uma vez só, na primeira abertura. Depois disso, a sua voz é entendida sem internet.</summary>
/// <param name="folder">Onde ficam guardados.</param>
public sealed class SpeechModels(string folder, IReadOnlyList<SpeechModels.Part>? parts = null)
{
    internal const string Large = "large";
    internal const string Small = "small";

    /// <param name="Address">De onde vem.</param>
    /// <param name="Hash">SHA-256 do arquivo certo. Qualquer outro conteúdo é recusado.</param>
    public sealed record Part(string Name, string Address, long Size, string Hash);

    // Presos a uma versão: o arquivo de amanhã, no mesmo endereço, poderia ser outro.
    private const string LargeAddress = "https://huggingface.co/csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8/resolve/47ae16ffe8296c615b38407145d645adf5f9e8c0/";
    private const string SmallAddress = "https://huggingface.co/csukuangfj/sherpa-onnx-nemo-transducer-stt_pt_fastconformer_hybrid_large_pc-int8/resolve/8f00b3b3689a0899c9a0fb84aaf28a534e104432/";

    private static readonly Part[] Published =
    [
        In(Small, SmallAddress, "tokens.txt", 795, "c79cd022b6b04e090901e1acce380ad9476bb6a3694112199b835256bb079b9b"),
        In(Small, SmallAddress, "decoder.int8.onnx", 3_382_423, "cbb4384f315043caec22a44e76739cd727a24ff61e0045f9cacf42e4f5e937f6"),
        In(Small, SmallAddress, "joiner.int8.onnx", 831_155, "51cc441a2289bf281850106ebdc2d5226caa459fde1510f6f936cc94198369b5"),
        In(Small, SmallAddress, "encoder.int8.onnx", 131_201_478, "6765b0fbe07f9912b8cc6d330c6cf6a7f98473b08df4d6054c43295da9b48d69"),
        In(Large, LargeAddress, "tokens.txt", 93_939, "d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d"),
        In(Large, LargeAddress, "decoder.int8.onnx", 11_845_274, "0222a86147299d4dee90edf95b6d13827edb42ad8b7c9cf0b2582f030937c0b5"),
        In(Large, LargeAddress, "joiner.int8.onnx", 6_355_277, "cbd02f3696e9944970111fb439d9c3fd365a80374565f13f2b9c7007d253fc98"),
        In(Large, LargeAddress, "encoder.int8.onnx", 653_312_901, "269c3819b33395c9a85b68afa6378d76cb52ccb2f38cb9e657285c23e0a1ebe8"),
    ];

    /// <summary>Uma conexão muda por este tempo caiu, mesmo que ninguém tenha avisado.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(30);

    private readonly IReadOnlyList<Part> parts = parts ?? Published;

    private Part[] Needed => [.. parts.Where(part => !IsEnglish || !part.Name.StartsWith(Small + "/", StringComparison.Ordinal))];

    /// <summary>Tudo, em megabytes, para dizer à pessoa antes de baixar.</summary>
    public int Megabytes => (int)(Needed.Sum(part => part.Size) / 1_000_000);

    private static Part In(string model, string address, string file, long size, string hash) => new($"{model}/{file}", address + file, size, hash);

    public string Folder => folder;

    /// <summary>Só vai para o nome final o que já foi conferido, então basta olhar se está lá.</summary>
    public bool AreReady => Needed.All(part => Final(part) is { Exists: true } file && file.Length == part.Size);

    private FileInfo Final(Part part) => new(Path.Combine(folder, part.Name));

    /// <summary>Baixa o que falta e continua de onde parou. progress vai de 0 a 1.</summary>
    /// <exception cref="HttpRequestException">Sem internet, ou o endereço falhou. Dá para chamar de novo.</exception>
    /// <exception cref="InvalidDataException">O que veio não é o arquivo certo.</exception>
    public async Task DownloadAsync(HttpClient http, IProgress<double>? progress = null, CancellationToken cancel = default)
    {
        var needed = Needed;
        double total = needed.Sum(part => part.Size);
        long before = 0;
        var told = -1;
        void Tell(long got)
        {
            // Um aviso por pedaço seriam quase 50 mil, e cada um redesenha a janela.
            var percent = (int)(got / total * 100);
            if (percent == told) return;
            told = percent;
            progress?.Report(got / total);
        }
        foreach (var part in needed)
        {
            if (Final(part) is not { Exists: true } file || file.Length != part.Size)
                await DownloadAsync(part, http, got => Tell(before + got), cancel).ConfigureAwait(false);
            before += part.Size;
            Tell(before);
        }
    }

    private async Task DownloadAsync(Part part, HttpClient http, Action<long> progress, CancellationToken cancel)
    {
        var file = Final(part);
        Directory.CreateDirectory(file.DirectoryName!);
        var unfinished = file.FullName + ".part";
        await using (var target = new FileStream(unfinished, FileMode.OpenOrCreate, FileAccess.ReadWrite))
        {
            if (target.Length > part.Size) target.SetLength(0);
            if (target.Length < part.Size)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, part.Address);
                if (target.Length > 0) request.Headers.Range = new RangeHeaderValue(target.Length, null);
                using var response = await Answer(http, request, cancel).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                // Quem não sabe continuar manda tudo de novo.
                if (response.StatusCode != HttpStatusCode.PartialContent) target.SetLength(0);
                target.Seek(0, SeekOrigin.End);
                await using var source = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                var buffer = new byte[1 << 16];
                try
                {
                    while (true)
                    {
                        limit.CancelAfter(Silence);
                        var count = await source.ReadAsync(buffer, limit.Token).ConfigureAwait(false);
                        if (count == 0) break;
                        await target.WriteAsync(buffer.AsMemory(0, count), cancel).ConfigureAwait(false);
                        progress(target.Length);
                    }
                }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw new HttpRequestException(Tr("A internet parou no meio.", "The internet stopped halfway.")); }
                // Caiu antes do fim: o pedaço que veio serve de começo para a próxima tentativa.
                if (target.Length < part.Size) throw new HttpRequestException(Tr("A internet caiu no meio.", "The internet dropped halfway."));
            }
            target.Seek(0, SeekOrigin.Begin);
            var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(target, cancel).ConfigureAwait(false));
            // Um pedaço errado não pode servir de começo para a próxima tentativa.
            if (hash != part.Hash) { target.SetLength(0); throw new InvalidDataException(Tr($"O arquivo {part.Name} veio com defeito.", $"The file {part.Name} arrived damaged.")); }
        }
        File.Move(unfinished, file.FullName, overwrite: true);
    }

    /// <summary>O limite de tempo do HttpClient chega como se a pessoa tivesse desistido. Só o cancel dela é desistência.</summary>
    private static async Task<HttpResponseMessage> Answer(HttpClient http, HttpRequestMessage request, CancellationToken cancel)
    {
        try { return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false); }
        catch (OperationCanceledException error) when (!cancel.IsCancellationRequested) { throw new HttpRequestException(Tr("O servidor não respondeu.", "The server didn't answer."), error); }
    }
}
