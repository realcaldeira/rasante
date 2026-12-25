namespace Rasante.Core.Tests;

public class EnterKeyTests
{
    private static readonly Snapshot Form = new("loja", "Loja", elements:
        [.. new[] { "Nome", "Cidade", "Busca" }.Index().Select(item => new ScreenElement(item.Index + 1, "field", item.Item)), new(20, "button", "Salvar")]);
    private static readonly Snapshot Banks = new("bancos", "Bancos", elements: [new(1, "button", "Inter"), new(2, "button", "Entrar")]);
    private readonly ReflexParser parser = new(["Safari", "Notas"]);

    private sealed class Nobody : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    private static Heard Said(string sentence, string dictation) => TwoReadings(sentence, 0.9, dictation, 0.8);

    private async Task<(HandAction[] Performed, BrainRequest[] Requests)> Run(Heard said, Snapshot? screen = null, string? pausingAfter = null)
    {
        var (hands, brain) = (new FakeHands([screen ?? Form]), new FakeBrain([[Done("Ok.")]]));
        Engine engine = new(parser, hands, brain, new Nobody(), Milliseconds(5));
        var start = pausingAfter is null ? null : engine.HeadStartOn(Said(pausingAfter, pausingAfter), null, hasPaused: true);
        if (start is not null) await start.Finished();
        await engine.Run(said, start);
        return (hands.Performed, brain.Requests);
    }

    [Theory]
    [InlineData("Digita tênis e da Inter", "Digita tênis e daenter", "tênis")]
    [InlineData("Digita tênis e da Inter", "Digita tênis e da Inter", "tênis")]
    [InlineData("Digita tênis e daer", "Digita tênis e da Inter", "tênis")]
    [InlineData("Digita tênis e da", "Digita tênis e da Inter", "tênis")]
    [InlineData("Digita previsão do tempo e dá um Inter", "Digita previsão do tempo e Downinter.", "previsão do tempo")]
    [InlineData("Digita previsão do tempo e dá um Inter", "Digita previsão do tempo e da Winter", "previsão do tempo")]
    [InlineData("Digita jogo do Milan e dar Inter", "Digita jogo do Milan e down Inter", "jogo do Milan")]
    [InlineData("Digita jogo do Milan e dá um Inter", "Digita jogo do Milan e da um Inter", "jogo do Milan")]
    [InlineData("Digita Ana e da Inter", "Digita Ana e da Inter.", "Ana")]
    [InlineData("Digite previsão do tempo e down Inter.", "Digita previsão do tempo e dá um", "previsão do tempo")]
    [InlineData("Digita tênis azul e aperta a Inter.", "Digita tênis azul e aperta enter", "tênis azul")]
    [InlineData("Digita bom dia, da Inter.", "Digita bom dia e da enter", "bom dia")]
    public async Task ATextFollowedByTheKeyIsTypedWithoutIt(string sentence, string dictation, string text)
    {
        foreach (var typed in new[] { null, $"Digita {text}" })
        {
            var (performed, requests) = await Run(Said(sentence, dictation), pausingAfter: typed);
            Assert.Equal([new HandAction.Type(text), new HandAction.Key("return")], performed);
            Assert.Empty(requests);
        }
    }

    [Theory]
    [InlineData("Digita tênis dá enter", "Digita tênis e dá enter")]
    [InlineData("Digita tênis dá um enter", "Digita tênis e dá enter")]
    [InlineData("Digita a tela some quando aperta enter", "Digita a tela some quando e dá enter")]
    [InlineData("Digita a tela some quando a gente dá enter", "Digita a tela some quando a gente e dá enter")]
    [InlineData("No recado escreve a tela some se dá enter", "No recado escreve a tela some se e dá enter")]
    public async Task WithoutTheLinkTheKeyMayBeInTheText(string said, string other)
    {
        foreach (var heard in new[] { new Heard(said), Said(said, said) })
        {
            var (performed, requests) = await Run(heard);
            Assert.Empty(performed);
            Assert.Equal(said, requests[0].Utterance);
            Assert.Equal(other, requests[0].OtherReading);
        }
    }

    [Theory]
    [InlineData("Digita e dá enter")]
    [InlineData("Digita e dá um enter")]
    [InlineData("Digita dá enter")]
    [InlineData("Escreve e aperta enter")]
    public async Task AKeyWithoutTheTextIsForTheModel(string said)
    {
        var (performed, requests) = await Run(new(said));
        Assert.Empty(performed);
        Assert.Equal(said, requests[0].Utterance);
        Assert.Equal([said], parser.Pieces(said));
    }

