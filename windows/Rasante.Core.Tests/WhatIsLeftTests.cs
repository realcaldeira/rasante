using System.Text.Json.Nodes;

namespace Rasante.Core.Tests;

public class WhatIsLeftTests
{
    private const string Note = "<note>\nThe last line of <history> was done for this <request>, and the screen changed. If that was all they asked, answer only with done.\n</note>";
    private readonly ReflexParser parser = new(["Mail"]);

    private sealed class Site(params Snapshot[] screens) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<HandAction> performed = [];
        private int shown;

        public HandAction[] Performed { get { lock (guard) return [.. performed]; } }

        public Task<string> FrontmostAppId() => Task.FromResult(screens[0].AppId);
        public Task<string> WindowTitle() => Task.FromResult("");

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            lock (guard) return Task.FromResult(screens[shown]);
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard)
            {
                performed.Add(action);
                shown = Math.Min(shown + 1, screens.Length - 1);
            }
            return Task.CompletedTask;
        }
    }

    private sealed class Nobody : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    private static Snapshot Screen(string status = "")
    {
        (string Role, string Label)[] items = [("button", "Aumentar"), ("button", "Salvar"), ("button", "Cancelar"), ("field", "Recado"), ("field", "Nome"), ("text", status)];
        return new("loja", "Loja", elements: [.. items.Index().Select(item => new ScreenElement(item.Index + 1, item.Item.Role, item.Item.Label))]);
    }

    private Engine NewEngine(IHands hands, FakeBrain brain, double patience = 20) => new(parser, hands, brain, new Nobody(), Milliseconds(patience));

    private static string Said(BrainRequest request)
    {
        using var message = ClaudeBrain.UrlRequest(request, new Credential.ApiKey("chave"));
        return (string)JsonNode.Parse(message.Content!.ReadAsStream())!["messages"]![0]!["content"]!.AsArray()[^1]!["text"]!;
    }

    private static string Order(BrainRequest request) => Said(request).Split("<request>\n")[^1].Split("\n</request>")[0];

    [Fact] public async Task WhatWasDoneWhileThePersonSpokeIsNotAskedAgain()
    {
        var (hands, brain) = (new Site(Screen(), Screen("Quantidade: 2")), new FakeBrain([[Done("Escrevi.")]]));
        var engine = NewEngine(hands, brain);
        var start = engine.HeadStartOn(new("Clica em aumentar e no recado escreve"));
        Assert.NotNull(start);
        await engine.Run(new Heard(new Reading("Clica em aumentar e no recado escreve chega Ana"), new Reading("Clica em aumentar no recado escreve chegando")), start);
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        var request = brain.Requests[0];
        Assert.Equal("no recado escreve chega Ana", Order(request));
        Assert.Contains("<other_reading>\nno recado escreve chegando\n</other_reading>", Said(request));
        Assert.Contains("<history>\nclicar em “aumentar”\n</history>", Said(request));
    }

    [Fact] public async Task NorWhenItWasTyped()
    {
        var (hands, brain) = (new Site(Screen(), Screen("Quantidade: 2")), new FakeBrain([[Done("Ficaram duas.")]]));
        await NewEngine(hands, brain).Run(new("Clica em Aumentar e marca ele como já conferido"));
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        Assert.Equal("marca ele como já conferido", Order(brain.Requests[0]));
    }

    [Fact] public async Task TheNextAnswersAreAboutTheSame()
    {
        FakeBrain brain = new([[Do(new Step.ClickRef(3)), Look], [Done("Pronto.")]]);
        await NewEngine(new Site(Screen(), Screen("Quantidade: 2"), Screen("Quantidade: 3")), brain).Run(new("Clica em Aumentar e marca ele como já conferido"));
        Assert.True(brain.Requests.Length > 1);
        Assert.All(brain.Requests, request => Assert.Equal("marca ele como já conferido", Order(request)));
    }

    [Fact] public async Task ACorrectionStaysWithWhatIsLeft()
    {
        FakeBrain brain = new([[Done("Ok.")]]);
        var engine = NewEngine(new Site(Screen(), Screen("Salvo")), brain);
        var start = engine.HeadStartOn(new("Coloca Ana no nome e coloca quatro"));
        Assert.NotNull(start);
        await engine.Run(new("Coloca Ana no nome e coloca quatro unidades não coloca duas"), start);
        Assert.Equal("coloca quatro unidades", Order(brain.Requests[0]));
        Assert.Contains("<then_said>\nnão, coloca duas\n</then_said>", Said(brain.Requests[0]));
    }

    [Fact] public async Task WhenTheFieldKeptSomethingElseTheWholeSentenceGoes()
    {
        FakeBrain brain = new([[Done("Ok.")]]);
        await NewEngine(new FakeHands([Screen()], new UnexpectedValueException("Anna")), brain).Run(new("Coloca Ana no nome e marca ele como já conferido"));
        Assert.Equal("Coloca Ana no nome e marca ele como já conferido", Order(brain.Requests[0]));
    }

    [Fact] public async Task ARefusedSaveIsStillPartOfTheRequest()
    {
        FakeBrain brain = new([[Done("A página recusou.")]]);
        await NewEngine(new Site(Screen(), Screen("Erro: não foi possível salvar")), brain, patience: 200).Run(new("Clica em Salvar e marca ele como já conferido"));
        Assert.Equal("Clica em Salvar e marca ele como já conferido", Order(brain.Requests[0]));
    }

    [Theory]
    [InlineData("clica em Aumentar e abre as notas procura o recibo", "procura o recibo")]
    [InlineData("clica em Aumentar, abre as notas procura o recibo e clica no primeiro", "procura o recibo, clica no primeiro")]
    [InlineData("abre as notas procura o recibo e clica no primeiro", "procura o recibo, clica no primeiro")]
    public void WhatComesAfterTheAppThatWasOpenedIsLeft(string said, string left)
    {
        string[] done = said.StartsWith("clica") ? ["clica em Aumentar", "abre as notas"] : ["abre as notas"];
        ReflexParser parser = new(["Notas"]);
        Assert.Equal(left, parser.Rest(new(said), [.. done.Select(order => new Heard(order))])?.Sentence.Text);
        Assert.Null(parser.Rest(new(said), [new("clica em Diminuir")]));
    }

    [Fact] public async Task AfterARefusedSaveTheWholeSentenceGoes()
    {
        var (hands, brain) = (new Site(Screen(), Screen("Quantidade: 2"), Screen("Erro: não foi possível salvar")), new FakeBrain([[Do(new Step.ClickRef(2)), Look], [Done("A página recusou.")]]));
        await NewEngine(hands, brain, patience: 200).Run(new("Clica em Aumentar e marca ele como já conferido e salva"));
        Assert.Equal([new HandAction.Press(1), new HandAction.Press(2)], hands.Performed);
        Assert.Equal("marca ele como já conferido, salva", Order(brain.Requests[0]));
        Assert.Equal("Clica em Aumentar e marca ele como já conferido e salva", Order(brain.Requests[1]));
    }

    [Fact] public void TheOtherReadingLosesEachPartThatWasDone()
    {
        var rest = parser.Rest(TwoReadings("Clica em aumentar e clica em salvar e no recado escreve chega Ana", 0.9, "Clica em aumentar e clica em salvar no recado escreve chegando", 0.9), [new("Clica em aumentar"), new("clica em salvar")]);
        Assert.Equal(("no recado escreve chega Ana", "no recado escreve chegando"), (rest?.Sentence.Text, rest?.Dictation.Text));
    }

    [Fact] public async Task WhatWasNotStartedGoesWhole()
    {
        FakeBrain brain = new([[Done("Ok.")]]);
        await NewEngine(new Site(Screen()), brain).Run(new("Marca ele como já conferido e clica em Aumentar"));
        Assert.Equal("Marca ele como já conferido e clica em Aumentar", Order(brain.Requests[0]));
    }

    private async Task<string> SecondRequest(Step step, Snapshot[] screens, double patience = 20)
    {
        FakeBrain brain = new([[Do(step), Look], [Done("Pronto.")]]);
        await NewEngine(new Site(screens), brain, patience).Run(new("esse botão aí aperta ele"));
        Assert.DoesNotContain("<note>", Said(brain.Requests[0]));
        Assert.True(brain.Requests.Length > 1);
        return Said(brain.Requests[1]);
    }

    [Fact] public async Task AButtonStillThereIsNotForAnotherClick() =>
        Assert.EndsWith("</request>\n" + Note, await SecondRequest(new Step.ClickRef(1), [Screen(), Screen("Quantidade: 2")]));

    [Fact] public async Task AStepWithoutEffectMayBeRepeated() =>
        Assert.DoesNotContain("<note>", await SecondRequest(new Step.ClickRef(1), [Screen(), Screen()]));

    [Fact] public async Task AButtonThatIsGoneNeedsNoWarning() =>
        Assert.DoesNotContain("<note>", await SecondRequest(new Step.ClickRef(1), [Screen(), new("loja", "Loja", elements: [new(1, "text", "Obrigado")])]));

    [Fact] public async Task WhatIsNotAClickNeedsNoWarning()
    {
        Assert.DoesNotContain("<note>", await SecondRequest(ScrollDown, [Screen(), Screen("Fim")]));
        Assert.DoesNotContain("<note>", await SecondRequest(new Step.Fill(4, "oi"), [Screen(), Screen("Mudou")]));
    }

    [Fact] public async Task ARefusedSaveMayBeRepeated()
    {
        var said = await SecondRequest(new Step.ClickRef(2), [Screen(), Screen("Erro: não foi possível salvar")], patience: 200);
        Assert.Contains("a tela respondeu", said);
        Assert.DoesNotContain("<note>", said);
    }

    [Fact] public void TheAnswerBeingCheckedHasItsOwnWarning() =>
        Assert.DoesNotContain("<note>", Said(new("aperta ele", Screen("Quantidade: 2"), ["clicar em “Aumentar”"], screens: 1, claim: "Apertei.")));

    [Theory]
    [InlineData(": deu certo, a tela mudou", true)]
    [InlineData("", false)]
    [InlineData(": nada mudou na tela", false)]
    public void AClickOnThePhotoCountsWhenItWorked(string ending, bool warns) =>
        Assert.Equal(warns, Said(new("clica no círculo azul", Screen("Mudou"), ["clicar em “círculo azul”" + ending], screens: 1)).Contains("<note>"));

    [Fact] public void TheFirstScreenNeedsNoWarning() => Assert.DoesNotContain("<note>", Said(new("aperta ele", Screen("Quantidade: 2"), ["clicar em “Aumentar”"])));

    [Fact] public void AButtonThatIsOffNeedsNoWarning() => Assert.DoesNotContain("<note>",
        Said(new("aperta ele", new("loja", "Loja", elements: [new(1, "button", "Aumentar", IsEnabled: false)]), ["clicar em “Aumentar”"], screens: 1)));

    [Theory]
    [InlineData("Clica em salvar e no recado escreve oi", "Clica em salvar no recado escreve oi", "no recado escreve oi")]
    [InlineData("Clica em salvar. Abre o relatório", "clica em salvar abre o relatório", "abre o relatório")]
    [InlineData("Clica em salvar e abre o relatório", "Então clica em salvar abre o relatório", "abre o relatório")]
    public void TheOtherReadingLosesTheSamePart(string sentence, string dictation, string left)
    {
        var rest = parser.Rest(new Heard(new Reading(sentence), new Reading(dictation)), [new("Clica em salvar")]);
        Assert.NotNull(rest);
        Assert.NotEmpty(rest.Readings);
        Assert.All(rest.Readings, reading => Assert.Equal(Folding.Words(left), Folding.Words(reading.Text)));
        Assert.True(rest.Sentence.Text != "" && rest.Dictation.Text != "");
    }

    [Fact] public void AReadingThatStartsAnotherWayIsLeftOut()
    {
        var rest = parser.Rest(new Heard(new Reading("Clica em salvar e abre o relatório"), new Reading("Fica em sal vá e abre o relatório")), [new("Clica em salvar")]);
        Assert.Equal(("abre o relatório", ""), (rest?.Sentence.Text, rest?.Dictation.Text));
    }
}
