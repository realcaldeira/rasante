using System.Text.Json.Nodes;

namespace Rasante.Core.Tests;

/// <summary>Mãos que enxergam e desenham. Cada leitura e cada foto mostram a próxima; a última se repete.</summary>
internal sealed class DrawingHands(Snapshot[] screens, ScreenPhoto[][]? views = null, bool isOpen = true, Pointer? mouse = null, Sketch[]? drawn = null) : IHands
{
    private readonly Lock guard = new();
    private readonly Queue<Snapshot> screens = new(screens);
    private readonly Queue<ScreenPhoto[]> views = new(views ?? []);
    private readonly List<HandAction> performed = [];
    private readonly List<Area> closeUps = [];
    private readonly List<Place> around = [];
    private bool isOpen = isOpen;
    private int looks;

    public static ScreenPhoto View(short mark = 0, int count = 0, bool isCloseUp = false, Area? frame = null) =>
        new([1, 2, 3], 1456, 819, frame ?? new(0, 0, 2912, 1638), [.. Enumerable.Range(0, 100).Select(index => index < count ? mark : (short)0)], isCloseUp);

    public HandAction[] Performed { get { lock (guard) return [.. performed]; } }
    public Area[] CloseUps { get { lock (guard) return [.. closeUps]; } }
    public Place[] Around { get { lock (guard) return [.. around]; } }
    public int Looks { get { lock (guard) return looks; } }

    public Task<string> FrontmostAppId() => Do(() => screens.Peek().AppId);
    public Task<string> WindowTitle() => Task.FromResult("");
    public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Do(() => screens.Count > 1 ? screens.Dequeue() : screens.Peek());
    public Task Perform(HandAction action, CancellationToken cancel = default) => Do(() =>
    {
        if (action is HandAction.Clear && drawn is null) throw new StaleElement();
        performed.Add(action);
        return true;
    });
    public Task<bool> CanSee() => Do(() => isOpen && views.Count > 0);
    public Task AllowSight() => Do(() => isOpen = true);
    public Task<Pointer?> Pointer() => Task.FromResult(mouse);
    public Task<IReadOnlyList<Sketch>> Drawings() => Task.FromResult<IReadOnlyList<Sketch>>(drawn ?? []);
    public Task<IReadOnlyList<ScreenPhoto>> Look(CancellationToken cancel = default) => Do<IReadOnlyList<ScreenPhoto>>(() =>
    {
        if (views.Count == 0) throw new SightRefusedException(SightRefusal.Failed);
        looks++;
        return views.Count > 1 ? views.Dequeue() : views.Peek();
    });
    public Task<ScreenPhoto> LookAround(Place mouse, CancellationToken cancel = default) => Do(() =>
    {
        around.Add(mouse);
        return new ScreenPhoto([9], 640, 440, new(0, 0, 320, 220), [], isCloseUp: true, showsMouse: true);
    });
    public Task<ScreenPhoto> LookAt(Area area, CancellationToken cancel = default) => Do(() =>
    {
        closeUps.Add(area);
        return View(isCloseUp: true, frame: area);
    });

    private Task<T> Do<T>(Func<T> work) => Task.Run(() => { lock (guard) return work(); });
}

public class MarksTests
{
    private sealed class Partner(bool accepts = true) : ICompanion
    {
        public List<string> Questions { get; } = [];
        public int Turns { get; private set; }
        public int Stops { get; private set; }

        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            Questions.Add(question);
            return Task.FromResult(accepts);
        }

        public Task YourTurn()
        {
            Turns++;
            return Task.CompletedTask;
        }

