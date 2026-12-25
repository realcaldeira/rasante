using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Rasante.Core;
using Rasante.Hands;

static partial class Checks
{
    private const uint White = 0xFFFFFF, Blue = 0x195AF0, Red = 0xDC3C1E, Green = 0x14B43C, Black = 0;

    private static Picture Canvas(int width, int height, Func<int, int, uint> color)
    {
        var pixels = new byte[width * height * 4];
        for (var at = 0; at < width * height; at++) BitConverter.TryWriteBytes(pixels.AsSpan(at * 4), color(at % width, at / width));
        return new(pixels, width, height);
    }

    private static Picture Boxes(uint color, params Rectangle[] boxes) => Canvas(300, 200, (x, y) => boxes.Any(box => box.Contains(x, y)) ? color : White);

    private static Func<int, int, uint> Discs(uint color, uint ground, double radius, params Point[] centers) =>
        (x, y) => centers.Any(center => double.Hypot(x - center.X, y - center.Y) <= radius) ? color : ground;

    private static List<Area> Found(string name, Picture picture, Area? frame = null) => ColorTarget.Of(name)!.Areas(picture, frame ?? new(0, 0, picture.Width, picture.Height));

    private static void Targets()
    {
        Area window = new(1000, 500, 600, 400);
        Same([new Area(1020, 540, 40, 40), new Area(1400, 700, 60, 60)], Found("quadrados azuis", Boxes(Blue, new(10, 20, 20, 20), new(200, 100, 30, 30)), window), "cada quadrado onde ele está na tela");
        Same([], Found("quadrado azul", Boxes(Red, new Rectangle(10, 20, 20, 20)), window), "outra cor");
        Same([], Found("quadrado azul", Boxes(Blue, new Rectangle(10, 20, 90, 20)), window), "um retângulo comprido");
        foreach (var edge in new Rectangle[] { new(0, 20, 20, 20), new(280, 20, 20, 20), new(20, 0, 20, 20), new(20, 180, 20, 20) })
            Same([], Found("quadrado azul", Boxes(Blue, edge), window), $"cortado na borda {edge}");
        Same([new Area(1, 1, 20, 20), new Area(279, 179, 20, 20)], Found("quadrado azul", Boxes(Blue, new(1, 1, 20, 20), new(279, 179, 20, 20))), "a um ponto da borda já vale");
        Same([new Area(10, 20, 20, 20)], Found("quadrado vermelho", Boxes(Red, new Rectangle(10, 20, 20, 20))), "vermelho");
        Same([new Area(10, 20, 20, 20)], Found("quadrado verde", Boxes(Green, new Rectangle(10, 20, 20, 20))), "verde");

        Same([], Found("quadrado azul", Boxes(Blue, new Rectangle(10, 20, 4, 4))), "pequeno demais");
        Same([new Area(10, 20, 5, 5)], Found("quadrado azul", Boxes(Blue, new Rectangle(10, 20, 5, 5))), "o menor que vale");
        Same([new Area(10, 20, 20, 15)], Found("quadrado azul", Boxes(Blue, new Rectangle(10, 20, 20, 15))), "um pouco mais largo que alto");
        Same([], Found("quadrado azul", Boxes(Blue, new Rectangle(10, 20, 20, 14))), "largo demais");
        Same([], Found("quadrado azul", Boxes(Blue, new Rectangle(10, 20, 20, 26))), "alto demais");
        Same([new Area(20, 20, 40, 40)], Found("quadrado azul", Boxes(Blue, new Rectangle(10, 20, 20, 40)), new(0, 0, 600, 200)), "a proporção é a da tela, e não a da foto");
        Same([], Found("quadrado azul", Boxes(0x505078, new Rectangle(10, 20, 20, 20))), "pouca diferença de cor");
        Same([new Area(10, 20, 20, 20)], Found("quadrado azul", Boxes(0x505079, new Rectangle(10, 20, 20, 20))), "o bastante de cor");
        Same([], Found("quadrado azul", Canvas(60, 60, (x, y) => x is >= 10 and < 40 && y is >= 10 and < 40 && !(x is > 15 and < 34 && y is > 15 and < 34) ? Blue : White)), "uma moldura não é um quadrado");

        var disc = Canvas(64, 64, Discs(Blue, White, 12, new Point(30, 30)));
        Same([new Area(18, 18, 25, 25)], Found("círculo azul", disc), "um círculo");
        Same([], Found("quadrado azul", disc), "um círculo não é um quadrado");
        Same([], Found("círculo azul", Boxes(Blue, new Rectangle(10, 20, 20, 20))), "nem um quadrado é um círculo");
        Same([], Found("círculo azul", Canvas(64, 64, (x, y) => double.Hypot(x - 30, y - 30) is <= 12 and >= 7 ? Blue : White)), "um anel não é um círculo");
        Same([new Area(10, 10, 10, 10), new Area(20, 20, 10, 10)], Found("quadrados azuis", Boxes(Blue, new(10, 10, 10, 10), new(20, 20, 10, 10))), "dois que só se tocam pelo canto são dois");
        Equal(2, Found("bolinhas azuis", Canvas(80, 40, Discs(Blue, Black, 8, new Point(15, 20), new Point(33, 20)))).Count, "duas quase encostadas são duas");
        True(ColorTarget.Of("Salvar") is null && ColorTarget.Of("quadrado") is null && ColorTarget.Of("quadrado roxo") is null, "sem cor e forma não há o que procurar");
    }

