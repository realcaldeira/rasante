using System.Collections.Concurrent;

namespace Rasante.Core.Tests;

public class ChaseTests
{
    private readonly ReflexParser parser = new(["Safari"]);

    private sealed class LateButton(int shownAt, string label = "Baixar", bool sees = true) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<HandAction> clicks = [];
        private readonly List<Chase> chased = [];
        private readonly List<ChaseSignal> signals = [];
        private int looks;

        public int Looks { get { lock (guard) return looks; } }
        public ChaseSignal[] Signals { get { lock (guard) return [.. signals]; } }
        public HandAction[] Clicks { get { lock (guard) return [.. clicks]; } }
        public Chase[] Chased { get { lock (guard) return [.. chased]; } }

        public Task<string> FrontmostAppId() => Task.FromResult("local.loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<bool> CanSee() => Task.FromResult(sees);

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            lock (guard)
            {
                looks++;
                ScreenElement[] shown = looks < shownAt ? [] : [new(looks * 100 + 1, "button", label)];
                return Task.FromResult(new Snapshot("local.loja", "Loja", elements: [new(looks * 100, "text", label), .. shown]));
            }
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard) clicks.Add(action);
            return Task.CompletedTask;
        }

        public Task<int?> Chase(Chase chase, Func<ChaseSignal> signal, Func<string, bool> mayClick, CancellationToken cancel = default)
        {
            lock (guard)
            {
                chased.Add(chase);
                signals.Add(signal());
            }
            return Task.FromResult<int?>(mayClick("") && !mayClick("Excluir conta") ? 7 : 0);
        }
    }

    private sealed class Download(bool opensAnotherApp = false) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<string> clicked = [];
        private string front = "local.loja";
        private int looksAfter;
        private Snapshot screen = new("", "");

        public string[] Clicked { get { lock (guard) return [.. clicked]; } }

        public Task<string> FrontmostAppId() { lock (guard) return Task.FromResult(front); }
        public Task<string> WindowTitle() => Task.FromResult("");

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            lock (guard)
            {
                string[] labels = ["Baixar", "Ajuda"];
                if (clicked.Count > 0)
                {
                    looksAfter++;
                    if (looksAfter > 1 && opensAnotherApp) front = "local.baixador";
                    labels = looksAfter > 6 ? ["Baixando", "Ajuda", "Abrir"] : ["Baixando", "Ajuda"];
                }
                screen = new(front, front, elements: [.. labels.Select((label, index) => new ScreenElement(looksAfter * 10 + index + 1, "button", label))]);
                return Task.FromResult(screen);
            }
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard)
                if (action is HandAction.Press(var number, _) && screen.Elements.FirstOrDefault(element => element.Ref == number) is { } item) clicked.Add(item.Label);
            return Task.CompletedTask;
        }
    }

    private sealed class Vault(Func<int, string> front) : IHands
    {
        private readonly ConcurrentQueue<string> read = new();

        public string[] Read => [.. read];
        public Task<string> FrontmostAppId() => Task.FromResult(front(read.Count));
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<bool> CanSee() => Task.FromResult(true);

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            var app = front(read.Count);
            read.Enqueue(app);
            return Task.FromResult(new Snapshot(app, app));
        }

        public Task Perform(HandAction action, CancellationToken cancel = default) => Task.CompletedTask;
    }

    private sealed class Reply(bool yes) : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(yes);
    }

    private Engine NewEngine(IHands hands, IBrain brain, bool yes = true) => new(parser, hands, brain, new Reply(yes));

    [Theory]
    [InlineData("Clica no quadrado azul sempre que aparecer", "quadrado azul", null, 60)]
    [InlineData("Clica nos quadrados azuis que aparecerem", "quadrados azuis", null, 60)]
    [InlineData("Fica clicando no círculo verde", "circulo verde", null, 60)]
    [InlineData("Vai clicando nos círculos verdes por trinta segundos", "circulos verdes", null, 30)]
    [InlineData("clique em todos os quadrados vermelhos que forem aparecendo durante 2 minutos", "quadrados vermelhos", null, 120)]
    [InlineData("Clica no círculo azul assim que aparecer", "circulo azul", 1, 60)]
    public void UnderstandsAChaseByShape(string said, string name, int? times, int seconds) =>
        Assert.Equal(new Chase(new ChaseTarget.Shape(name), times, Seconds(seconds)), parser.Chase(new(said)));

    [Theory]
    [InlineData("Clica em Baixar assim que aparecer")]
    [InlineData("clica no botão Baixar quando aparecer")]
    [InlineData("Assim que aparecer o Baixar, clica nele")]
    [InlineData("Quando aparecer Baixar clica")]
    public void UnderstandsAButtonThatIsStillToCome(string said) =>
        Assert.Equal(new Chase(new ChaseTarget.Named("baixar"), 1, Seconds(300)), parser.Chase(new(said)));

    [Theory]
    [InlineData("Clica em Baixar")]
    [InlineData("Clica no quadrado azul")]
    [InlineData("Me avisa quando aparecer o Baixar")]
    [InlineData("Não clica em Baixar quando aparecer")]
    [InlineData("Fica clicando em Baixar")]
    [InlineData("quando terminar clica em salvar")]
    public void LeavesTheRestAlone(string said) => Assert.Null(parser.Chase(new(said)));

    [Theory]
    [InlineData("Fica clicando no quadrado azul por 9999999999999999999 minutos", 60)]
    [InlineData("Fica clicando no quadrado azul por 999999999999999999 minutos", 300)]
    [InlineData("Fica clicando no quadrado azul por 9 minutos", 300)]
    [InlineData("Fica clicando no quadrado azul por 2 minutos", 120)]
    public void AHugeTimeIsCut(string said, int seconds) => Assert.Equal(Seconds(seconds), parser.Chase(new(said))?.Limit);

    [Theory]
    [InlineData("não clica em Baixar assim que aparecer")]
    [InlineData("clica em Baixar assim que não aparecer")]
    public void OneEarThatHeardANoIsEnoughToLeaveItToTheModel(string other) =>
        Assert.Null(parser.Chase(TwoReadings("clica em Baixar assim que aparecer", 1, other, 1)));

    [Theory]
    [InlineData("Clica em Baixar e clica em Abrir assim que aparecer")]
    [InlineData("Clica em Baixar, depois clica em Abrir quando aparecer")]
    [InlineData("quando aparecer Salvar clica e quando aparecer Fechar clica")]
    [InlineData("clica em Baixar abre o Safari assim que aparecer")]
    [InlineData("quando aparecer Baixar abre o Safari e clica")]
    [InlineData("Fica clicando no quadrado azul e clica em Salvar")]
    public void SeveralOrdersAreNotOneButton(string said)
    {
        Assert.Null(parser.Chase(new(said)));
        Assert.Empty(parser.Sequence(said));
    }

    [Theory]
    [InlineData("Clica em Salvar e fechar assim que aparecer")]
    [InlineData("Quando aparecer Salvar e fechar, clica nele")]
    public void ANameWithAnAndIsStillOneButton(string said) => Assert.Equal(new ChaseTarget.Named("salvar e fechar"), parser.Chase(new(said))?.Target);

    private Engine Watching(Download hands, FakeBrain brain) => new(parser, hands, brain, new Reply(true), Milliseconds(300));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheFirstOrderIsDoneAndTheLastOneWaits(bool opensAnotherApp)
    {
        Download hands = new(opensAnotherApp);
        FakeBrain brain = new([[Done("x")]]);
        Assert.Equal(new Outcome.Done("Cliquei em “Abrir” assim que apareceu."), await Watching(hands, brain).Run(new("Clica em Baixar e clica em Abrir assim que aparecer")));
        Assert.Equal(["Baixar", "Abrir"], hands.Clicked);
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task TheLastOrderWaitsEvenIfTheFirstWasDoneWhileThePersonSpoke()
    {
        Download hands = new();
        FakeBrain brain = new([[Done("x")]]);
        var engine = Watching(hands, brain);
        Heard said = new("Clica em Baixar e clica em Abrir assim que aparecer");
        var start = engine.HeadStartOn(new("Clica em Baixar e clica"));
        Assert.Null(engine.Anticipate(said, start));
        Assert.Equal(new Outcome.Done("Cliquei em “Abrir” assim que apareceu."), await engine.Run(said, start));
        Assert.Equal(["Baixar", "Abrir"], hands.Clicked);
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task WhatWasSaidDuringTheWaitAlsoCountsAfterAFirstOrder()
    {
        Download hands = new();
        FakeBrain brain = new([[Done("Tudo bem.")]]);
        FollowUps followUps = new();
        var work = Watching(hands, brain).Run(new("Clica em Baixar e clica em Abrir assim que aparecer"), followUps: followUps);
        await WaitUntil(() => hands.Clicked is ["Baixar"]);
        followUps.Add(new("não abre mais"));
        Assert.Equal(new Outcome.Done("Tudo bem."), await work);
        Assert.Equal(["Baixar"], hands.Clicked);
        Assert.Equal(["não abre mais"], brain.Requests[0].Later);
    }

    [Fact] public async Task TheButtonIsOnlyClickedInTheAppWhereItWasAsked()
    {
        FakeHands hands = new([new("local.instalador", "Instalador", elements: [new(1, "text", "Copiando arquivos")])]);
        var work = NewEngine(hands, new FakeBrain([[Done("x")]])).Run(new("Clica em Continuar quando aparecer"));
        await Task.Delay(150);
        hands.BringToFront(new("chrome", "Google Chrome", "Carrinho", [new(2, "button", "Continuar")]));
        await Task.Delay(400);
        Assert.Empty(hands.Performed);
        hands.BringToFront(new("local.instalador", "Instalador", elements: [new(7, "button", "Continuar")]));
        Assert.Equal(new Outcome.Done("Cliquei em “Continuar” assim que apareceu."), await work);
        Assert.Equal([new HandAction.Press(7)], hands.Performed);
    }

    [Fact] public void ThereIsNothingToAskTheModelInAdvance()
    {
        var engine = NewEngine(new LateButton(1), new FakeBrain([[Done("x")]]));
        Assert.Null(engine.Anticipate(new("Clica em Baixar assim que aparecer"), labels: ["Preparando"]));
    }

    [Fact] public async Task WaitsForTheButtonAndClicksOnce()
    {
        LateButton hands = new(shownAt: 4);
        FakeBrain brain = new([[Done("x")]]);
        Assert.Equal(new Outcome.Done("Cliquei em “Baixar” assim que apareceu."), await NewEngine(hands, brain).Run(new("Clica em Baixar assim que aparecer")));
        Assert.Equal([new HandAction.Press(401)], hands.Clicks);
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task AButtonThatIsAlreadyThereIsClickedAtOnce()
    {
        LateButton hands = new(shownAt: 1);
        Assert.Equal(new Outcome.Done("Cliquei em “Baixar”."), await NewEngine(hands, new FakeBrain([[Done("x")]])).Run(new("Clica em Baixar assim que aparecer")));
        Assert.Single(hands.Clicks);
    }

    [Fact] public async Task ADangerousButtonStillAsks()
    {
        LateButton hands = new(shownAt: 2, label: "Excluir conta");
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, new FakeBrain([[Done("x")]]), yes: false).Run(new("Clica em Excluir conta assim que aparecer")));
        Assert.Empty(hands.Clicks);
    }

    [Fact] public async Task AShapeIsChasedByTheHandsAndWhatIsDangerousIsRefused()
    {
        LateButton hands = new(shownAt: 1);
        FakeBrain brain = new([[Done("x")]]);
        Assert.Equal(new Outcome.Done("Cliquei 7 vezes."), await NewEngine(hands, brain).Run(new("Fica clicando no quadrado azul")));
        Assert.Single(hands.Chased);
        Assert.Empty(brain.Requests);
    }

    [Theory]
    [InlineData("Clica em Baixar assim que aparecer")]
    [InlineData("Fica clicando no quadrado azul")]
    public async Task APasswordAppIsNotEvenRead(string said)
    {
        Vault hands = new(_ => "1password");
        Assert.Equal(new Outcome.Blocked(), await NewEngine(hands, new FakeBrain([[Done("x")]])).Run(new(said)));
        Assert.Empty(hands.Read);
    }

    [Fact] public async Task NorWhenItComesToTheFrontDuringTheWait()
    {
        Vault hands = new(reads => reads > 1 ? "1password" : "loja");
        using CancellationTokenSource stop = new();
        var work = NewEngine(hands, new FakeBrain([[Done("x")]])).Run(new("Clica em Baixar assim que aparecer"), cancel: stop.Token);
        await Task.Delay(500);
        stop.Cancel();
        Assert.Equal(new Outcome.Cancelled(), await work);
        Assert.Equal(["loja", "loja"], hands.Read);
    }

    [Fact] public async Task WithoutSightTheModelAnswers()
    {
        LateButton hands = new(shownAt: 1, sees: false);
        FakeBrain brain = new([[Done("Preciso ver a tela.")]]);
        await NewEngine(hands, brain).Run(new("Fica clicando no quadrado azul"));
        Assert.Empty(hands.Chased);
        Assert.NotEmpty(brain.Requests);
    }

    [Fact] public async Task HandsThatCannotChaseAShapeLeaveItToTheModel()
    {
        FakeBrain brain = new([[Ignore]]);
        Assert.Equal(new Outcome.Ignored(), await NewEngine(new SeeingHands(), brain).Run(new("Fica clicando no quadrado azul")));
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task WhatTheHandsRefuseEndsTheChase()
    {
        async Task<Outcome> Ending(Exception problem) => await NewEngine(new SeeingHands(problem), new FakeBrain([[Done("x")]])).Run(new("Fica clicando no quadrado azul"));
        Assert.Equal(new Outcome.Blocked(), await Ending(new SecureFieldRefusedException()));
        Assert.Equal(new Outcome.Failed("Parei: ali está “Excluir”, e isso eu só faço com a sua confirmação."), await Ending(new ChaseStoppedException("Excluir")));
    }

    private sealed class SeeingHands(Exception? problem = null) : IHands
    {
        public Task<string> FrontmostAppId() => Task.FromResult("local.loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<bool> CanSee() => Task.FromResult(true);
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(new Snapshot("local.loja", "Loja"));
        public Task Perform(HandAction action, CancellationToken cancel = default) => Task.CompletedTask;
        public Task<int?> Chase(Chase chase, Func<ChaseSignal> signal, Func<string, bool> mayClick, CancellationToken cancel = default) =>
            problem is null ? Task.FromResult<int?>(null) : throw problem;
    }

    [Fact] public async Task WaitHoldsTheClickUntilToldToGoOn()
    {
        LateButton hands = new(shownAt: 3);
        FollowUps followUps = new();
        followUps.Pause();
        var work = NewEngine(hands, new FakeBrain([[Done("x")]])).Run(new("Clica em Baixar assim que aparecer"), followUps: followUps);
        await Task.Delay(500);
        Assert.Empty(hands.Clicks);
        followUps.Resume();
        Assert.Equal(new Outcome.Done("Cliquei em “Baixar” assim que apareceu."), await work);
        Assert.Single(hands.Clicks);
    }

    [Fact] public async Task TheScreenIsReadAgainAfterAWait()
    {
        LateButton hands = new(shownAt: 1);
        FollowUps followUps = new();
        followUps.Pause();
        var work = NewEngine(hands, new FakeBrain([[Done("x")]])).Run(new("Clica em Baixar assim que aparecer"), followUps: followUps);
        await WaitUntil(() => hands.Looks > 0);
        followUps.Resume();
        Assert.Equal(new Outcome.Done("Cliquei em “Baixar”."), await work);
        Assert.Equal([new HandAction.Press(201)], hands.Clicks);
    }

    [Fact] public async Task WhatIsSaidMeanwhileGoesToTheModelBeforeAnyClick()
    {
        LateButton hands = new(shownAt: 4);
        FakeBrain brain = new([[Done("Tudo bem, não clico.")]]);
        FollowUps followUps = new();
        var work = NewEngine(hands, brain).Run(new("Clica em Baixar assim que aparecer"), followUps: followUps);
        await WaitUntil(() => hands.Looks > 0);
        followUps.Add(new("não clica mais"));
        Assert.Equal(new Outcome.Done("Tudo bem, não clico."), await work);
        Assert.Empty(hands.Clicks);
        Assert.Equal(["não clica mais"], brain.Requests[0].Later);
    }

    [Fact] public async Task ADirectCommandAlreadyCorrectedGoesToTheModel()
    {
        LateButton hands = new(shownAt: 1);
        FakeBrain brain = new([[Done("Certo.")]]);
        FollowUps followUps = new();
        followUps.Add(new("não clica"));
        Assert.Equal(new Outcome.Done("Certo."), await NewEngine(hands, brain).Run(new("Clica em Baixar"), followUps: followUps));
        Assert.Empty(hands.Clicks);
        Assert.Equal(["não clica"], brain.Requests[0].Later);
    }

    [Fact] public async Task TheHandsAreToldToHoldAndToStop()
    {
        LateButton hands = new(shownAt: 1);
        FollowUps followUps = new();
        followUps.Pause();
        await NewEngine(hands, new FakeBrain([[Done("x")]])).Run(new("Fica clicando no quadrado azul"), followUps: followUps);
        followUps.Resume();
        Assert.Equal([ChaseSignal.Hold], hands.Signals);
        followUps.Add(new("agora no vermelho"));
        FakeBrain brain = new([[Done("Certo.")]]);
        Assert.Equal(new Outcome.Done("Certo."), await NewEngine(hands, brain).Run(new("Fica clicando no quadrado azul"), followUps: followUps));
        Assert.Equal([ChaseSignal.Hold, ChaseSignal.Stop], hands.Signals);
        Assert.Contains(brain.Requests[0].History, done => done.Contains("cliquei 7 vezes"));
    }

    [Fact] public async Task WithNothingSaidTheHandsGoOn()
    {
        LateButton hands = new(shownAt: 1);
        await NewEngine(hands, new FakeBrain([[Done("x")]])).Run(new("Fica clicando no quadrado azul"));
        Assert.Equal([ChaseSignal.Go], hands.Signals);
    }

    [Fact] public async Task StoppingEndsTheWait()
    {
        LateButton hands = new(shownAt: int.MaxValue);
        using CancellationTokenSource stop = new();
        var work = NewEngine(hands, new FakeBrain([[Done("x")]])).Run(new("Clica em Baixar assim que aparecer"), cancel: stop.Token);
        await Task.Delay(80);
        stop.Cancel();
        Assert.Equal(new Outcome.Cancelled(), await work);
        Assert.Empty(hands.Clicks);
    }
}
