using System.Drawing;
using System.Runtime.InteropServices;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

internal sealed class DesktopCopy : IScreenCopier
{
    private readonly Rectangle area;
    private readonly Size size;
    private readonly List<object> opened = [];
    private IDXGIOutputDuplication? duplication;
    private ID3D11DeviceContext? context;
    private D3D11_BOX box;
    private nint page;

    private DesktopCopy(Rectangle area, Size size) => (this.area, this.size) = (area, size);

    public static DesktopCopy? Of(Rectangle area, Size size)
    {
        DesktopCopy copy = new(area, size);
        if (copy.Open()) return copy;
        copy.Dispose();
        return null;
    }

    public ScreenFrame? Copy(TimeSpan patience)
    {
        var result = duplication!.AcquireNextFrame((uint)patience.TotalMilliseconds, out var info, out var desktop);
        if (result == Graphics.NothingNew) return null;
        Need(result);
        try
        {
            if (info.PresentedAt == 0) return null;
            Need(Marshal.QueryInterface(desktop, Graphics.Resource, out var image));
            context!.CopySubresourceRegion(page, 0, 0, 0, 0, image, 0, box);
            Marshal.Release(image);
        }
        finally
        {
            Marshal.Release(desktop);
            duplication.ReleaseFrame();
        }
        Need(context.Map(page, 0, Graphics.Read, 0, out var rows));
        try { return new(Picture.Shrink(rows.Pixels, area.Width, area.Height, size.Width, size.Height, (int)rows.RowBytes / 4), info.PresentedAt); }
        finally { context.Unmap(page, 0); }
    }

    private bool Open()
    {
        using PhysicalPixels pixels = new();
        if (Graphics.CreateDXGIFactory1(typeof(IDXGIFactory1).GUID, out var made) != Ole.Ok || Keep<IDXGIFactory1>(made) is not { } factory) return false;
        for (uint card = 0; factory.EnumAdapters(card, out var found) == Ole.Ok && Keep<IDXGIAdapter>(found) is { } adapter; card++)
            for (uint plug = 0; adapter.EnumOutputs(plug, out var screen) == Ole.Ok && Keep<IDXGIOutput1>(screen) is { } output; plug++)
                if (output.GetDesc(out var description) == Ole.Ok && ((Rectangle)description.Frame).Contains(area))
                    return description.Rotation <= Graphics.Upright && Open(adapter, output, description.Frame);
        return false;
    }

    private bool Open(IDXGIAdapter adapter, IDXGIOutput1 output, Rectangle screen)
    {
        if (Graphics.D3D11CreateDevice(adapter, 0, 0, Graphics.SupportsBlueFirst, 0, 0, Graphics.SdkVersion, out var card, 0, out var immediate) != Ole.Ok) return false;
        context = Keep<ID3D11DeviceContext>(immediate);
        if (Keep<ID3D11Device>(card) is not { } device || context is null) return false;
        if (output.DuplicateOutput(device, out var copy) != Ole.Ok || (duplication = Keep<IDXGIOutputDuplication>(copy)) is null) return false;
        D3D11_TEXTURE2D_DESC description = new()
        {
            Width = (uint)area.Width, Height = (uint)area.Height, Levels = 1, Count = 1, Format = Graphics.BlueFirst, Samples = 1, Usage = Graphics.Staging, Access = Graphics.ReadByCpu,
        };
        var (left, top) = (area.X - screen.X, area.Y - screen.Y);
        box = new() { Left = (uint)left, Top = (uint)top, Right = (uint)(left + area.Width), Bottom = (uint)(top + area.Height), Back = 1 };
        return device.CreateTexture2D(description, 0, out page) == Ole.Ok;
    }

    private T? Keep<T>(nint pointer) where T : class
    {
        var instance = Ole.Wrap<T>(pointer);
        if (instance is not null) opened.Add(instance);
        return instance;
    }

    private static void Need(int result)
    {
        if (result < 0) throw new COMException(Tr("O Windows não copiou a tela.", "Windows didn't copy the screen."), result);
    }

    public void Dispose()
    {
        if (page != 0) Marshal.Release(page);
        page = 0;
        for (var last = opened.Count - 1; last >= 0; last--) Ole.Release(opened[last]);
        opened.Clear();
    }
}
