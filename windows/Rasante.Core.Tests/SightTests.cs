using System.Text.Json.Nodes;

namespace Rasante.Core.Tests;

public class SightTests
{
    private static ScreenPhoto Photo(short mark = 0, int count = 0, Area? frame = null) =>
        new([1, 2, 3], 1456, 819, frame ?? new(0, 0, 2560, 1440), [.. Enumerable.Range(0, 100).Select(index => index < count ? mark : (short)0)]);

    /// <summary>Mãos que enxergam. Cada olhada mostra a próxima foto; a última se repete.</summary>
    private sealed class SeeingHands(Snapshot screen, ScreenPhoto[][] views, SightRefusal? problem = null, string under = "", bool isOpen = true, Snapshot? after = null) : IHands
    {
        private readonly Queue<ScreenPhoto[]> views = new(views);
        private bool isOpen = isOpen;
        public List<HandAction> Performed { get; } = [];
        public int Looks { get; private set; }
        public string Under { get; set; } = under;
        public Func<Spot, Spot> Found { get; init; } = spot => spot;
        public Func<int, ScreenPhoto>? CloseUp { get; init; }

        public Task<(Spot Spot, ScreenPhoto? Region)> Inspect(Spot spot, CancellationToken cancel = default) => Task.FromResult((Found(spot), CloseUp?.Invoke(Performed.Count)));
        public Task<ScreenPhoto> LookAt(Area area, CancellationToken cancel = default) => Task.FromResult(CloseUp?.Invoke(Performed.Count) ?? throw new SightRefusedException(SightRefusal.Failed));

