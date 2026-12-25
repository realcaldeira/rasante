namespace Rasante.Core.Tests;

public class SaveAnswerTests
{
    private sealed class Clients(string reply, string start) : IHands
    {
        private string page = start, message = "", note = "";
        public double Patience { get; init; } = 60;
        public List<string> Pressed { get; } = [];
        public List<TimeSpan> Times { get; } = [];
        public Action WhenSaved { get; set; } = () => { };

        private Snapshot Screen
        {
            get
            {
                ScreenElement[] list = [new(1, "button", "Ana"), new(2, "button", "Bruno")];
                ScreenElement[] card = [new(10, "text", page), new(11, "field", "Recado", note), new(12, "field", "Telefone"), new(13, "button", "Salvar"), new(14, "button", "Voltar")];
                if (page == "Rascunho") card = [.. card.Where(item => item.Label != "Salvar")];
                return new("local.loja", "Loja", elements: page == "Lista" ? list : message == "" ? card : [.. card, new(15, "text", message)]);
            }
        }

        public void Open(string name) => (page, message) = (name, "");
        public void Answer(string text) => message = text;
        public Task<string> FrontmostAppId() => Task.FromResult("local.loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Screen);
        public Task<Snapshot?> Peek(CancellationToken cancel = default) => Task.FromResult<Snapshot?>(Screen);

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            if (action is HandAction.Fill(_, var text))
            {
                note = text;
                Pressed.Add("Recado");
            }
            var pressed = action switch
            {
                HandAction.Press(var number, _) => Screen.Elements.FirstOrDefault(element => element.Ref == number)?.Label,
                HandAction.Key(var keys) => keys,
                _ => null,
            };
            if (pressed is null) return Task.CompletedTask;
            Pressed.Add(pressed);
            Times.Add(Clock.Now);
            if (pressed is "Salvar" or "ctrl+s")
            {
                message = reply;
                WhenSaved();
            }
            else Open(pressed == "Voltar" ? "Lista" : pressed);
            return Task.CompletedTask;
        }
    }

    private sealed class Shelf : IHands
    {
        private volatile string page = "Lista";
        private bool isSaved;
        public List<string> Pressed { get; } = [];

        private ScreenElement[] Items
        {
            get
            {
                var (labels, first) = page == "Lista" ? (new[] { "Salvar", "Cadeira", "Mesa", "Imprimir" }, 1) : (["Imprimir", "Voltar"], 11);
                return [.. labels.Select((label, index) => new ScreenElement(first + index, "button", label)), .. isSaved ? [new ScreenElement(9, "text", "Tudo salvo")] : Array.Empty<ScreenElement>()];
            }
        }

        public Task<string> FrontmostAppId() => Task.FromResult("local.loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(new Snapshot("local.loja", "Loja", elements: Items));

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            if (action is not HandAction.Press(var number, _) || Items.FirstOrDefault(item => item.Ref == number)?.Label is not { } label) return Task.CompletedTask;
            Pressed.Add($"{page}: {label}");
            if (label == "Salvar") isSaved = true;
            if (label == "Mesa") _ = Task.Delay(80, CancellationToken.None).ContinueWith(_ => page = label, TaskScheduler.Default);
            return Task.CompletedTask;
        }
    }