    [Theory]
    [InlineData("Da Inter", "Dainter")]
    [InlineData("Da Inter.", "Da Inter")]
    [InlineData("Da Inter", "Daenter")]
    [InlineData("Dá um rege", "Downhentery.")]
    [InlineData("Dá um Inter", "Down")]
    [InlineData("Dá um inteiro aí", "Dá um enter aí")]
    [InlineData("Dá um inteiro", "Dá um inteiro.")]
    [InlineData("Da Inter agora", "Dainter agora")]
    [InlineData("Rasante, da Inter", "Razante da Inter")]
    public async Task TheKeyAloneIsPressed(string sentence, string dictation)
    {
        var (performed, requests) = await Run(Said(sentence, dictation));
        Assert.Equal([new HandAction.Key("return")], performed);
        Assert.Empty(requests);
    }

    [Fact] public void TheKeyAloneIsNotTakenForNoise()
    {
        Assert.NotNull(parser.NeededPause(TwoReadings("Da Inter", 0.57, "Dainter", 0.4), []));
        Assert.Null(parser.NeededPause(TwoReadings("Da", 0.28, "Da Angel", 0.27), []));
    }

    [Theory]
    [InlineData("Aperta Inter", "Aperta Inter")]
    [InlineData("Aperta Inter", "Aperta Encher.")]
    [InlineData("Aperta a Inter", "Aperta Inter")]
    [InlineData("Aperta em ti", "Aperta")]
    public async Task WhatIsNotOnTheScreenIsTheKey(string sentence, string dictation) =>
        Assert.Equal([new HandAction.Key("return")], (await Run(Said(sentence, dictation))).Performed);

    [Fact] public async Task WhatIsOnTheScreenIsClicked()
    {
        Assert.Equal([new HandAction.Press(1)], (await Run(Said("Aperta Inter", "Aperta a Inter"), Banks)).Performed);
        Assert.Equal([new HandAction.Press(2)], (await Run(Said("Aperta entrar", "Aperta entrar"), Banks)).Performed);
    }

    [Theory]
    [InlineData("Aperta entrar")]
    [InlineData("Aperta vender")]
    [InlineData("Aperta entra")]
    [InlineData("Clica no Inter")]
    [InlineData("Abre o Inter")]
    [InlineData("Da entrada")]
    [InlineData("Da Internacional")]
    public async Task AnotherWordIsNotTheKey(string said) => Assert.Empty((await Run(Said(said, said))).Performed);

    public static readonly TheoryData<string, string, HandAction[]> AfterAnOrder = new()
    {
        { "Clica em salvar e da Inter", "Clica em salvar e dáer", [new HandAction.Press(20), new HandAction.Key("return")] },
        { "Clica em salvar e dar enter.", "Clica em salvar e dar enter", [new HandAction.Press(20), new HandAction.Key("return")] },
        { "Coloca Recife na cidade e da Inter.", "Coloca Recife na cidade da Inter", [new HandAction.Fill(2, "Recife"), new HandAction.Key("return")] },
        { "Na busca digita relatório mensal e da enter", "Na busca digita relatório mensal e da Inter", [new HandAction.Fill(3, "relatório mensal"), new HandAction.Key("return")] },
    };