    private static void Nearest()
    {
        Area frame = new(-60, 80, 64, 64);
        Place point = new(-28, 112);
        Picture one = Canvas(64, 64, Discs(0xF0, Black, 7, new Point(18, 32))), two = Canvas(64, 64, Discs(0xF0, Black, 7, new Point(18, 32), new Point(46, 32)));
        double? Middle(string name, Picture picture, Place? near = null, double scale = 1) => ColorTarget.Of(name)!.Locate(picture, frame, near ?? point, scale) is { } area ? area.X + area.Width / 2 : null;
        Equal(-41.5, Middle("círculo azul", one), "o círculo ao lado do ponto");
        Equal(null, Middle("círculo vermelho", one), "a cor tem de bater");
        Equal(null, Middle("quadrado azul", one), "e a forma também");
        Equal(null, Middle("círculo azul", two), "entre dois, não escolhe");
        Equal(-13.5, Middle("bolinha azul da direita", two), "a da direita");
        Equal(-41.5, Middle("bolinha azul da esquerda", two), "a da esquerda");
        Equal(null, Middle("círculo azul", one, new(-19, 112)), "longe do ponto não conta");
        Equal(-41.5, Middle("círculo azul", one, new(-19, 112), 1.5), "com o Windows ampliado, o alcance é maior");
        Equal(null, Middle("círculo azul da direita", Canvas(64, 64, (_, _) => Black)), "nada na foto");
        var big = Canvas(64, 64, Discs(0xF0, Black, 20, new Point(32, 32)));
        Equal(-27.5, Middle("círculo azul", big, new(-57, 112)), "num alvo grande, o ponto pode cair longe do meio");
        Equal(null, Middle("círculo azul", big, new(-62, 112)), "mas ainda perto dele");
    }

    private static void Rows()
    {
        uint Tight(int x, int y) => (uint)(0x102030 * (y + 1) + x);
        uint[] tight = Painted(6, 4, Tight), padded = Painted(9, 4, (x, y) => x < 6 ? Tight(x, y) : 0xFF00FF);
        Same(Colors(Shrunk(tight, 6, 4, 6, 4)), Colors(Shrunk(padded, 6, 4, 6, 4, 9)), "a sobra no fim de cada linha não entra");
        Same(Colors(Shrunk(tight, 6, 4, 3, 2)), Colors(Shrunk(padded, 6, 4, 3, 2, 9)), "nem ao encolher");

        ScreenEyes.Monitor[] monitors = [new(new(0, 0, 1920, 1080), 1), new(new(1920, 0, 2560, 1440), 1.5)];
        Same([(0, new Rectangle(118, 218, 164, 164))], ScreenEyes.Near(monitors, new(200, 300), 82, 82), "de perto, o mesmo tanto para cada lado");
        Same([(1, new Rectangle(1920, 77, 203, 246))], ScreenEyes.Near(monitors, new(2000, 200), 82, 82), "com o Windows ampliado, mais pontos, e nunca da tela ao lado");
    }

    private sealed class Board(int seed = 7, bool isRound = false, params Rectangle[] fixedTargets) : IScreenCopier
    {
        private const int Cell = 40;
        private readonly Random dice = new(seed);
        private Rectangle? target;
        private int blank = 1;
        public int Hits { get; private set; }
        public int Misses { get; private set; }
        public int Copies { get; private set; }
        public int Disposals { get; private set; }
        public Exception? Failure { get; set; }
        public bool Vanishes { get; init; }
        public List<Point> Clicks { get; } = [];

        public ScreenFrame? Copy(TimeSpan patience)
        {
            Thread.Sleep(1);
            if (Failure is not null) throw Failure;
            Copies++;
            if (fixedTargets.Length == 0 && target is null && --blank < 0) target = new(10 + dice.Next(6) * Cell, 10 + dice.Next(4) * Cell, 20, 20);
            Rectangle[] shown = Vanishes && Hits > 0 ? [] : fixedTargets.Length > 0 ? fixedTargets : target is { } only ? [only] : [];
            var time = Stopwatch.GetTimestamp();
            return new(isRound ? Canvas(300, 200, Discs(Blue, White, 10, [.. shown.Select(box => new Point(box.X + 10, box.Y + 10))])) : Boxes(Blue, shown), time);
        }

