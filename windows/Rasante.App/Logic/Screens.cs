using Rasante.Core;

namespace Rasante.App;

/// <summary>Um pedaço do desktop virtual em pixels físicos, com o Y para baixo, como o Windows conta.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;

    /// <summary>As tiras da borda, que não se cruzam. Uma só quando não sobra nada no meio.</summary>
    public IEnumerable<PixelRect> Edges(int thick) => Width <= 2 * thick || Height <= 2 * thick ? [this] :
    [
        new(X, Y, Width, thick), new(X, Bottom - thick, Width, thick),
        new(X, Y + thick, thick, Height - 2 * thick), new(Right - thick, Y + thick, thick, Height - 2 * thick),
    ];
}

/// <summary>Um monitor. Scale é 1 a 100%, 1,5 a 150%.</summary>
public sealed record ScreenInfo(PixelRect Bounds, PixelRect WorkArea, double Scale)
{
    /// <summary>A parte livre, sem a barra de tarefas, nas unidades do desenho e com o Y para cima, como o TextMap conta.</summary>
    public Area Room => new(0, 0, WorkArea.Width / Scale, WorkArea.Height / Scale);

    public Area ToRoom(Area pixels) =>
        new((pixels.X - WorkArea.X) / Scale, (WorkArea.Bottom - pixels.MaxY) / Scale, pixels.Width / Scale, pixels.Height / Scale);

    public PixelRect ToPixels(Area room) =>
        new(Round(WorkArea.X + room.X * Scale), Round(WorkArea.Bottom - room.MaxY * Scale), Round(room.Width * Scale), Round(room.Height * Scale));

    /// <summary>Um comprimento do desenho em pixels desta tela.</summary>
    public int Pixels(double length) => Round(length * Scale);

    /// <summary>Um quadrado de lado side, em unidades do desenho, com o meio neste ponto da tela.</summary>
    public PixelRect Around(double x, double y, double side)
    {
        var pixels = Pixels(side);
        return new(Round(x - pixels / 2.0), Round(y - pixels / 2.0), pixels, pixels);
    }

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