        public Task StopWatching()
        {
            Stops++;
            return Task.CompletedTask;
        }
    }

    private static readonly Snapshot Shop = new("loja", "Loja", elements: [new(1, "button", "Salvar"), new(2, "button", "Continuar")]);
    private static readonly Snapshot Next = new("loja", "Loja", elements: [new(5, "button", "Pagar")]);
    private static readonly ScreenPhoto Whole = DrawingHands.View();

    private static Engine NewEngine(IHands hands, FakeBrain brain, Partner? partner = null) => new(new(["Notas"]), hands, brain, partner ?? new(), TimeSpan.Zero);
    private static FakeBrain Brain(params PlanLine[][] rounds) => new(rounds);
    private static ReflexParser Parser => new([]);
    private static PlanLine Zoom(Area area) => new PlanLine.Zoom(area);
    private static PlanLine Lesson(string note = "") => new PlanLine.YourTurn(new Step.PointRef(1, new(note)));
    private static readonly PlanLine See = new PlanLine.See();

    // O que o modelo escreve.

    [Fact] public void ReadsMarksAndDrawings() => Assert.Equal(
        [
            Do(new Step.PointRef(4, new("Clique aqui", MarkShape.Circle, Ink.Red))),
            Do(new Step.PointAt(new("gráfico", new(0, 0, 1456, 819)), new("As vendas"))),
            Do(new Step.Draw(Sketch.Of(SketchShape.Arrow, [new(1456, 819), new(0, 0), new(728, 819)], Ink.Blue, "Daqui para cá")!)),
            Do(new Step.Draw(Sketch.Of(SketchShape.Text, [new(1456, 819)], note: "Oi")!)),
            Do(new Step.Clear()),
        ],
        new PlanParser(photos: [Whole]).Feed("""
            {"do":"show","name":"Salvar","ref":4,"note":"Clique aqui","shape":"circle","color":"red"}
            {"do":"show","name":"gráfico","at":[0,0,728,409.5],"note":"As vendas"}
            {"do":"draw","shape":"arrow","path":[[728,409.5],[0,0],[364,409.5]],"color":"blue","note":"Daqui para cá"}
            {"do":"draw","shape":"text","path":[[728,409.5]],"note":"Oi"}
            {"do":"clear"}

            """));

    /// <summary>Uma cor que não existe não pode derrubar a resposta.</summary>
    [Theory]
    [InlineData("rosa", "estrela")]
    [InlineData("1", "1")]
    public void AnUnknownColourIsTheUsualOne(string color, string shape) => Assert.Equal([Do(new Step.PointRef(4))],
        new PlanParser().Feed($$"""{"do":"show","name":"Salvar","ref":4,"color":"{{color}}","shape":"{{shape}}"}""" + "\n"));

    [Theory]
    [InlineData("""{"do":"draw","shape":"arrow","path":[[10,10]]}""")]
    [InlineData("""{"do":"draw","shape":"arrow","path":[[10,10],[9000,10]]}""")]
    [InlineData("""{"do":"draw","shape":"text","path":[[10,10]]}""")]
    [InlineData("""{"do":"draw","path":[[10],[20]]}""")]
    [InlineData("""{"do":"zoom","at":[10,10]}""")]
    [InlineData("""{"do":"zoom","at":[10,10,10,300]}""")]
    [InlineData("""{"do":"watch"}""")]
    [InlineData("""{"do":"watch","for":" "}""")]
    public void ADrawingWithoutAPlaceIsNotAPlan(string line) => Assert.Throws<InvalidPlanLineException>(() => new PlanParser(photos: [Whole]).Feed(line + "\n"));

    [Fact] public void ReadsHowToLook()
    {
        Assert.Equal(
            [
                Zoom(new(2912, 0, 200, 100)), new PlanLine.Film(new(4, 1)), new PlanLine.Film(new()),
                new PlanLine.Watch(new("o download terminar", "abre o arquivo")), new PlanLine.YourTurn(new Step.PointRef(4, new("Clique aqui"))),
            ],
            new PlanParser(photos: [Whole, DrawingHands.View(frame: new(2912, 0, 2912, 1638))]).Feed("""
                {"do":"zoom","at":[0,0,100,50],"screen":2}
                {"do":"film","seconds":4,"screen":2}
                {"do":"film"}
                {"do":"watch","for":"o download terminar","then":"abre o arquivo"}
                {"do":"show","name":"Salvar","ref":4,"note":"Clique aqui","wait":true}

                """));
        Assert.Equal(10, new Film(600).Seconds);
    }

    // Sem IA.

    [Theory]
    [InlineData("limpa a tela")]
    [InlineData("Apaga os desenhos.")]
    [InlineData("tira as marcas")]
    [InlineData("limpa as marcações, por favor")]
    public async Task ClearsWithoutTheModel(string said)
    {
        DrawingHands hands = new([Shop], drawn: [Sketch.Of(SketchShape.Line, [new(0, 0), new(9, 9)])!]);
        var brain = Brain([Done()]);
        Assert.Equal(new Outcome.Done(""), await NewEngine(hands, brain).Run(new(said)));
        Assert.Equal([new HandAction.Clear()], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    /// <summary>Sem nada desenhado, "limpa a tela" é um pedido sobre o app da frente.</summary>
    [Fact] public async Task WithNothingDrawnClearingIsForTheApp()
    {
        var brain = Brain([Ignore]);
        Assert.Equal(new Outcome.Ignored(), await NewEngine(new DrawingHands([Shop]), brain).Run(new("limpa a tela")));
        Assert.NotEmpty(brain.Requests);
    }

    [Theory]
    [InlineData("para de olhar")]
    [InlineData("pode parar de olhar")]
    [InlineData("Para de vigiar.")]
    public async Task StopsWatchingWithoutTheModel(string said)
    {
        var (partner, brain) = (new Partner(), Brain([Done()]));
        Assert.Equal(new Outcome.Done(""), await NewEngine(new DrawingHands([Shop]), brain, partner).Run(new(said)));
        Assert.Equal(1, partner.Stops);
        Assert.Empty(brain.Requests);
    }

    [Theory]
    [InlineData("desenha uma seta do nome até o preço", true)]
    [InlineData("circula o total da nota", true)]
    [InlineData("me ensina a criar uma camada", true)]
    [InlineData("o que está acontecendo no vídeo", true)]
    [InlineData("para que lado o quadrado está andando", true)]
    [InlineData("o que está escrito na letra miúda", true)]
    [InlineData("quem está passando na frente do carro", true)]
    [InlineData("eu estou andando na praia", false)]
    [InlineData("abre o vídeo da reunião", false)]
    [InlineData("limpa a tela", false)]
    public void DrawingAndTeachingNeedThePhoto(string said, bool expected) => Assert.Equal(expected, Parser.NeedsEyes(new(said)));

    [Theory]
    [InlineData("o que é isso aqui", true)]
    [InlineData("clica aqui", true)]
    [InlineData("traduz esse parágrafo", true)]
    [InlineData("ela está em casa", false)]
    [InlineData("escreve que isso é meu", false)]
    [InlineData("clica em Salvar", false)]
    public void KnowsWhenTheMousePoints(string said, bool expected) => Assert.Equal(expected, Parser.PointsWithMouse(new(said)));

    // Enxergar melhor.

    [Fact] public async Task ACloseUpGoesWithTheWholeScreen()
    {
        DrawingHands hands = new([Shop], [[Whole]]);
        Area area = new(100, 100, 300, 200);
        var brain = Brain([See], [Zoom(area)], [Done("Vence dia 12.")]);
        Assert.Equal(new Outcome.Done("Vence dia 12."), await NewEngine(hands, brain).Run(new("quando vence a fatura")));
        Assert.Equal([[], [false], [false, true]], brain.Requests.Select(request => request.Photos.Select(photo => photo.IsCloseUp).ToArray()).ToArray());
        Assert.Equal([area], hands.CloseUps);
        Assert.All(brain.Requests, request => Assert.Equal(0, request.Failures));
    }

    public static TheoryData<Area, int> CloseUps => new()
    {
        { new(102, 98, 290, 204), 1 }, { new(180, 160, 60, 20), 0 }, { new(100, 100, 100, 200), 0 }, { new(900, 100, 300, 200), 0 }, { new(900, 900, 300, 200), 0 }, { new(50, 50, 600, 400), 0 },
    };

    [Theory, MemberData(nameof(CloseUps))]
    public async Task TheSameCloseUpIsNotAskedForAgain(Area next, int failures)
    {
        var brain = Brain([Zoom(new(100, 100, 300, 200))], [Zoom(next)], [Done("Vence dia 12.")]);
        Assert.Equal(new Outcome.Done("Vence dia 12."), await NewEngine(new DrawingHands([Shop], [[Whole]]), brain).Run(new("quando vence a fatura da letra miúda")));
        Assert.Equal([0, 0, failures], brain.Requests.Select(request => request.Failures));
        Assert.Equal([false, true], brain.Requests[^1].Photos.Select(photo => photo.IsCloseUp));
    }

    /// <summary>Ele não pode ficar aproximando para sempre.</summary>
    [Fact] public async Task LookingCloserHasALimit()
    {
        var brain = Brain([See], [Zoom(new(0, 0, 50, 50))]);
        Assert.IsType<Outcome.Asked>(await NewEngine(new DrawingHands([Shop], [[Whole]]), brain).Run(new("quando vence a fatura")));
        Assert.True(brain.Requests.Length < 12);
    }

    /// <summary>Sem mudança na tela, não deu certo, mesmo que a foto de perto seja outra.</summary>
    [Fact] public async Task TheCloseUpIsNotComparedWithTheScreen()
    {
        var brain = Brain([Zoom(new(0, 0, 50, 50))], [Do(new Step.ClickAt(new("azul", new(10, 10, 0, 0)))), Done("Cliquei.")]);
        Assert.IsType<Outcome.Asked>(await NewEngine(new DrawingHands([Shop], [[Whole]]), brain).Run(new("clica no círculo azul")));
    }

    [Fact] public async Task FilmsWhatMoves()
    {
        DrawingHands hands = new([Shop], [[Whole], [DrawingHands.View(255, count: 9)]]);
        var brain = Brain([new PlanLine.Film(new(1))], [Done("Um gato pulando.")]);
        Assert.Equal(new Outcome.Done("Um gato pulando."), await NewEngine(hands, brain).Run(new("o que acontece ali")));
        Assert.Equal(2, brain.Requests.Length);
        var request = brain.Requests[^1];
        Assert.Single(request.Photos);
        Assert.Equal(5, request.Frames.Count);
        // Sem saber que o filme já veio, a IA pedia outro, e outro.
        Assert.StartsWith("já filmei", request.History[^1]);
        Assert.Empty(brain.Requests[0].History);
        Assert.All(request.Frames.Zip(request.Frames.Skip(1)), pair => Assert.True(pair.First.Age > pair.Second.Age));
    }

    public static readonly TheoryData<PlanLine> WaysOfLooking = [Zoom(new(0, 0, 9, 9)), new PlanLine.Film(new()), new PlanLine.Watch(new("o download terminar"))];

    /// <summary>Desligada, a visão não tira foto nenhuma, seja qual for o jeito de olhar.</summary>
    [Theory, MemberData(nameof(WaysOfLooking))] public async Task EveryWayOfLookingNeedsLeave(PlanLine line)
    {
        DrawingHands hands = new([Shop], [[Whole]], isOpen: false);
        Partner partner = new(accepts: false);
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, Brain([line]), partner).Run(new("vê isso para mim")));
        Assert.Equal(0, hands.Looks);
        Assert.Single(partner.Questions);
    }

    [Fact] public async Task TheMouseSaysWhatIsMeant()
    {
        Pointer mouse = new(new(200, 100), 1);
        async Task<BrainRequest> Asked(DrawingHands hands, string said)
        {
            var brain = Brain([Done("Ok.")]);
            await NewEngine(hands, brain).Run(new(said));
            return brain.Requests[0];
        }
        Assert.Equal(mouse, (await Asked(new([Shop], mouse: mouse), "o que é isso aqui")).Pointer);
        Assert.Null((await Asked(new([Shop], mouse: mouse), "grava o rascunho")).Pointer);
        // O que não está escrito em lugar nenhum só se sabe olhando.
        Assert.Equal([false, true], (await Asked(new([Shop], [[Whole]], mouse: new(new(200, 100))), "o que é isso aqui")).Photos.Select(photo => photo.IsCloseUp));
    }

    /// <summary>Só o número do ponto não basta para o modelo achar o que está embaixo do mouse: vai também uma foto de perto dali.</summary>
    [Fact] public async Task WhatIsUnderTheMouseIsSeenUpClose()
    {
        DrawingHands hands = new([Shop], [[Whole]], mouse: new(new(1000, 800)));
        var brain = Brain([Done("Verde.")]);
        await NewEngine(hands, brain).Run(new("que cor é essa aqui"));
        Assert.Equal([new(1000, 800)], hands.Around);
        Assert.Empty(hands.CloseUps);
        Assert.Equal([false, true], brain.Requests[0].Photos.Select(photo => photo.IsCloseUp));
    }

    /// <summary>O reconhecedor devolveu "dizem é uma seta" para "desenha uma seta".</summary>
    [Theory]
    [InlineData("Dizem é uma seta do nome até o preço", "Desenha uma seta do nome até o preço")]
    [InlineData("Dizerem é uma seta até ali", "Desenha uma seta até ali")]
    [InlineData("Dizem que é uma pena", "Dizem que é uma pena")]
    [InlineData("Dizem é uma loja boa", "Dizem é uma loja boa")]
    [InlineData("dizer um círculo no total", "Desenha um círculo no total")]
    [InlineData("dizem e\u0301 um ci\u0301rculo no total", "Desenha um ci\u0301rculo no total")]
    public void HearsDraw(string heard, string meant) => Assert.Equal(meant, new Heard(heard).Readings[0].Text);

    /// <summary>Lido como passado, o pedido parecia já feito, e o nome ficava sem preencher.</summary>
    [Theory]
    [InlineData("Preenchi o nome com João Souza A cidade com Recife", "Preenche o nome com João Souza A cidade com Recife")]
    [InlineData("preenchi a cidade com Natal", "Preenche a cidade com Natal")]
    [InlineData("Preenchi o formulário ontem", "Preenchi o formulário ontem")]
    [InlineData("Eu preenchi o nome com João", "Eu preenchi o nome com João")]
    public void FillingIsAnOrderAndNotThePast(string heard, string meant) => Assert.Equal(meant, new Heard(heard).Readings[0].Text);

    // A aula.

    [Fact] public async Task WaitsForThePersonAndGoesOn()
    {
        DrawingHands hands = new([Shop, Shop, Shop, Next]);
        var (partner, brain) = (new Partner(), Brain([Lesson("Clique aqui")], [Done("É isso.")]));
        Assert.Equal(new Outcome.Done("É isso."), await NewEngine(hands, brain, partner).Run(new("me ajuda a pagar")));
        Assert.Equal([new HandAction.Point(1, new("Clique aqui"))], hands.Performed);
        Assert.Equal(1, partner.Turns);
        Assert.Equal(Next, brain.Requests[^1].Snapshot);
        Assert.Contains("a tela mudou", brain.Requests[^1].History[^1]);
        Assert.All(brain.Requests, request => Assert.Equal(0, request.Failures));
    }

    /// <summary>Com a frase ainda no meio, ninguém começa a aula.</summary>
    [Fact] public async Task ALessonWaitsForTheWholeSentence()
    {
        DrawingHands hands = new([Shop]);
        var brain = Brain([Lesson()]);
        var start = NewEngine(hands, brain).HeadStartOn(new("me guia até a compra, clica em Salvar e rola para baixo"));
        Assert.NotNull(start);
        await start.Finished();
        Assert.Empty(brain.Requests);
        Assert.Empty(hands.Performed);
    }

    [Fact] public async Task WhatIsSaidDuringALessonEndsTheWait()
    {
        DrawingHands hands = new([Shop]);
        var (followUps, brain) = (new FollowUps(), Brain([Lesson()], [Done("Tudo bem.")]));
        var work = NewEngine(hands, brain).Run(new("me ajuda a pagar"), followUps: followUps);
        await WaitUntil(() => hands.Performed.Length == 1);
        followUps.Add(new("já fiz isso"));
        Assert.Equal(new Outcome.Done("Tudo bem."), await work);
        Assert.Equal(["já fiz isso"], brain.Requests[^1].Later);
    }

    [Theory]
    [InlineData("não achei esse botão")]
    [InlineData("qual deles?")]
    [InlineData("já fiz isso")]
    public async Task SpeakingIsNotDoingTheLesson(string said)
    {
        DrawingHands hands = new([Shop]);
        var (followUps, brain) = (new FollowUps(), Brain([Lesson()], [Done("Tudo bem.")]));
        var work = NewEngine(hands, brain).Run(new("me ensina a pagar"), followUps: followUps);
        await WaitUntil(() => hands.Performed.Length == 1);
        followUps.Add(new(said));
        await work;
        var last = brain.Requests[^1];
        Assert.Equal(Shop, last.Snapshot);
        Assert.Equal([said], last.Later);
        Assert.DoesNotContain(last.History, line => line.Contains("a tela mudou", StringComparison.Ordinal));
    }

    [Fact] public async Task MarkingDoesNotMoveTheScreen()
    {
        var brain = Brain([Do(new Step.PointRef(1)), Do(new Step.Draw(Line)), Look], [Done("Mostrei.")]);
        Assert.Equal(new Outcome.Done("Mostrei."), await NewEngine(new DrawingHands([Shop]), brain).Run(new("mostra o que o primeiro faz")));
        Assert.Equal(2, brain.Requests.Length);
        var second = brain.Requests[^1];
        Assert.Equal(["mostrar “Salvar”", "desenhar"], second.History);
        Assert.False(second.IsInDoubt);
        Assert.Equal(0, second.Screens);
    }

    private static readonly Sketch Line = Sketch.Of(SketchShape.Line, [new(0, 0), new(9, 9)])!;
    public static readonly TheoryData<Step> WaysToMark = [new Step.PointRef(1), new Step.PointAt(new("gráfico", new(0, 0, 100, 50))), new Step.Draw(Line), new Step.Clear()];

    [Theory, MemberData(nameof(WaysToMark))]
    public async Task NoWayOfMarkingMovesTheScreen(Step step)
    {
        var brain = Brain([Do(step), Look], [Done("Mostrei.")]);
        await NewEngine(new DrawingHands([Shop], drawn: [Line]), brain).Run(new("mostra o que o primeiro faz"));
        Assert.Equal(2, brain.Requests.Length);
        var second = brain.Requests[^1];
        Assert.Single(second.History);
        Assert.False(second.IsInDoubt);
        Assert.Equal(0, second.Screens);
    }

    public static readonly TheoryData<Step[]> ClicksAmongMarks = new(new Step[] { new Step.ClickRef(1), new Step.PointRef(2) }, new Step[] { new Step.PointRef(2), new Step.ClickRef(1) }, new Step[] { new Step.Scroll(ScrollDirection.Down), new Step.PointRef(2) });

    [Theory, MemberData(nameof(ClicksAmongMarks))]
    public async Task AClickAmongTheMarksStillCounts(Step[] steps)
    {
        var brain = Brain([.. steps.Select(Do), Look], [Done("Mostrei.")]);
        await NewEngine(new DrawingHands([Shop]), brain).Run(new("mostra o que o primeiro faz"));
        Assert.Equal(2, brain.Requests.Length);
        var second = brain.Requests[^1];
        Assert.StartsWith("a tela não mudou", second.History[^1]);
        Assert.True(second.IsInDoubt);
        Assert.Equal(1, second.Screens);
    }

    public static readonly TheoryData<PlanLine, int> AfterTheMark = new()
    {
        { new PlanLine.YourTurn(new Step.PointRef(2)), 3 },
        { new PlanLine.Seek(ScrollDirection.Down, ["Pagar"]), 3 },
        { new PlanLine.Tour(["Continuar"]), 2 },
    };

    [Theory, MemberData(nameof(AfterTheMark))]
    public async Task WhatComesAfterTheMarkCounts(PlanLine line, int looks)
    {
        var brain = Brain([Do(new Step.PointRef(1)), line], [Done("É isso.")]);
        await NewEngine(new DrawingHands([.. Enumerable.Repeat(Shop, looks), Next]), brain).Run(new("me ensina a pagar"));
        Assert.Equal(1, brain.Requests[^1].Screens);
    }

    public static readonly TheoryData<PlanLine> Looks = new(See, Zoom(new(0, 0, 50, 50)), new PlanLine.Film(new(1)), Ask("Qual deles?"));

    [Theory, MemberData(nameof(Looks))]
    public async Task ALookAfterTheMarkDoesNotSpeakOfTheScreen(PlanLine line)
    {
        var brain = Brain([Do(new Step.PointRef(1)), line], [Done("Mostrei.")]);
        await NewEngine(new DrawingHands([Shop], [[Whole]]), brain).Run(new("mostra o que o primeiro faz"));
        Assert.Equal(2, brain.Requests.Length);
        Assert.DoesNotContain(brain.Requests[^1].History, done => done.StartsWith("a tela não mudou", StringComparison.Ordinal));
    }

    [Theory, MemberData(nameof(Looks))]
    public async Task ALookAfterAClickStillSpeaksOfTheScreen(PlanLine line)
    {
        var brain = Brain([Do(new Step.ClickRef(1)), Do(new Step.PointRef(2)), line], [Done("Mostrei.")]);
        await NewEngine(new DrawingHands([Shop], [[Whole]]), brain).Run(new("clica no primeiro e mostra o que o segundo faz"));
        Assert.Equal(2, brain.Requests.Length);
        Assert.Contains(brain.Requests[^1].History, done => done.StartsWith("a tela não mudou", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("mostra os dois botões e escreve do lado o que cada um faz", "mostra os dois botões e escreve do lado o que cada")]
    [InlineData("circula o primeiro e o segundo e depois desenha uma linha", "circula o primeiro e o segundo e depois desenha")]
    public async Task AMarkWaitsForTheWholeSentence(string said, string half)
    {
        var brain = Brain([Do(new Step.PointRef(1, new("guarda"))), Do(new Step.PointRef(2, new("segue"))), Done("Pronto.")]);
        DrawingHands hands = new([Shop]);
        var engine = NewEngine(hands, brain);
        var start = engine.HeadStartOn(new(half));
        if (start is not null) await start.Finished();
        Assert.Empty(hands.Performed);
        Assert.Empty(brain.Requests);
        Assert.Equal(new Outcome.Done("Pronto."), await engine.Run(new(said), start));
        Assert.Empty(Assert.Single(brain.Requests).History);
        Assert.Equal([new HandAction.Point(1, new("guarda")), new HandAction.Point(2, new("segue"))], hands.Performed);
    }

    [Theory]
    [InlineData("mostra os dois botões e escreve do lado", "amostra os dois botões e escreve do lado")]
    [InlineData("amostra os dois botões e escreve do lado", "mostra os dois botões e escreve do lado")]
    public async Task AMarkHeardInOnlyOneOfTheReadingsWaitsToo(string sentence, string dictation)
    {
        var brain = Brain([Do(new Step.PointRef(1)), Done("Pronto.")]);
        var start = NewEngine(new DrawingHands([Shop]), brain).HeadStartOn(new(new Reading(sentence), new Reading(dictation)));
        if (start is not null) await start.Finished();
        Assert.Empty(brain.Requests);
    }

    [Theory]
    [InlineData("mostra onde eu pago", true)]
    [InlineData("quando a compra chegar, clica nela", true)]
    [InlineData("assim que a compra chegar, clica nela", true)]
    [InlineData("vê quando vence a conta da Ana", false)]
    [InlineData("vê se a compra é assim que ela pediu", false)]
    public void AskingToShowOrToWatch(string said, bool isAsking) => Assert.Equal(isAsking, Showing.SpeaksOfShowing(said));

    // O que vai para o modelo.

    [Fact] public void TellsTheModelWhatItNeedsToSee()
    {
        BrainRequest request = new("o que é isso", Shop, [], photos: [Whole, DrawingHands.View(isCloseUp: true, frame: new(0, 0, 50, 50))], frames: [new(Whole, 2.4)],
            pointer: new(new(200, 100), 2), drawn: [Sketch.Of(SketchShape.Arrow, [new(20, 20), new(200, 100)], Ink.Blue, "Aqui")!]);
        using var message = ClaudeBrain.UrlRequest(request, new Credential.ApiKey("chave"));
        var content = JsonNode.Parse(message.Content!.ReadAsStream())!["messages"]![0]!["content"]!.AsArray();
        string[] texts = [.. content.Select(part => (string?)part!["text"]).OfType<string>()];
        Assert.Equal(3, content.Count(part => (string)part!["type"]! == "image"));
        Assert.Contains("2.4 seconds ago:", texts);
        Assert.Contains(texts, text => text.StartsWith("Screen 2, the close-up you asked for, as sharp as it gets,", StringComparison.Ordinal));
        Assert.Contains("""over 2 button "Continuar", at [100,50] of screen 1""", texts[^1]);
        Assert.Contains("""arrow blue "Aqui" [[10,10],[100,50]] on screen 1""", texts[^1]);
    }

    [Fact] public async Task SaysWhereTheMouseIsInTheCloseUp()
    {
        BrainRequest request = new("que cor é essa", Shop, [], photos: [Whole, await new DrawingHands([Shop]).LookAround(new(0, 0))], pointer: new(new(200, 100)));
        using var message = ClaudeBrain.UrlRequest(request, new Credential.ApiKey("chave"));
        var body = await message.Content!.ReadAsStringAsync();
        Assert.Contains("at [100,50] of screen 1, inside the magenta ring drawn on screen 2", body);
        Assert.Contains("Screen 2, a close-up of a part of the other,", body);
    }

    /// <summary>Vigiando, a resposta é um sim ou não, e não uma frase para interpretar.</summary>
    [Fact] public void AWatchIsAnsweredWithYesOrNo()
    {
        PlanParser parser = new();
        Assert.Equal([Ignore], parser.Feed("""{"do":"check","seen":"Preparando…","happened":false,"text":"Ainda não."}""" + "\n"));
        Assert.Equal([Done("Ficou pronto.")], parser.Feed("""{"do":"check","seen":"PRONTO","happened":true,"text":"Ficou pronto."}""" + "\n"));
        Assert.Throws<InvalidPlanLineException>(() => parser.Feed("""{"do":"check","seen":"PRONTO"}""" + "\n"));
        using var message = ClaudeBrain.UrlRequest(new("o download terminar", new("", ""), [], photos: [Whole], watching: new("o download terminar")), new Credential.ApiKey("chave"));
        var body = JsonNode.Parse(message.Content!.ReadAsStream())!;
        var system = Assert.Single(body["system"]!.AsArray())!;
        Assert.Contains("happened", (string)system["text"]!);
        Assert.DoesNotContain("You operate", body.ToJsonString());
        // Curta assim, ela nem cabe no cache.
        Assert.Null(system["cache_control"]);
        Assert.Equal(["text", "image", "text"], body["messages"]![0]!["content"]!.AsArray().Select(part => (string)part!["type"]!));
    }

    /// <summary>Juntas em todo pedido, as instruções de mostrar e desenhar faziam "marca como urgente" virar um contorno na tela.</summary>
    [Theory]
    [InlineData("marca como urgente todos os clientes de Recife", false)]
    [InlineData("copia o telefone do Bruno para a observação da Carla", false)]
    [InlineData("coloca Ana Lima no nome", false)]
    [InlineData("monta um pedido de dois bonés para Ana", false)]
    [InlineData("responde as mensagens que pedem orçamento", false)]
    [InlineData("mostra os três botões e escreve do lado o que cada um faz", true)]
    [InlineData("me ensina a salvar", true)]
    [InlineData("desenha uma seta até o total", true)]
    [InlineData("circula o total", true)]
    [InlineData("me avisa se chegar mensagem", true)]
    [InlineData("quando o download terminar abre o arquivo", true)]
    [InlineData("assim que aparecer pronto clica em salvar", true)]
    [InlineData("me guia passo a passo", true)]
    public void ExplainsDrawingOnlyWhenAsked(string said, bool expected)
    {
        static bool Explains(BrainRequest request)
        {
            using var message = ClaudeBrain.UrlRequest(request, new Credential.ApiKey("chave"));
            var system = JsonNode.Parse(message.Content!.ReadAsStream())!["system"]!.AsArray();
            Assert.All(system.Take(1), Kept);
            Assert.StartsWith(ClaudeBrain.Instructions, (string)system[0]!["text"]!);
            var shown = system.Where(part => ((string)part!["text"]!).Contains("draws over the screen")).ToArray();
            Assert.All(shown, Kept);
            return shown.Length > 0;
        }
        static void Kept(JsonNode? part) => Assert.Equal("ephemeral", (string)part!["cache_control"]!["type"]!);
        Assert.Equal(expected, Explains(new(said, Shop, [])));
        Assert.Equal(expected, Explains(new("clica em salvar", Shop, [], later: [said])));
        Assert.True(Explains(new(said, Shop, [], photos: [Whole])));
        Assert.True(Explains(new(said, Shop, [], pointer: new(new(0, 0)))));
    }

    [Fact] public void APlaceBecomesAPixelAndBack()
    {
        var second = DrawingHands.View(frame: new(2912, -200, 1456, 819));
        Assert.Equal(new Place(88, 200), second.PixelOf(new(3000, 0)));
        Assert.Null(second.PixelOf(new(0, 0)));
    }

    /// <summary>Letra miúda só se lê com todos os pontos que a tela tem.</summary>
    [Fact] public void TheCloseUpHasEveryPointOfTheScreen()
    {
        Assert.Equal((800, 600), ScreenPhoto.CloseUpSize(400, 300, 2));
        Assert.InRange(ScreenPhoto.CloseUpSize(2000, 100, 2).Width, 1, 2576);
        var (width, height) = ScreenPhoto.CloseUpSize(2560, 1440, 2);
        Assert.InRange((width + 27) / 28 * ((height + 27) / 28), 1, 4784);
    }

    // Onde escrever.

    [Fact] public void TheNoteGoesWhereNothingIsWritten()
    {
        Area screen = new(0, 0, 1000, 800), item = new(400, 300, 100, 40);
        Area Beside(Area area, params Area[] texts) => NotePlace.Beside(area, 150, 30, screen, note => texts.Count(note.Intersects));
        Assert.Equal(new(510, 305, 150, 30), Beside(item));
        Assert.Equal(new(240, 305, 150, 30), Beside(item, new Area(520, 300, 50, 40)));
        // Com os quatro lados cobertos, desliza por um deles até achar espaço.
        Area[] around = [new(200, 260, 190, 700), new(505, 280, 400, 60), new(400, 200, 100, 90), new(400, 345, 100, 90)];
        Assert.Equal(new(510, 350, 150, 30), Beside(item, around));
        // Encostado na borda, vai para o outro lado. Grande demais, fica por dentro.
        Assert.True(Beside(new(880, 300, 100, 40)).MaxX <= 880);
        Assert.True(screen.Contains(Beside(screen)));
        Assert.All((Area[])[new(0, 0, 990, 20), new(0, 780, 990, 20)], area => Assert.True(screen.Contains(Beside(area)) && !Beside(area).Intersects(area)));
        // Numa tela ampliada, a distância até o item cresce junto.
        Assert.Equal(520, NotePlace.Beside(item, 150, 30, screen, _ => 0, scale: 2).X);
    }

    /// <summary>Duas marcas iguais são a mesma, e uma nota comprida não corta um emoji ao meio.</summary>
    [Fact] public void MarksAreComparedByWhatTheyShow()
    {
        Assert.Equal(default, new Mark(""));
        Assert.Equal(new Step.PointRef(1), new Step.PointRef(1, new()));
        Assert.EndsWith("👍🏽", new Mark(new string('a', 119) + "👍🏽b").Note);
        Assert.Equal(Sketch.Of(SketchShape.Line, [new(0, 0), new(1, 1)]), Sketch.Of(SketchShape.Line, [new(0, 0), new(1, 1)]));
        Assert.NotEqual(Sketch.Of(SketchShape.Line, [new(0, 0), new(1, 1)]), Sketch.Of(SketchShape.Line, [new(0, 0), new(1, 2)]));
    }
}