        public Task<bool> Click(Point point)
        {
            Clicks.Add(point);
            if (fixedTargets.Length > 0) Hits++;
            else if (target is { } now && now.Contains(point)) (Hits, target, blank) = (Hits + 1, null, dice.Next(3));
            else Misses++;
            return Task.FromResult(true);
        }

        public void Dispose() => Disposals++;
    }

    private static Pursuit Chasing(string name, double seconds, int? times = null) => Pursuit.Of(new(new ChaseTarget.Shape(name), times, TimeSpan.FromSeconds(seconds)))!;

    private static FrameFeed FeedOf(IScreenCopier board) => new(new(0, 0, 300, 200), null, board, () => { });

    private static async Task Pursuing()
    {
        ChaseSignal Go() => ChaseSignal.Go;
        foreach (var isRound in new[] { false, true })
        {
            Board board = new(seed: 5, isRound);
            var count = await Chasing(isRound ? "círculo azul" : "quadrados azuis", 0.6).Run(FeedOf(board), Go, board.Click, default);
            Equal((0, count), (board.Misses, board.Hits), $"{(isRound ? "círculos" : "quadrados")}: nenhum clique fora");
            True(count > 5, $"{(isRound ? "círculos" : "quadrados")}: acertou {count}");
        }

        Board held = new();
        Equal(0, await Chasing("quadrado azul", 0.15).Run(FeedOf(held), () => ChaseSignal.Hold, held.Click, default), "em pausa não clica");
        Equal((0, 0), (held.Copies, held.Clicks.Count), "nem olha a tela");
        Board stopped = new();
        var clock = Stopwatch.StartNew();
        Equal(3, await Chasing("quadrado azul", 30).Run(FeedOf(stopped), () => stopped.Hits < 3 ? ChaseSignal.Go : ChaseSignal.Stop, stopped.Click, default), "para quando a pessoa fala");
        True(clock.Elapsed.TotalSeconds < 10, "sem esperar o tempo acabar");
        Board told = new(fixedTargets: new Rectangle(100, 60, 20, 20));
        Equal(0, await Chasing("quadrado azul", 5).Run(FeedOf(told), () => told.Copies == 0 ? ChaseSignal.Go : ChaseSignal.Stop, told.Click, default), "a fala que chega com o alvo já visto ainda segura o clique");
        Board counted = new();
        Equal((4, 4), (await Chasing("quadrado azul", 30, times: 4).Run(FeedOf(counted), Go, counted.Click, default), counted.Clicks.Count), "só quantas vezes foi pedido");

        Board still = new(fixedTargets: new Rectangle(100, 60, 20, 20));
        Equal(1, await Chasing("quadrado azul", 0.2).Run(FeedOf(still), Go, still.Click, default), "o mesmo alvo parado não é clicado sem parar");
        Same([new Point(110, 70)], still.Clicks, "no meio dele");
        Board patient = new(fixedTargets: new Rectangle(100, 60, 20, 20));
        Equal(2, await Chasing("quadrado azul", 0.55).Run(FeedOf(patient), Go, patient.Click, default), "se continua ali depois de um tempo, vai de novo");
        Board pair = new(fixedTargets: [new(20, 20, 20, 20), new(200, 100, 30, 30)]);
        Equal(2, await Chasing("quadrados azuis", 0.25).Run(FeedOf(pair), Go, pair.Click, default), "dois de uma vez");
        Same([new Point(30, 30), new Point(215, 115)], pair.Clicks, "um clique em cada");

        Board vanishing = new(fixedTargets: [new(20, 20, 20, 20), new(200, 100, 30, 30)]) { Vanishes = true };
        Equal(1, await Chasing("quadrados azuis", 0.25).Run(FeedOf(vanishing), Go, vanishing.Click, default), "o que sumiu com o primeiro clique não é mais clicado");

        Board covered = new(fixedTargets: [new(20, 20, 20, 20), new(200, 100, 30, 30)]);
        List<Point> tried = [];
        Equal(1, await Chasing("quadrados azuis", 0.2).Run(FeedOf(covered), Go, point => { tried.Add(point); return Task.FromResult(point.X > 100); }, default), "o que está coberto não conta");
        Same([new Point(30, 30), new Point(215, 115)], tried.Take(2), "e não impede o outro");

        await Throws<ChaseStoppedException>(Chasing("quadrado azul", 5).Run(FeedOf(new Board()), Go, _ => throw new ChaseStoppedException("Excluir"), default), "o que a trava recusa encerra tudo");
        using CancellationTokenSource stop = new(80);
        await Throws<OperationCanceledException>(Chasing("quadrado verde", 5).Run(FeedOf(new Board()), Go, _ => Task.FromResult(true), stop.Token), "interrompido");
        True(Pursuit.Of(new(new ChaseTarget.Named("Baixar"), 1, TimeSpan.FromSeconds(1))) is null && Pursuit.Of(new(new ChaseTarget.Shape("quadrado"), null, TimeSpan.FromSeconds(1))) is null, "só persegue cor e forma");
    }

