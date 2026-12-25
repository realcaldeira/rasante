using System.Diagnostics;
using System.Drawing;
using Rasante.Core;
using Rasante.Hands;

// Os cliques novos e a foto da tela.
static partial class Checks
{
    private static void Clicks()
    {
        Rectangle desktop = new(0, 0, 1920, 1080);
        const uint move = 0xC001, leftDown = 0x2, leftUp = 0x4, rightDown = 0x8, rightUp = 0x10;
        foreach (var (click, isSwapped, wanted) in new (MouseClick, bool, uint[])[]
        {
            (MouseClick.Double, false, [move, leftDown, leftUp, leftDown, leftUp]), (MouseClick.Double, true, [move, rightDown, rightUp, rightDown, rightUp]),
            (MouseClick.Right, false, [move, rightDown, rightUp]), (MouseClick.Right, true, [move, leftDown, leftUp]),
        })
        {
            var events = InputPlan.Click(new(10, 10), desktop, isSwapped, click);
            Same(wanted, events.Select(x => x.Data.Mouse.Flags), $"{click}{(isSwapped ? " com botões trocados" : "")}");
            True(events.All(x => x is { Kind: 0, Data.Mouse.ExtraInfo: 0x52415341 }), $"marca no {click}");
        }
        Same([move, leftDown], InputPlan.Grab(new(5, 5), desktop, false).Select(x => x.Data.Mouse.Flags), "pegar");
        Same([move, leftUp], InputPlan.Drop(new(5, 5), desktop, false).Select(x => x.Data.Mouse.Flags), "soltar");
        Same([move, rightDown], InputPlan.Grab(new(5, 5), desktop, true).Select(x => x.Data.Mouse.Flags), "pegar com botões trocados");
        Same([move, rightUp], InputPlan.Drop(new(5, 5), desktop, true).Select(x => x.Data.Mouse.Flags), "soltar com botões trocados");

        foreach (var (start, end) in new (Point, Point)[] { (new(100, 100), new(-3000, 900)), (new(0, 0), new(7, 3)), (new(50, 50), new(50, 50)), (new(-900, 2000), new(3800, -200)) })
        {
            var way = InputPlan.Way(start, end, 16).ToList();
            Equal((16, end), (way.Count, way[^1]), $"o arrasto chega em {end}");
            var longest = Math.Max(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y)) / 16 + 1;
            True(way.Prepend(start).Zip(way).All(pair => Math.Abs(pair.Second.X - pair.First.X) <= longest && Math.Abs(pair.Second.Y - pair.First.Y) <= longest), $"sem pulos até {end}");
        }
    }

    private static unsafe Picture Shrunk(uint[] pixels, int width, int height, int newWidth, int newHeight, int? pixelsPerRow = null)
    {
        fixed (uint* first = pixels) return Picture.Shrink((nint)first, width, height, newWidth, newHeight, pixelsPerRow);
    }

    private static uint[] Colors(Picture picture) => [.. Enumerable.Range(0, picture.Width * picture.Height).Select(at => BitConverter.ToUInt32(picture.Pixels, at * 4))];

    private static uint[] Painted(int width, int height, Func<int, int, uint> color) => [.. Enumerable.Range(0, width * height).Select(at => color(at % width, at / width))];

    private static void Pictures()
    {
        Random dice = new(7);
        var noise = Painted(41, 30, (_, _) => (uint)dice.Next(0x1000000));
        Same(noise, Colors(Shrunk(noise, 41, 30, 41, 30)), "no tamanho certo passa intacta");
        foreach (var color in new uint[] { 0, 0xFFFFFF, 0x010203, 0xFF8D28 })
            foreach (var (width, height, newWidth, newHeight) in new[] { (640, 360, 485, 273), (1000, 700, 333, 211), (77, 5, 1, 1) })
                True(Colors(Shrunk(Painted(width, height, (_, _) => color), width, height, newWidth, newHeight)).All(x => x == color), $"cor lisa {color:X6} de {width} para {newWidth}");
        True(Colors(Shrunk(Painted(640, 360, (_, _) => 0xAB123456), 640, 360, 485, 273)).All(x => x == 0x123456), "o byte sem uso não vira cor");
        Same([0x808080u], Colors(Shrunk([0, 0xFFFFFF, 0xFFFFFF, 0], 2, 2, 1, 1)), "média de quatro pontos");
        Same([0x800000u, 0x0000FFu], Colors(Shrunk([0xFF0000, 0, 0x0000FF, 0x0000FF], 4, 1, 2, 1)), "as cores não se misturam, e o que está à esquerda fica à esquerda");
        Same([0x00FF00u, 0x0000FFu], Colors(Shrunk([0x00FF00, 0x00FF00, 0x0000FF, 0x0000FF], 1, 4, 1, 2)), "a linha de cima fica em cima");
        // De três pontos para dois, cada um novo cobre um inteiro e metade do vizinho: dois terços de branco à esquerda, nada à direita.
        var uneven = Colors(Shrunk([0xFFFFFF, 0, 0], 3, 1, 2, 1));
        True((uneven[0] & 0xFF) is >= 167 and <= 173 && uneven[1] == 0, $"um ponto e meio por ponto: {uneven[0]:X6} {uneven[1]:X6}");

        // Uma linha de um ponto, como as das letras, não pode sumir em lugar nenhum da tela.
        for (var line = 0; line < 1920; line += 7)
        {
            var small = Colors(Shrunk(Painted(1920, 1, (x, _) => x == line ? 0u : 0xFFFFFF), 1920, 1, 1456, 1));
            var dark = Enumerable.Range(0, 1456).Where(at => small[at] != 0xFFFFFF).ToList();
            var lost = dark.Sum(at => 255 - (int)(small[at] & 0xFF));
            if (dark.Count is not (1 or 2) || Math.Abs(dark[0] - line * 1456.0 / 1920) > 1.01 || Math.Abs(lost - 255 * 1456.0 / 1920) > 6) { True(false, $"linha {line}: {dark.Count} pontos, soma {lost}"); break; }
        }
        True(true, "linhas finas continuam lá");

        var corner = Shrunk(Painted(16, 8, (x, y) => x >= 12 && y >= 4 ? 0xFFFFFFu : 0), 16, 8, 16, 8);
        Same<short>([0, 0, 0, 0, 0, 0, 0, 255], corner.Grays(4), "quadradinhos de cinza");
        Equal(364 * 204, new Picture(new byte[1456 * 819 * 4], 1456, 819).Grays(4).Length, "a sobra da borda fica de fora");
        Equal(1, new Picture(new byte[3 * 2 * 4], 3, 2).Grays(4).Length, "imagem menor que um quadradinho");
        True(Shrunk([0x0000FF], 1, 1, 1, 1).Grays(4)[0] < Shrunk([0xFF0000], 1, 1, 1, 1).Grays(4)[0] && Shrunk([0xFF0000], 1, 1, 1, 1).Grays(4)[0] < Shrunk([0x00FF00], 1, 1, 1, 1).Grays(4)[0], "o verde é mais claro que o vermelho, e o azul é o mais escuro");

        // O anel do mouse: magenta com borda branca, e o que está dentro e fora dele intacto.
        foreach (var scale in new[] { 1, 1.5, 2 })
        {
            Picture ringed = new([.. Enumerable.Repeat((byte)0x40, 200 * 160 * 4)], 200, 160);
            ringed.Ring(100.5, 80.5, scale);
            uint At(double away) => Colors(ringed)[80 * 200 + 100 + (int)Math.Round(away * scale)] & 0xFFFFFF;
            Same([0x404040u, 0x404040u, 0xFFFFFFu, 0xFF00FFu, 0xFFFFFFu, 0x404040u], [At(0), At(10), At(scale == 1 ? 12 : 12.1), At(14), At(scale == 1 ? 16 : 15.9), At(18)], $"o anel a {scale * 100}%");
        }
        Picture edge = new(new byte[20 * 20 * 4], 20, 20);
        edge.Ring(0.5, 0.5, 1);
        True(Colors(edge)[14] == 0xFF00FF && Colors(edge)[14 * 20] == 0xFF00FF && Colors(edge)[0] == 0, "no canto da tela, só a parte que cabe");

        // O que o próprio app desenhou. A tela tem o dobro do tamanho da foto e fica à esquerda da principal.
        short[] Marked(params Rectangle[] drawn)
        {
            var grays = new short[8 * 4];
            Picture.Exclude(grays, 32, 16, 4, new(-1000, 200, 64, 32), drawn);
            return grays;
        }
        int[] Where(short[] grays) => [.. Enumerable.Range(0, grays.Length).Where(at => grays[at] == ScreenPhoto.Own)];
        Same([], Where(Marked()), "nada desenhado");
        Same([9, 10], Where(Marked(new Rectangle(-992, 208, 16, 8))), "encaixado em dois quadradinhos");
        Same([0, 1, 8, 9], Where(Marked(new Rectangle(-995, 203, 6, 6))), "tocar já conta");
        Same([31], Where(Marked(new Rectangle(-940, 228, 500, 500))), "o que passa da borda");
        Same([], Where(Marked(new Rectangle(0, 0, 500, 500), new Rectangle(-1000, 232, 64, 50), Rectangle.Empty)), "em outra tela");
        Equal(32, Where(Marked(new Rectangle(-5000, -5000, 9000, 9000))).Length, "a tela toda");

        var big = Painted(3840, 2160, (x, y) => (uint)(x * 7 + y * 13));
        Shrunk(big, 3840, 2160, 1456, 819);
        var clock = Stopwatch.StartNew();
        var photo = Shrunk(big, 3840, 2160, 1456, 819);
        var shrinking = clock.Elapsed.TotalMilliseconds;
        photo.Grays(4);
        Console.WriteLine($"  uma tela 4K encolhe em {shrinking:0.0} ms e vira cinza em {clock.Elapsed.TotalMilliseconds - shrinking:0.0} ms");
        True(clock.ElapsedMilliseconds < 400, "rápido o bastante");
    }

    private static void Screens()
    {
        Rectangle left = new(-1920, 0, 1920, 1080), main = new(0, 0, 2560, 1440), right = new(2560, 0, 1080, 1920);
        Same([1, 0, 2], ScreenEyes.Order([left, main, right], new(100, 100, 800, 600)), "a tela da janela vem primeiro");
        Same([2, 0, 1], ScreenEyes.Order([left, main, right], new(2300, 100, 900, 600)), "a que tem mais da janela");
        Same([0, 1, 2], ScreenEyes.Order([left, main, right], Rectangle.Empty), "sem janela, na ordem do Windows");
        Same([0, 1], ScreenEyes.Order([main, right], new(9000, 9000, 10, 10)), "janela fora de todas");
        Same([], ScreenEyes.Order([], main), "sem tela nenhuma");

        Rectangle window = new(100, 100, 800, 600);
        True(ScreenEyes.ShowsPasswords([("chrome", window), ("1password", window)]), "o app de senhas à vista");
        True(ScreenEyes.ShowsPasswords([("keepassxc", new(-1500, 50, 100, 400))]), "em outra tela, e estreito");
        True(!ScreenEyes.ShowsPasswords([("1password", new(1800, 1000, 320, 60)), ("chrome", window)]), "só um aviso no canto");
        True(!ScreenEyes.ShowsPasswords([("chrome", window), ("", window)]), "nenhum app de senhas");
        True(!ScreenEyes.ShowsPasswords([]), "nenhuma janela");
    }

    /// <summary>A foto de perto, e as contas de quem acompanha um item na tela.</summary>
    private static void Following()
    {
        Rectangle left = new(-1920, 0, 1920, 1080), main = new(0, 0, 2560, 1440);
        Same([(1, (Rectangle?)new Rectangle(100, 200, 300, 51))], ScreenEyes.PieceOf([left, main], new(100, 200, 299.5, 50.2)), "o pedaço inteiro, com as beiradas");
        Same([(0, (Rectangle?)new Rectangle(-120, 10, 120, 40))], ScreenEyes.PieceOf([left, main], new(-120, 10, 180, 40)), "só a parte da tela que tem mais dele");
        Same([(1, (Rectangle?)new Rectangle(2500, 1400, 60, 40))], ScreenEyes.PieceOf([left, main], new(2500, 1400, 400, 400)), "o que passa da borda fica de fora");
        Same([], ScreenEyes.PieceOf([left, main], new(9000, 0, 50, 50)), "fora de todas as telas");
        Same([], ScreenEyes.PieceOf([left, main], new(50, 50, 0, 0)), "um pedaço vazio");
        Same([], ScreenEyes.PieceOf([], new(0, 0, 50, 50)), "sem tela nenhuma");
        ScreenEyes.Monitor[] monitors = [new(left, 1), new(main, 1.5)];
        Same([(0, (Rectangle?)new Rectangle(-1160, 390, 320, 220))], ScreenEyes.Near(monitors, new(-1000, 500)), "em volta do mouse");
        Same([(1, (Rectangle?)new Rectangle(760, 335, 480, 330))], ScreenEyes.Near(monitors, new(1000, 500)), "ampliado, cabe o mesmo em mais pontos");
        Same([(1, (Rectangle?)new Rectangle(0, 0, 240, 165))], ScreenEyes.Near(monitors, new(0, 0)), "no canto, só a tela em que o mouse está");
        Same([], ScreenEyes.Near(monitors, new(9000, 0)), "o mouse fora de todas as telas");
        Equal((300, 51), ScreenPhoto.CloseUpSize(300, 51, 1), "de perto, um ponto da foto é um ponto da tela");

        Rectangle item = new(300, 200, 120, 30), window = new(0, 0, 1000, 800), list = new(250, 100, 400, 300);
        bool Sees(Rectangle area, bool isOffscreen = false, params Rectangle[] holders) => Follower.Sees(area, area.Center(), isOffscreen, holders);
        True(Sees(item, false, window, list), "à vista");
        True(!Sees(item with { Y = 50 }, false, window, list), "rolou para fora da lista, com a janela ainda ali");
        True(Sees(item with { Y = 90 }, false, window, list), "meio para fora ainda aparece");
        True(!Sees(item, true, window, list), "o app diz que está fora da tela");
        True(!Sees(new(300, 200, 0, 30), false, window), "sem tamanho");
        True(Sees(item, false, window, Rectangle.Empty), "uma lista que não respondeu não esconde ninguém");

        const int own = 7, other = 8, rasante = 9;
        Point center = item.Center();
        True(!Desktop.IsCovered(own, [(own, false, window)], center), "a janela dele na frente");
        True(Desktop.IsCovered(own, [(other, false, window), (own, false, window)], center), "outro app por cima");
        True(!Desktop.IsCovered(own, [(other, false, new(900, 700, 500, 500)), (own, false, window)], center), "outro app ao lado");
        True(!Desktop.IsCovered(own, [(rasante, true, window), (other, true, window), (own, false, window)], center), "avisos e os desenhos do Rasante passam");
        True(!Desktop.IsCovered(own, [(own, true, window), (other, false, window)], center), "uma janela dele presa por cima das outras");
        True(!Desktop.IsCovered(own, [], center), "nenhuma janela");
    }
}
