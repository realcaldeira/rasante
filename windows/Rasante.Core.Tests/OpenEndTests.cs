namespace Rasante.Core.Tests;

public class OpenEndTests
{
    private sealed class Shop(Dictionary<string, ScreenElement[]> pages, string start) : IHands
    {
        private readonly HashSet<string> marked = [];
        private string page = start;
        public List<string> Pressed { get; } = [];

        private Snapshot Screen => new("local.loja", "Loja", elements:
            [.. pages[page].Select(item => item.Role == "radio" ? item with { Value = marked.Contains(page + item.Label) ? "checked" : "unchecked" } : item)]);

        public Task<string> FrontmostAppId() => Task.FromResult("local.loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Screen);
        public Task<Snapshot?> Peek(CancellationToken cancel = default) => Task.FromResult<Snapshot?>(Screen);

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            var number = action switch { HandAction.Press(var pressed, _) => pressed, HandAction.Fill(var field, _) => field, _ => 0 };
            if (pages[page].FirstOrDefault(item => item.Ref == number) is not { } item)
            {
                Pressed.Add($"{action}");
                return Task.CompletedTask;
            }
            Pressed.Add(item.Label);
            if (item.Role == "radio") marked.Add(page + item.Label);
            page = (item.Label, page) switch
            {
                ("Voltar", _) => "Lista",
                ("Continuar", "Pedido") => "Entrega",
                ("Continuar", "Entrega") => "Revisão",
                _ => pages.ContainsKey(item.Label) ? item.Label : page,
            };
            return Task.CompletedTask;
        }
    }

