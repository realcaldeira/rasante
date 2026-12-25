namespace Rasante.Core.Tests;

/// <summary>O que é feito com a frase ainda no meio.</summary>
public class HeadStartTests
{
    private readonly ReflexParser parser = new(["Mail", "Notas"]);
    private static readonly Snapshot Form = new("loja", "Loja", elements:
    [
        new(1, "field", "Nome"), new(2, "field", "Cidade", "Recife"), new(3, "radio", "Retirar na loja", "unchecked"), new(4, "button", "Continuar"),
        new(5, "button", "Salvar"), new(6, "button", "Salvar e fechar"), new(7, "button", "Enviar"), new(8, "checkbox", "Embrulhar", "checked"),
    ]);
    private static string[] Labels => [.. Form.Elements.Select(element => element.Label)];

    private Engine NewEngine(FakeHands hands, FakeBrain brain) => new(parser, hands, brain, new Refusal(), TimeSpan.Zero);

    /// <summary>Se perguntasse algo no meio da fala, o teste veria.</summary>
    private sealed class Refusal : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    private static FakeBrain Brain(params PlanLine[][] rounds) => new(rounds);
    private static FakeHands OnForm(bool renumbers = false) => new([Form]) { Renumbers = renumbers };
    private static readonly HandAction Down = new HandAction.Scroll(ScrollDirection.Down);

    // Onde a frase muda de pedido

    /// <summary>Um dos dois já ouviu o pedido seguinte e o outro ainda não. O que este ouviu do primeiro também vale.</summary>
    [Theory]
    [InlineData("Coloca Ana Lima no nome. Escolhohe", "Coloca na Lima no nome escolhi retirar na loja", "Ana Lima", false)]
    [InlineData("Coloca Ana no campo nome", "Coloca Ana no campo não me escolhe retirar", "Ana", true)]
    public void AClosedPieceKeepsWhatTheOtherOneHeard(string sentence, string dictation, string name, bool replaces)
    {
        var piece = parser.FirstClosedPiece(TwoReadings(sentence, 0.5, dictation, 0.7));
        Assert.NotNull(piece);
        Assert.Equal([new Step.FillField("nome", name, replaces)], parser.Commands(piece));
    }

    [Fact] public void ADifferentReadingIsNotForcedIntoThePiece()
    {
        var piece = parser.FirstClosedPiece(new(new Reading("Coloque a língua"), new Reading("Coloca Ana no nome e clica em Salvar")));
        Assert.NotNull(piece);
        Assert.Equal(("", "Coloca Ana no nome"), (piece.Sentence.Text, piece.Dictation.Text));
    }

    /// <summary>Aconteceu no ensaio: o de ditado perdeu "a quantidade para três", fechou "Aumenta clica e salvar", e o pedido saiu pela metade.</summary>
    [Theory]
    [InlineData("Aumenta a quantidade para três Eclipse e salvar", "Aumenta clica e salvar e rola")]
    [InlineData("Aumenta a quantidade para três", "Aumenta clica e salvar e rola para baixo")]
    [InlineData("Aumenta a quantidade para três clica", "Aumenta clica e salvar e rola para baixo")]
    public void AReadingThatLostWordsDoesNotStartTheOrder(string sentence, string dictation) =>
        Assert.Null(parser.FirstClosedPiece(TwoReadings(sentence, 0.5, dictation, 0.7)));

    /// <summary>Uma palavra trocada não impede: o resto combina.</summary>
    [Fact] public void AMisheardWordInTheOtherReadingDoesNotHoldTheOrder()
    {
        var piece = parser.FirstClosedPiece(new(new Reading("Escolher retirar na lousa Eclipse em"), new Reading("Escolhe retirar na loja e clica")));
        Assert.NotNull(piece);
        Assert.Equal("Escolhe retirar na loja", piece.Dictation.Text);
    }

    [Theory]
    [InlineData("clica em Salvar. Rola para baixo", "clica em Salvar tudo e rola para baixo", "clica em Salvar", "clica em Salvar tudo")]
    [InlineData("preenche o nome com Ana Lima e clica", "preenche o nome com Eva e clica", "preenche o nome com Ana Lima", "preenche o nome com Eva")]
    public void WhatEachOneHeardIsKept(string sentence, string dictation, string first, string second)
    {
        var piece = parser.FirstClosedPiece(new(new Reading(sentence), new Reading(dictation)));
        Assert.NotNull(piece);
        Assert.Equal((first, second), (piece.Sentence.Text, piece.Dictation.Text));
    }

