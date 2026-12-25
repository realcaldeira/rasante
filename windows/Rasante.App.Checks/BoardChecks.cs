using Rasante.App;
using Rasante.Core;

/// <summary>As regras do que é desenhado por cima da tela. As mesmas do Mac, sem janela e com um relógio de mentira.</summary>
internal sealed class BoardChecks(Action<string, bool> check)
{
    private static readonly ScreenInfo Main = new(new(0, 0, 1920, 1080), new(0, 0, 1920, 1032), 1), Side = new(new(1920, 0, 3840, 2160), new(1920, 0, 3840, 2088), 2);
    private static readonly Area Button = new(300, 200, 120, 30);
    private static readonly Place Away = new(-5000, -5000);

    private TimeSpan clock = TimeSpan.FromSeconds(5);

    /// <summary>Um item de mentira, que anda, some e se esconde quando se manda.</summary>
    private sealed class Moving(Area area)
    {
        public AnchorPlace? Place { get; set; } = new(area);
        public Anchor Anchor => new(() => Task.FromResult(Place));
    }

    private Board NewBoard(params Area[] texts) => new(() => [Main, Side], (text, scale) => ((23 + Math.Min(280, text.Length * 8)) * scale, 34 * scale), () => clock, (90, 32))
    {
        ReadTexts = () => Task.FromResult<IReadOnlyList<TextLayer>>([new(new(0, 0, 1920, 1080), texts)]),
    };

    private static Sketch Of(SketchShape shape, string note, params (double X, double Y)[] path) => Sketch.Of(shape, [.. path.Select(point => new Place(point.X, point.Y))], note: note)!;

    private async Task<bool?> Step(Board board, Place? mouse = null, double after = 0.05)
    {
        clock += TimeSpan.FromSeconds(after);
        return await board.Step(mouse ?? Away);
    }

    public async Task Run()
    {
        Colors();
        Shapes();
        await Notes();
        await Follows();
        await Leaves();
        await Pages();
        await Clears();
        await OtherScreen();
        Captions();
        Tips();
    }