    private sealed class Silent : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(true);
    }

    private const string Refusal = "Não salvei: preencha o telefone", Refused = $"clicar em “Salvar”: a tela respondeu “{Refusal}”";
    private static readonly PlanLine[] Note = [Do(new Step.Fill(11, "Ligar")), Click(13)], First = [Click(1), Look];
    private static readonly PlanLine AsksThePhone = Ask("Qual é o telefone da Ana?");

    private static PlanLine Click(int number) => Do(new Step.ClickRef(number));
    private static PlanLine Click(string name) => Do(new Step.Click(name));

    private static Task<(Outcome Outcome, BrainRequest[] Requests)> Run(Clients hands, FollowUps? followUps, params PlanLine[][] rounds) =>
        Run("anota ligar no recado da Ana e depois me mostra o Bruno", "", hands, followUps, rounds);

    private static async Task<(Outcome Outcome, BrainRequest[] Requests)> Run(string said, string whileSpeaking, Clients hands, FollowUps? followUps, params PlanLine[][] rounds)
    {
        FakeBrain brain = new(rounds);
        Engine engine = new(new([]), hands, brain, new Silent(), Milliseconds(hands.Patience));
        var start = whileSpeaking == "" ? null : engine.HeadStartOn(new(whileSpeaking));
        if (start is not null) await start.Finished();
        var outcome = await engine.Run(new(said), start, followUps: followUps);
        return (outcome, brain.Requests);
    }

    [Theory]
    [InlineData("Clica em Salvar", "")]
    [InlineData("Clica em Salvar e clica em Voltar", "")]
    [InlineData("Clica em Salvar e clica em Voltar", "Clica em Salvar e clica")]
    [InlineData("Clica em Salvar, clica em Voltar e clica em Bruno", "Clica em Salvar, clica em Voltar e clica")]
    [InlineData("Clica em Salvar e rola para baixo", "")]
    public async Task WhatIsDoneWithoutTheModelHearsTheRefusalToo(string said, string whileSpeaking)
    {
        Clients hands = new(Refusal, "Ana");
        var (outcome, requests) = await Run(said, whileSpeaking, hands, null, [AsksThePhone]);
        Assert.Equal(new Outcome.Asked("Qual é o telefone da Ana?"), outcome);
        Assert.Equal(["Salvar"], hands.Pressed);
        Assert.Equal([Refused], requests[0].History);
        Assert.True(requests[0].IsInDoubt);
        Assert.Null(requests[0].Left);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Salva e clica")]
    public async Task TheKeyThatSavesHearsTheRefusalToo(string whileSpeaking)
    {
        Clients hands = new(Refusal, "Rascunho");
        var (_, requests) = await Run("Salva e clica em Voltar", whileSpeaking, hands, null, [AsksThePhone]);
        Assert.Equal(["ctrl+s"], hands.Pressed);
        Assert.Equal([$"apertar ctrl+s: a tela respondeu “{Refusal}”"], requests[0].History);
    }

    [Fact] public async Task ARefusalIsForTheWholeRequestToSolve()
    {
        var (_, requests) = await Run("Clica em Ana e clica em Salvar", "Clica em Ana e clica", new(Refusal, "Lista"), null, [AsksThePhone]);
        Assert.Equal(["clicar em “Ana”", Refused], requests[0].History);
        Assert.Null(requests[0].Left);
    }

    [Theory]
    [InlineData("O sistema não salvou: está sem conexão.")]
    [InlineData("O salvamento falhou.")]
    [InlineData("Escrevi o recado.")]
    public async Task ARefusedSaveIsNotTheEndOfTheRequest(string said)
    {
        Clients hands = new(Refusal, "Ana");
        var (_, requests) = await Run("Escreve ligar no recado e salva", "", hands, null, [Done(said)], [Click(13), Done("Salvei.")], [Done("Não salvou.")]);
        Assert.True(requests.Length > 1);
        Assert.Equal(said, requests[1].Claim);
        Assert.Equal(["Recado", "Salvar", "Salvar"], hands.Pressed.Take(3));
    }

    [Theory]
    [InlineData("Escrevi o recado.", "Escrevi o recado. Falta salvar.")]
    [InlineData("Escrevi o recado", "Escrevi o recado. Falta salvar.")]
    [InlineData(" Escrevi o recado!\n", "Escrevi o recado! Falta salvar.")]
    [InlineData("Escrevi o recado…", "Escrevi o recado… Falta salvar.")]
    [InlineData("Escrevi o recado, sem salvar.", "Escrevi o recado, sem salvar.")]
    [InlineData("Escrevi o recado. Falta gravar.", "Escrevi o recado. Falta gravar.")]
    [InlineData("", "Falta salvar.")]
    public async Task WhatWasWrittenOnThePersonsOwnPageIsToldAsUnsaved(string said, string told)
    {
        Clients hands = new("", "Ana");
        var (outcome, _) = await Run("Anota aí para mim que é para ligar cedo", "", hands, null, [Do(new Step.Fill(12, "ligar cedo")), Done(said)]);
        Assert.Equal(new Outcome.Done(told), outcome);
        Assert.Equal(["Recado"], hands.Pressed);
    }

    [Fact] public void AQuestionAtTheEndNeedsNoOtherPeriod() => Assert.Equal("Escrevi. Quer mais? Falta salvar.", "Escrevi. Quer mais?".TellingItIsUnsaved());

    [Fact] public async Task WhoAskedNotToSaveIsNotRemindedOfIt()
    {
        var (outcome, _) = await Run("Anota aí para mim que é para ligar cedo, mas não salva ainda", "", new("", "Ana"), null, [Do(new Step.Fill(12, "ligar cedo")), Done("Escrevi o recado.")]);
        Assert.Equal(new Outcome.Done("Escrevi o recado."), outcome);
    }

    [Theory]
    [InlineData("Ana", "Anota aí para mim que é para ligar cedo e grava isso", true)]
    [InlineData("Rascunho", "Anota aí para mim que é para ligar cedo", false)]
    public async Task WhatWasSavedOrHasNoWayToSaveIsNotToldAsUnsaved(string page, string said, bool saves)
    {
        PlanLine[] write = [Do(new Step.Fill(12, "ligar cedo"))], save = saves ? [Click(13)] : [];
        var (outcome, _) = await Run(said, "", new("", page), null, [.. write, .. save, Done("Escrevi o recado.")]);
        Assert.Equal(new Outcome.Done("Escrevi o recado."), outcome);
    }

    [Fact] public async Task ARefusedSaveIsLookedAtOnlyOnce()
    {
        var (outcome, requests) = await Run("Escreve ligar no recado e salva", "", new(Refusal, "Ana"), null, [Done("O salvamento falhou.")]);
        Assert.Equal(new Outcome.Done("O salvamento falhou."), outcome);
        Assert.Equal(2, requests.Length);
    }

    [Fact] public async Task ASaveAcceptedAfterARefusalIsNotLookedAtAgain()
    {
        Clients hands = new(Refusal, "Ana");
        hands.WhenSaved = () => { if (hands.Pressed.Count(item => item == "Salvar") > 1) hands.Answer("Cliente salvo"); };
        var (outcome, requests) = await Run("Escreve ligar no recado e salva", "", hands, null, [Do(new Step.Fill(12, "9999-1111")), Click(13), Look], [Done("Escrevi o recado e salvei.")]);
        Assert.Equal(["Recado", "Salvar", "Recado", "Salvar"], hands.Pressed);
        Assert.Equal(new Outcome.Done("Escrevi o recado e salvei."), outcome);
        Assert.Equal(2, requests.Length);
    }

    [Fact] public async Task ARefusalSolvedByTheNextSaveIsNotCheckedAgain()
    {
        Clients hands = new(Refusal, "Ana");
        hands.WhenSaved = () => { if (hands.Pressed.Count(item => item == "Salvar") > 1) hands.Answer("Cliente salvo"); };
        var (outcome, requests) = await Run("Escreve ligar no recado e salva", "", hands, null, [Do(new Step.Fill(12, "9999-1111")), Click(13), Done("Salvei.")]);
        Assert.Equal(new Outcome.Done("Salvei."), outcome);
        Assert.Single(requests);
    }

    [Theory]
    [InlineData("Ana", true)]
    [InlineData("Ana", false)]
    [InlineData("Rascunho", true)]
    [InlineData("Rascunho", false)]
    public async Task WhatWasFixedAfterARefusalStillHasToBeSaved(string page, bool isAtOnce)
    {
        PlanLine fix = Do(new Step.Fill(12, "9999-1111")), said = Done("Escrevi o telefone."), save = page == "Ana" ? Click(13) : Do(new Step.Key("ctrl+s"));
        PlanLine[][] rounds = isAtOnce ? [[fix, said]] : [[fix, Look], [said]];
        Clients hands = new(Refusal, page);
        await Run("Escreve ligar no recado e salva", "", hands, null, [.. rounds, [save, Done("Salvei.")], [Done("Salvei.")]]);
        var key = page == "Ana" ? "Salvar" : "ctrl+s";
        Assert.Equal(["Recado", key, "Recado", key], hands.Pressed.Take(4));
    }

    [Fact] public async Task TheAnswerIsWaitedForOnlyOnce()
    {
        Clients hands = new("", "Ana") { Patience = 3000 };
        await Run("Clica em Salvar e clica em Voltar", "", hands, null, [Done("Pronto.")]);
        Assert.Equal(["Salvar", "Voltar"], hands.Pressed);
        Assert.True(hands.Times[^1] - hands.Times[0] < Milliseconds(1900));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Clica em Salvar, clica em Voltar e clica")]
    public async Task TheStepsAfterTheSaveGoOnInOrder(string whileSpeaking)
    {
        Clients hands = new("Cliente salvo", "Ana");
        var (_, requests) = await Run("Clica em Salvar, clica em Voltar e clica em Bruno", whileSpeaking, hands, null, [Done("Pronto.")]);
        Assert.Equal(["Salvar", "Voltar", "Bruno"], hands.Pressed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("Cliente salvo")]
    [InlineData("")]
    public async Task AndGoesOnWithoutTheModelWhenThereIsNone(string reply)
    {
        Clients hands = new(reply, "Ana");
        var (outcome, requests) = await Run("Clica em Salvar e clica em Voltar", "", hands, null, [Done("Pronto.")]);
        Assert.Equal(new Outcome.Done(""), outcome);
        Assert.Equal(["Salvar", "Voltar"], hands.Pressed);
        Assert.Empty(requests);
    }

    public static readonly TheoryData<PlanLine[]> Rests = new(new[] { Click("Bruno"), Look }, new[] { Click("Voltar"), Click("Bruno"), Look }, new[] { Click(14), Look }, new[] { Done("Anotei.") }, new[] { Look },
        new PlanLine[] { new PlanLine.Tour(["Bruno"]) }, new PlanLine[] { new PlanLine.Seek(ScrollDirection.Down, ["Bruno"]) }, new[] { Do(new Step.Key("alt+left")), Look },
        new[] { Do(new Step.OpenApp("Notas")), Look }, new[] { Do(ScrollDown), Look });

    [Theory, MemberData(nameof(Rests))]
    public async Task ARefusedSaveKeepsThePageOpen(PlanLine[] rest)
    {
        Clients hands = new(Refusal, "Lista");
        var (outcome, requests) = await Run(hands, null, First, [.. Note, .. rest], [AsksThePhone]);
        Assert.Equal(new Outcome.Asked("Qual é o telefone da Ana?"), outcome);
        Assert.Equal(["Ana", "Recado", "Salvar"], hands.Pressed);
        Assert.Equal(Refused, requests[2].History[^1]);
        Assert.True(requests[2].IsInDoubt);
        Assert.True(requests[2].HasPageToFinish);
        Assert.Null(requests[2].Claim);
    }

    public static readonly TheoryData<PlanLine> Wanderings =
    [
        new PlanLine.Tour(["Bruno"]), new PlanLine.Seek(ScrollDirection.Down, ["Bruno"]), Click("Bruno"), Click("Voltar"), Click(14), Do(new Step.Key("alt+left")), Do(new Step.OpenApp("Notas")), Done("Anotei."),
    ];

    [Theory, MemberData(nameof(Wanderings))]
    public async Task ALateRefusalIsWaitedForToo(PlanLine next)
    {
        Clients hands = new("", "Lista") { Patience = 900 };
        hands.WhenSaved = () => _ = Task.Delay(150).ContinueWith(_ => hands.Answer(Refusal), TaskScheduler.Default);
        var (_, requests) = await Run(hands, null, First, [.. Note, next], [AsksThePhone]);
        Assert.Equal(["Ana", "Recado", "Salvar"], hands.Pressed);
        Assert.Equal(Refused, requests[^1].History[^1]);
    }

    [Fact] public async Task ATourDoesNotLeaveWhatWasWritten()
    {
        Clients hands = new("", "Lista");
        var (_, requests) = await Run(hands, null, First, [Note[0], new PlanLine.Tour(["Bruno"])], [Done("Pronto.")]);
        Assert.Equal(["Ana", "Recado"], hands.Pressed);
        Assert.StartsWith("falhou: percorrer a lista", requests[2].History[^1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSavedPageIsRemembered(bool isByKey)
    {
        var (_, requests) = await Run(new("Cliente salvo", "Lista"), null, First, [.. Note, isByKey ? Do(new Step.Key("alt+left")) : Click(14), Look], [Done("Pronto.")]);
        Assert.Contains("text \"Cliente salvo\"", requests[2].Earlier);
        Assert.Contains("field \"Recado\" = \"Ligar\"", requests[2].Earlier);
    }

    [Fact] public async Task OnThePageOfThePersonToo()
    {
        var (outcome, requests) = await Run(new(Refusal, "Ana"), null, [.. Note, Done("Salvei o recado.")], [AsksThePhone]);
        Assert.Equal(new Outcome.Asked("Qual é o telefone da Ana?"), outcome);
        Assert.Equal(Refused, requests[^1].History[^1]);
    }

    [Fact] public async Task ASecondRefusalWithTheSameWordsIsHeardToo()
    {
        Clients hands = new(Refusal, "Lista");
        var (_, requests) = await Run(hands, null, First, [.. Note, Look], [Click(13), Click("Bruno"), Look], [AsksThePhone]);
        Assert.Equal(["Ana", "Recado", "Salvar", "Salvar"], hands.Pressed);
        Assert.Equal([Refused, Refused], requests[3].History.TakeLast(2));
    }

    [Fact] public async Task SayingItWasSavedAnywayIsChecked()
    {
        var (outcome, requests) = await Run(new(Refusal, "Lista"), null, First, [.. Note, Look], [Done("Salvei o recado.")], [AsksThePhone]);
        Assert.Equal(new Outcome.Asked("Qual é o telefone da Ana?"), outcome);
        Assert.Equal("Salvei o recado.", requests[3].Claim);
    }

    [Fact] public async Task ASaveThatTheScreenConfirmsGoesOn()
    {
        Clients hands = new("Cliente salvo", "Lista");
        var (_, requests) = await Run(hands, null, First, [.. Note, Click("Bruno"), Look], [Done("Pronto.")]);
        Assert.Equal(["Ana", "Recado", "Salvar", "Voltar", "Bruno"], hands.Pressed);
        Assert.Equal(["clicar em “Salvar”", "clicar em “Voltar”", "clicar em “Bruno”"], requests[2].History.TakeLast(3));
    }

    [Fact] public async Task ASilentSaveHoldsTheNextStepOnlyForAMoment()
    {
        Clients hands = new("", "Lista") { Patience = 1800 };
        await Run(hands, null, First, [.. Note, Click("Voltar"), Look], [Done("Pronto.")]);
        Assert.Equal(["Ana", "Recado", "Salvar", "Voltar"], hands.Pressed);
        Assert.True(hands.Times[^1] - hands.Times[^2] < Milliseconds(1300));
    }

    [Fact] public async Task WithNoAnswerItDoesNotGoBackAlone()
    {
        Clients hands = new("", "Lista");
        var (_, requests) = await Run(hands, null, First, [.. Note, Click("Bruno"), Look], [Done("Pronto.")]);
        Assert.Equal(["Ana", "Recado", "Salvar"], hands.Pressed);
        Assert.StartsWith("falhou: clicar em “Bruno”", requests[2].History[^1]);
    }

    [Fact] public async Task AfterAPauseTheScreenIsReadAgain()
    {
        FollowUps followUps = new();
        Clients hands = new("Cliente salvo", "Lista");
        hands.WhenSaved = () => _ = OpenTheListByHand();
        var (_, requests) = await Run(hands, followUps, First, [.. Note, Click("Bruno"), Look], [Done("Pronto.")]);
        Assert.Equal(["Ana", "Recado", "Salvar", "Bruno"], hands.Pressed);
        Assert.Equal(["clicar em “Salvar”", "clicar em “Bruno”"], requests[2].History.TakeLast(2));

        async Task OpenTheListByHand()
        {
            await Task.Delay(20);
            followUps.Pause();
            await Task.Delay(200);
            hands.Open("Lista");
            followUps.Resume();
        }
    }

    [Fact] public async Task AStepOfTheModelAfterTheSaveIsWaitedForToo()
    {
        Shelf hands = new();
        Engine engine = new(new([]), hands, new FakeBrain([[Click(3), Done("Abri.")], [Done("Pronto.")]]), new Silent(), Milliseconds(1500));
        Engine.HeadStart? start = null;
        foreach (var said in (string[])["Clica em Salvar. Abre", "Clica em Salvar. Abre o item mais caro. Clica", "Clica em Salvar. Abre o item mais caro. Clica em Imprimir. E"])
        {
            start = engine.HeadStartOn(new(said), start);
            if (start is not null) await start.Finished();
        }
        await engine.Run(new("Clica em Salvar. Abre o item mais caro. Clica em Imprimir."), start);
        Assert.Equal(["Lista: Salvar", "Lista: Mesa", "Mesa: Imprimir"], hands.Pressed);
    }

    [Fact] public async Task TheSameSaveMayBePressedTwice()
    {
        FakeHands hands = new([new("local.loja", "Loja", elements: [new(1, "field", "Recado"), new(2, "button", "Salvar")])]) { Renumbers = true };
        FakeBrain brain = new([[Click(202), Click(202), Done("Apertei duas vezes.")]]);
        Assert.Equal(new Outcome.Done("Apertei duas vezes."), await new Engine(new([]), hands, brain, new Silent(), Milliseconds(60)).Run(new("aperta o salvar duas vezes")));
        Assert.Equal(2, hands.Performed.Length);
        Assert.Single(brain.Requests);
    }

    private static SaveAnswer? Answer(string text)
    {
        Snapshot before = new("a", "A", elements: [new(1, "button", "Salvar"), new(2, "text", "Não perturbe")]);
        return SaveAnswer.On(new("a", "A", elements: [.. before.Elements, new(3, "text", text)]), before);
    }

    [Theory]
    [InlineData("Cliente salvo")]
    [InlineData("Alterações salvas com sucesso")]
    [InlineData("Rascunho salvo às 10h")]
    [InlineData("Saved")]
    [InlineData("Perfil atualizado")]
    [InlineData("Tudo gravado.")]
    [InlineData("Salvo sem erros")]
    [InlineData("Alteração no cadastro salva")]
    [InlineData("Mudanças no perfil salvas com sucesso")]
    [InlineData("Contato no celular atualizado")]
    [InlineData("Salvo. Informe o número ao cliente.")]
    [InlineData("Não se preocupe, tudo salvo")]
    public void TheseSayItWasKept(string text) => Assert.Equal(new SaveAnswer.Kept(), Answer(text));

    [Theory]
    [InlineData("Não salvei: preencha o telefone")]
    [InlineData("Telefone obrigatório")]
    [InlineData("Não foi possível salvar")]
    [InlineData("Alterações não salvas")]
    [InlineData("O cliente não foi salvo")]
    [InlineData("Erro ao salvar")]
    [InlineData("E-mail inválido")]
    [InlineData("Could not save")]
    [InlineData("This field is required")]
    [InlineData("Preencha o CPF")]
    [InlineData("Sem conexão. Tente de novo.")]
    [InlineData("Couldn't save")]
    [InlineData("Algo deu errado. Tente novamente.")]
    [InlineData("Ocorreu um problema")]
    [InlineData("Você não tem permissão")]
    [InlineData("Something went wrong")]
    [InlineData("Erro no envio. O rascunho anterior continua salvo.")]
    [InlineData("Não deu para salvar")]
    public void TheseSayItWasNot(string text) => Assert.Equal(new SaveAnswer.Refused(text), Answer(text));

    [Theory]
    [InlineData("Salvando…")]
    [InlineData("Cobrar até dia 10")]
    [InlineData("Cliente desde 2019")]
    [InlineData("Não perturbe")]
    [InlineData("Não lidas: 2")]
    [InlineData("Nenhum erro")]
    [InlineData("Entrega no sábado")]
    public void TheseSayNothingAboutIt(string text) => Assert.Null(Answer(text));

    private static readonly Snapshot Card = new("a", "A", elements: [new(1, "button", "Salvar")]);

    [Fact] public void WhatWasAlreadyReadOnAnotherScreenIsNotAnAnswer()
    {
        Snapshot list = new("a", "A", elements: [new(1, "text", "Erro na entrega")]);
        Assert.Null(SaveAnswer.On(list, Card, [list]));
    }

    [Fact] public void TheTextsOfAnotherPageAreNotAnAnswer()
    {
        string[] list = ["Clientes", "Não ligar antes das 9", "Erro na entrega", "Rui", "Davi"];
        Assert.Null(SaveAnswer.On(new("a", "A", elements: [.. list.Select((label, index) => new ScreenElement(index + 5, "text", label))]), Card));
    }

    private static SaveAnswer? After(params (string Role, string Label)[] shown) =>
        SaveAnswer.On(new("a", "A", elements: [.. shown.Select((item, index) => new ScreenElement(index + 5, item.Role, item.Label))]), Card);

    [Fact] public void OnlyATextIsAnAnswer()
    {
        Assert.Equal(new SaveAnswer.Kept(), After(("text", "Cliente salvo"), ("button", "Ana")));
        Assert.Null(After(("button", "Itens salvos"), ("link", "Erro na entrega")));
    }

    [Fact] public void TheSamePageMayAnswerWithManyTexts()
    {
        (string, string)[] texts = [("text", "Revise o cadastro"), ("text", "Nome"), ("text", "Telefone"), ("text", "Cidade"), ("text", "O telefone é obrigatório")];
        Assert.Equal(new SaveAnswer.Refused("O telefone é obrigatório"), After([("button", "Salvar"), .. texts]));
        Assert.Null(After(texts));
    }

    [Fact] public void ARefusalCountsMoreThanAConfirmation() =>
        Assert.Equal(new SaveAnswer.Refused("Erro ao enviar"), After(("text", "Rascunho salvo"), ("text", "Erro ao enviar")));

    [Fact] public void TheSameConfirmationIsHeardAgainOnTheNextPage()
    {
        static Snapshot Page(string name, bool isSaved) =>
            new("a", "A", elements: [new(1, "text", name), new(2, "button", "Salvar"), .. isSaved ? [new ScreenElement(3, "text", "Cliente salvo")] : Array.Empty<ScreenElement>()]);
        Assert.IsType<SaveAnswer.Kept>(SaveAnswer.On(Page("Rui", true), Page("Rui", false), [Page("Davi", true)]));
        Assert.Null(SaveAnswer.On(Page("Davi", true), Page("Davi", true), [Page("Davi", false)]));
    }
}