    [Theory]
    [InlineData("salva depois", true)]
    [InlineData("salva depois de abrir", true)]
    [InlineData("salva e depois", false)]
    [InlineData("depois clica em Salvar", false)]
    [InlineData("depois", false)]
    public void SavingAfterSomethingElseHasNotClosed(string said, bool waits)
    {
        Assert.Equal(waits, ReflexParser.WaitsForSomething(Folding.Words(said)));
        Assert.Null(parser.FirstClosedPiece(new(said)));
    }

    public static readonly TheoryData<string, string[]> Cuts = new()
    {
        { "Preenche o nome com João Souza clica em continuar", ["Preenche o nome com João Souza", "clica em continuar"] },
        { "Coloca Ana no nome, escolhe retirar na loja e depois clica em Continuar.", ["Coloca Ana no nome", "escolhe retirar na loja", "clica em Continuar"] },
        { "desce e clica em Salvar", ["desce", "clica em Salvar"] },
        { "e clica em Salvar", ["clica em Salvar"] },
        { "Clica em salvar", ["Clica em salvar"] },
        // "e rola" soa igual a "enrola".
        { "Aumenta a quantidade para três Clica e salvar enrola para baixo.", ["Aumenta a quantidade para três", "Clica e salvar", "enrola para baixo"] },
        { "Aumenta a quantidade para três Explica e salvar enrola para baixo", ["Aumenta a quantidade para três", "Explica e salvar", "enrola para baixo"] },
        { "clica em Enrola", ["clica em Enrola"] },
        // Um verbo que também é nome só corta depois de "e", "depois" ou vírgula.
        { "Coloca Nike na marca", ["Coloca Nike na marca"] }, { "clica em Nova Marca", ["clica em Nova Marca"] },
        { "clica em Nome e marca Embrulhar", ["clica em Nome", "marca Embrulhar"] },
        { "clica no botão abre conta", ["clica no botão abre conta"] }, { "clica em abre conta", ["clica em abre conta"] },
        // O que se dita não é ordem.
        { "Escreve um email para a Ana e abre o coração", ["Escreve um email para a Ana e abre o coração"] },
        { "Digita clica em salvar e fecha", ["Digita clica em salvar e fecha"] },
        { "Coloca no recado que eu saio e fecha a porta", ["Coloca no recado que eu saio e fecha a porta"] },
        { "clica em Nome e escreve abre e fecha", ["clica em Nome", "escreve abre e fecha"] },
        { "coloca cola no nome", ["coloca cola no nome"] },
        // Como o reconhecedor escreveu de verdade no ensaio.
        { "Coloca Ana Lima no nome. Escolho retirar na loja e clica e continuar.", ["Coloca Ana Lima no nome", "Escolho retirar na loja", "clica e continuar"] },
        { "Coloca Ana Lima no nome escolhi retirar na loja", ["Coloca Ana Lima no nome", "escolhi retirar na loja"] },
        { "clica em salvar. Marca Embrulhar", ["clica em salvar", "Marca Embrulhar"] },
        { "clica em Relatório e me explica o gráfico", ["clica em Relatório e me explica o gráfico"] },
    };

    [Theory, MemberData(nameof(Cuts))]
    public void ASentenceIsCutWhereAnotherOrderBegins(string text, string[] pieces) => Assert.Equal(pieces, parser.Pieces(text));

    // Durante a fala

