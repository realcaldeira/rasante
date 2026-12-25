using System.Runtime.CompilerServices;

namespace Rasante.Core.Tests;

public class EngineTests
{
    /// <summary>Um app de verdade: demora a reagir, e cada leitura da tela dá números novos aos elementos.</summary>
    /// <param name="reaction">O que está na tela na enésima leitura depois do primeiro passo.</param>
    private sealed class SlowHands(Snapshot screen, Func<int, Snapshot> reaction) : IHands
    {
        private Snapshot screen = screen;
        private bool hasActed;
        private int readsSinceAction, reads;

        public Task<string> FrontmostAppId() => Task.FromResult(screen.AppId);
        public Task<string> WindowTitle() => Task.FromResult("");

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            hasActed = true;
            return Task.CompletedTask;
        }

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            reads++;
            if (hasActed) screen = reaction(readsSinceAction++);
            var elements = screen.Elements.Select((element, index) => element with { Ref = reads * 100 + index }).ToArray();
            return Task.FromResult(new Snapshot(screen.AppId, screen.AppName, screen.WindowTitle, elements));
        }
    }

    private sealed class Answer(bool accepts) : ICompanion
    {
        public List<string> Questions { get; } = [];

        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            Questions.Add(question);
            return Task.FromResult(accepts);
        }
    }

    /// <summary>Responde fora do formato nas primeiras vezes.</summary>
    private sealed class GarblingBrain(int times) : IBrain
    {
        private int left = times;
        public List<int> Failures { get; } = [];

        public IAsyncEnumerable<PlanLine> Plan(BrainRequest request, CancellationToken cancel = default)
        {
            Failures.Add(request.Failures);
            return Lines(--left >= 0);
        }

        private static async IAsyncEnumerable<PlanLine> Lines(bool isGarbled, [EnumeratorCancellation] CancellationToken cancel = default)
        {
            await Task.Yield();
            if (isGarbled) throw new InvalidPlanLineException("Claro!");
            yield return Done("Ok.");
        }
    }

    private static readonly ScreenElement Save = new(1, "button", "Salvar"), Send = new(2, "button", "Enviar"), Password = new(3, "field", "Senha", IsSecure: true);
    private static readonly Snapshot Notes = new("notepad", "Notas"), Mail = new("outlook", "Mail", elements: [Save, Send, Password]);

    private static Engine NewEngine(IHands hands, IBrain brain, bool accepts = true, TimeSpan? patience = null) =>
        new(new(["Mail", "Notas", "Google Chrome"]), hands, brain, new Answer(accepts), patience ?? TimeSpan.Zero);

    private static Engine NewEngine(IHands hands, IBrain brain, Answer companion) => new(new([]), hands, brain, companion, TimeSpan.Zero);

    private static FakeBrain Brain(params PlanLine[][] rounds) => new(rounds);

    [Fact] public async Task DirectCommandNeverCallsTheModel()
    {
        FakeHands hands = new([Mail]);
        var brain = Brain([Done()]);
        await NewEngine(hands, brain).Run(new("clica em Salvar"));
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task ClicksWhicheverReadingIsOnTheScreen()
    {
        FakeHands hands = new([Mail]);
        var brain = Brain([Done()]);
        await NewEngine(hands, brain).Run(TwoReadings("Clica em celular.", 0.93, "Clica em salvar", 0.54));
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task GivesTheModelBothReadingsWhenTheyDisagree()
    {
        var brain = Brain([Ignore]);
        var engine = NewEngine(new FakeHands([Mail]), brain);
        await engine.Run(TwoReadings("Escvem em maio paralela", 0.65, "Escreve um e-mail para Ana", 0.67));
        await engine.Run(new("Escreve um e-mail para Ana"));
        Assert.Equal(["Escreve um e-mail para Ana", "Escreve um e-mail para Ana"], brain.Requests.Select(request => request.Utterance));
        Assert.Equal(["Escvem em maio paralela", null], brain.Requests.Select(request => request.OtherReading));
    }

    [Fact] public async Task ModelTakesOverWhenTheTargetIsNotOnScreen()
    {
        var brain = Brain([Done("Não achei.")]);
        Assert.Equal(new Outcome.Done("Não achei."), await NewEngine(new FakeHands([Mail]), brain).Run(new("clica em Arquivar")));
        Assert.Equal(["clica em Arquivar", "clica em Arquivar"], brain.Requests.Select(request => request.Utterance));
        Assert.Equal([0, 1], brain.Requests.Select(request => request.Failures));
    }

    [Fact] public async Task FirstStepRunsWhileThePlanIsStillArriving()
    {
        FakeHands hands = new([Mail]);
        var seen = new List<int>();
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), Done()]], async _ =>
        {
            await WaitUntil(() => hands.Performed.Length > 0);
            seen.Add(hands.Performed.Length);
        });
        await NewEngine(hands, brain).Run(new("grava esse rascunho"));
        Assert.Equal(1, seen[0]);
    }

    [Fact] public async Task IrreversibleClickWaitsForAYes()
    {
        FakeHands declinedHands = new([Mail]), acceptedHands = new([Mail]);
        PlanLine[] plan = [Do(new Step.ClickRef(2)), Done("Enviado.")];
        Assert.Equal(new Outcome.Declined(), await NewEngine(declinedHands, Brain(plan), accepts: false).Run(new("manda esse email")));
        Assert.Empty(declinedHands.Performed);
        Assert.Equal(new Outcome.Done("Enviado."), await NewEngine(acceptedHands, Brain(plan)).Run(new("manda esse email")));
        Assert.Equal([new HandAction.Press(2)], acceptedHands.Performed);
    }

    /// <summary>"Excluir" pode ser só uma parte do que está escrito no botão.</summary>
    [Theory]
    [InlineData("clica em excluir")]
    [InlineData("tira isso daqui")]
    public async Task TheQuestionNamesTheWholeButton(string request)
    {
        FakeHands hands = new([new("chrome", "Google Chrome", elements: [new(1, "button", "Excluir conta e todos os dados")])]);
        Answer companion = new(accepts: false);
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, Brain([Do(new Step.ClickRef(1))]), companion).Run(new(request)));
        Assert.Equal(["Posso clicar em “Excluir conta e todos os dados”?"], companion.Questions);
    }

    private static readonly Snapshot Orders = new("loja", "Loja", elements:
        [new(1, "button", "Pedido 104"), new(2, "button", "Excluir"), new(3, "button", "Pedido 105"), new(4, "button", "Excluir"), new(5, "button", "Esvaziar"), new(6, "text", "Esvaziar"), new(7, "button", "Filtrar")]);
    private const string ShownQuestion = "Posso clicar em “Excluir”? É o que marquei na tela.";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheQuestionShowsWhichOfTheEqualButtons(bool isAccepted)
    {
        async Task<(HandAction[] Performed, List<string> Questions)> Ask(int number)
        {
            FakeHands hands = new([Orders]);
            Answer companion = new(isAccepted);
            await NewEngine(hands, Brain([Do(new Step.ClickRef(number)), Done()], [Done()]), companion).Run(new("tira esse pedido daqui"));
            return (hands.Performed, companion.Questions);
        }
        var (repeated, asked) = await Ask(4);
        Assert.Equal([ShownQuestion], asked);
        Assert.Equal([new HandAction.Flag(4), new HandAction.Unflag(), .. isAccepted ? [new HandAction.Press(4)] : Array.Empty<HandAction>()], repeated);
        var (only, plain) = await Ask(5);
        Assert.Equal(["Posso clicar em “Esvaziar”?"], plain);
        Assert.Equal(isAccepted ? [new HandAction.Press(5)] : [], only);
    }

    [Fact] public async Task WithNothingMarkedTheQuestionDoesNotSpeakOfIt()
    {
        FakeHands hands = new([Orders], new ElementGoneException());
        Answer companion = new(accepts: true);
        await NewEngine(hands, Brain([Do(new Step.ClickRef(4)), Done()], [Done()]), companion).Run(new("tira esse pedido daqui"));
        Assert.Equal(["Posso clicar em “Excluir”?"], companion.Questions);
        Assert.Equal([new HandAction.Press(4)], hands.Performed);
    }

    private sealed class Strict(Snapshot screen) : IHands
    {
        public List<HandAction> Performed { get; } = [];
        public Task<string> FrontmostAppId() => Task.FromResult(screen.AppId);
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(screen);

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            cancel.ThrowIfCancellationRequested();
            Performed.Add(action);
            return Task.CompletedTask;
        }
    }

    private sealed class Interrupting(CancellationTokenSource stop) : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            stop.Cancel();
            return Task.FromResult(false);
        }
    }

    [Fact] public async Task TheMarkGoesAwayWhenTheRequestIsDropped()
    {
        Strict hands = new(Orders);
        using CancellationTokenSource stop = new();
        Engine engine = new(new([]), hands, Brain([Do(new Step.ClickRef(4)), Done()]), new Interrupting(stop), TimeSpan.Zero);
        Assert.Equal(new Outcome.Cancelled(), await engine.Run(new("tira esse pedido daqui"), cancel: stop.Token));
        Assert.Equal([new HandAction.Flag(4), new HandAction.Unflag()], hands.Performed);
    }

    [Fact] public async Task NothingIsMarkedWhileThePersonStillSpeaks()
    {
        FakeHands hands = new([Orders]);
        Answer companion = new(accepts: false);
        PlanLine[] plan = [Do(new Step.ClickRef(4)), Done()];
        var brain = Brain(plan, plan);
        var engine = NewEngine(hands, brain, companion);
        var start = Assert.IsType<Engine.HeadStart>(engine.HeadStartOn(new("Tira o pedido 105 da lista e clica")));
        await start.Finished();
        Assert.Single(brain.Requests);
        Assert.Empty(hands.Performed);
        Assert.Equal(new Outcome.Declined(), await engine.Run(new("Tira o pedido 105 da lista e clica em Filtrar"), start));
        Assert.Equal([ShownQuestion], companion.Questions);
        Assert.Equal([new HandAction.Flag(4), new HandAction.Unflag()], hands.Performed);
    }

    /// <summary>Diz sim, mas troca de app enquanto a pergunta está na tela.</summary>
    private sealed class Distracted(FakeHands hands) : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            hands.BringToFront(new("slack", "Slack", elements: [Send]));
            return Task.FromResult(true);
        }
    }

    [Fact] public async Task AYesDoesNotServeAnotherAppThatCameToTheFront()
    {
        FakeHands hands = new([Mail]);
        var brain = Brain([Do(new Step.ClickRef(2)), Done("Enviado.")], [Done("Ok.")]);
        Assert.Equal(new Outcome.Done("Ok."), await new Engine(new([]), hands, brain, new Distracted(hands), TimeSpan.Zero).Run(new("manda esse email")));
        Assert.Empty(hands.Performed);
    }

    public static readonly TheoryData<Step> PlainAnswers = [new Step.ClickRef(3), new Step.Key("return")];

    [Theory, MemberData(nameof(PlainAnswers))]
    public async Task ThePlainAnswerToAWarningIsYours(Step step)
    {
        FakeHands hands = new([new("notepad", "Notas", elements: [new(1, "text", "Excluir 3 itens?"), new(2, "button", "Cancelar"), new(3, "button", "OK")])]);
        Answer companion = new(accepts: false);
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, Brain([Do(step), Done()]), companion).Run(new("vai em frente com isso")));
        Assert.Empty(hands.Performed);
        Assert.EndsWith("? A tela diz: “Excluir 3 itens?”", companion.Questions[0]);
    }

    /// <summary>O aviso só vale para o botão perto dele, senão toda página que fala em excluir travaria.</summary>
    [Fact] public async Task AFarAwayWarningDoesNotCount()
    {
        ScreenElement[] elements = [new(90, "text", "Excluir 3 itens?"), .. Enumerable.Range(10, 31).Select(number => new ScreenElement(number, "text", $"linha {number}")), new(3, "button", "OK")];
        FakeHands hands = new([new("notepad", "Notas", elements: elements)]);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(hands, Brain([Do(new Step.ClickRef(3)), Done("Ok.")]), accepts: false).Run(new("vai em frente com isso")));
        Assert.Equal([new HandAction.Press(3)], hands.Performed);
    }

    /// <summary>Apontar não muda nada, nem num botão perigoso.</summary>
    [Fact] public async Task PointsWithoutAskingOrClicking()
    {
        FakeHands hands = new([Mail]);
        Assert.Equal(new Outcome.Done("É este."), await NewEngine(hands, Brain([Do(new Step.PointRef(2)), Done("É este.")]), accepts: false).Run(new("onde fica o botão de enviar")));
        Assert.Equal([new HandAction.Point(2)], hands.Performed);
    }

    [Fact] public async Task AsksBeforeReplacingAWholeNote()
    {
        ScreenElement text = new(1, "field", "Texto da nota", "Senha do portão: perguntar ao síndico.\nLigar para o eletricista.");
        FakeHands hands = new([new("notepad", "Notas", elements: [text])]);
        Answer companion = new(accepts: false);
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, Brain([Do(new Step.Fill(1, "comprar leite")), Done()]), companion).Run(new("escreve comprar leite")));
        Assert.Empty(hands.Performed);
        Assert.Equal(["Posso preencher “Texto da nota” com “comprar leite”, no lugar do texto que já está lá?"], companion.Questions);
    }

    private static readonly Snapshot Chat = new("chrome", "Google Chrome", "WhatsApp - Google Chrome");

    [Fact] public async Task AsksBeforeSendingInAChatOpenInTheBrowser()
    {
        FakeHands hands = new([Chat]);
        var brain = Brain([Do(new Step.Type("chego às nove")), Do(new Step.Key("return")), Done()]);
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, brain, accepts: false).Run(new("responde que eu chego às nove")));
        Assert.Equal([new HandAction.Type("chego às nove")], hands.Performed);
    }

    /// <summary>A leitura foi feita noutro app: o título dela não diz nada sobre a janela em que o Enter cai.</summary>
    [Fact] public async Task AsksBeforeSendingInAChatThePlanItselfOpened()
    {
        FakeHands hands = new([Mail, Chat]);
        var brain = Brain([Do(new Step.OpenApp("Google Chrome")), Do(new Step.Type("oi")), Do(new Step.Key("return")), Done()]);
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, brain, accepts: false).Run(new("manda oi lá no navegador")));
        Assert.Equal([new HandAction.OpenApp("Google Chrome"), new HandAction.Type("oi")], hands.Performed);
    }

    /// <summary>Uma resposta só chegou a clicar 150 vezes seguidas. Numa loja, seria uma compra.</summary>
    [Fact] public async Task AsksBeforeClickingTooManyTimesInARow()
    {
        FakeHands hands = new([Mail]);
        var clicks = Enumerable.Repeat(Do(new Step.ClickRef(1)), 60).ToArray();
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, Brain(clicks), accepts: false).Run(new("aumenta bastante")));
        Assert.Equal(Engine.ManyClicks, hands.Performed.Length);
    }

    [Fact] public async Task AsksBeforeClickingTooManyDifferentButtonsToo()
    {
        FakeHands hands = new([new("loja", "Loja", elements: [.. Enumerable.Range(1, 60).Select(number => new ScreenElement(number, "button", $"Adicionar item {number}"))])]);
        PlanLine[] clicks = [.. Enumerable.Range(1, 60).Select(number => Do(new Step.ClickRef(number)))];
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, Brain(clicks), accepts: false).Run(new("enche o carrinho com tudo daqui")));
        Assert.Equal(Engine.ManyClicks, hands.Performed.Length);
    }

    [Fact] public async Task LooksAgainWithTheNewScreenAndWhatWasDone()
    {
        var brain = Brain([Do(new Step.OpenApp("Notas")), Look], [Done("Pronto.")]);
        Assert.Equal(new Outcome.Done("Pronto."), await NewEngine(new FakeHands([Mail, Notes]), brain).Run(new("anota uma ideia")));
        Assert.Equal(["Mail", "Notas"], brain.Requests.Select(request => request.Snapshot.AppName));
        Assert.Single(brain.Requests[^1].History);
    }

    [Fact] public async Task WaitsForTheAppToReactBeforeLookingAgain()
    {
        Snapshot loading = new("outlook", "Mail", "Carregando"), loaded = new("outlook", "Mail", "Enviadas", [Save]);
        SlowHands hands = new(Mail, read => new[] { Mail, Mail, loading, loaded, loaded }[Math.Min(read, 4)]);
        var brain = Brain([Do(new Step.Key("ctrl+2")), Look], [Done("Pronto.")]);
        Assert.Equal(new Outcome.Done("Pronto."), await NewEngine(hands, brain, patience: Seconds(2)).Run(new("mostra as enviadas")));
        Assert.Equal(["", "Enviadas"], brain.Requests.Select(request => request.Snapshot.WindowTitle));
    }

    [Fact] public async Task TheFirstLookAfterOpeningAnAppWaitsForItToFinish()
    {
        Snapshot full = new("notepad", "Notas", elements: [Save]);
        SlowHands hands = new(Mail, read => read == 0 ? Notes : full);
        var brain = Brain([Do(new Step.Type("leite")), Done("Ok.")]);
        var engine = NewEngine(hands, brain, patience: Seconds(2));
        await engine.Run(new("abre as notas e escreve leite"), engine.HeadStartOn(new("abre as notas e escreve")));
        Assert.Equal([1], brain.Requests.Select(request => request.Snapshot.Elements.Count));
    }

    [Fact] public async Task AScreenThatNeverStopsChangingDoesNotHoldTheRequest()
    {
        SlowHands hands = new(Mail, read => new("outlook", "Mail", $"{read} s"));
        var brain = Brain([Do(new Step.Key("space")), Look], [Done("Pronto.")]);
        var start = Clock.Now;
        Assert.Equal(new Outcome.Done("Pronto."), await NewEngine(hands, brain, patience: Milliseconds(80)).Run(new("toca o vídeo")));
        Assert.True(Clock.Now - start < Seconds(5));
    }

    [Fact] public async Task FailedStepLeadsToAnotherLookInsteadOfGuessing()
    {
        FakeHands hands = new([Mail], new StaleElement());
        var brain = Brain([Do(new Step.ClickRef(1)), Do(new Step.Type("não digitar"))], [Done("Ok.")]);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(hands, brain).Run(new("grava e escreve")));
        Assert.Empty(hands.Performed);
        Assert.Equal([0, 1], brain.Requests.Select(request => request.Failures));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AnAnswerOutOfFormatIsAskedOnlyOnceMore(int times)
    {
        GarblingBrain brain = new(times);
        Outcome expected = times == 1 ? new Outcome.Done("Ok.") : new Outcome.Failed("O modelo respondeu fora do formato combinado.");
        Assert.Equal(expected, await NewEngine(new FakeHands([Mail]), brain).Run(new("grava isso")));
        Assert.Equal([0, 1], brain.Failures);
    }

    /// <summary>Pedir licença para uma tecla que não existe só faria você dizer "sim" para nada.</summary>
    [Fact] public async Task AnUnknownShortcutGoesBackToTheModelWithoutAsking()
    {
        var brain = Brain([Do(new Step.Key("ctrl+banana"))], [Done("Ok.")]);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(new FakeHands([Mail]), brain, accepts: false).Run(new("faz aquilo")));
        Assert.Equal(["falhou: apertar ctrl+banana."], brain.Requests[^1].History);
    }

    [Fact] public async Task UnknownElementLeadsToAnotherLook()
    {
        FakeHands hands = new([Mail]);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(hands, Brain([Do(new Step.ClickRef(99))], [Done("Ok.")])).Run(new("grava isso")));
        Assert.Empty(hands.Performed);
    }

    [Fact] public async Task DoesNothingWhenTheSpeechWasNotForTheComputer()
    {
        FakeHands hands = new([Mail]);
        Assert.Equal(new Outcome.Ignored(), await NewEngine(hands, Brain([Ignore, Do(new Step.ClickRef(1))])).Run(new("amanhã eu passo aí")));
        Assert.Empty(hands.Performed);
    }

    /// <summary>No uso real, o modelo pediu para olhar de novo cinco vezes seguidas: ninguém contava a ele que já tinha olhado.</summary>
    [Fact] public async Task AnIdleLookIsToldToTheModelAndTheSecondCallsTheStrongerOne()
    {
        var brain = Brain([Look], [Look], [Done("Ok.")]);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(new FakeHands([Mail]), brain).Run(new("abre o terceiro resultado")));
        Assert.Equal([0, 1, 2], brain.Requests.Select(request => request.History.Count));
        Assert.All(brain.Requests[^1].History, done => Assert.StartsWith("falhou", done));
        Assert.Equal([0, 0, 1], brain.Requests.Select(request => request.Failures));
    }

    /// <summary>Com duas Anas na tela, o modelo rápido abria a primeira sem perguntar.</summary>
    [Fact] public async Task DoesNotChooseAloneBetweenTwoPeopleWithTheSameName()
    {
        var people = new Snapshot("conversas", "Conversas", elements: [new(1, "row", "Ana Lima"), new(2, "row", "Ana Souza")]);
        var hands = new FakeHands([people]);
        var brain = Brain([Do(new Step.ClickRef(1)), Done("Abri.")], [new PlanLine.Ask("Qual Ana?")]);
        Assert.Equal(new Outcome.Asked("Qual Ana?"), await NewEngine(hands, brain).Run(new("abre a conversa com a Ana")));
        Assert.Empty(hands.Performed);
        Assert.Equal([0, 1], brain.Requests.Select(request => request.Failures));
        Assert.Empty(brain.Requests[^1].History);
        // O forte pode saber qual é, pelo que foi dito antes, e aí não há pergunta.
        var known = new FakeHands([people]);
        var sure = Brain([Do(new Step.ClickRef(1)), Done("Abri.")]);
        Assert.Equal(new Outcome.Done("Abri."), await NewEngine(known, sure).Run(new("abre a conversa com a Ana")));
        Assert.Equal([new HandAction.Press(1)], known.Performed);
        Assert.Equal(2, sure.Requests.Length);
    }

    [Fact] public async Task AsksInsteadOfLookingForever()
    {
        var brain = Brain([Look]);
        Assert.IsType<Outcome.Asked>(await NewEngine(new FakeHands([Mail]), brain).Run(new("abre o terceiro resultado")));
        Assert.Equal(Engine.MaxIdleLooks, brain.Requests.Length);
    }

    /// <summary>No uso real, um clique que não pegou foi repetido por 20 segundos: o sistema dizia que deu certo, e o modelo acreditava.</summary>
    [Fact] public async Task TheModelIsToldWhenAStepChangedNothingOnScreen()
    {
        var still = Brain([Do(new Step.ClickRef(1)), Look], [Done("Ok.")]);
        await NewEngine(new FakeHands([Mail]), still).Run(new("abre o rascunho"));
        Assert.Equal(2, still.Requests[^1].History.Count);
        Assert.Contains("não mudou", still.Requests[^1].History[^1]);
        Assert.Equal([0, 0], still.Requests.Select(request => request.Failures));

        var moved = Brain([Do(new Step.OpenApp("Notas")), Look], [Done("Ok.")]);
        await NewEngine(new FakeHands([Mail, Notes]), moved).Run(new("abre as notas para anotar"));
        Assert.DoesNotContain(moved.Requests[^1].History, done => done.Contains("não mudou"));
    }

    [Fact] public async Task ALookAfterAStepIsNotIdle()
    {
        var brain = Brain([Look], [Do(new Step.Key("space")), Look], [Look], [Done("Ok.")]);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(new FakeHands([Mail]), brain).Run(new("toca o vídeo")));
        Assert.Equal([0, 0, 0, 0], brain.Requests.Select(request => request.Failures));
    }

    [Fact] public async Task GivesUpAfterTooManyRounds()
    {
        var brain = Brain([.. Enumerable.Range(0, Engine.MaxRounds).Select(round => new[] { Do(new Step.Type($"{round}")), Look })]);
        Assert.IsType<Outcome.Failed>(await NewEngine(new FakeHands([Mail]), brain).Run(new("faz algo impossível")));
        Assert.Equal(Engine.MaxRounds, brain.Requests.Length);
    }

    [Fact] public async Task NeverFillsAPasswordField()
    {
        FakeHands hands = new([Mail]);
        Assert.Equal(new Outcome.Blocked(), await NewEngine(hands, Brain([Do(new Step.Fill(3, "123")), Done()])).Run(new("põe a senha 123")));
        Assert.Empty(hands.Performed);
    }

    [Fact] public async Task NeverTypesWhileAPasswordFieldHasFocus()
    {
        var brain = Brain([Done()]);
        Assert.Equal(new Outcome.Blocked(), await NewEngine(new FakeHands([Mail], new SecureFieldRefusedException()), brain).Run(new("digita 123")));
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task JudgesEachStepByTheAppInFrontAtThatMoment()
    {
        FakeHands hands = new([Mail, new("whatsapp.root", "WhatsApp")]);
        var brain = Brain([Do(new Step.OpenApp("WhatsApp")), Do(new Step.Key("return")), Done()]);
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, brain, accepts: false).Run(new("manda o que está escrito")));
        Assert.Equal([new HandAction.OpenApp("WhatsApp")], hands.Performed);
    }

    [Fact] public async Task ForgetsReferencesOfTheAppThatLeftTheFront()
    {
        FakeHands hands = new([Mail, Notes]);
        var brain = Brain([Do(new Step.OpenApp("Notas")), Do(new Step.ClickRef(1))], [Done("Ok.")]);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(hands, brain).Run(new("vai nas notas e grava")));
        Assert.Equal([new HandAction.OpenApp("Notas")], hands.Performed);
    }

    public static readonly TheoryData<Step> Blind = [new Step.Type("ligar para o Pedro"), new Step.Key("ctrl+v"), ScrollDown];

    /// <summary>Você dita uma nota e abre a conversa do trabalho enquanto o modelo ainda responde.</summary>
    [Theory, MemberData(nameof(Blind))]
    public async Task NeverActsOnAnAppThatCameToTheFrontMeanwhile(Step step)
    {
        FakeHands hands = new([Notes]);
        FakeBrain brain = new([[Do(new Step.Key("ctrl+n")), Do(step)], [Done("Ok.")]], async _ =>
        {
            await WaitUntil(() => hands.Performed.Length > 0);
            hands.BringToFront(new("slack", "Slack"));
        });
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(hands, brain).Run(new("anota ligar para o Pedro")));
        Assert.Equal([new HandAction.Key("ctrl+n")], hands.Performed);
        Assert.EndsWith("O app da frente deixou de ser Notas.", brain.Requests[^1].History[^1]);
    }

    [Fact] public async Task GoesOnInTheAppThePlanItselfOpened()
    {
        FakeHands hands = new([Mail, Notes]);
        var brain = Brain([Do(new Step.OpenApp("Notas")), Do(new Step.Type("leite")), Done("Anotei.")]);
        Assert.Equal(new Outcome.Done("Anotei."), await NewEngine(hands, brain).Run(new("anota leite")));
        Assert.Equal([new HandAction.OpenApp("Notas"), new HandAction.Type("leite")], hands.Performed);
    }

    private static readonly Snapshot Vault = new("1password", "Senhas", "Banco", [Save]);

    [Fact] public async Task NeverSendsABlockedAppToTheModel()
    {
        var brain = Brain([Done()]);
        Assert.Equal(new Outcome.Blocked(), await NewEngine(new FakeHands([Vault]), brain).Run(new("qual é a minha senha do banco")));
        Assert.Empty(brain.Requests);
    }

    // Pedido adiantado

    [Fact] public async Task APlanAskedEarlyRunsNothingUntilTheSentenceEnds()
    {
        FakeHands hands = new([Mail]);
        var brain = Brain([Do(new Step.ClickRef(1)), Done("Gravei.")]);
        var engine = NewEngine(hands, brain);
        var early = engine.Anticipate(new("grava esse rascunho"));
        await WaitUntil(() => brain.Requests.Length == 1);
        await Task.Delay(30);
        Assert.Single(brain.Requests);
        Assert.Empty(hands.Performed);
        Assert.Equal(new Outcome.Done("Gravei."), await engine.Run(new("Grava esse rascunho."), early: early));
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task ASentenceThatWentOnIsPlannedAgain()
    {
        FakeHands hands = new([Mail]);
        var brain = Brain([Do(new Step.ClickRef(1)), Done("errado")], [Ignore]);
        var engine = NewEngine(hands, brain);
        var early = engine.Anticipate(new("grava esse rascunho"));
        await WaitUntil(() => brain.Requests.Length == 1);
        Assert.Equal(new Outcome.Ignored(), await engine.Run(new("grava esse rascunho amanhã"), early: early));
        Assert.Empty(hands.Performed);
        Assert.Equal(["grava esse rascunho", "grava esse rascunho amanhã"], brain.Requests.Select(request => request.Utterance));
        Assert.True(brain.Stops[0].IsCancellationRequested);
    }

    [Fact] public void ADirectCommandIsNeverAskedEarly() => Assert.Null(NewEngine(new FakeHands([Mail]), Brain([Done()])).Anticipate(new("clica em Salvar")));

    [Fact] public async Task ABlockedAppIsNotSentEarlyEither()
    {
        var brain = Brain([Done()]);
        var engine = NewEngine(new FakeHands([Vault]), brain);
        var early = engine.Anticipate(new("qual é a minha senha do banco"));
        Assert.Equal(new Outcome.Blocked(), await engine.Run(new("qual é a minha senha do banco"), early: early));
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task DroppingAnEarlyRequestStopsIt()
    {
        bool? wasStopped = null;
        FakeBrain brain = new([[Look, Look]], async stop =>
        {
            await Task.Delay(Seconds(5), stop).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            wasStopped ??= stop.IsCancellationRequested;
        });
        var early = NewEngine(new FakeHands([Mail]), brain).Anticipate(new("grava esse rascunho"));
        Assert.NotNull(early);
        await WaitUntil(() => brain.Requests.Length == 1);
        early.Dispose();
        await WaitUntil(() => wasStopped is not null);
        Assert.True(wasStopped);
    }

    // Largada

    [Fact] public void OpensNothingWhenOneReadingHeardANo() =>
        Assert.Null(NewEngine(new FakeHands([Mail]), Brain([Done()])).HeadStartOn(TwoReadings("Abre as notas e escreve", 0.7, "Não abre as notas e escreve", 0.6)));

    [Fact] public async Task OpensTheFirstAppWhileTheRestIsStillBeingSaid()
    {
        FakeHands hands = new([Mail, Notes]);
        var brain = Brain([Do(new Step.Type("leite")), Done("Anotei.")]);
        var engine = NewEngine(hands, brain);
        var start = engine.HeadStartOn(new("abre as notas e escreve"));
        await WaitUntil(() => hands.Performed.Length > 0);
        Assert.Equal([new HandAction.OpenApp("Notas")], hands.Performed);
        Assert.Empty(brain.Requests);
        Assert.Equal(new Outcome.Done("Anotei."), await engine.Run(new("Abre as notas e escreve leite."), start));
        Assert.Equal([new HandAction.OpenApp("Notas"), new HandAction.Type("leite")], hands.Performed);
        Assert.Equal("Notas", Assert.Single(brain.Requests).Snapshot.AppName);
        Assert.Equal(["abrir Notas"], brain.Requests[0].History);
    }

    [Fact] public async Task TheEarlyRequestWaitsForTheAppThatIsOpening()
    {
        var brain = Brain([Do(new Step.Type("leite")), Done("Ok.")]);
        var engine = NewEngine(new FakeHands([Mail, Notes]), brain);
        var start = engine.HeadStartOn(new("abre as notas e escreve"));
        var early = engine.Anticipate(new("abre as notas e escreve leite"), start);
        Assert.Equal(new Outcome.Done("Ok."), await engine.Run(new("abre as notas e escreve leite"), start, early));
        Assert.Equal("Notas", Assert.Single(brain.Requests).Snapshot.AppName);
        Assert.Equal(["abrir Notas"], brain.Requests[0].History);
    }

    [Fact] public async Task AnAppThatFailsToOpenIsNotToldAsDone()
    {
        var brain = Brain([Ignore]);
        var engine = NewEngine(new FakeHands([Mail], new StaleElement()), brain);
        await engine.Run(new("abre as notas e escreve leite"), engine.HeadStartOn(new("abre as notas e escreve")));
        Assert.Empty(Assert.Single(brain.Requests).History);
    }

    [Fact] public async Task TheModelMayAlsoNameOnlyPartOfTheApp()
    {
        FakeHands hands = new([Mail]);
        await NewEngine(hands, Brain([Do(new Step.OpenApp("Chrome")), Done()])).Run(new("quero navegar na internet"));
        Assert.Equal([new HandAction.OpenApp("Google Chrome")], hands.Performed);
    }

    [Fact] public async Task StoppingLeavesTheRestOfThePlanUndone()
    {
        FakeHands hands = new([Mail]);
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), Do(new Step.Type("não digitar")), Done()]], stop => Task.Delay(600, stop));
        using var stop = new CancellationTokenSource();
        var run = NewEngine(hands, brain).Run(new("grava e escreve"), cancel: stop.Token);
        await WaitUntil(() => hands.Performed.Length > 0);
        stop.Cancel();
        Assert.Equal(new Outcome.Cancelled(), await run);
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
    }

    [Fact] public async Task RunsSeveralCommandsWithoutTheModel()
    {
        FakeHands hands = new([Notes, Mail]);
        var brain = Brain([Done()]);
        Assert.Equal(new Outcome.Done(""), await NewEngine(hands, brain).Run(new("abre o Mail e clica em salvar e desce")));
        Assert.Equal([new HandAction.OpenApp("Mail"), new HandAction.Press(1), new HandAction.Scroll(ScrollDirection.Down)], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task TheModelGoesOnFromWhereTheSequenceStopped()
    {
        var brain = Brain([Do(ScrollDown), Done("Ok.")]);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(new FakeHands([Notes, Mail]), brain).Run(new("abre o Mail e clica em arquivar")));
        Assert.Equal(["abrir Mail"], Assert.Single(brain.Requests).History);
    }

    [Fact] public async Task ACorrectionInTheSameSentenceGoesApart()
    {
        var brain = Brain([Ignore]);
        await NewEngine(new FakeHands([Mail]), brain).Run(new("bota quatro na quantidade não bota dois"));
        Assert.Equal("bota quatro na quantidade", Assert.Single(brain.Requests).Utterance);
        Assert.Equal(["não, bota dois"], brain.Requests[0].Later);
    }

    /// <summary>"Grava isso… não, espera, desce": o que vem depois muda o que falta fazer.</summary>
    [Fact] public async Task WhatIsSaidMeanwhileChangesTheRestOfThePlan()
    {
        FakeHands hands = new([Mail]);
        FollowUps followUps = new();
        var wasSaid = 0;
        FakeBrain brain = new([[Do(new Step.ClickRef(1)), Do(new Step.Type("errado")), Done()], [Do(ScrollDown), Done("Ok.")]], async _ =>
        {
            await WaitUntil(() => hands.Performed.Length > 0);
            if (Interlocked.Exchange(ref wasSaid, 1) == 0) followUps.Add(new("não, só desce"));
        });
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(hands, brain).Run(new("grava e escreve"), recent: ["“abre o Mail” → feito"], followUps: followUps));
        Assert.Equal([new HandAction.Press(1), new HandAction.Scroll(ScrollDirection.Down)], hands.Performed);
        Assert.Equal([[], ["não, só desce"]], brain.Requests.Select(request => request.Later));
        Assert.All(brain.Requests, request => Assert.Equal(["“abre o Mail” → feito"], request.Recent));
        Assert.Equal(["clicar em “Salvar”"], brain.Requests[^1].History);
    }

    /// <summary>O registro leva só tempos e tipos, nunca o que foi dito ou lido.</summary>
    [Fact] public async Task TheLogCarriesNothingOfWhatWasSaid()
    {
        var written = new List<string>();
        void Sink(string category, string text) { lock (written) written.Add($"{category}: {text}"); }
        Log.Sink += Sink;
        await NewEngine(new FakeHands([Mail]), Brain([Do(new Step.Type("zebra")), Done("zebra zebra")])).Run(new("escreve zebra aqui"));
        Log.Sink -= Sink;
        lock (written)
        {
            Assert.Contains(written, line => line.StartsWith("plano: type aos "));
            Assert.DoesNotContain(written, line => line.Contains("zebra"));
        }
    }
}