    private static void Feeding()
    {
        Board fast = new(), slow = new();
        using (FrameFeed feed = new(new(5, 6, 300, 200), fast, slow, () => { }))
        {
            Equal(new Area(5, 6, 300, 200), feed.Area, "a área acompanhada");
            True(feed.Next(TimeSpan.Zero) is not null, "a primeira imagem");
            Equal((0, 1), (fast.Copies, slow.Copies), "vem da cópia comum: a rápida só avisa do que muda");
            feed.Next(TimeSpan.Zero);
            feed.Next(TimeSpan.Zero);
            Equal((2, 1), (fast.Copies, slow.Copies), "depois, a rápida");
            fast.Failure = new COMException("a tela mudou", unchecked((int)0x887A0026));
            True(feed.Next(TimeSpan.Zero) is not null, "se ela cai, a comum assume");
            Equal((2, 2, 1), (fast.Copies, slow.Copies, fast.Disposals), "e a rápida é solta");
            feed.Next(TimeSpan.Zero);
            Equal((2, 3), (fast.Copies, slow.Copies), "até o fim");
        }
        Equal((1, 1), (fast.Disposals, slow.Disposals), "tudo é solto uma vez só");

        Board both = new(), other = new();
        FrameFeed whole = new(new(0, 0, 10, 10), both, other, () => { });
        whole.Dispose();
        Equal((1, 1), (both.Disposals, other.Disposals), "as duas são soltas");

        var checks = 0;
        FrameFeed watched = new(new(0, 0, 300, 200), null, new Board(), () => { if (++checks == 3) throw new SightRefusedException(SightRefusal.Passwords); }, TimeSpan.FromMilliseconds(30));
        var refused = false;
        for (var start = Stopwatch.GetTimestamp(); !refused && Stopwatch.GetElapsedTime(start).TotalSeconds < 5;)
            try { watched.Next(TimeSpan.Zero); }
            catch (SightRefusedException) { refused = true; }
        True(refused && checks == 3, $"um app de senhas que aparece no meio encerra: {checks}");
        FrameFeed calm = new(new(0, 0, 300, 200), null, new Board(), () => checks++);
        for (var turn = 0; turn < 20; turn++) calm.Next(TimeSpan.Zero);
        Equal(4, checks, "sem conferir isso a cada imagem");
    }

    private static void Placing()
    {
        Rectangle work = new(0, 0, 1920, 1040), odd = new(-1367, 10, 1367, 700);
        Equal(new Rectangle(0, 0, 960, 1040), WindowSpot.Of(WindowPlacement.Left, work), "metade da esquerda");
        Equal(new Rectangle(960, 0, 960, 1040), WindowSpot.Of(WindowPlacement.Right, work), "metade da direita");
        Equal(work, WindowSpot.Of(WindowPlacement.Full, work), "a tela toda, sem a barra de tarefas");
        Equal(new Rectangle(-1367, 10, 683, 700), WindowSpot.Of(WindowPlacement.Left, odd), "tela de largura ímpar, à esquerda da principal");
        Equal(new Rectangle(-683, 10, 683, 700), WindowSpot.Of(WindowPlacement.Right, odd), "e a outra metade encosta na borda");

        Rectangle shown = new(960, 0, 960, 1040), frame = new(107, 100, 800, 600), whole = new(100, 100, 814, 607);
        Equal(new Rectangle(953, 0, 974, 1047), WindowSpot.WithBorder(shown, frame, whole), "a borda invisível fica para fora");
        Equal(new Rectangle(953, -5, 974, 1052), WindowSpot.WithBorder(shown, frame, new(100, 95, 814, 612)), "também em cima, se houver");
        Equal(shown, WindowSpot.WithBorder(shown, frame, frame), "sem borda");
        Equal(shown, WindowSpot.WithBorder(shown, frame, new(500, 500, 100, 100)), "medidas que não combinam não valem");
        Equal(shown, WindowSpot.WithBorder(shown, new(900, 400, 10, 10), new(0, 0, 1920, 1040)), "nem no meio da animação");
    }
}