    [Fact] public async Task DoesTheFirstOrderWhileTheSecondIsBeingSaid()
    {
        var hands = OnForm();
        var brain = Brain([Done()]);
        var engine = NewEngine(hands, brain);
        var start = engine.HeadStartOn(new("rola para baixo e clica"));
        await WaitUntil(() => hands.Performed.Length > 0);
        Assert.Equal([Down], hands.Performed);
        Assert.Equal(new Outcome.Done(""), await engine.Run(new("Rola para baixo e clica em Continuar."), start));
        Assert.Equal([Down, new HandAction.Press(4)], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Theory]
    [InlineData("Salvar", 1)]
    [InlineData("Cancelar", null)]
    public async Task SavingEarlyUsesTheButtonOfThePageAndOtherwiseTheKey(string label, int? pressed)
    {
        FakeHands hands = new([new("loja", "Loja", elements: [new(1, "button", label)])]);
        await NewEngine(hands, Brain([Done()])).HeadStartOn(new("salva e clica"))!.Finished();
        Assert.Equal([pressed is { } number ? new HandAction.Press(number) : new HandAction.Key("ctrl+s")], hands.Performed);
    }

    [Fact] public async Task AButtonThatIsOffDoesNotHoldTheOrder()
    {
        FakeHands hands = new([new("loja", "Loja", elements: [new(1, "button", "Continuar", IsEnabled: false), new(2, "button", "Continuar")])]);
        await NewEngine(hands, Brain([Done()])).HeadStartOn(new("clica em continuar e rola"))!.Finished();
        Assert.Equal([new HandAction.Press(2)], hands.Performed);
    }

    [Fact] public async Task TheModelKnowsWhichPieceItIsDoing()
    {
        var brain = Brain([Done("Segui.")]);
        await NewEngine(OnForm(), brain).HeadStartOn(new("rola para baixo e vai para a próxima etapa e clica"))!.Finished();
        Assert.Equal("vai para a próxima etapa", Assert.Single(brain.Requests).Left);
    }

    [Fact] public async Task AndWhatIsLeftWhenItIsAskedInThePause()
    {
        var brain = Brain([Done("Segui.")]);
        var engine = NewEngine(OnForm(), brain);
        using var later = engine.Anticipate(new("rola para baixo e vai para a próxima etapa"), engine.HeadStartOn(new("rola para baixo e vai")));
        await WaitUntil(() => brain.Requests.Length == 1);
        using var alone = engine.Anticipate(new("vai para a próxima etapa"));
        await WaitUntil(() => brain.Requests.Length == 2);
        Assert.Equal(["vai para a próxima etapa", null], brain.Requests.Select(request => request.Left));
    }

    [Fact] public async Task WhenNothingIsLeftNothingIsAsked()
    {
        var hands = OnForm();
        var brain = Brain([Done("Pronto.")]);
        var engine = NewEngine(hands, brain);
        Assert.Equal(new Outcome.Done(""), await engine.Run(new("Rola para baixo."), engine.HeadStartOn(new("rola para baixo e clica"))));
        Assert.Equal([Down], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task KeepsGoingAsMoreOrdersClose()
    {
        var hands = OnForm();
        var engine = NewEngine(hands, Brain([Done()]));
        var first = engine.HeadStartOn(new("rola para baixo e escolhe"));
        var second = engine.HeadStartOn(new("rola para baixo e escolhe retirar na loja e clica"), first);
        await WaitUntil(() => hands.Performed.Length == 2);
        Assert.Equal([Down, new HandAction.Press(3)], hands.Performed);
        var same = engine.HeadStartOn(new("rola para baixo e escolhe retirar na loja e clica em"), second);
        Assert.Same(second, same);
        Assert.Equal(new Outcome.Done(""), await engine.Run(new("rola para baixo e escolhe retirar na loja e clica em continuar"), same));
        Assert.Equal([Down, new HandAction.Press(3), new HandAction.Press(4)], hands.Performed);
    }

    [Fact] public async Task TheModelAlsoStartsBeforeTheSentenceEnds()
    {
        var hands = OnForm();
        var brain = Brain([Do(new Step.Fill(1, "João Souza")), Do(new Step.Fill(2, "Natal")), Done("Preenchi.")]);
        var engine = NewEngine(hands, brain);
        var start = engine.HeadStartOn(new("Coloca João Souza no nome Natal na cidade clica"));
        await WaitUntil(() => hands.Performed.Length == 2);
        Assert.Equal(["Coloca João Souza no nome Natal na cidade"], brain.Requests.Select(request => request.Utterance));
        Assert.Equal(new Outcome.Done(""), await engine.Run(new("Coloca João Souza no nome, Natal na cidade e clica em Continuar."), start));
        Assert.Equal([new HandAction.Fill(1, "João Souza"), new HandAction.Fill(2, "Natal"), new HandAction.Press(4)], hands.Performed);
        Assert.Single(brain.Requests);
    }

    /// <summary>A pessoa parou um instante e continuou: o plano daquela pausa não serve mais, mas o pedaço que está sendo feito, sim.</summary>
    [Fact] public async Task DroppingThePlanFromAPauseDoesNotStopWhatIsBeingDone()
    {
        var hands = OnForm();
        FakeBrain brain = new([[Do(new Step.Scroll(ScrollDirection.Down)), Do(new Step.Scroll(ScrollDirection.Up)), Done("")]], _ => Task.Delay(40));
        var engine = NewEngine(hands, brain);
        var start = engine.HeadStartOn(new("vai para a próxima etapa e clica no círculo azul"))!;
        var early = engine.Anticipate(new("vai para a próxima etapa e clica no círculo azul"), start, labels: ["Salvar"])!;
        await Task.Delay(20);
        early.Dispose();
        await start.Finished();
        Assert.Equal([new HandAction.Scroll(ScrollDirection.Down), new HandAction.Scroll(ScrollDirection.Up)], hands.Performed);
    }

    /// <summary>Quem respirou no meio já tem o plano do primeiro pedaço pronto.</summary>
    [Fact] public async Task APlanAskedInThePauseServesTheOrderThatClosed()
    {
        var hands = OnForm();
        var brain = Brain([Do(new Step.ClickRef(4)), Done("Segui.")]);
        var engine = NewEngine(hands, brain);
        var early = engine.Anticipate(new("vai para a próxima etapa"));
        await WaitUntil(() => brain.Requests.Length == 1);
        Assert.Empty(hands.Performed);
        var start = engine.HeadStartOn(new("vai para a próxima etapa e clica"), early: early);
        await WaitUntil(() => hands.Performed.Length > 0);
        Assert.Equal(new Outcome.Declined(), await engine.Run(new("vai para a próxima etapa e clica em enviar"), start));
        Assert.Equal([new HandAction.Press(4)], hands.Performed);
        Assert.Single(brain.Requests);
    }

    /// <summary>Entre a pausa e o próximo verbo, os dois reconhecedores às vezes trocam de ordem ou um deles muda uma palavra.</summary>
    [Fact] public async Task ThePlanFromThePauseStillServesWhenOneReadingChanges()
    {
        var hands = OnForm();
        var brain = Brain([Do(new Step.Fill(1, "Ana Lima")), Done()], [Do(new Step.Fill(1, "Lima")), Done()]);
        var engine = NewEngine(hands, brain);
        var early = engine.Anticipate(TwoReadings("Coloca Ana Lima no nome.", 0.9, "Coloca na Lima no nome", 0.6));
        var start = engine.HeadStartOn(TwoReadings("Coloca Ana Lima no nome. Escolho", 0.5, "Coloca a Lima no nome escolhi", 0.7), early: early);
        Assert.NotNull(start);
        await start.Finished();
        Assert.Equal([new HandAction.Fill(1, "Ana Lima")], hands.Performed);
        Assert.Single(brain.Requests);
    }

    /// <summary>"Três, clica" soa "três explica", e o pedido da quantidade fecha ali do mesmo jeito.</summary>
    [Fact] public async Task AMisheardClickStillClosesTheOrderBeforeIt()
    {
        var hands = OnForm();
        var brain = Brain([Do(new Step.ClickRef(4)), Do(new Step.ClickRef(4)), Done()]);
        var engine = NewEngine(hands, brain);
        var early = engine.Anticipate(new("Aumenta a quantidade para três"));
        var first = engine.HeadStartOn(TwoReadings("Aumenta a quantidade para três Explica", 0.5, "Aumenta clica", 0.7), early: early);
        var said = TwoReadings("Aumenta a quantidade para três Explica e salvar enrola para baixo", 0.5, "Aumenta clica e salvar e rola para baixo", 0.7);
        var start = engine.HeadStartOn(said, first);
        Assert.Equal(new Outcome.Done(""), await engine.Run(said, start));
        Assert.Equal([new HandAction.Press(4), new HandAction.Press(4), new HandAction.Press(5), Down], hands.Performed);
        Assert.Single(brain.Requests);
    }

    /// <summary>O plano pedido na pausa cita os itens pelos números daquela leitura da tela. Ler de novo antes de usá-lo o estragaria.</summary>
    [Fact] public async Task AnEarlyPlanIsNotSpoiledByReadingTheScreenAgain()
    {
        var hands = OnForm(renumbers: true);
        var brain = Brain([Do(new Step.ClickRef(105)), Do(new Step.ClickRef(104)), Done("Pronto.")]);
        var engine = NewEngine(hands, brain);
        Heard said = new("Clica em salvar e depois continuar");
        Assert.Equal(new Outcome.Done("Pronto."), await engine.Run(said, early: engine.Anticipate(said, labels: Labels)));
        // O primeiro usa o número do plano. Depois dele a página pode ter mudado, e o segundo é o mesmo item com o número de agora.
        Assert.Equal([new HandAction.Press(105), new HandAction.Press(204)], hands.Performed);
    }

    [Fact] public async Task NorInTheMiddleOfTheSentence()
    {
        var hands = OnForm(renumbers: true);
        var brain = Brain([Do(new Step.ClickRef(105)), Done("Pronto.")]);
        var engine = NewEngine(hands, brain);
        var early = engine.Anticipate(new("clica no botão de gravar"), labels: Labels);
        var start = engine.HeadStartOn(new("clica no botão de gravar e clica"), early: early);
        Assert.NotNull(start);
        await start.Finished();
        Assert.Equal([new HandAction.Press(105)], hands.Performed);
        Assert.Single(brain.Requests);
    }

    /// <summary>"Salvar" pode ser o começo de "Salvar e fechar": aí só a frase inteira decide.</summary>
    [Fact] public async Task ALabelThatMayGoOnIsNotClickedEarly()
    {
        var hands = OnForm();
        var brain = Brain([Ask("Qual?")]);
        var start = NewEngine(hands, brain).HeadStartOn(new("clica em salvar e fecha"));
        Assert.NotNull(start);
        await start.Finished();
        Assert.Empty(hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Fact] public async Task WhatNeedsConfirmationWaitsForTheWholeSentence()
    {
        var hands = OnForm();
        var engine = NewEngine(hands, Brain([Done()]));
        var start = engine.HeadStartOn(new("clica em enviar e rola para baixo e clica"));
        Assert.NotNull(start);
        await start.Finished();
        Assert.Empty(hands.Performed);
        Assert.Equal(new Outcome.Declined(), await engine.Run(new("clica em enviar e rola para baixo e clica em continuar"), start));
        Assert.Empty(hands.Performed);
    }

    [Theory]
    [InlineData("não rola para baixo e clica")]
    [InlineData("rola para baixo, não, sobe e clica")]
    public void ANoHoldsEverythingUntilTheEnd(string said) => Assert.Null(NewEngine(OnForm(), Brain([Done()])).HeadStartOn(new(said)));

    [Fact] public async Task ANoThatComesLaterKeepsWhatWasDoneAndGoesToTheModel()
    {
        var brain = Brain([Do(ScrollUp), Done("Subi.")]);
        var engine = NewEngine(OnForm(), brain);
        var start = engine.HeadStartOn(new("rola para baixo e clica"));
        Assert.Same(start, engine.HeadStartOn(new("rola para baixo e clica em salvar não sobe e clica"), start));
        Assert.Equal(new Outcome.Done("Subi."), await engine.Run(new("rola para baixo e clica em salvar não sobe"), start));
        Assert.Equal([["rolar para baixo"]], brain.Requests.Select(request => request.History));
    }

    /// <summary>O reconhecedor mudou de ideia sobre o começo: o modelo recebe a frase inteira e o que já foi feito.</summary>
    [Fact] public async Task WhenTheBeginningWasMisheardTheModelSortsItOut()
    {
        var hands = OnForm();
        var brain = Brain([Done("Pronto.")]);
        var engine = NewEngine(hands, brain);
        var start = engine.HeadStartOn(new("rola para baixo e clica"));
        Assert.Equal(new Outcome.Done("Pronto."), await engine.Run(new("Digamos que eu queira o fim da página e clica em Continuar"), start));
        Assert.Equal([["rolar para baixo"]], brain.Requests.Select(request => request.History));
        Assert.Equal([Down], hands.Performed);
    }

    [Fact] public async Task ASmallChangeInTheWordsIsStillTheSameOrder()
    {
        var hands = OnForm();
        var brain = Brain([Do(new Step.Fill(1, "João Souza")), Done("Preenchi.")]);
        var engine = NewEngine(hands, brain);
        var start = engine.HeadStartOn(new("Preenchi um nome com João Souza clica"));
        Assert.NotNull(start);
        await start.Finished();
        Assert.Equal([new HandAction.Fill(1, "João Souza")], hands.Performed);
        Assert.Equal(new Outcome.Done(""), await engine.Run(new("Preenche o nome com João Souza. Clica em continuar."), start));
        Assert.Equal([new HandAction.Fill(1, "João Souza"), new HandAction.Press(4)], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    /// <summary>"Ana" que no fim era "Eva" não conta como feito: quem conserta é o modelo.</summary>
    [Fact] public async Task ANameThatChangedAtTheEndIsNotTheSameOrder()
    {
        var brain = Brain([Do(new Step.Fill(1, "Eva")), Done("Corrigi.")]);
        var engine = NewEngine(OnForm(), brain);
        var start = engine.HeadStartOn(new("Coloca Ana no campo nome clica"));
        Assert.Equal(new Outcome.Done("Corrigi. Falta salvar."), await engine.Run(new("Coloca Eva no campo nome clica em continuar"), start));
        Assert.Equal([["preencher “Nome” com “Ana”"]], brain.Requests.Select(request => request.History));
    }

    [Fact] public async Task CancellingStopsWhatWasStillToBeDone()
    {
        var hands = OnForm();
        FakeBrain brain = new([[Do(ScrollDown), Do(ScrollDown), Done()]], stop => Task.Delay(Seconds(20), stop));
        var start = NewEngine(hands, brain).HeadStartOn(new("vai até o fim da página e clica"));
        Assert.NotNull(start);
        await WaitUntil(() => hands.Performed.Length > 0);
        start.Cancel();
        await start.Finished();
        Assert.Equal([Down], hands.Performed);
    }

    /// <summary>Esc com a frase já terminada, mas o pedaço adiantado ainda em andamento.</summary>
    [Fact] public async Task StoppingTheRequestAlsoStopsWhatWasStartedEarly()
    {
        var hands = OnForm();
        FakeBrain brain = new([[Do(ScrollDown), Do(ScrollDown), Done()]], stop => Task.Delay(Seconds(20), stop));
        var engine = NewEngine(hands, brain);
        using var stop = new CancellationTokenSource();
        var run = engine.Run(new("vai até o fim da página e clica em continuar"), engine.HeadStartOn(new("vai até o fim da página e clica")), cancel: stop.Token);
        await WaitUntil(() => hands.Performed.Length > 0);
        stop.Cancel();
        Assert.Equal(new Outcome.Cancelled(), await run);
        Assert.Equal([Down], hands.Performed);
    }

    /// <summary>Depois de um passo, o plano pedido na pausa fala de uma tela que já mudou.</summary>
    [Fact] public async Task APlanFromThePauseIsNotUsedAfterAStep()
    {
        var hands = OnForm();
        var brain = Brain([Do(new Step.ClickRef(7)), Done("velho")], [Done("Novo.")]);
        var engine = NewEngine(hands, brain);
        Heard said = new("clica em salvar e clica no círculo azul");
        var start = engine.HeadStartOn(new("clica em salvar e clica"));
        Assert.Equal(new Outcome.Done("Novo."), await engine.Run(said, start, engine.Anticipate(said, start, labels: Labels)));
        Assert.Equal([new HandAction.Press(5)], hands.Performed);
        Assert.Empty(brain.Requests[0].History);
        Assert.Equal("clicar em “salvar”", brain.Requests[1].History[0]);
    }

    [Fact] public async Task ASecondStepReadsTheScreenAgain()
    {
        var hands = OnForm(renumbers: true);
        var engine = NewEngine(hands, Brain([Done("velho")]));
        Heard said = new("clica em salvar e clica em continuar");
        var start = engine.HeadStartOn(new("clica em salvar e clica"));
        // A última leitura não tinha o "Continuar", e por isso o pedido adiantado existe.
        var early = engine.Anticipate(said, start, labels: ["Salvar"]);
        Assert.NotNull(early);
        Assert.Equal(new Outcome.Done(""), await engine.Run(said, start, early));
        Assert.Equal([5, 4], hands.Performed.Select(action => action is HandAction.Press(var number, _) ? number % 100 : 0));
    }

    // No Swift, soltar o pedido adiantado já o desfaz. Aqui, a largada nova é que fica com ele.

    [Fact] public async Task AnEarlyPlanThatNoOrderUsesIsStopped()
    {
        var brain = Brain([Done()]);
        var engine = NewEngine(OnForm(), brain);
        var early = engine.Anticipate(new("vai para a próxima etapa"));
        await WaitUntil(() => brain.Stops.Length == 1);
        Assert.Null(engine.HeadStartOn(new("vai para a próxima etapa"), early: early));
        Assert.False(brain.Stops[0].IsCancellationRequested);
        Assert.NotNull(engine.HeadStartOn(new("rola para baixo e clica"), early: early));
        Assert.True(brain.Stops[0].IsCancellationRequested);
    }

    [Fact] public async Task AnEarlyPlanIsStoppedAfterItsOrderIsDone()
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(4)), Done("Segui.")]], stop => Task.Delay(40, stop));
        var engine = NewEngine(OnForm(), brain);
        var early = engine.Anticipate(new("vai para a próxima etapa"));
        await WaitUntil(() => brain.Stops.Length == 1);
        var start = engine.HeadStartOn(new("vai para a próxima etapa e clica"), early: early);
        Assert.NotNull(start);
        Assert.False(brain.Stops[0].IsCancellationRequested);
        Assert.False((await start.Finished()).IsHeld);
        Assert.True(brain.Stops[0].IsCancellationRequested);
    }

    // O que se dita

    [Fact] public async Task TypesAtEachPauseAndOnlyWhatIsNew()
    {
        var hands = OnForm();
        var engine = NewEngine(hands, Brain([Done()]));
        Assert.Null(engine.HeadStartOn(new("digita bom dia")));
        var first = engine.HeadStartOn(new("Digita bom dia."), hasPaused: true);
        var second = engine.HeadStartOn(new("Digita bom dia, tudo bem"), first, hasPaused: true);
        Assert.Equal(new Outcome.Done(""), await engine.Run(new("Digita bom dia, tudo bem com você?"), second));
        Assert.Equal([new HandAction.Type("bom dia"), new HandAction.Type(", tudo bem"), new HandAction.Type(" com você?")], hands.Performed);
    }

    /// <summary>O ponto que só aparece no fim ninguém ditou.</summary>
    [Fact] public async Task ALonePointIsNotTypedAfterwards()
    {
        var hands = OnForm();
        var engine = NewEngine(hands, Brain([Done()]));
        var start = engine.HeadStartOn(new("Digita bom dia"), hasPaused: true);
        Assert.Equal(new Outcome.Done(""), await engine.Run(new("Digita bom dia."), start));
        Assert.Equal([new HandAction.Type("bom dia")], hands.Performed);
    }

    [Fact] public async Task WhatWasTypedAndThenHeardDifferentlyGoesToTheModel()
    {
        var brain = Brain([Done("Troquei.")]);
        var engine = NewEngine(OnForm(), brain);
        var start = engine.HeadStartOn(new("digita bom dia"), hasPaused: true);
        Assert.Equal(new Outcome.Done("Troquei."), await engine.Run(new("digita boa tarde a todos"), start));
        Assert.Equal([["digitar “bom dia”"]], brain.Requests.Select(request => request.History));
    }

    // Direto, sem o modelo

    public static readonly TheoryData<string, HandAction> Common = new()
    {
        { "Coloca Ana Lima no campo nome", new HandAction.Fill(1, "Ana Lima") }, { "bota ana lima no nome.", new HandAction.Fill(1, "Ana Lima") },
        { "Preenche o nome com João Souza", new HandAction.Fill(1, "João Souza") }, { "Preenche a cidade com o Natal.", new HandAction.Fill(2, "Natal") },
        { "Troca a cidade para Salvador.", new HandAction.Fill(2, "Salvador") }, { "Coloca Natal no campo cidade", new HandAction.Fill(2, "Natal") },
        { "Escolhe retirar na loja", new HandAction.Press(3) }, { "Escolhi retirar na loja.", new HandAction.Press(3) }, { "Aperta em continuar", new HandAction.Press(4) },
    };

    [Theory, MemberData(nameof(Common))]
    public async Task CommonOrdersNeedNoModel(string said, HandAction action)
    {
        var hands = OnForm();
        var brain = Brain([Done()]);
        Assert.Equal(new Outcome.Done(""), await NewEngine(hands, brain).Run(new(said)));
        Assert.Equal([action], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Theory]
    // O campo já tem texto, e não ficou claro se é para trocar.
    [InlineData("coloca Natal na cidade")]
    [InlineData("coloca Ana no apelido")]
    [InlineData("coloca três no nome")]
    [InlineData("coloca ana arroba loja ponto com no nome")]
    [InlineData("coloca no nome que eu quiser")]
    [InlineData("escolhe Embrulhar")]
    [InlineData("escolhe a segunda")]
    public async Task AnythingLessClearGoesToTheModel(string said)
    {
        var hands = OnForm();
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(hands, Brain([Done("Ok.")])).Run(new(said)));
        Assert.Empty(hands.Performed);
    }

    [Fact] public async Task TheClearFieldIsFilledAndTheOtherGoesToTheModel()
    {
        var hands = OnForm();
        var brain = Brain([Done("Ok.")]);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(hands, brain).Run(new("coloca Ana no nome e Natal na cidade")));
        Assert.Equal([new HandAction.Fill(1, "Ana")], hands.Performed);
        Assert.Equal(["preencher “Nome” com “Ana”"], brain.Requests[0].History);
    }

