using System.Drawing;
using Rasante.Core;
using Rasante.Hands;

static partial class Checks
{
    private static readonly Rectangle Everywhere = new(-10_000, -10_000, 30_000, 30_000);

    private static string TintedWithin(PhotoPixels photo, params (Rectangle Area, Rectangle Visible)[] items) =>
        string.Join(" / ", photo.Painted(items.Select((item, index) => (index + 1, item.Area, item.Visible))).Select(item => $"{item.Ref} {item.Tones}"));

    private static string Tinted(PhotoPixels photo, params Rectangle[] items) => TintedWithin(photo, [.. items.Select(item => (item, Everywhere))]);

    private static void ItemColors()
    {
        (Rectangle Box, uint Color)[] buttons = [(new(20, 20, 60, 20), 0x0D6EFD), (new(120, 20, 60, 20), 0x28A745), (new(20, 120, 60, 20), White), (new(120, 120, 60, 20), 0x4F46E5)];
        uint Button(int x, int y) => buttons.FirstOrDefault(button => button.Box.Contains(x, y)) is { Color: not 0 } button && (x % 5 != 0 || y % 20 < 6) ? button.Color : White;
        Area window = new(1000, 500, 600, 400);
        PhotoPixels shop = new(Canvas(300, 200, Button), window, []);
        Rectangle[] places = [.. buttons.Select(button => new Rectangle(1000 + button.Box.X * 2, 500 + button.Box.Y * 2, button.Box.Width * 2, button.Box.Height * 2))];
        Equal("1 Blue / 2 Green / 3 White / 4 Blue, Purple", Tinted(shop, places), "cada botão tem a cor de que é pintado");
        Equal(new PaintedItem(1, new(1040, 540, 120, 40), Tones.Blue), shop.Painted([(1, places[0], Everywhere)]).Single(), "e o lugar dele na tela");
        Equal("", Tinted(shop, new Rectangle(1700, 540, 120, 40), Rectangle.Empty), "fora da foto não tem cor");

        PhotoPixels blue = new(Canvas(100, 100, (_, _) => Blue), new(0, 0, 100, 100), []);
        Equal("1 Blue / 3 Blue", Tinted(blue, new(60, 10, 80, 20), new(61, 10, 80, 20), new(10, -10, 20, 20), new(10, -11, 20, 20)), "metade à vista ainda conta");
        Equal("1 Blue", TintedWithin(blue, (new(10, 10, 40, 20), new(0, 20, 100, 80)), (new(10, 10, 40, 20), new(0, 21, 100, 79))), "e o que ficou atrás do topo da página não está à vista");

        PhotoPixels Part(int painted) => new(Canvas(20, 20, (x, y) => y * 20 + x < painted ? Blue : White), new(0, 0, 20, 20), []);
        Rectangle whole = new(0, 0, 20, 20);
        Equal("1 Blue, White", Tinted(Part(180), whole), "45% já é a cor dele");
        Equal("1 White", Tinted(Part(179), whole), "menos do que isso é só um detalhe");
        PhotoPixels thirds = new(Canvas(30, 10, (x, _) => x < 10 ? Blue : x < 20 ? Red : Green), new(0, 0, 30, 10), []);
        Equal("1 None", Tinted(thirds, new Rectangle(0, 0, 30, 10)), "de três cores iguais, nenhuma é a dele");

        PhotoPixels spaced = new(Canvas(300, 200, (x, y) => x % 8 == 0 && y % 8 == 0 ? Blue : White), new(0, 0, 300, 200), []);
        Equal("1 Blue", Tinted(spaced, new Rectangle(0, 0, 300, 200)), "um item grande é visto de tantos em tantos pontos");
        Equal("1 White", Tinted(spaced, new Rectangle(0, 0, 30, 30)), "e um pequeno, ponto por ponto");

        uint Captioned(int x, int y) => y >= 60 ? Black : Blue;
        PhotoPixels Under(int top) => new(Canvas(100, 100, Captioned), new(0, 0, 100, 100), [new(0, 60, 100, 40)]);
        Equal("1 Blue", Tinted(new(Canvas(100, 100, Captioned), new(1000, 500, 100, 100), [new(1000, 560, 100, 40)]), new Rectangle(1010, 540, 40, 40)), "nem numa janela no meio da tela");
        Equal("1 Blue", Tinted(Under(60), new Rectangle(10, 40, 40, 40)), "o que o próprio Rasante desenhou por cima não é a cor do item");
        Equal("", Tinted(Under(60), new Rectangle(10, 42, 40, 40)), "e o que ele cobriu quase todo não está à vista");
        Equal("1 Blue, Black", Tinted(new(Canvas(100, 100, Captioned), new(0, 0, 100, 100), []), new Rectangle(10, 40, 40, 40)), "sem desenho dele, conta tudo");

        var circles = Canvas(300, 200, Discs(Blue, White, 10, new Point(50, 50), new Point(200, 100)));
        ShapeName circle = ShapeName.Of("círculo azul")!;
        Same([new Area(1080, 580, 42, 42), new Area(1380, 680, 42, 42)], new PhotoPixels(circles, window, []).Shapes(circle), "os círculos da janela inteira");
        Same([new Area(1080, 580, 42, 42)], new PhotoPixels(circles, window, [new(1390, 690, 30, 30)]).Shapes(circle), "menos o que é do próprio Rasante");

        Equal(new Size(1280, 720), ScreenEyes.Reduced(new(0, 0, 1920, 1080), 1280), "uma janela grande é vista menor");
        Equal(new Size(720, 1280), ScreenEyes.Reduced(new(0, 0, 1080, 1920), 1280), "pelo lado maior");
        Equal(new Size(800, 600), ScreenEyes.Reduced(new(5, 5, 800, 600), 1280), "e uma pequena, como é");
        Equal(new Size(1280, 1), ScreenEyes.Reduced(new(0, 0, 5000, 2), 1280), "nunca some");
    }
}