    private void Colors()
    {
        static double Light(Tone tone)
        {
            static double Part(byte value) => value / 255.0 <= 0.04045 ? value / 255.0 / 12.92 : Math.Pow((value / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * Part(tone.Red) + 0.7152 * Part(tone.Green) + 0.0722 * Part(tone.Blue);
        }
        static double Contrast(Tone one, Tone other) => (Math.Max(Light(one), Light(other)) + 0.05) / (Math.Min(Light(one), Light(other)) + 0.05);
        foreach (var ink in Enum.GetValues<Rasante.Core.Ink>())
        {
            check($"dá para ler a nota {ink}: {Contrast(ink.Color(), ink.Text()):0.0}", Contrast(ink.Color(), ink.Text()) >= 4.5);
            check($"o fio de {ink} aparece no fundo da mesma cor", Contrast(ink.Color(), ink.Halo()) > 1.3);
        }
        check("cada cor é uma", Enum.GetValues<Rasante.Core.Ink>().Select(ink => ink.Color()).Distinct().Count() == 8);
    }

    private void Shapes()
    {
        bool Near(Area? got, Area wanted) => got is { } area && Math.Abs(area.X - wanted.X) < 0.01 && Math.Abs(area.Y - wanted.Y) < 0.01 && Math.Abs(area.Width - wanted.Width) < 0.01 && Math.Abs(area.Height - wanted.Height) < 0.01;
        foreach (var scale in new[] { 1, 1.5, 2 })
        {
            var box = Figures.Around(Button, MarkShape.Box, scale);
            check($"a caixa fica em volta do item a {scale}", Near(Figures.Bounds(box), Button.Inset(-6 * scale)));
            check("e fecha", box[0][0] == box[0][^1]);
            var circle = Figures.Around(Button, MarkShape.Circle, scale);
            var round = Figures.Bounds(circle)!.Value;
            // Os quatro cantos do item, com a folga, ficam dentro da elipse.
            check("o círculo não corta o que está escrito", new[] { (Button.X, Button.Y), (Button.MaxX, Button.MaxY) }.All(corner =>
                Math.Pow((corner.Item1 - round.X - round.Width / 2) / (round.Width / 2), 2) + Math.Pow((corner.Item2 - round.Y - round.Height / 2) / (round.Height / 2), 2) < 1));
        }
        check("uma caixa mais fina que o canto", Near(Figures.Bounds(Figures.Of(Of(SketchShape.Box, "", (10, 10), (14, 100)), 1)), new(10, 10, 4, 90)));
        check("o círculo do desenho cabe na área", Near(Figures.Bounds(Figures.Of(Of(SketchShape.Circle, "", (100, 50), (20, 10)), 1)), new(20, 10, 80, 40)));
        check("o texto não tem traço", Figures.Of(Of(SketchShape.Text, "oi", (5, 5)), 1).Count == 0 && Figures.Bounds([]) is null);

        // O último pontinho volta para trás, como num traço feito à mão, e a ponta continua na direção do fim.
        var arrow = Figures.Of(Of(SketchShape.Arrow, "", (0, 0), (100, 0), (203, 0), (200, 0)), 1);
        check("a seta tem o traço e dois lados da ponta", arrow.Count == 3 && arrow[0].Length == 4 && arrow[1][^1] == new Place(200, 0) && arrow[2][^1] == new Place(200, 0));
        check("a ponta aponta para a frente", arrow[1][0].X < 200 && arrow[2][0].X < 200 && Math.Abs(arrow[1][0].Y + arrow[2][0].Y) < 1e-9);
        check("a ponta tem 20", Math.Abs(double.Hypot(arrow[1][0].X - 200, arrow[1][0].Y) - 20) < 1e-9);
        var small = Figures.Of(Of(SketchShape.Arrow, "", (0, 0), (18, 0)), 1);
        check("numa seta curta a ponta encolhe", Math.Abs(double.Hypot(small[1][0].X - 18, small[1][0].Y) - 9) < 1e-9);

        var line = Figures.Of(Of(SketchShape.Line, "", (0, 0), (100, 0), (100, 100)), 1);
        check("meio traço", Figures.Upto(line, 0.5)[0][^1] == new Place(100, 0) && Figures.Upto(line, 0.75)[0][^1] == new Place(100, 50));
        var rest = Figures.After(line, 0.25);
        check("ao se apagar, resta o fim do traço", rest.Count == 1 && rest[0][0] == line[0][^1] && Figures.After(line, 1).Count == 0);
        check("a caneta passa pelo traço, e não pela cabeça da seta", Figures.Route(Of(SketchShape.Arrow, "", (0, 0), (100, 0))) is [{ X: 0 }, { X: 100 }] && Figures.Route(Of(SketchShape.Text, "oi", (0, 0))).Length == 0);
        check("num círculo, ela volta ao começo", Figures.Route(Of(SketchShape.Circle, "", (0, 0), (100, 60))) is var turn && turn.Length > 20 && Math.Abs(turn[0].X - turn[^1].X) < 0.01);
        check("traço nenhum e traço inteiro", Figures.Upto(line, 0).Count == 0 && Figures.Upto(line, 1) == line);
        check("a cabeça da seta vem por último", Figures.Upto(arrow, 0.5).Count == 1);
        check("perto do traço", Figures.Touches(line, new(50, 8.9), 9) && !Figures.Touches(line, new(50, 9.1), 9) && !Figures.Touches(line, new(-10, 0), 9));

        // O que está pintado cobre o traço todo e deixa o meio livre.
        foreach (var lines in new[] { Figures.Of(Of(SketchShape.Circle, "", (0, 0), (900, 600)), 1), Figures.Of(Of(SketchShape.Box, "", (0, 0), (900, 600)), 1), Figures.Of(Of(SketchShape.Line, "", (0, 0), (900, 600)), 1) })
        {
            var pieces = Figures.Pieces(lines, 8, 32).ToArray();
            check("todo ponto do traço está num pedaço", lines.All(points => points.All(point => pieces.Any(piece => piece.Holds(point)))));
            check($"o resto não conta: {pieces.Length} pedaços", pieces.Sum(piece => piece.Width * piece.Height) < 900 * 600 * 0.45 && pieces.All(piece => piece.Width <= 48.01 && piece.Height <= 48.01));
            check("nem é um pedaço por pontinho", pieces.Length < 160);
        }
        check("o meio do círculo é da pessoa", !Figures.Pieces(Figures.Of(Of(SketchShape.Circle, "", (0, 0), (900, 600)), 1), 8, 32).Any(piece => piece.Holds(new(450, 300))));
    }

    private async Task Notes()
    {
        var board = NewBoard();
        var changes = 0;
        board.Changed += () => changes++;
        Area below = new(300, 240, 120, 30);
        await board.Mark(Button, new("1. Clique aqui"), null);
        await board.Mark(below, new("2. Depois aqui", MarkShape.Circle, Rasante.Core.Ink.Blue), null);
        var notes = board.Items.Select(item => item.Note).OfType<Area>().ToArray();
        check("duas marcas com as duas notas", board.Items.Count == 2 && notes.Length == 2 && !notes[0].Intersects(notes[1]) && changes >= 4);
        check("as notas não cobrem os itens", notes.All(note => !note.Intersects(Button) && !note.Intersects(below)));
        check("limpar tira tudo, e só uma vez", board.Clear() && board.Items.Count == 0 && !board.Clear());

        await board.Mark(Button, new("Clique aqui"), null);
        var first = board.Items[0].Note!.Value;
        var circle = Of(SketchShape.Circle, "", (first.X + 40, first.Y - 20), (first.MaxX + 100, first.MaxY + 20));
        var written = board.Items[0].WrittenAt;
        clock += TimeSpan.FromSeconds(1);
        await board.Draw(circle, null);
        check("a nota sai de baixo de um desenho novo", board.Items[0].Note is { } moved && !moved.Intersects(circle.Area) && board.Items[0].WrittenAt > written);
        board.Clear();

        await board.Draw(Of(SketchShape.Text, "Rascunho", (first.X, first.Y)), null);
        await board.Draw(circle, null);
        check("um texto fica onde foi pedido", board.Items[0].Note is { } text && text.X == first.X && text.Y == first.Y);
        board.Clear();
        await board.Draw(Of(SketchShape.Text, "Rascunho", (1870, 1000)), null);
        check("mas não sai da tela", board.Items[0].Note is { MaxX: 1920, MaxY: 1032 });

        Area words = new(425, 190, 300, 60);
        var busy = NewBoard(words);
        await busy.Mark(Button, new("Clique aqui"), null);
        check("a nota desvia do que está escrito", busy.Items[0].Note is { } free && !free.Intersects(words));
        await busy.Draw(Of(SketchShape.Arrow, "Daqui", (900, 500), (1300, 520)), null);
        check("a nota da seta fica junto do começo dela", busy.Items[1].Note is { } start && Math.Abs(start.X + start.Width / 2 - 900) < 120 && Math.Abs(start.Y - 500) < 60);
        await busy.Mark(new(700, 700, 50, 20), default, null);
        check("sem nota, nada é escrito", busy.Items[2].Note is null && busy.Items[2].Frame == new Area(690, 690, 70, 40));

        // Várias marcas de uma vez usam a mesma leitura da tela.
        var reads = 0;
        var shared = NewBoard();
        shared.ReadTexts = () => { reads++; return Task.FromResult<IReadOnlyList<TextLayer>>([]); };
        await shared.Mark(Button, new("a"), null);
        await shared.Mark(below, new("b"), null);
        check("uma leitura para as duas", reads == 1);
        clock += TimeSpan.FromSeconds(2);
        await shared.Mark(new(900, 900, 50, 20), new("c"), null);
        check("e outra depois", reads == 2);

        // A leitura demora, e a marca já saiu quando ela chega.
        TaskCompletionSource<IReadOnlyList<TextLayer>> slow = new();
        var late = NewBoard();
        late.ReadTexts = () => slow.Task;
        await late.Mark(Button, new("a"), null);
        var gone = late.Items[0];
        check("a marca aparece antes da nota", gone.Note is null);
        late.Clear();
        slow.SetResult([]);
        await Task.Delay(20);
        check("uma nota atrasada não volta", gone.Note is null && late.Items.Count == 0);
    }

    private async Task Follows()
    {
        var board = NewBoard();
        Moving item = new(Button);
        await board.Mark(Button, new("Clique aqui"), item.Anchor);
        await board.Draw(Of(SketchShape.Arrow, "Aqui", (100, 100), (290, 210)), item.Anchor);
        var note = board.Items[0].Note!.Value;
        check("parado, nada muda", await Step(board) == false);
        item.Place = new(Button with { Y = Button.Y - 80 });
        check("a página rolou", await Step(board) == true);
        check("a marca foi junto, com a nota", board.Items[0].Area == Button with { Y = 120 } && board.Items[0].Note == note with { Y = note.Y - 80 });
        check("e o desenho também", board.Drawings.Single().Path.SequenceEqual([new Place(100, 20), new Place(290, 130)]));
        check("parou", await Step(board) == false);

        item.Place = new(Button with { Y = -200 }, IsVisible: false);
        await Step(board);
        check("fora da vista, some tudo", board.Items.All(shown => shown.IsHidden) && board.Occupied.Count == 0 && board.Drawings.Count == 0);
        item.Place = new(Button);
        await Step(board);
        check("e volta no lugar", board.Items.All(shown => !shown.IsHidden) && board.Items[0].Area == Button && board.Occupied.Count == 2 && Main.Bounds.Width >= board.Items[0].Note!.Value.MaxX);

        item.Place = new(Button with { Width = 200, Height = 60 });
        await Step(board);
        check("a marca cresce com o item, e o desenho não", board.Items[0].Area is { Width: 200, Height: 60 } && board.Items[1].Area is { Width: 190, Height: 110 });
        item.Place = new(Button with { X = 1790 });
        await Step(board);
        check("na beirada, a nota troca de lado", board.Items[0].Note is { } side && side.MaxX <= 1790 && side.X >= 0);

        // O lugar é lido antes de desenhar: o que rolou enquanto isso também conta.
        var early = NewBoard();
        Moving running = new(Button);
        await early.Draw(Of(SketchShape.Line, "", (300, 200), (400, 200)), running.Anchor);
        running.Place = new(Button with { Y = 150 });
        await Step(early);
        check("rolou logo depois de desenhar", early.Items[0].Area.Y == 150);
    }

    private async Task Leaves()
    {
        var board = NewBoard();
        Moving item = new(Button);
        await board.Mark(Button, default, item.Anchor);
        await board.Draw(Of(SketchShape.Line, "", (0, 0), (50, 50)), item.Anchor);
        item.Place = null;
        for (var turn = 0; turn < 9; turn++) await Step(board);
        check("uma página que se redesenha some por um instante", board.Items.Count == 2);
        item.Place = new(Button);
        await Step(board);
        item.Place = null;
        for (var turn = 0; turn < 9; turn++) await Step(board);
        check("a conta recomeça", board.Items.Count == 2);
        await Step(board);
        check("fechada a janela, a marca sai e o desenho fica", board.Items.Count == 1 && board.Items[0].Mark is null);

        await board.Mark(Button, default, null);
        await Step(board, after: 119);
        check("a marca dura dois minutos", board.Items.Count == 2);
        await Step(board, after: 1.1);
        check("e só ela sai", board.Items.Count == 1 && board.Items[0].Sketch is not null);
        board.Clear();
        check("sem nada, para de acompanhar", await Step(board) is null);
    }

    private async Task Pages()
    {
        var board = NewBoard();
        await board.Mark(Button, default, null);
        await board.Mark(Button, new(shape: MarkShape.Circle), null);
        check("a mesma marca de novo não se empilha", board.Items.Count == 1 && board.Items[0].Mark?.Shape == MarkShape.Circle);
        await board.Draw(Of(SketchShape.Circle, "", (0, 0), (50, 50)), null);
        board.TurnPage();
        check("uma pergunta que não marca nada não apaga o que se está vendo", board.Items.Count == 2);
        await board.Mark(Button with { Y = 300 }, default, null);
        check("a marca nova toma o lugar da antiga, e o desenho fica", board.Items.Select(item => item.Mark is null).SequenceEqual([true, false]));
        board.Clicked(new(10, 10));
        check("clicar no desenho não o tira", board.Items.Count == 2);
        board.Clicked(new(500, 310));
        check("clicar fora não tira a marca", board.Items.Count == 2);
        board.Clicked(new(350, 310));
        check("clicar no item tira a marca", board.Items.Count == 1 && board.Items[0].Mark is null);
        await board.Mark(Button, default, null);
        board.ClearMarks();
        check("Esc tira as marcas e deixa os desenhos", board.Items.Count == 1 && board.Items[0].Sketch is not null);
    }

    private async Task Clears()
    {
        var board = NewBoard();
        await board.Draw(Of(SketchShape.Box, "Nota", (100, 100), (400, 300)), null);
        Place middle = new(250, 200), edge = new(100, 200);
        for (var turn = 0; turn < 12; turn++) await Step(board, middle);
        check("no meio da caixa há o que clicar", board.ClearButton is null);
        for (var turn = 0; turn < 6; turn++) await Step(board, edge);
        check("de passagem pelo traço, ainda não", board.ClearButton is null);
        for (var turn = 0; turn < 4; turn++) await Step(board, new(edge.X + turn % 2, edge.Y));
        check("parado no traço, o botão aparece", board.ClearButton is { Width: 90, Height: 32 });
        var spot = board.ClearButton!.Value;
        check("longe da nota e perto do mouse", !spot.Intersects(board.Items[0].Note!.Value) && Math.Abs(spot.X - 110) < 1);
        await Step(board, new(spot.X + 40, spot.Y + 10));
        check("continua enquanto o mouse vai até ele", board.ClearButton == spot);
        await Step(board, new(900, 900));
        check("e sai quando o mouse vai embora", board.ClearButton is null);
        var note = board.Items[0].Note!.Value;
        for (var turn = 0; turn < 10; turn++) await Step(board, new(note.X + 5, note.Y + 5));
        check("em cima da nota também aparece", board.ClearButton is not null);
        board.Clear();
        check("limpo, o botão sai junto", board.ClearButton is null);
    }

    /// <summary>Numa tela a 200%, tudo tem o dobro dos pixels.</summary>
    private async Task OtherScreen()
    {
        var board = NewBoard();
        Moving item = new(new(2400, 400, 200, 60));
        await board.Mark(item.Place!.Value.Area, new("Aqui"), item.Anchor);
        var shown = board.Items[0];
        check("o zoom da outra tela", shown.Scale == 2 && shown.Outline!.Value.X == 2388 && shown.Note is { Height: 68 } note && note.X == 2612 + 20);
        item.Place = new(new(400, 400, 100, 30));
        await Step(board);
        check("arrastada para a tela principal, a nota muda de tamanho", shown.Scale == 1 && shown.Note is { Height: 34 } small && small.X == 516);
        var nowhere = new Board(() => [], (_, _) => (50, 20), () => clock, (90, 32));
        await nowhere.Mark(Button, new("a"), null);
        check("sem tela nenhuma não quebra", nowhere.Items.Count == 1 && await nowhere.Step(Away) == false);
    }

    private void Captions()
    {
        var room = Main.Room;
        Area drawn = Main.ToRoom(new(1700, 20, 150, 80));
        var free = Rasante.App.Spot.Find(Rasante.App.Spot.Map(room, [], []), room, 200, 60, null, false, false);
        var spot = Rasante.App.Spot.Find(Rasante.App.Spot.Map(room, [], [drawn, new(1500, 0, 420, 200)]), room, 200, 60, null, false, false);
        check("sem desenhos, a legenda fica no canto", free?.Corner == Corner.TopRight);
        check("a legenda desvia de todos os desenhos", spot is { } place && !place.Card.Intersects(drawn) && place.Corner == Corner.TopLeft);
    }

    private void Tips()
    {
        ListeningState on = new(true, MicrophoneStatus.Hearing);
        check("a dica diz o que está sendo vigiado", on.Tip(["o download acabar", "chegar email"]) == "Rasante: Ouvindo. De olho: o download acabar; chegar email. Clique para desligar a escuta.");
        foreach (var length in Enumerable.Range(1, 140))
            foreach (var letter in new[] { "a", "🙂" })
            {
                var tip = on.Tip([string.Concat(Enumerable.Repeat(letter, length))]);
                if (tip.Length > ListeningState.LongestTip || !tip.EndsWith(". Clique para desligar a escuta.") || !System.Text.Encoding.UTF8.GetString(System.Text.Encoding.UTF8.GetBytes(tip)).Equals(tip))
                {
                    check($"a dica com uma meta de {length} letras: {tip}", false);
                    return;
                }
            }
        check("a dica comprida é cortada na meta", true);
    }
}