    [Theory]
    [InlineData("preenche o nome com Ana a cidade com Natal")]
    [InlineData("Preenche o nome com Ana, a cidade com Natal.")]
    [InlineData("troca o nome para Ana a cidade para Natal")]
    public async Task FieldsAreToldApartWithOrWithoutTheComma(string said)
    {
        var hands = OnForm();
        var brain = Brain([Done()]);
        Assert.Equal(new Outcome.Done(""), await NewEngine(hands, brain).Run(new(said)));
        Assert.Equal([new HandAction.Fill(1, "Ana"), new HandAction.Fill(2, "Natal")], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Theory]
    [InlineData(new[] { "Coloca Ana no nome Natal na cidade" }, "clica em Continuar")]
    [InlineData(new[] { "Coloca Ana no nome" }, "Coloca Natal na cidade, clica em Continuar")]
    [InlineData(new[] { "Coloca Ana no nome", "Coloca Natal na cidade" }, "clica em Continuar")]
    [InlineData(new[] { "Coloca Eva no nome" }, null)]
    public void WhatIsDoneIsTheSameWithOrWithoutTheComma(string[] done, string? rest) =>
        Assert.Equal(rest, parser.Rest(new("Coloca Ana no nome, Natal na cidade e clica em Continuar"), [.. done.Select(said => new Heard(said))])?.Sentence.Text);

    [Fact] public void OnlyOneReadingWithTheCommaIsEnough() =>
        Assert.Equal(["Coloca Ana no nome"], parser.FirstClosedPiece(TwoReadings("Coloca Ana no nome, Natal na cidade e clica", 0.8, "coloca Ana no nome Natal na cidade e clica", 0.8))?.Readings.Select(reading => reading.Text));

    /// <summary>Com o valor ouvido de dois jeitos, o modelo escolhe. Com o mesmo valor, tanto faz como ouviram o resto.</summary>
    [Fact] public void ANameHeardInTwoWaysGoesToTheModel()
    {
        Assert.Empty(parser.Commands(TwoReadings("Coloca Pedro no campo nome", 0.75, "Coloca preso no campo nome.", 0.65)));
        Assert.Equal([new Step.FillField("nome", "Pedro", true)], parser.Commands(TwoReadings("Coloca Pedro no campo nome", 0.9, "Coloca Pedro no canto nome.", 0.65)));
        Assert.Equal([new Step.FillField("nome", "Maria", true)], parser.Commands(TwoReadings("Coloca a Maria no campo não me", 0.9, "Coloca a Maria no campo nome.", 0.6)));
        // O "a" de "coloca" engole o de "Ana".
        Assert.Equal([new Step.FillField("nome", "Ana Lima", false)], parser.Commands(TwoReadings("Coloca Ana Lima no nome.", 0.6, "Coloca na Lima no nome", 0.7)));
        Assert.Empty(parser.Commands(TwoReadings("Coloca Bia Lima no nome.", 0.6, "Coloca Ana Lima no nome", 0.7)));
        Assert.Empty(parser.Commands(TwoReadings("Coloca Pedro no campo nome", 0.6, "", 0)));
    }

    [Fact] public async Task SeveralCommonOrdersInOneSentenceNeedNoModelEither()
    {
        var hands = OnForm();
        var brain = Brain([Done()]);
        Assert.Equal(new Outcome.Done(""), await NewEngine(hands, brain).Run(new("Coloca Ana Lima no nome escolhe retirar na loja clica em Continuar")));
        Assert.Equal([new HandAction.Fill(1, "Ana Lima"), new HandAction.Press(3), new HandAction.Press(4)], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    /// <summary>Um botão que não está na tela vai para o modelo, então o pedido já sai na pausa.</summary>
    [Fact] public void WhatIsNotOnTheScreenIsAlsoAskedEarly()
    {
        var engine = NewEngine(OnForm(), Brain([Done()]));
        Assert.NotNull(engine.Anticipate(new("clica no círculo azul"), labels: ["Salvar"]));
        Assert.Null(engine.Anticipate(new("clica em salvar"), labels: ["Salvar"]));
        Assert.NotNull(engine.Anticipate(new("coloca Ana no apelido"), labels: ["Nome"]));
        Assert.Null(engine.Anticipate(new("coloca Ana no nome"), labels: ["Nome"]));
    }
}