    private sealed class Silent : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(true);
    }

    private static ScreenElement[] Client(string name, int first) =>
    [
        new(first, "text", name), new(first + 1, "radio", "Urgente"), new(first + 2, "field", "Recado"), new(first + 3, "button", "Salvar"), new(first + 4, "button", "Voltar"),
    ];

    private static readonly Dictionary<string, ScreenElement[]> Pages = new()
    {
        ["Lista"] = [new(1, "button", "Davi"), new(2, "button", "Rui"), new(3, "button", "Pedido")],
        ["Davi"] = Client("Davi Rocha", 10),
        ["Rui"] = Client("Rui Melo", 20),
        ["Pedido"] = [new(30, "field", "Cliente"), new(31, "button", "Continuar")],
        ["Entrega"] = [new(40, "radio", "Entregar em casa"), new(41, "button", "Continuar")],
        ["Revisão"] = [new(50, "text", "Revisão do pedido"), new(51, "button", "Finalizar pedido")],
    };

    private static PlanLine Click(int number) => Do(new Step.ClickRef(number));

    private static async Task<(Outcome Outcome, List<string> Pressed, FakeBrain Brain)> Run(string said, string start, params PlanLine[][] rounds)
    {
        Shop hands = new(Pages, start);
        FakeBrain brain = new(rounds);
        var outcome = await new Engine(new([]), hands, brain, new Silent(), Milliseconds(20)).Run(new(said));
        return (outcome, hands.Pressed, brain);
    }

    private static IEnumerable<bool> ToFinish(FakeBrain brain) => brain.Requests.Select(request => request.HasPageToFinish);

    public static readonly TheoryData<PlanLine> Changes = [Click(11), Do(new Step.Fill(12, "Ligar"))];

    [Theory, MemberData(nameof(Changes))]
    public async Task AChangeThatWasNotSavedIsNotDone(PlanLine change)
    {
        var (outcome, pressed, brain) = await Run("deixa o Davi como urgente para mim", "Lista",
            [Click(1), Look], [change, Look], [Done("O Davi está como urgente.")], [Click(13), Look], [Done("Salvei.")]);
        Assert.Equal(new Outcome.Done("Salvei."), outcome);
        Assert.Equal("Salvar", pressed[^1]);
        Assert.Equal([null, null, null, "O Davi está como urgente.", null], brain.Requests.Select(request => request.Claim));
        Assert.Equal([false, true, true, true, false], ToFinish(brain));
    }

    private static Task<Outcome> RunOnPage(string field, string said, params PlanLine[] plan)
    {
        Shop hands = new(new() { ["Página"] = [new(60, "field", field), new(61, "button", "Salvar")] }, "Página");
        return new Engine(new([]), hands, new FakeBrain([plan]), new Silent(), Milliseconds(20)).Run(new(said));
    }

    [Theory]
    [InlineData("Buscar cliente", "Achei a Ana.")]
    [InlineData("Pesquisar", "Achei a Ana.")]
    [InlineData("Recado", "Achei a Ana. Falta salvar.")]
    public async Task WhatIsTypedInASearchIsNotLeftUnsaved(string field, string told)
    {
        Step[] ways = [new Step.Fill(60, "Ana"), new Step.FillField(field, "Ana", true)];
        foreach (var way in ways) Assert.Equal(new Outcome.Done(told), await RunOnPage(field, "vê se tem alguma Ana por aí para mim", Do(way), Done("Achei a Ana.")));
    }

    [Theory]
    [InlineData("Busca", true)]
    [InlineData("Buscar", true)]
    [InlineData("Filtrar por nome", true)]
    [InlineData("Filtro", true)]
    [InlineData("Find a client", true)]
    [InlineData("Pesquisa", true)]
    [InlineData("Pesquisar", true)]
    [InlineData("Procurar", true)]
    [InlineData("Search", true)]
    [InlineData("Recado", false)]
    [InlineData("Nome", false)]
    [InlineData("", false)]
    public void ASearchFieldIsNotAChange(string field, bool isSearch)
    {
        Snapshot screen = new("local.loja", "Loja", elements: [new(1, "field", field)]);
        OpenEnd byNumber = new OpenEnd().Add(new Step.Fill(1, "Ana"), screen, 0), byName = new OpenEnd().Add(new Step.FillField(field, "Ana", true), screen, 0);
        Assert.Equal([!isSearch, !isSearch], new[] { byNumber, byName }.Select(end => end.IsUnsaved));
        Assert.Equal([!isSearch, !isSearch], new[] { byNumber, byName }.Select(end => end.HasChanged));
    }

    public static readonly TheoryData<PlanLine[], string> Sent = new()
    {
        { [Do(new Step.Fill(60, "Tinta")), Do(new Step.Key("return"))], "Coloquei a tinta." },
        { [Do(new Step.Type("Tinta\n"))], "Coloquei a tinta." },
        { [Do(new Step.Type("Tinta"))], "Coloquei a tinta. Falta salvar." },
        { [Do(new Step.Fill(60, "Tinta")), Do(new Step.Key("tab"))], "Coloquei a tinta. Falta salvar." },
        { [Do(new Step.Fill(60, "Tinta")), Do(new Step.Key("return")), Do(new Step.Fill(60, "Pincel"))], "Coloquei a tinta. Falta salvar." },
        { [Do(new Step.Fill(60, "Tinta")), Do(new Step.Key("return")), Do(new Step.Type("Pincel"))], "Coloquei a tinta. Falta salvar." },
    };

    [Theory, MemberData(nameof(Sent))]
    public async Task WhatWasSentWithReturnIsNotLeftUnsaved(PlanLine[] plan, string told) =>
        Assert.Equal(new Outcome.Done(told), await RunOnPage("Item", "bota aí uma tinta para mim", [.. plan, Done("Coloquei a tinta.")]));

    [Fact] public async Task WhatWasSavedIsNotCheckedAgain()
    {
        var (outcome, _, brain) = await Run("deixa o Davi como urgente para mim", "Lista", [Click(1), Look], [Click(11), Click(13), Look], [Done("Pronto.")]);
        Assert.Equal(new Outcome.Done("Pronto."), outcome);
        Assert.Equal(3, brain.Requests.Length);
    }

    [Fact] public async Task OnThePageThatWasAlreadyOpenTheSavingIsTheirs()
    {
        var (outcome, _, brain) = await Run("deixa como urgente para mim e olha se ficou bom", "Davi", [Click(11), Look], [Done("Ficou.")]);
        Assert.Equal(new Outcome.Done("Ficou. Falta salvar."), outcome);
        Assert.Equal([false, false], ToFinish(brain));
    }

    [Fact] public async Task AnotherPageOfTheSameKindIsNotTheOneThatWasOpen()
    {
        var (outcome, pressed, brain) = await Run("deixa o Rui como urgente para mim", "Davi",
            [Click(14), Look], [Click(2), Look], [Click(21), Look], [Done("Marquei.")], [Click(23), Look], [Done("Salvei.")]);
        Assert.Equal(new Outcome.Done("Salvei."), outcome);
        Assert.Equal(["Voltar", "Rui", "Urgente", "Salvar"], pressed);
        Assert.Equal([false, false, true, true, true, false], ToFinish(brain));
    }

    [Fact] public async Task WhoAskedNotToSaveIsNotAskedAgain()
    {
        var (outcome, _, brain) = await Run("deixa o Davi como urgente, mas não salva ainda", "Lista", [Click(1), Look], [Click(11), Look], [Done("Marquei, sem salvar.")]);
        Assert.Equal(new Outcome.Done("Marquei, sem salvar."), outcome);
        Assert.Equal([false, false, false], ToFinish(brain));
    }

    [Fact] public async Task OpeningAPageIsNotAChange()
    {
        var (outcome, _, brain) = await Run("mostra o Davi e me diz se tem recado", "Lista", [Click(1), Look], [Done("Não tem.")]);
        Assert.Equal(new Outcome.Done("Não tem."), outcome);
        Assert.Equal(2, brain.Requests.Length);
    }

    [Fact] public async Task ASequenceOfPagesThatStillGoesOnIsNotDone()
    {
        var (outcome, pressed, brain) = await Run("monta um pedido para o Davi, com entrega em casa, e para na revisão", "Lista",
            [Click(3), Look], [Do(new Step.Fill(30, "Davi")), Click(31), Look], [Done("Parei na revisão.")], [Click(41), Look], [Done("Parei na revisão.")]);
        Assert.Equal(new Outcome.Done("Parei na revisão."), outcome);
        Assert.Equal(["Pedido", "Cliente", "Continuar", "Continuar"], pressed);
        Assert.Equal([null, null, null, "Parei na revisão.", null], brain.Requests.Select(request => request.Claim));
        Assert.Equal([false, true, true, true, false], ToFinish(brain));
    }

    [Fact] public async Task NorIsItCheckedOnTheSequenceTheUserWasIn()
    {
        var (outcome, _, brain) = await Run("preenche o cliente com o Davi, continua e me diz como fica a entrega", "Pedido",
            [Do(new Step.Fill(30, "Davi")), Click(31), Look], [Done("A entrega é em casa.")]);
        Assert.Equal(new Outcome.Done("A entrega é em casa."), outcome);
        Assert.Equal([false, false], ToFinish(brain));
    }

    [Fact] public async Task ThePageAfterASavedOneIsToFinishToo()
    {
        var (outcome, _, brain) = await Run("deixa o Davi e o Rui como urgentes para mim", "Lista",
            [Click(1), Look], [Click(11), Click(13), Look], [Click(14), Do(new Step.Click("Rui")), Look], [Click(21), Click(23), Look], [Done("Marquei os dois.")]);
        Assert.Equal(new Outcome.Done("Marquei os dois."), outcome);
        Assert.Equal([false, true, false, true, false], ToFinish(brain));
    }

    [Fact] public async Task ThePageThatALocalStepOpenedIsToFinishToo()
    {
        var (_, pressed, brain) = await Run("Clica em Davi e clica na mais rápida", "Lista", [Click(11), Click(13), Look], [Done("Marquei.")]);
        Assert.Equal(["Davi", "Urgente", "Salvar"], pressed);
        Assert.Equal([true, false], ToFinish(brain));
    }

    private static async Task<(List<string> Early, List<string> All, FakeBrain Brain, BrainRequest? AtPause)> Speak(string said, int requests, params PlanLine[][] rounds)
    {
        Shop hands = new(Pages, "Lista");
        FakeBrain brain = new(rounds);
        Engine engine = new(new([]), hands, brain, new Silent(), Milliseconds(20));
        var words = said.Split(' ');
        Engine.HeadStart? start = null;
        for (var count = 1; count <= words.Length; count++)
        {
            start = engine.HeadStartOn(new(string.Join(' ', words.Take(count))), start);
            if (start is not null) await start.Finished();
        }
        List<string> early = [.. hands.Pressed];
        var plan = engine.Anticipate(new(said), start);
        await WaitUntil(() => brain.Requests.Length == requests);
        var atPause = brain.Requests.LastOrDefault();
        await engine.Run(new(said), start, plan);
        return (early, hands.Pressed, brain, atPause);
    }

    [Fact] public async Task NothingIsSavedWhileThePersonIsStillTalking()
    {
        var (early, all, brain, _) = await Speak("Clica em Davi, clica na mais rápida e escreve no recado que eu ligo amanhã, mas não salva ainda", 2,
            [Click(11), Click(13), Done("Marquei.")], [Done("Pronto.")]);
        Assert.Equal(["Davi", "Urgente"], early);
        Assert.DoesNotContain("Salvar", all);
        Assert.DoesNotContain(true, ToFinish(brain));
    }

    [Fact] public async Task TheRequestMadeInThePauseKnowsWhatWasForbidden()
    {
        var (_, _, _, atPause) = await Speak("Clica em Davi, clica na mais rápida, mas não salva ainda", 1, [Click(11), Look], [Done("Marquei, sem salvar.")]);
        Assert.False(Assert.IsType<BrainRequest>(atPause).HasPageToFinish);
    }

    [Fact] public async Task ThePageThatWasOpenedWhileThePersonSpokeIsToFinishInTheEnd()
    {
        var (early, all, brain, _) = await Speak("Clica em Davi, clica na mais rápida e me diz se ficou bom", 1, [Click(11), Click(13), Look], [Done("Ficou.")]);
        Assert.Equal(["Davi"], early);
        Assert.Equal(["Davi", "Urgente", "Salvar"], all);
        Assert.Equal([true, false], ToFinish(brain));
    }

    public static readonly TheoryData<PlanLine> Saves = [Click(13), Do(new Step.Click("Salvar")), Do(new Step.Key("ctrl+s"))];

    [Theory, MemberData(nameof(Saves))]
    public async Task ASaveThatTheModelAddsWaitsForTheEndOfTheSentence(PlanLine save)
    {
        Shop hands = new(Pages, "Davi");
        FakeBrain brain = new([[Click(11), save, Done("Marquei.")], [Click(14), Done("Marquei.")]]);
        Engine engine = new(new([]), hands, brain, new Silent(), Milliseconds(20));
        var plan = engine.Anticipate(new("clica na mais rápida"), labels: ["Urgente"]);
        await WaitUntil(() => brain.Requests.Length == 1);
        var start = Assert.IsType<Engine.HeadStart>(engine.HeadStartOn(new("clica na mais rápida e clica"), early: plan));
        await start.Finished();
        Assert.Equal(["Urgente"], hands.Pressed);
        await engine.Run(new("clica na mais rápida e clica na seta que volta, sem salvar"), start);
        Assert.Equal(["Urgente", "Voltar"], hands.Pressed.Take(2));
        Assert.Equal(["clicar em “Urgente”"], brain.Requests[1].History);
    }

    [Fact] public async Task WhatWasSavedByVoiceIsNotLeftToSave()
    {
        var (_, pressed, brain) = await Run("Clica em Davi, clica em Salvar e clica na mais rápida", "Lista", [Done("Pronto.")]);
        Assert.Equal(["Davi", "Salvar"], pressed);
        Assert.DoesNotContain(true, ToFinish(brain));
    }

    [Fact] public async Task WhoNamesEachClickAlsoSavesByVoice()
    {
        var (_, pressed, brain) = await Run("Clica em Davi, clica em Urgente e clica na mais rápida", "Lista", [Done("Já está.")]);
        Assert.Equal(["Davi", "Urgente"], pressed);
        Assert.All(brain.Requests, request => Assert.Null(request.Claim));
    }

    [Fact] public async Task OnlyOneCheck()
    {
        var (outcome, _, brain) = await Run("deixa o Davi como urgente para mim", "Lista", [Click(1), Look], [Click(11), Look], [Done("Marquei.")], [Done("Marquei mesmo.")]);
        Assert.Equal(new Outcome.Done("Marquei mesmo. Falta salvar."), outcome);
        Assert.Equal(4, brain.Requests.Length);
    }

    [Theory]
    [InlineData("radio", true)]
    [InlineData("checkbox", true)]
    [InlineData("toggle", true)]
    [InlineData("slider", true)]
    [InlineData("item", true)]
    [InlineData("button", false)]
    [InlineData("link", false)]
    [InlineData("tab", false)]
    public void ChoosingAnOptionIsAChange(string role, bool isChange)
    {
        Snapshot screen = new("a", "A", elements: [new(1, role, "Urgente")]);
        Assert.Equal(isChange, new OpenEnd().Add(new Step.ClickRef(1), screen, 0).IsUnsaved);
        Assert.Equal(isChange, new OpenEnd().Add(new Step.Click("urgente"), screen, 0).IsUnsaved);
    }

    private static readonly Snapshot Card = new("a", "A", elements:
        [new(1, "button", "Urgente", IsEnabled: false), new(2, "checkbox", "Urgente"), new(3, "field", "Recado"), new(4, "button", "Salvar"), new(5, "button", "Continuar"), new(6, "button", "Voltar")]);
    private static readonly Step Save = new Step.ClickRef(4), Continue = new Step.ClickRef(5), Write = new Step.Fill(3, "Oi"), Tab = new Step.Key("tab");
    private static readonly ScreenElement SaveButton = new(4, "button", "Salvar"), ContinueButton = new(5, "button", "Continuar");
    private static readonly string[] Lines = ["um", "dois", "três"];

    private static OpenEnd After(params Step[] steps) => steps.Index().Aggregate(new OpenEnd(), (end, step) => end.Add(step.Item, Card, step.Index));

    private static Snapshot Saying(string text) => new("a", "A", elements: [.. Card.Elements, new(9, "text", text)]);

    [Fact] public void WhatIsWrittenIsAChangeAndWhatOnlyMovesIsNot()
    {
        Assert.All([Write, new Step.FillField("Recado", "Oi", false), new Step.Type("Oi")], step => Assert.True(After(step).IsUnsaved));
        Assert.All([Tab, new Step.Scroll(ScrollDirection.Down), new Step.ClickRef(6), new Step.OpenApp("Notas")], step => Assert.False(After(step).IsUnsaved));
        Assert.All([Write, Save], step => Assert.True(After(step).HasChanged));
        Assert.False(After(Tab, Continue).HasChanged);
    }

    [Fact] public void ATwinThatCannotBeClickedIsNotTheOne() => Assert.True(After(new Step.Click("Urgente")).IsUnsaved);

    [Theory]
    [InlineData("button", "Salvar", true, true)]
    [InlineData("button", "Continuar para a entrega", true, true)]
    [InlineData("button", "Salvar", false, false)]
    [InlineData("link", "Salvar", true, false)]
    [InlineData("button", "Voltar", true, false)]
    public void TheLastButtonOfAPage(string role, string label, bool isEnabled, bool isLast) => Assert.Equal(isLast, OpenEnd.IsLast(new ScreenElement(1, role, label, IsEnabled: isEnabled)));

    [Fact] public void OnlyTheSaveIsTheSave()
    {
        Assert.Equal(1, After(Write, Save, Tab).Saved?.Line);
        Assert.Equal(0, After(Save, Continue).Saved?.Line);
        Assert.NotNull(After(Write, Save).Unanswered);
        Assert.Null(After(Save, Write).Unanswered);
    }

    [Fact] public void ThereIsMoreToSaveAfterMovingOnOrChangingSomethingElse()
    {
        Assert.True(After(Write, Save, Tab).IsKept);
        Assert.False(After(Write, Save, Continue).IsKept);
        Assert.False(After(Write, Save, Write).IsKept);
        Assert.False(After(Write, Save, new Step.ClickRef(6)).IsKept);
    }

    [Fact] public void OnlyTheButtonThatSavesIsAwaited()
    {
        Assert.True(After(Write).Awaits(SaveButton));
        Assert.False(After(Write).Awaits(ContinueButton));
        Assert.False(After(Write, Save).Awaits(SaveButton));
        Assert.True(After(Write, Continue).Awaits(ContinueButton));
    }

    [Fact] public void TheScreenRightBeforeTheSaveIsTheOneToCompare()
    {
        var before = Saying("Telefone inválido");
        var end = new OpenEnd().Add(Save, Card, 0, before);
        Assert.Same(before, end.Unanswered);
        Assert.Null(end.Listen(before, [], Lines).Refusal);
        Assert.NotNull(After(Save).Listen(before, [], Lines).Refusal);
        Assert.Null(After(Save).Listen(before, [before], Lines).Refusal);
    }

    [Fact] public void TheRefusalIsHeardOnceAndBelongsToItsSave()
    {
        var (end, refusal) = After(Write, Save).Listen(Saying("Telefone inválido"), [], Lines);
        Assert.Equal((1, "dois: a tela respondeu “Telefone inválido”"), refusal);
        Assert.True(end.WasRefusedAt(1));
        Assert.False(end.WasRefusedAt(2));
        Assert.True(end is { IsUnsaved: true, IsKept: false, Unanswered: null });
        Assert.False(end.Add(Save, Card, 2).WasRefusedAt(2));
        Assert.False(After(Write, Save).Add(Write, Card, 2).WasRefusedAt(1));
    }

    [Fact] public void AnAnswerIsWaitedForOnce()
    {
        var (end, refusal) = After(Save).Listen(Card, [], Lines);
        Assert.Null(refusal);
        Assert.True(end.IsKept);
        Assert.Null(end.Unanswered);
    }
}
