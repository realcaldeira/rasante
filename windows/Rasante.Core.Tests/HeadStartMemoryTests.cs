using System.Collections.Concurrent;

namespace Rasante.Core.Tests;

internal sealed class Pages(Dictionary<string, ScreenElement[]> pages, TimeSpan delay = default) : IHands
{
    private readonly Lock guard = new();
    private readonly List<HandAction> performed = [];
    private readonly List<string> clicked = [];
    private string page = "Lista";

    public Action WhenPressed { get; set; } = () => { };
    public HandAction[] Performed { get { lock (guard) return [.. performed]; } }
    public string[] Clicked { get { lock (guard) return [.. clicked]; } }

    private Snapshot Screen { get { lock (guard) return new("loja", "Loja", "Loja", pages[page]); } }

    public Task<string> FrontmostAppId() => Task.FromResult("loja");
    public Task<string> WindowTitle() => Task.FromResult("Loja");
    public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Screen);
    public Task<Snapshot?> Peek(CancellationToken cancel = default) => Task.FromResult<Snapshot?>(Screen);

    public Task Perform(HandAction action, CancellationToken cancel = default)
    {
        lock (guard)
        {
            performed.Add(action);
            if (action is HandAction.Press(var number, _) && pages[page].FirstOrDefault(item => item.Ref == number) is { Label: var label })
            {
                clicked.Add(label);
                _ = Turn(label == "Voltar" ? "Lista" : label);
            }
            if (action is HandAction.OpenApp(var app)) _ = Turn(app);
        }
        if (action is HandAction.Press) WhenPressed();
        return Task.CompletedTask;
    }

    public void Show(string next) { lock (guard) page = next; }

    private async Task Turn(string next)
    {
        if (!pages.ContainsKey(next)) return;
        if (delay > TimeSpan.Zero) await Task.Delay(delay);
        lock (guard) page = next;
    }
}

public class HeadStartMemoryTests
{
    private static ScreenElement Button(int number, string label) => new(number, "button", label);
    private static ScreenElement Text(int number, string label) => new(number, "text", label);

    private sealed class Quiet : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    private sealed class DroppingBrain : IBrain
    {
        private readonly ConcurrentQueue<BrainRequest> requests = new();
        public BrainRequest[] Requests => [.. requests];

