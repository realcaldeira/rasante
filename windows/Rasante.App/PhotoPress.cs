using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Rasante.Hands;

namespace Rasante.App;

/// <summary>
/// Transforma a foto da tela em JPEG, só na memória. Tem uma thread só dela: a da interface não pode parar para isso, e o WPF
/// deixaria uma janela escondida em cada thread que usasse estas peças.
/// </summary>
internal static class PhotoPress
{
    private const int Quality = 80;
    private const double UsualDpi = 96;
    private static readonly Lazy<Dispatcher> Bench = new(Open);

    public static Task<byte[]> Compress(Picture picture) => Bench.Value.InvokeAsync(() =>
    {
        var pixels = BitmapSource.Create(picture.Width, picture.Height, UsualDpi, UsualDpi, PixelFormats.Bgr32, null, picture.Pixels, picture.Width * 4);
        JpegBitmapEncoder encoder = new() { QualityLevel = Quality, Frames = { BitmapFrame.Create(pixels) } };
        using MemoryStream file = new();
        encoder.Save(file);
        return file.ToArray();
    }).Task;

    private static Dispatcher Open()
    {
        TaskCompletionSource<Dispatcher> ready = new();
        Thread thread = new(() =>
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true, Name = "fotos" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.Result;
    }
}