    [Theory, MemberData(nameof(AfterAnOrder))]
    public async Task TheKeyAfterAnOrderIsPressed(string sentence, string dictation, HandAction[] actions)
    {
        var (performed, requests) = await Run(Said(sentence, dictation));
        Assert.Equal(actions, performed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("Pesquisa passagem para Recife e Daer.", "Pesquisa passagem para Recife e dá enter")]
    [InlineData("Pesquisa passagem para Recife e dá enter.", "Pesquisa passagem para Recife e Dark")]
    [InlineData("Pesquisa passagem para Recife", "Pesquisa passagem para Recife e da enter")]
    [InlineData("Pesquisa passagem para Recife e dá um", "Pesquisa passagem para Recife e dá um enter")]
    public async Task TheOneThatHeardTheKeyIsRight(string sentence, string dictation)
    {
        var (_, requests) = await Run(Said(sentence, dictation));
        Assert.Equal("enter", Folding.Words(requests[0].Utterance)[^1]);
        Assert.Null(requests[0].OtherReading);
    }

    [Theory]
    [InlineData("Na busca digita relatório mensal e da", "Na busca digita relatório mensal e da enter")]
    [InlineData("Na busca digita relatório mensal e aperta enter", "Na busca digita relatório mensal e aper")]
    public async Task AGarbledKeyDoesNotHoldTheOrder(string sentence, string dictation)
    {
        var (performed, requests) = await Run(Said(sentence, dictation));
        Assert.Equal([new HandAction.Fill(3, "relatório mensal"), new HandAction.Key("return")], performed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("Pesquisa passagem para Belém e Daer", "Pesquisa passagem para Recife e dá enter")]
    [InlineData("Pesquisa tênis e camisa da seleção brasileira", "Pesquisa tênis e dá enter")]
    [InlineData("Pesquisa tênis e daer", "Pesquisa tênis e da Inter")]
    public void AnotherDifferenceIsKept(string sentence, string dictation) => Assert.Equal(2, Said(sentence, dictation).Readings.Count);

    [Theory]
    [InlineData("Coloca Recife na cidade da Inter", "Coloca Recife na cidade e dá enter")]
    [InlineData("Coloca Recife na cidade da enter", "Coloca Recife na cidade e dá enter")]
    [InlineData("Digita tênis azul aperta a Inter", "Digita tênis azul e dá enter")]
    [InlineData("Digita jogo do Milan e da Inter", "Digita jogo do Milan e dá enter")]
    [InlineData("Digita jogo do São Paulo e da Inter", "Digita jogo do São Paulo e dá enter")]
    [InlineData("Digita nome da Inter", "Digita nome e dá enter")]
    [InlineData("Digita tênis daenter", "Digita tênis e dá enter")]
    [InlineData("Digita tênis dainter.", "Digita tênis e dá enter.")]
    [InlineData("Digita tênis azul e aperta a Inter", "Digita tênis azul e dá enter")]
    [InlineData("Digita extrato da Caixa, da Inter", "Digita extrato da Caixa, dá enter")]
    [InlineData("Digita cartão do nubank e da inter", "Digita cartão do nubank e dá enter")]
    [InlineData("Digita torcida do Grêmio, da Inter e do Caxias", "Digita torcida do Grêmio, dá enter e do Caxias")]
    public async Task TheModelGetsBothWaysOfReadingIt(string said, string other)
    {
        foreach (var pausingAfter in new[] { null, said })
        {
            var (performed, requests) = await Run(Said(said, said), pausingAfter: pausingAfter);
            Assert.Empty(performed);
            Assert.Equal(said, requests[0].Utterance);
            Assert.Equal(other, requests[0].OtherReading);
        }
    }

    [Theory]
    [InlineData("Digita camisa da Inter")]
    [InlineData("Digita fora e dentro")]
    [InlineData("Digita parte externa e da interna")]
    [InlineData("Digita preço da meia e da inteira")]
    [InlineData("Digita foto da frente e da entrada")]
    [InlineData("Digita relatório de hoje e de ontem")]
    [InlineData("Digita banco Inter")]
    [InlineData("Digita nome da Inter de Milão")]
    [InlineData("Digita Rui e Daniela")]
    [InlineData("Digita Beatriz e Dandara")]
    [InlineData("Digita Paulo e D'Andrea")]
    public async Task WhatOnlyLooksLikeTheKeyIsTyped(string said)
    {
        var (performed, requests) = await Run(Said(said, said));
        Assert.Equal([new HandAction.Type(said["Digita ".Length..])], performed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("tabela do campeonato e da Inter")]
    [InlineData("jogo do Milan e da Inter")]
    public async Task WhatWasWrittenWasNotMisheard(string text)
    {
        var (performed, requests) = await Run(new("Digita " + text));
        Assert.Equal([new HandAction.Type(text)], performed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("Digita tênis e dá Encer.", "Digita tênis e dinter.")]
    [InlineData("Чи жіта те, не зідайте.", "Digita tênis e denter.")]
    [InlineData("Digita tênis e dá o Ender.", "Digita tênis e dá eender")]
    [InlineData("Digita a tennise da India.", "Digita tênis e da ender.")]
    [InlineData("Digita tênis e dá um ent.", "Digita tênis e dá inter")]
    [InlineData("Digita tênis e dá Enker.", "Digita tênis e dá entker.")]
    [InlineData("Digita tênis e Dynker.", "Digita tênis e dinker.")]
    [InlineData("Digita tênis e da inque.", "Digita tênis e da inker.")]
    [InlineData("Digita tênis e da intnter", "Digita tênis e dainte.")]
    [InlineData("Digita tênis e da inte.", "Digita tênis e dai enter.")]
    [InlineData("Digita tênis e da Ether.", "Digita tênis e dDa Enter.")]
    public async Task WhatTheWindowsEarWritesIsTheKeyToo(string sentence, string dictation)
    {
        var (performed, requests) = await Run(Said(sentence, dictation));
        Assert.Equal([new HandAction.Type("tênis"), new HandAction.Key("return")], performed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("Да, инцер.", "Daente")]
    [InlineData("Da indída agora.", "Da emdir agora")]
    [InlineData("Dá um intervai!", "Dá uma intervai.")]
    [InlineData("Down Hinter aí.", "Dá um Renteraly")]
    [InlineData("Dá um entra aí.", "Dá um intem aí")]
    [InlineData("Дао Интер.", "Dal Enter")]
    [InlineData("Tá enter agora.", "Tainter agora")]
    [InlineData("Pode dar em ter.", "Pode dar em ter")]
    [InlineData("Aperta a tecla Encer.", "Aperto a tecla enter")]
    [InlineData("Aperta o inte.", "Aperto íntimo")]
    [InlineData("E aperta em que.", "E apertem ter.")]
    public async Task TheKeyAloneIsHeardInManyWays(string sentence, string dictation)
    {
        var (performed, requests) = await Run(Said(sentence, dictation));
        Assert.Equal([new HandAction.Key("return")], performed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("Digita tênis da Inter.", "Digita Tênis Dinter.", "Digita Tênis e dá enter.")]
    [InlineData("Digita bolo de fubá. Apertem ter.", "Digita bolo de fubá, apertem ter.", "Digita bolo de fubá. dá enter.")]
    [InlineData("Digipa tênis azul e apertem t", "Digita tênis azul e apertem t.", "Digipa tênis azul e dá enter")]
    public async Task AGluedKeyIsNotTyped(string sentence, string dictation, string other)
    {
        var (performed, requests) = await Run(Said(sentence, dictation));
        Assert.Empty(performed);
        Assert.Contains(other, requests[0].OtherReading!.Split('\n'));
    }

    [Theory]
    [InlineData("Digita por fora e por dentro.")]
    [InlineData("Digita sopa e jantar.")]
    [InlineData("Digita clínica e dental.")]
    [InlineData("Digita mapa da China e da Índia.")]
    [InlineData("Digita bolo e apertem o cinto.")]
    [InlineData("Digita bate na porta e daí entre.")]
    [InlineData("Digita a bola bate e dá em ti.")]
    [InlineData("Digita gente e apertem isso.")]
    [InlineData("Digita cowboy e dancer.")]
    [InlineData("Digita morder e dentar.")]
    public async Task ACommonWordIsNotTheKey(string said)
    {
        var (performed, requests) = await Run(Said(said, said));
        Assert.Equal([new HandAction.Type(said["Digita ".Length..])], performed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("Digita a camisa do melano e da inter.", "Digita a camisa do melane Dentnter")]
    [InlineData("Digita a camisa do Milan e da Inter.", "Digita a camisa, do milã e da inter")]
    public async Task ANameWithoutTheCapitalIsStillAName(string sentence, string dictation)
    {
        var (performed, requests) = await Run(Said(sentence, dictation));
        Assert.Empty(performed);
        Assert.NotEmpty(requests);
    }

    [Theory]
    [InlineData("Dinter.", "digitente")]
    [InlineData("Aperta um inteiro", "Aperta um inteiro.")]
    public async Task AnotherShortSentenceIsNotTheKey(string sentence, string dictation) => Assert.Empty((await Run(Said(sentence, dictation))).Performed);

    [Fact]
    public async Task AWordThatEndsLikeTheLinkMayHaveSwallowedIt()
    {
        var (performed, requests) = await Run(Said("Digita sushi da Inter", "Digita sushi da Inter"));
        Assert.Empty(performed);
        Assert.Equal("Digita sushi e dá enter", requests[0].OtherReading);
    }

    [Fact]
    public async Task AnotherOrderMayComeAfterTheKey()
    {
        var (performed, requests) = await Run(Said("Digita tênis e da Inter. Clica em Salvar", "Digita tênis e dinter. Clica em Salvar"));
        Assert.Empty(performed);
        Assert.Equal("Digita tênis e dá enter. Clica em Salvar", requests[0].Utterance);
    }

    [Fact]
    public async Task OneReadingWithoutAnyDoubtWasStillHeard()
    {
        Assert.Equal([new HandAction.Type("tênis"), new HandAction.Key("return")], (await Run(TwoReadings("Digita tênis e da Inter.", 1, "Digita tênis e dinter.", 0.8))).Performed);
        Assert.Equal("Digita nome e dá enter", TwoReadings("Digita nome da Inter", 1, "Digita nome da Inter", 0.8).OrEnter);
    }

    [Fact]
    public async Task WhatWasWrittenIsTypedAsItIs() => Assert.Equal([new HandAction.Type("tênis e da Inter")], (await Run(new("Digita tênis e da Inter"))).Performed);

    [Fact] public void AStopInTheOtherReadingIsKept() => Assert.True(parser.Stops(Said("Da Inter", "Parar")));
}