        public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default)
        {
            requests.Enqueue(request);
            var isFirst = requests.Count == 1;
            return EagerStream.Start<PlanLine>((deliver, _) =>
            {
                deliver(isFirst ? Do(new Step.Type("chego às nove")) : Done("Escrevi."));
                return isFirst ? Task.FromException(new StaleElement()) : Task.CompletedTask;
            }, cancel);
        }
    }

    private static readonly Dictionary<string, ScreenElement[]> Plans = new()
    {
        ["Lista"] = [Button(1, "Básico"), Button(2, "Médio"), Button(3, "Completo")],
        ["Básico"] = [Text(11, "Custa 90 reais"), Button(12, "Voltar")],
        ["Médio"] = [Text(21, "Custa 45 reais"), Button(22, "Voltar")],
        ["Completo"] = [Text(31, "Custa 120 reais"), Button(32, "Voltar")],
    };
    private static readonly Dictionary<string, ScreenElement[]> Orders = new()
    {
        ["Lista"] = [Button(1, "Pedido 975"), Button(2, "Pedido 974")],
        ["Pedido 975"] = [Text(20, "Pedido 975"), Text(21, "Telefone: 3333-4444"), Button(22, "Voltar")],
    };
    private static readonly Dictionary<string, ScreenElement[]> Shop = new()
    {
        ["Lista"] = [Button(1, "Ana"), Button(2, "Bruno")],
        ["Ana"] = [Button(11, "Compras"), Button(12, "Voltar")],
        ["Compras"] = [Text(21, "Compra 12"), Text(22, "Compra 15"), Button(23, "Voltar")],
    };
    private const string Mark = "the user was on this screen when they made the request:";
    private static readonly Dictionary<string, ScreenElement[]> Apps = new()
    {
        ["Lista"] = [Button(1, "Novo"), Button(2, "Ana")],
        ["Mail"] = [Button(31, "Ana")],
    };
    private static readonly Snapshot Price = new("loja", "Loja", elements: [new(1, "field", "Valor"), Button(2, "Salvar")]);

    private static Engine NewEngine(IHands hands, IBrain brain, double patience = 20) => new(new(["Mail"]), hands, brain, new Quiet(), Milliseconds(patience));

    private static Heard Said(string said, bool isAnswer) => new(said) { Pending = isAnswer ? new("abre a loja", "Qual delas?") : null };

    [Fact] public async Task WhatWasReadWhileThePersonSpokeReachesTheModel()
    {
        FakeBrain brain = new([[new PlanLine.Tour(["Básico", "Médio", "Completo"])], [Done("É o Médio.")], [Done("É o Médio.")]]);
        var engine = NewEngine(new Pages(Plans), brain);
        var start = Assert.IsType<Engine.HeadStart>(engine.HeadStartOn(new("Compara o preço dos três planos e abre o")));
        await engine.Run(new("Compara o preço dos três planos e abre o mais barato"), start);
        Assert.Contains(brain.Requests[1].Earlier, line => line.Contains("45 reais"));
        Assert.Equal([0, 3], brain.Requests.Take(2).Select(request => request.Screens));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheScreenWhereThePersonSpokeIsNotTheOneBeforeTheLastStep(bool isAnswer)
    {
        FakeBrain brain = new([[Done("É a 15.")]]);
        await NewEngine(new Pages(Shop), brain).Run(Said("Clica em Ana, clica em Compras e clica na mais cara", isAnswer));
        var earlier = brain.Requests[0].Earlier;
        Assert.Equal([Mark, "app \"Loja\" window \"Loja\"", "button \"Ana\"", "button \"Bruno\""], earlier.Take(4));
        Assert.Contains("button \"Compras\"", earlier);
    }

    [Fact] public async Task NorWhenTheModelStartedWhileThePersonSpoke()
    {
        FakeBrain brain = new([[Do(new Step.Click("Ana")), Do(new Step.Click("Compras")), Done("Abri.")], [Done("É a 15.")]]);
        var engine = NewEngine(new Pages(Shop), brain);
        var start = Assert.IsType<Engine.HeadStart>(engine.HeadStartOn(new("Compara as compras da Ana com as de ontem e abre a")));
        await engine.Run(new("Compara as compras da Ana com as de ontem e abre a mais cara"), start);
        var earlier = brain.Requests[1].Earlier;
        Assert.Single(earlier, line => line == Mark);
        Assert.Equal([Mark, "app \"Loja\" window \"Loja\"", "button \"Ana\"", "button \"Bruno\""], earlier.Take(4));
    }

    [Fact] public async Task NorAfterALocalStepThatFollowedTheModel()
    {
        FakeBrain brain = new([[Do(new Step.Click("Ana")), Do(new Step.Click("Compras")), Done("Abri.")], [Done("É a Ana.")]]);
        Pages hands = new(Shop);
        var engine = NewEngine(hands, brain);
        var start = Assert.IsType<Engine.HeadStart>(engine.HeadStartOn(new("Compara as compras da Ana com as de ontem, clica em Voltar e abre a")));
        await engine.Run(new("Compara as compras da Ana com as de ontem, clica em Voltar e abre a mais cara"), start);
        Assert.Equal(["Ana", "Compras", "Voltar"], hands.Clicked);
        Assert.Contains("text \"Compra 15\"", brain.Requests[1].Earlier);
        Assert.DoesNotContain(Mark, brain.Requests[1].Earlier);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NorTheFirstOneOfAnAppThatWasOpened(bool isAnswer)
    {
        FakeBrain brain = new([[Done("É a 15.")]]);
        await NewEngine(new Pages(Shop), brain).Run(Said("Abre o Mail, clica em Ana e clica na mais cara", isAnswer));
        Assert.Contains("button \"Bruno\"", brain.Requests[0].Earlier);
        Assert.DoesNotContain(Mark, brain.Requests[0].Earlier);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAppThatIsStillOpeningIsWaitedFor(bool isAnswer)
    {
        Pages hands = new(Apps, Milliseconds(200));
        await NewEngine(hands, new FakeBrain([[Done("Pronto.")]]), patience: 1000).Run(Said("Clica em Novo, abre o Mail e clica em Ana", isAnswer));
        Assert.Equal([new HandAction.Press(1), new HandAction.OpenApp("Mail"), new HandAction.Press(31)], hands.Performed);
    }

    [Fact] public async Task EachStepWaitsForTheScreenOfTheOneBefore()
    {
        Pages hands = new(Shop, Milliseconds(200));
        await NewEngine(hands, new FakeBrain([[Done("Pronto.")]]), patience: 1000).Run(Said("Clica em Ana, clica em Compras e clica em Voltar", isAnswer: true));
        Assert.Equal([new HandAction.Press(1), new HandAction.Press(11), new HandAction.Press(23)], hands.Performed);
    }

    [Fact] public async Task AScreenNobodyReadIsNotMarked()
    {
        FakeBrain brain = new([[Do(new Step.Click("Ana")), Look], [Done("Pronto.")]]);
        await NewEngine(new Pages(Shop), brain).Run(new("Abre o Mail e arruma o cadastro da primeira cliente"));
        Assert.True(brain.Requests.Length > 1);
        Assert.All(brain.Requests, request => Assert.DoesNotContain(Mark, request.Earlier));
    }

    [Fact] public async Task AStepDoneBeforeTheAnswerBrokeIsRemembered()
    {
        FakeHands hands = new([new("loja", "Loja", elements: [new(1, "field", "Recado")])]);
        DroppingBrain brain = new();
        var engine = NewEngine(hands, brain);
        var start = Assert.IsType<Engine.HeadStart>(engine.HeadStartOn(new("Arruma o recado da Ana. Clica")));
        await engine.Run(new("Arruma o recado da Ana. Clica em Fechar"), start);
        Assert.Single(hands.Performed);
        Assert.Contains(brain.Requests[^1].History, line => line.Contains("chego às nove"));
    }

    [Fact] public async Task TheEarlyPlanSeesTheScreenTheFirstStepOpened()
    {
        FakeBrain brain = new([[Done("É o 3333-4444.")]]);
        var engine = NewEngine(new Pages(Orders, Milliseconds(200)), brain, patience: 1000);
        Heard said = new("Abre o pedido 975 e procura o telefone do cliente");
        var start = Assert.IsType<Engine.HeadStart>(engine.HeadStartOn(said, hasPaused: true));
        var early = Assert.IsType<Engine.EarlyRequest>(engine.Anticipate(said, start, labels: ["Pedido 975", "Pedido 974"]));
        await engine.Run(said, start, early);
        Assert.Contains(brain.Requests[0].Snapshot.Elements, element => element.Label.Contains("Telefone"));
    }

    [Fact] public async Task TheNextAnswerSeesThePageTheModelOpenedWhileThePersonSpoke()
    {
        FakeBrain brain = new([[Do(new Step.Click("Pedido 975")), Look], [Done("É o 3333-4444.")]]);
        var engine = NewEngine(new Pages(Orders, Milliseconds(200)), brain, patience: 1000);
        var start = Assert.IsType<Engine.HeadStart>(engine.HeadStartOn(new("Acha o pedido 975 para mim e abre")));
        await engine.Run(new("Acha o pedido 975 para mim e abre o cadastro do cliente"), start);
        Assert.Contains(brain.Requests[1].Snapshot.Elements, element => element.Label.Contains("Telefone"));
    }

    [Fact] public async Task AValueTheFieldChangedIsNotSavedWhenTheButtonAppearsEither()
    {
        FakeHands hands = new([Price], new UnexpectedValueException("1,00"));
        FakeBrain brain = new([[Done("O campo ficou com 1,00.")]]);
        await NewEngine(hands, brain).Run(new("Preenche o valor com 100 e clica em Salvar assim que aparecer"));
        Assert.Empty(hands.Performed);
        Assert.Contains(brain.Requests[0].History, line => line.Contains("1,00"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AValueTheFieldChangedIsNotSaved(bool isWhileSpeaking)
    {
        FakeHands hands = new([Price], new UnexpectedValueException("1,00"));
        FakeBrain brain = new([[Done("O campo ficou com 1,00.")]]);
        var engine = NewEngine(hands, brain);
        var start = isWhileSpeaking ? engine.HeadStartOn(new("Preenche o valor com 100 e clica")) : null;
        Assert.Equal(isWhileSpeaking, start is not null);
        Assert.Equal(new Outcome.Done("O campo ficou com 1,00."), await engine.Run(new("Preenche o valor com 100 e clica em Salvar"), start));
        Assert.Empty(hands.Performed);
        Assert.Contains(brain.Requests[0].History, line => line.Contains("1,00"));
    }

    [Fact] public async Task SayingItIsDoneAfterTheLocalStartWithoutTouchingAnythingIsChecked()
    {
        Pages hands = new(new() { ["Lista"] = Orders["Lista"], ["Pedido 975"] = [Text(20, "Pedido 975"), Button(21, "Marcar como conferido"), Button(22, "Voltar")] });
        FakeBrain brain = new([[Done("Marquei o pedido 975 como conferido.")], [Do(new Step.ClickRef(21)), Done("Marquei.")]]);
        await NewEngine(hands, brain).Run(new("Abre o pedido 975 e marca ele como já conferido"));
        Assert.Equal([new HandAction.Press(1), new HandAction.Press(21)], hands.Performed);
        Assert.True(brain.Requests.Length > 1);
    }

    [Fact] public async Task AQuestionAnsweredOnTheOpenedScreenIsNotCheckedAgain()
    {
        FakeBrain brain = new([[Done("O telefone é 3333-4444.")]]);
        Assert.Equal(new Outcome.Done("O telefone é 3333-4444."), await NewEngine(new Pages(Orders), brain).Run(new("Abre o pedido 975 e me diz qual é o telefone do cliente")));
        Assert.Single(brain.Requests);
    }

    [Theory]
    [InlineData("Abre o Mail depois de salvar o documento")]
    [InlineData("Abre o Mail depois que o download terminar")]
    [InlineData("abre o Mail depois da reunião")]
    [InlineData("Abre o Mail só depois do almoço")]
    public async Task WhatComesAfterSomethingElseWaits(string said)
    {
        FakeHands hands = new([new("notepad", "Notas"), new("outlook", "Mail")]);
        FakeBrain brain = new([[Done("Ok.")]]);
        var engine = NewEngine(hands, brain);
        Assert.Null(engine.HeadStartOn(new(said)));
        await engine.Run(new(said));
        Assert.Empty(hands.Performed);
        Assert.Null(brain.Requests[0].Left);
    }

    [Theory]
    [InlineData("Abre o Mail depois", false)]
    [InlineData("Clica em Salvar, depois de carregar a página, clica", false)]
    [InlineData("Abre o Mail e depois", true)]
    [InlineData("Abre o Mail e depois clica em Salvar", true)]
    [InlineData("Abre o Mail, depois clica em Salvar", true)]
    [InlineData("Abre o Mail e depois disso clica em Salvar", true)]
    public void OnlyWhatComesNextStarts(string said, bool starts) => Assert.Equal(starts, NewEngine(new FakeHands([Price]), new FakeBrain([[Done()]])).HeadStartOn(new(said)) is not null);
}