        public Task<string> FrontmostAppId() => Task.FromResult(screen.AppId);
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Performed.Count > 0 ? after ?? screen : screen);
        public Task<Snapshot?> Peek(CancellationToken cancel = default) => Task.FromResult(after);
        public Task<bool> CanSee() => Task.FromResult(isOpen);
        public Task<string> NameAt(Place place) => Task.FromResult(Under);

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            Performed.Add(action);
            return Task.CompletedTask;
        }

        public Task AllowSight()
        {
            isOpen = true;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ScreenPhoto>> Look(CancellationToken cancel = default)
        {
            if (problem is { } reason) throw new SightRefusedException(reason);
            Looks++;
            return Task.FromResult<IReadOnlyList<ScreenPhoto>>(views.Count > 1 ? views.Dequeue() : views.Peek());
        }
    }

    private sealed class Notes(bool accepts = true) : ICompanion
    {
        public List<string> Questions { get; } = [];
        public int Signs { get; private set; }
        public Action OnQuestion { get; init; } = () => { };

        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            Questions.Add(question);
            OnQuestion();
            return Task.FromResult(accepts);
        }

        public Task Saw()
        {
            Signs++;
            return Task.CompletedTask;
        }
    }

    private static readonly Snapshot Shop = new("loja", "Loja", elements: [new(1, "button", "Salvar")]);
    private static readonly Spot Circle = new("círculo azul", new(100, 200, 0, 0));
    private static readonly PlanLine See = new PlanLine.See();

    private static Engine NewEngine(IHands hands, IBrain brain, Notes? notes = null, TimeSpan patience = default) => new(new(["Notas"]), hands, brain, notes ?? new(), patience);
    private static FakeBrain Brain(params PlanLine[][] rounds) => new(rounds);
    private static int[] PhotosIn(FakeBrain brain) => [.. brain.Requests.Select(request => request.Photos.Count)];
    private static int[] FailuresIn(FakeBrain brain) => [.. brain.Requests.Select(request => request.Failures)];

    // A foto.

    [Theory]
    [InlineData(2560, 1440, 1456, 819)]
    [InlineData(1440, 900, 1440, 900)]
    [InlineData(5120, 1440, 2576, 725)]
    [InlineData(1080, 1920, 819, 1456)]
    public void ThePhotoFitsTheModelWithoutBeingShrunkThere(double screenWidth, double screenHeight, int width, int height) =>
        Assert.Equal((width, height), ScreenPhoto.SizeFor(screenWidth, screenHeight));

    [Fact] public void AHugeSquareScreenStillFits()
    {
        var (width, height) = ScreenPhoto.SizeFor(6000, 6000);
        Assert.True((width + 27) / 28 * ((height + 27) / 28) <= 4784);
        Assert.True(width > 1800);
    }

    [Fact] public void APlaceInThePhotoBecomesAPlaceOnTheRightScreen()
    {
        var second = Photo(frame: new(2560, -200, 1280, 720));
        Assert.Equal(new Place(3200, 160), second.PlaceOf(728, 409.5));
        // Um pouco fora da borda é a borda, sem passar para a tela ao lado. Longe dela, o modelo se perdeu.
        Assert.Equal(new Place(3839, -200), second.PlaceOf(1460, 0));
        Assert.Null(second.PlaceOf(1800, 0));
        Assert.Null(second.PlaceOf(double.NaN, 0));
    }

    [Fact] public void ABlinkingCaretIsNotAChange()
    {
        Assert.False(Photo().HasChanged(Photo(255, count: 3)));
        Assert.False(Photo().HasChanged(Photo(8, count: 90)));
        Assert.True(Photo().HasChanged(Photo(255, count: 6)));
        // O que o próprio app desenhou não conta.
        Assert.False(Photo().HasChanged(Photo(ScreenPhoto.Own, count: 50)));
    }

    // Quando olhar.

    [Theory]
    [InlineData("clica no círculo azul", true)]
    [InlineData("abre aquele ícone verde", true)]
    [InlineData("o que diz esse gráfico", true)]
    [InlineData("onde fica a engrenagem", true)]
    [InlineData("arrasta o relatório para a pasta Vendas", true)]
    [InlineData("arraste a bolinha verde até a azul", true)]
    // É assim que "quantos círculos" chega muitas vezes do ouvido.
    [InlineData("quando os círculos aparecem na tela", true)]
    [InlineData("quando a foto chegar eu te conto", false)]
    [InlineData("clica em Salvar", false)]
    [InlineData("preenche o nome com Rosa", false)]
    [InlineData("escreve que a blusa é azul", false)]
    [InlineData("comprei uma blusa azul ontem com a Ana", false)]
    [InlineData("rola para baixo", false)]
    public void OnlyWhatHasToBeSeenAsksForAPhoto(string said, bool expected) => Assert.Equal(expected, new ReflexParser([]).NeedsEyes(new(said)));

    // O que o modelo responde.

    [Fact] public void ReadsPlacesInThePhoto()
    {
        var parser = new PlanParser([new(12, "text", "foto.png")], [Photo(), Photo(frame: new(2560, 0, 2560, 1440))]);
        PlanLine[] expected =
        [
            See, Do(new Step.ClickAt(new("círculo azul", new(1280, 720, 0, 0)))),
            Do(new Step.ClickAt(new("pasta verde", new(3840, 720, 0, 0), MouseClick.Double))),
            Do(new Step.PointAt(new("gráfico", new(0, 0, 1280, 720)))),
            Do(new Step.ClickAt(new("pasta verde", new(1280, 720, 0, 0), MouseClick.Right))),
            Do(new Step.ClickRef(12, MouseClick.Double)), Do(new Step.ClickRef(12, MouseClick.Right)),
            Do(new Step.ClickAt(new("pasta azul", new(1280, 720, 0, 0), MouseClick.Double))),
            Do(new Step.Drag(new("foto", new(1280, 720, 0, 0)), new("pasta verde", new(0, 0, 0, 0)))),
        ];
        Assert.Equal(expected, parser.Feed("""
            {"do":"see"}
            {"do":"click","name":"círculo azul","at":[728,409.5]}
            {"do":"click","name":"pasta verde","at":[728,409.5],"screen":2,"double":true}
            {"do":"show","name":"gráfico","at":[0,0,728,409.5]}
            {"do":"click","name":"pasta verde","at":[728,409.5],"right":true}
            {"do":"click","name":"foto.png","ref":12,"double":true}
            {"do":"click","name":"foto.png","ref":12,"right":true}
            {"do":"double","name":"pasta azul","at":[728,409.5]}
            {"do":"drag","name":"foto","at":[728,409.5],"to":[0,0],"onto":"pasta verde"}

            """));
    }

    [Theory]
    [InlineData("""{"do":"drag","name":"x","at":[10,10]}""")]
    [InlineData("""{"do":"drag","name":"x","at":[10,10],"to":[9000,10]}""")]
    [InlineData("""{"do":"click","name":"x","at":[9000,10]}""")]
    [InlineData("""{"do":"click","name":"x","at":[10]}""")]
    [InlineData("""{"do":"click","name":"x","at":[10,10],"screen":3}""")]
    [InlineData("""{"do":"click","name":"x","at":[10,10],"screen":-2147483648}""")]
    [InlineData("""{"do":"click","name":"x","at":["10",10]}""")]
    [InlineData("""{"do":"click","name":"x","at":[10,10],"double":"sim"}""")]
    public void APlaceOutsideThePhotosIsNotAPlan(string line) =>
        Assert.Throws<InvalidPlanLineException>(() => new PlanParser(photos: [Photo()]).Feed(line + "\n"));

    // O pedido ao modelo.

    private static (string System, JsonArray Content) Body(params ScreenPhoto[] photos)
    {
        using var message = ClaudeBrain.UrlRequest(new("clica no azul", Shop, [], photos: photos), new Credential.ApiKey("chave"));
        var body = JsonNode.Parse(message.Content!.ReadAsStream())!;
        return ((string)body["system"]![0]!["text"]!, body["messages"]![0]!["content"]!.AsArray());
    }

    [Fact] public void PhotosGoBeforeTheTextAndOnlyWhenThereAreAny()
    {
        static string[] Kinds(JsonArray content) => [.. content.Select(part => (string)part!["type"]!)];
        var (blindSystem, blind) = Body();
        Assert.Equal(["text", "text"], Kinds(blind));
        Assert.DoesNotContain("pictures above", blind.ToJsonString());
        var (system, seeing) = Body(Photo(), Photo());
        // As mesmas instruções nos dois casos: elas ficam guardadas do lado do modelo, e assim a resposta começa antes.
        Assert.Equal(blindSystem, system);
        Assert.Contains("\"see\"", system);
        // No ensaio, ele pedia a foto que já tinha recebido.
        Assert.Contains("pictures above", (string)seeing[^1]!["text"]!);
        Assert.Equal(["text", "image", "text", "image", "text", "text"], Kinds(seeing));
        Assert.Equal("Screen 1, 1456x819 pixels:", (string)seeing[0]!["text"]!);
        Assert.Equal("Screen 2, 1456x819 pixels:", (string)seeing[2]!["text"]!);
        Assert.Equal("""{"data":"AQID","media_type":"image/jpeg","type":"base64"}""", seeing[1]!["source"]!.ToJsonString());
        Assert.Equal("""{"oversized_image":"error"}""", seeing[1]!["transformations"]!.ToJsonString());
    }

    // O motor.

    [Fact] public async Task AVisualRequestGoesWithThePhotoAtOnce()
    {
        SeeingHands hands = new(Shop, [[Photo()], [Photo(255, count: 50)]]);
        var (notes, brain) = (new Notes(), Brain([Do(new Step.ClickAt(Circle)), Done("Cliquei.")]));
        Assert.Equal(new Outcome.Done("Cliquei."), await NewEngine(hands, brain, notes).Run(new("clica no círculo azul")));
        Assert.Equal([1], PhotosIn(brain));
        Assert.Equal([new HandAction.ClickAt(new(100, 200), MouseClick.Single)], hands.Performed);
        Assert.Equal(1, notes.Signs);
    }

    [Fact] public async Task AClickThatThePhotoShowedToWorkIsNotCheckedAgain()
    {
        SeeingHands hands = new(Shop, [[Photo()], [Photo(255, count: 50)]], after: new(Shop.AppId, Shop.AppName, elements: [new(9, "button", "Carrinho")]));
        var brain = Brain([Do(new Step.ClickAt(Circle)), Done("Cliquei e abriu o carrinho.")]);
        Assert.Equal(new Outcome.Done("Cliquei e abriu o carrinho."), await NewEngine(hands, brain).Run(new("clica no círculo azul")));
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task AnOrdinaryRequestTakesNoPhoto()
    {
        SeeingHands hands = new(Shop, [[Photo()]]);
        var notes = new Notes();
        await NewEngine(hands, Brain([Do(new Step.ClickRef(1)), Done("Salvo.")]), notes).Run(new("grava o rascunho"));
        Assert.Equal((0, 0), (hands.Looks, notes.Signs));
    }

    [Fact] public async Task TheModelCanAskToSee()
    {
        var brain = Brain([See], [Done("É o boné.")]);
        Assert.Equal(new Outcome.Done("É o boné."), await NewEngine(new SeeingHands(Shop, [[Photo()]]), brain).Run(new("qual desses é mais em conta")));
        Assert.Equal([0, 1], PhotosIn(brain));
        Assert.Equal([0, 0], FailuresIn(brain));
        Assert.Empty(brain.Requests[1].History);
    }

    /// <summary>Na medição, um pedido de texto tirou 16 fotos à toa: depois da primeira, todas as telas iam com foto.</summary>
    [Fact] public async Task OnePhotoDoesNotBringOthers()
    {
        var reading = Brain([See], [Do(new Step.Key("space")), Look], [Done("Pronto.")]);
        await NewEngine(new SeeingHands(Shop, [[Photo()], [Photo(255, count: 50)]]), reading).Run(new("vê quem deve mais"));
        Assert.Equal([0, 1, 0], PhotosIn(reading));
        // Clicando pela foto, a tela seguinte também precisa ser vista.
        var clicking = Brain([See], [Do(new Step.ClickAt(Circle)), Look], [Done("Pronto.")]);
        await NewEngine(new SeeingHands(Shop, [[Photo()], [Photo(255, count: 50)]]), clicking).Run(new("vê quem deve mais"));
        Assert.Equal([0, 1, 1], PhotosIn(clicking));
    }

    /// <summary>Pedir a foto que já veio não pode custar o modelo caro nem parecer uma falha da tela.</summary>
    [Fact] public async Task AskingForThePhotoItAlreadyHasIsToldApart()
    {
        var brain = Brain([See], [Done("Ok.")]);
        await NewEngine(new SeeingHands(Shop, [[Photo()]]), brain).Run(new("clica no círculo azul"));
        Assert.Equal([1, 1], PhotosIn(brain));
        Assert.Contains("já estão aqui", brain.Requests[^1].History[^1]);
    }

    /// <summary>No ensaio, ele clicava de novo no que já tinha dado certo: ninguém contava que a tela mudou.</summary>
    [Fact] public async Task AClickThatWorkedIsToldToTheModel()
    {
        var brain = Brain([Do(new Step.ClickAt(Circle))], [Done("Cliquei.")]);
        Assert.Equal(new Outcome.Done("Cliquei."), await NewEngine(new SeeingHands(Shop, [[Photo()], [Photo(255, count: 50)]]), brain).Run(new("clica no círculo azul")));
        Assert.Contains("deu certo, a tela mudou", brain.Requests[^1].History[^1]);
        Assert.Equal([0, 0], FailuresIn(brain));
    }

    [Fact] public async Task AClickThatChangesNothingIsNotCalledDone()
    {
        SeeingHands hands = new(Shop, [[Photo()], [Photo()], [Photo()], [Photo(255, count: 50)]]);
        var brain = Brain([Do(new Step.ClickAt(Circle)), Done("Cliquei.")], [Do(new Step.ClickAt(new("círculo azul", new(300, 200, 0, 0)))), Done("Agora sim.")]);
        Assert.Equal(new Outcome.Done("Agora sim."), await NewEngine(hands, brain).Run(new("clica no círculo azul")));
        Assert.Equal([0, 1], FailuresIn(brain));
        Assert.Contains("nada mudou na tela", brain.Requests[1].History[^1]);
    }

    [Fact] public async Task AfterTwoClicksWithoutEffectItSaysSo()
    {
        SeeingHands hands = new(Shop, [[Photo()]]);
        Assert.Equal(new Outcome.Asked("Tentei clicar em “círculo azul”, mas não vi nada mudar na tela. Era isso mesmo?"),
            await NewEngine(hands, Brain([Do(new Step.ClickAt(Circle)), Done("Cliquei.")])).Run(new("clica no círculo azul")));
        Assert.Equal(2, hands.Performed.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhatChangedNothingInThePhotoIsNotRepeatedOnTheItem(bool isByName)
    {
        SeeingHands hands = new(Shop, [[Photo()]]);
        Step save = isByName ? new Step.Click("Salvar") : new Step.ClickRef(1);
        var brain = Brain([Do(new Step.ClickAt(new("Salvar", Circle.Area)))], [Do(save), Done("Salvei.")]);
        Assert.Equal(new Outcome.Asked("Tentei clicar em “Salvar”, mas não vi nada mudar na tela. Era isso mesmo?"), await NewEngine(hands, brain).Run(new("clica no círculo azul")));
        Assert.Single(hands.Performed);
    }

    /// <summary>O perigo pode estar no nome que o modelo dá ou no botão que está mesmo embaixo do ponto.</summary>
    [Theory]
    [InlineData("avião de papel", "Enviar")]
    [InlineData("avião de papel, enviar", "")]
    [InlineData("", "")]
    public async Task ADangerousPlaceWaitsForAYes(string name, string under)
    {
        SeeingHands hands = new(Shop, [[Photo()]], under: under);
        var notes = new Notes(accepts: false);
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, Brain([Do(new Step.ClickAt(new(name, Circle.Area))), Done()]), notes).Run(new("clica no ícone azul")));
        Assert.Empty(hands.Performed);
        Assert.Single(notes.Questions);
    }

    [Fact] public async Task APhotoClickThatChangesNothingUpCloseIsLookedAtAgain()
    {
        SeeingHands hands = new(Shop, [[Photo()]]) { CloseUp = _ => Photo() };
        Assert.Equal(new Outcome.Done("Não vi mudança."), await NewEngine(hands, Brain([Do(new Step.ClickAt(Circle))], [Done("Não vi mudança.")])).Run(new("clica no círculo azul")));
        Assert.Single(hands.Performed);
    }

    private static readonly PlanLine Seen = new PlanLine.Sight("A barra mais baixa é março.");

    public static readonly TheoryData<PlanLine[], string[]> Sights = new()
    {
        { [Seen, new PlanLine.Sight("Vou à ficha."), Do(new Step.ClickRef(1)), Look], ["na imagem desta tela, vi: “A barra mais baixa é março. Vou à ficha.”", "clicar em “Salvar”"] },
        { [Seen, new PlanLine.Note("pior mês: março"), Do(new Step.ClickRef(1)), Look], ["anotado: pior mês: março", "clicar em “Salvar”"] },
        { [Do(new Step.ClickRef(1)), Seen, Look], ["clicar em “Salvar”"] },
        { [Seen, Do(new Step.ClickRef(1)), Do(new Step.Key("right")), Look], ["na imagem desta tela, vi: “A barra mais baixa é março.”", "clicar em “Salvar”", "apertar right"] },
    };

    [Theory, MemberData(nameof(Sights))]
    public async Task WhatWasSeenInAPictureGoesAlong(PlanLine[] lines, string[] history)
    {
        var brain = Brain(lines, [Done("Março.")]);
        await NewEngine(new SeeingHands(Shop, [[Photo()]]), brain).Run(new("qual foi o pior mês do gráfico"));
        Assert.True(brain.Requests.Length > 1);
        Assert.Equal(history, brain.Requests[^1].History.Where(line => !line.Contains("não mudou")));
    }

    public static readonly TheoryData<PlanLine> Acts = [new PlanLine.Tour(["Salvar"]), new PlanLine.Seek(ScrollDirection.Down, ["Total"]), new PlanLine.YourTurn(new Step.PointRef(1))];

    [Theory, MemberData(nameof(Acts))]
    public async Task WhatWasSeenInAPictureGoesWithAnyAct(PlanLine act)
    {
        SeeingHands hands = new(Shop, [[Photo()]], after: new("loja", "Loja", elements: [new(2, "button", "Voltar")]));
        var brain = Brain([Seen, act], [Done("Março.")]);
        await NewEngine(hands, brain).Run(new("qual foi o pior mês do gráfico"));
        Assert.Equal("na imagem desta tela, vi: “A barra mais baixa é março.”", brain.Requests[^1].History[0]);
    }

    [Fact] public async Task WhatWasSeenInAPictureIsKeptShortAndOnlyWithAnAct()
    {
        var brain = Brain([new PlanLine.Sight(new('z', 500)), Do(new Step.ClickRef(1)), Look], [Seen, Look], [Done("Março.")]);
        await NewEngine(new SeeingHands(Shop, [[Photo()]]), brain).Run(new("qual foi o pior mês do gráfico"));
        Assert.Equal([$"na imagem desta tela, vi: “{new string('z', 400)}”"], brain.Requests[^1].History.Where(line => line.StartsWith("na imagem", StringComparison.Ordinal)));
    }

    [Fact] public async Task APictureThatChangesIsNotGoingInCircles()
    {
        ScreenPhoto[][] slides = [.. Enumerable.Range(0, 8).Select(slide => new[] { Photo((short)(slide * 30), count: 50) })];
        PlanLine[] see = [new PlanLine.See()], next = [Do(new Step.Key("right")), new PlanLine.See()];
        var brain = Brain([see, .. Enumerable.Repeat(next, 7), [Done("Achei o gráfico.")]]);
        Assert.Equal(new Outcome.Done("Achei o gráfico."), await NewEngine(new SeeingHands(Shop, slides), brain).Run(new("avança até aparecer o gráfico azul")));
        Assert.Equal(9, brain.Requests.Length);
        Assert.All(brain.Requests, request => Assert.True(request.Failures == 0 && !request.History.Any(line => line.Contains("não mudou"))));
        Assert.All(brain.Requests.Skip(1), request => Assert.NotEmpty(request.Photos));
    }

    private static readonly PlanLine Right = Do(new Step.Key("right")), Near = new PlanLine.Zoom(new(0, 0, 400, 300));
    private const string Slides = "avança até aparecer o gráfico azul", NoPicture = "arruma a lista de ontem para mim";

    public static readonly TheoryData<string, PlanLine[][]> StillPictures = new()
    {
        { Slides, [[See], [Right, See]] }, { Slides, [[See], [Near], [Right, See]] }, { Slides, [[See], [Right, Near]] }, { NoPicture, [[Right, See]] }, { NoPicture, [[See], [Right, Look]] },
    };

    [Theory, MemberData(nameof(StillPictures))]
    public async Task APictureThatStaysTheSameIsStill(string said, PlanLine[][] rounds)
    {
        SeeingHands hands = new(Shop, [[Photo()]]) { CloseUp = _ => new([1], 400, 300, new(0, 0, 400, 300), new short[100], isCloseUp: true) };
        var brain = Brain([.. rounds, [Done("Não avançou.")]]);
        Assert.Equal(new Outcome.Done("Não avançou."), await NewEngine(hands, brain).Run(new(said)));
        Assert.Contains("não mudou", brain.Requests[^1].History[^1]);
    }

    [Fact] public async Task ASlowMachineStillLooksUpCloseMoreThanOnce()
    {
        var looks = 0;
        SeeingHands hands = new(Shop, [[Photo()]])
        {
            CloseUp = clicks =>
            {
                if (clicks == 0) return Photo();
                Thread.Sleep(250);
                return ++looks < 2 ? Photo() : Photo(255, 50);
            },
        };
        FakeBrain brain = new([[Do(new Step.ClickAt(Circle))], [Done("Cliquei.")]]);
        await NewEngine(hands, brain, patience: Milliseconds(600)).Run(new("clica no círculo azul"));
        Assert.Contains("deu certo, a tela mudou", brain.Requests[^1].History[^1]);
    }

    [Fact] public async Task ASlowMachineStillSeesAChangeFarFromTheClick()
    {
        SeeingHands hands = new(Shop, [[Photo()], [Photo(255, 50)]])
        {
            CloseUp = clicks =>
            {
                if (clicks > 0) Thread.Sleep(250);
                return Photo();
            },
        };
        FakeBrain brain = new([[Do(new Step.ClickAt(Circle))], [Done("Cliquei.")]]);
        await NewEngine(hands, brain, patience: Milliseconds(600)).Run(new("clica no círculo azul"));
        Assert.Contains("deu certo, a tela mudou", brain.Requests[^1].History[^1]);
    }

    [Fact] public async Task AChangeUpCloseIsEnough()
    {
        SeeingHands hands = new(Shop, [[Photo()]]) { CloseUp = clicks => clicks == 0 ? Photo() : Photo(255, count: 50) };
        var brain = Brain([Do(new Step.ClickAt(Circle))], [Done("Cliquei.")]);
        await NewEngine(hands, brain).Run(new("clica no círculo azul"));
        Assert.Contains("deu certo, a tela mudou", brain.Requests[1].History[^1]);
        Assert.Single(hands.Performed);
    }

    private static async Task<string> TextAfterAClick(SeeingHands hands)
    {
        var brain = Brain([Do(new Step.ClickAt(Circle))], [Done("Cliquei.")]);
        await new Engine(new(["Notas"]), hands, brain, new Notes(), Milliseconds(600)).Run(new("clica no círculo azul"));
        return brain.Requests[1].History[^1];
    }

    [Fact] public async Task AChangeThatTakesAWhileIsWaitedFor() =>
        Assert.Contains("deu certo, a tela mudou", await TextAfterAClick(new(Shop, [[Photo()], [Photo()], [Photo()], [Photo(255, count: 50)]])));

    [Fact] public async Task AChangeFarFromTheClickCountsToo() =>
        Assert.Contains("deu certo, a tela mudou", await TextAfterAClick(new(Shop, [[Photo()], [Photo(255, count: 50)]]) { CloseUp = _ => Photo() }));

    [Fact] public async Task TheSecondPhotoClickIsComparedWithTheScreenTheFirstOneLeft()
    {
        SeeingHands hands = new(Shop, [[Photo()], [Photo(255, count: 50)]]) { CloseUp = clicks => clicks == 0 ? Photo() : Photo(255, count: 50) };
        var brain = Brain([Do(new Step.ClickAt(Circle)), Do(new Step.ClickAt(new("bola azul", new(300, 200, 0, 0))))], [Done("Só o primeiro.")]);
        await new Engine(new(["Notas"]), hands, brain, new Notes(), Milliseconds(200)).Run(new("clica nos círculos azuis"));
        Assert.Equal(2, hands.Performed.Count);
        Assert.Contains("deu certo, a tela mudou", brain.Requests[1].History[0]);
        Assert.Contains("nada mudou na tela", brain.Requests[1].History[1]);
    }

    public static readonly TheoryData<Step> OtherSteps = [new Step.ClickRef(1), new Step.Click("Salvar"), ScrollDown];

    [Theory, MemberData(nameof(OtherSteps))]
    public async Task APhotoClickIsNotCreditedWithWhatAnotherStepChanged(Step before)
    {
        SeeingHands hands = new(new("loja", "Loja", elements: [new(1, "button", "Salvar")]), [[Photo()], [Photo(255, count: 50)]]) { CloseUp = _ => Photo() };
        var brain = Brain([Do(before), Do(new Step.ClickAt(Circle))], [Done("Nada.")]);
        await new Engine(new(["Notas"]), hands, brain, new Notes(), Milliseconds(200)).Run(new("clica no círculo azul"));
        Assert.Equal(2, hands.Performed.Count);
        Assert.Contains("nada mudou na tela", brain.Requests[1].History[^1]);
    }

    [Fact] public async Task AClickThatChangedNothingWhileThePersonSpokeIsSeenAgainWithThePhoto()
    {
        SeeingHands hands = new(Shop, [[Photo()]]);
        var brain = Brain([Do(new Step.ClickAt(Circle))], [Done("Não vi mudança.")]);
        var engine = NewEngine(hands, brain);
        var start = engine.HeadStartOn(new("clica no círculo azul e marca"));
        Assert.Equal(new Outcome.Done("Não vi mudança."), await engine.Run(new("clica no círculo azul e marca o primeiro"), start));
        Assert.Single(hands.Performed);
        Assert.Equal([1, 1], PhotosIn(brain));
        Assert.Contains("nada mudou na tela", Assert.Single(brain.Requests[1].History));
        Assert.True(brain.Requests[1].IsInDoubt);
    }

    [Fact] public async Task ThePlaceFoundUpCloseIsTheOneThatCounts()
    {
        Spot Moved(Spot spot) => spot with { Area = new(spot.Area.X + 5, spot.Area.Y - 5, 10, 10) };
        async Task<HandAction> Performed(Step step)
        {
            SeeingHands hands = new(Shop, [[Photo()], [Photo(255, count: 50)]]) { Found = Moved };
            await NewEngine(hands, Brain([Do(step), Done("Pronto.")])).Run(new("mexe no círculo azul"));
            return Assert.Single(hands.Performed);
        }
        Assert.Equal(new HandAction.ClickAt(new(110, 200), MouseClick.Right), await Performed(new Step.ClickAt(Circle with { Button = MouseClick.Right })));
        Assert.Equal(new HandAction.Drag(new(110, 200), new(510, 300)), await Performed(new Step.Drag(Beach, new("pasta Viagem", new(500, 300, 0, 0)))));
        Assert.Equal(new HandAction.Mark(new(86, 176, 48, 48)), await Performed(new Step.PointAt(Circle)));
    }

    [Fact] public async Task WhatIsNotThereUpCloseIsLookedForAgain()
    {
        var tries = 0;
        SeeingHands hands = new(Shop, [[Photo()], [Photo()], [Photo(255, count: 50)]]) { Found = spot => ++tries == 1 ? throw new ElementGoneException() : spot };
        var brain = Brain([Do(new Step.ClickAt(Circle)), Done("Cliquei.")], [Do(new Step.ClickAt(Circle)), Done("Agora sim.")]);
        Assert.Equal(new Outcome.Done("Agora sim."), await NewEngine(hands, brain).Run(new("clica no círculo azul")));
        Assert.Equal("falhou: clicar em “círculo azul”. O elemento saiu da tela.", brain.Requests[1].History[^1]);
        Assert.Equal([1, 1], PhotosIn(brain));
        Assert.Equal([0, 1], FailuresIn(brain));
        Assert.Single(hands.Performed);
    }

    [Fact] public async Task AnyProblemUpCloseIsOnlyAFailedAttempt()
    {
        SeeingHands hands = new(Shop, [[Photo()]]) { Found = _ => throw new InvalidOperationException("detalhe técnico") };
        var brain = Brain([Do(new Step.ClickAt(Circle)), Done("Cliquei.")], [Done("Não deu.")]);
        Assert.Equal(new Outcome.Done("Não deu."), await NewEngine(hands, brain).Run(new("clica no círculo azul")));
        Assert.Equal("falhou: clicar em “círculo azul”.", brain.Requests[1].History[^1]);
        Assert.Empty(hands.Performed);
    }

    [Fact] public async Task WhatCannotBeSeenUpCloseIsNeverTouched()
    {
        async Task<Outcome> Ending(Func<Spot, Spot> found, Step step)
        {
            SeeingHands hands = new(Shop, [[Photo()]]) { Found = found };
            var outcome = await NewEngine(hands, Brain([Do(step), Done("Cliquei.")])).Run(new("clica no círculo azul"));
            Assert.Empty(hands.Performed);
            return outcome;
        }
        Assert.Equal(new Outcome.Blocked(), await Ending(_ => throw new SecureFieldRefusedException(), new Step.ClickAt(Circle)));
        Assert.Equal(new Outcome.Failed("Há um app de senhas à vista, e assim eu não olho a tela. Esconda ele e peça de novo."),
            await Ending(_ => throw new SightRefusedException(SightRefusal.Passwords), new Step.ClickAt(Circle)));
        Assert.Equal(new Outcome.Failed("Origem e destino coincidem."), await Ending(spot => spot with { Area = Circle.Area }, new Step.Drag(Beach, new("pasta Viagem", new(500, 300, 0, 0)))));
    }

    [Theory]
    [InlineData("Enviar", true)]
    [InlineData("Excluir conta", false)]
    [InlineData("", false)]
    public async Task AYesIsOnlyForWhatWasUnderThePoint(string later, bool isClicked)
    {
        SeeingHands hands = new(Shop, [[Photo()], [Photo(255, count: 50)]], under: "Enviar");
        Notes notes = new() { OnQuestion = () => hands.Under = later };
        var outcome = await NewEngine(hands, Brain([Do(new Step.ClickAt(Circle)), Done("Enviado.")]), notes).Run(new("clica no círculo azul"));
        Assert.Equal(isClicked ? new Outcome.Done("Enviado.") : new Outcome.Cancelled(), outcome);
        Assert.Equal(isClicked ? 1 : 0, hands.Performed.Count);
        Assert.Single(notes.Questions);
    }

    [Fact] public async Task ShowsAPlaceWithoutTouchingIt()
    {
        SeeingHands hands = new(Shop, [[Photo()]]);
        var chart = new Spot("gráfico", new(10, 20, 300, 200));
        Assert.Equal(new Outcome.Done("Aqui."), await NewEngine(hands, Brain([Do(new Step.PointAt(chart)), Done("Aqui.")])).Run(new("onde está o gráfico azul")));
        Assert.Equal([new HandAction.Mark(chart.Area)], hands.Performed);
    }

    /// <summary>Um ponto sozinho não se vê.</summary>
    [Fact] public async Task APlaceWithoutSizeIsShownWithSomeRoom()
    {
        SeeingHands hands = new(Shop, [[Photo()]]);
        await NewEngine(hands, Brain([Do(new Step.PointAt(Circle)), Done("Aqui.")])).Run(new("onde fica o círculo azul"));
        Assert.Equal([new HandAction.Mark(new(76, 176, 48, 48))], hands.Performed);
    }

    private static readonly Spot Beach = new("foto da praia", Circle.Area);

    [Fact] public async Task DragsFromOnePlaceToAnother()
    {
        SeeingHands hands = new(Shop, [[Photo()], [Photo(255, count: 50)]]);
        var brain = Brain([Do(new Step.Drag(Beach, new("pasta Viagem", new(500, 300, 0, 0)))), Done("Pronto.")]);
        Assert.Equal(new Outcome.Done("Pronto."), await NewEngine(hands, brain).Run(new("arrasta a foto para a pasta verde")));
        Assert.Equal([new HandAction.Drag(new(100, 200), new(500, 300))], hands.Performed);
    }

    /// <summary>Soltar na Lixeira é apagar, diga o modelo o nome ou não, e em qualquer das duas línguas do Windows.</summary>
    [Theory]
    [InlineData("Lixeira", "")]
    [InlineData("cesto", "Lixeira")]
    [InlineData("cesto", "Recycle Bin")]
    [InlineData("Trash", "")]
    [InlineData("", "")]
    public async Task DroppingInTheBinWaitsForAYes(string name, string under)
    {
        SeeingHands hands = new(Shop, [[Photo()]], under: under);
        var notes = new Notes(accepts: false);
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, Brain([Do(new Step.Drag(Beach, new(name, new(500, 300, 0, 0)))), Done()]), notes).Run(new("joga a foto azul fora")));
        Assert.Empty(hands.Performed);
        Assert.Single(notes.Questions);
    }

    [Fact] public async Task TheOtherMouseButtonsReachTheHands()
    {
        SeeingHands hands = new(Shop, [[Photo()]]);
        await NewEngine(hands, Brain([Do(new Step.ClickRef(1, MouseClick.Right)), Done()])).Run(new("abre o menu do botão salvar"));
        Assert.Equal([new HandAction.Press(1, MouseClick.Right)], hands.Performed);
    }

    [Fact] public async Task SaysWhyItCannotLook()
    {
        SeeingHands hands = new(Shop, [[Photo()]], SightRefusal.Passwords);
        Assert.Equal(new Outcome.Failed("Há um app de senhas à vista, e assim eu não olho a tela. Esconda ele e peça de novo."),
            await NewEngine(hands, Brain([See])).Run(new("qual desses é mais em conta")));
        // Sem a foto, o que está escrito ainda pode bastar.
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(hands, Brain([Do(new Step.ClickRef(1)), Done("Ok.")])).Run(new("clica naquele botão azul")));
    }

    /// <summary>Desligada, a visão não tira foto nenhuma. Um "sim" liga, e o mesmo pedido continua.</summary>
    [Fact] public async Task AsksForLeaveBeforeTheFirstPhoto()
    {
        SeeingHands refused = new(Shop, [[Photo()]], isOpen: false), allowed = new(Shop, [[Photo()]], isOpen: false);
        Notes no = new(accepts: false), yes = new();
        Assert.Equal(new Outcome.Declined(), await NewEngine(refused, Brain([See]), no).Run(new("clica no círculo azul")));
        Assert.Equal((0, 0), (refused.Looks, no.Signs));
        Assert.Contains("ver a tela", Assert.Single(no.Questions));

        var brain = Brain([See], [Done("É o boné.")]);
        Assert.Equal(new Outcome.Done("É o boné."), await NewEngine(allowed, brain, yes).Run(new("qual desses é mais em conta")));
        Assert.Equal([0, 1], PhotosIn(brain));
        Assert.Single(yes.Questions);
    }
}
