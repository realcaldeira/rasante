namespace Rasante.Core.Tests;

public class LiteralValueTests
{
    private static readonly string[] Labels = ["Nome", "Cidade", "Telefone", "Recado", "Quantidade", "Data", "E-mail", "Busca", "CEP", "Endereço", "Título", "Status", "Total", "Linha 3", "Entrega", "Dia", "Visita"];
    private static readonly Snapshot Form = new("loja", "Loja", elements: [.. Labels.Index().Select(item => new ScreenElement(item.Index + 1, "field", item.Item)), new(20, "button", "Salvar")]);

    private static HandAction Fill(string label, string text) => new HandAction.Fill(Array.IndexOf(Labels, label) + 1, text);

    private static Engine NewEngine(FakeHands hands, FakeBrain brain) => new(new(["Safari", "Notas"]), hands, brain, new Nobody(), Milliseconds(10));

    private sealed class Nobody : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    private static async Task<(HandAction[] Performed, int Requests)> Run(Heard said, bool withPause = false)
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var engine = NewEngine(hands, brain);
        await engine.Run(said, withPause ? engine.HeadStartOn(said, hasPaused: true) : null);
        return (hands.Performed, brain.Requests.Length);
    }

    private static async Task ExpectOnlyTheModel(Heard said)
    {
        foreach (var withPause in new[] { false, true })
        {
            var (performed, requests) = await Run(said, withPause);
            Assert.Empty(performed);
            Assert.True(requests > 0);
        }
    }

    [Theory]
    [InlineData("coloca também Recife na cidade", "Cidade", "Recife")]
    [InlineData("coloca só Ana no nome", "Nome", "Ana")]
    [InlineData("coloca apenas Ana Lima no nome", "Nome", "Ana Lima")]
    [InlineData("coloca de novo Ana no nome", "Nome", "Ana")]
    [InlineData("coloca primeiro Ana no nome", "Nome", "Ana")]
    [InlineData("coloca então a Ana no nome", "Nome", "Ana")]
    [InlineData("coloca Ana de novo no nome", "Nome", "Ana")]
    [InlineData("coloca Maria da Silva também no nome", "Nome", "Maria da Silva")]
    [InlineData("coloca Recife ali na cidade", "Cidade", "Recife")]
    [InlineData("coloca Recife lá na cidade", "Cidade", "Recife")]
    [InlineData("coloca 350 ali na quantidade", "Quantidade", "350")]
    [InlineData("preenche a cidade com Recife também", "Cidade", "Recife")]
    [InlineData("troca a cidade para Recife de novo", "Cidade", "Recife")]
    [InlineData("aí muda a cidade pra Recife também", "Cidade", "Recife")]
    [InlineData("coloca Ana no nome de novo", "Nome", "Ana")]
    [InlineData("coloca Ana no nome também", "Nome", "Ana")]
    [InlineData("muda de novo a cidade para Recife", "Cidade", "Recife")]
    [InlineData("coloca só um 5 na quantidade", "Quantidade", "5")]
    public async Task ARemarkAboutTheOrderIsNotTyped(string said, string label, string text)
    {
        var (performed, requests) = await Run(new(said));
        Assert.Equal([Fill(label, text)], performed);
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData("No recado escreve e entregue.", "No recado escreve entregue", "entregue")]
    [InlineData("no recado escreve enviado pelo correio", "No recado Escreve e enviado pelo correio", "enviado pelo correio")]
    [InlineData("Escreve e estou chegando no recado", "escreve estou chegando no recado", "estou chegando")]
    [InlineData("No recado põe entregue", "No recado põe e entregue", "entregue")]
    public async Task AnEchoOfTheVerbIsNotPartOfTheText(string sentence, string dictation, string text)
    {
        var (performed, requests) = await Run(TwoReadings(sentence, 0.95, dictation, 0.85));
        Assert.Equal([Fill("Recado", text)], performed);
        Assert.Equal(0, requests);
    }

    [Fact] public async Task AnEchoIsGoneFromWhatIsLeftToo()
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var engine = NewEngine(hands, brain);
        await engine.Run(TwoReadings("Clica em salvar e no recado escreve e entregue", 0.6, "C em salvar no recado escreve entregue", 0.5), engine.HeadStartOn(new("Clica em salvar e no recado escreve")));
        Assert.Equal(new HandAction.Press(20), hands.Performed[0]);
        Assert.DoesNotContain(brain.Requests.SelectMany(request => new[] { request.Utterance, request.OtherReading, request.Left, request.OtherLeft }), text => text?.Contains(" e entregue") == true);
        Assert.Contains(brain.Requests, request => request.Left == "no recado escreve entregue");
    }

    [Theory]
    [InlineData("No recado escreve e entregue", "No recado escreve e entregue")]
    [InlineData("No recado escreve e aí tudo bem", "No recado escreve aí tudo bem")]
    [InlineData("No recado escreve e entregue", "No recado escreve entregues")]
    [InlineData("No recado escreve e aí tudo bem", "No recado escreve a ir tudo bem")]
    [InlineData("Coloca Ana e Paulo no nome", "Coloca Ana Paulo no nome")]
    [InlineData("No recado coloca e eles já pagaram", "No recado coloca eles já pagaram")]
    [InlineData("Bota e entregue no recado", "bota entregue no recado")]
    [InlineData("No recado escreve e isso é tudo", "No recado escreve isso é tudo")]
    public Task ALinkThatMayBeInTheTextIsForTheModel(string sentence, string dictation) => ExpectOnlyTheModel(TwoReadings(sentence, 0.95, dictation, 0.85));

    [Theory]
    [InlineData("coloca também recife na cidade")]
    [InlineData("coloca pago também no status")]
    [InlineData("coloca Ana também no recado")]
    [InlineData("coloca ligar depois no recado")]
    [InlineData("coloca de novo no nome")]
    [InlineData("coloca Ana já paga no nome")]
    [InlineData("preenche a cidade com também")]
    public Task ARemarkThatMayBePartOfTheValueIsForTheModel(string said) => ExpectOnlyTheModel(new(said));

    [Theory]
    [InlineData("coloca o telefone da Ana no campo telefone")]
    [InlineData("coloca o telefone da ana no recado")]
    [InlineData("coloca meu nome no nome")]
    [InlineData("coloca meu e-mail no e-mail")]
    [InlineData("coloca o nome dela no nome")]
    [InlineData("coloca o total no recado")]
    [InlineData("coloca o dobro na quantidade")]
    [InlineData("coloca a metade na quantidade")]
    [InlineData("coloca metade na quantidade")]
    [InlineData("coloca o valor certo na quantidade")]
    [InlineData("coloca tudo no recado")]
    [InlineData("coloca esse endereço no endereço")]
    [InlineData("coloca aquele nome no nome")]
    [InlineData("preenche o nome com o nome da Ana")]
    [InlineData("preenche o nome com qualquer coisa")]
    [InlineData("preenche o nome com outra coisa")]
    [InlineData("troca o nome para o da Ana")]
    [InlineData("troca a cidade por outra")]
    [InlineData("coloca o preço no recado")]
    [InlineData("coloca o maior no recado")]
    [InlineData("coloca a senhora no nome")]
    [InlineData("coloca telefone da Ana no telefone")]
    [InlineData("coloca nossa cidade na cidade")]
    [InlineData("coloca eu Ana Lima no nome")]
    [InlineData("preenche o recado com cliente vai ligar amanhã cedo para confirmar o pedido novo")]
    public Task WhatStandsForAnotherValueIsNotTyped(string said) => ExpectOnlyTheModel(new(said));

    [Theory]
    [InlineData("coloca o nome Ana Lima no campo nome")]
    [InlineData("coloca a cidade Recife no campo cidade")]
    [InlineData("coloca a palavra teste no nome")]
    [InlineData("coloca o texto bom dia no recado")]
    [InlineData("coloca nome Ana Lima no nome")]
    [InlineData("coloca cliente Ana Lima no nome")]
    [InlineData("coloca o CEP 50030230 no CEP")]
    public Task TheNameOfTheFieldSaidTwiceIsNotPartOfTheValue(string said) => ExpectOnlyTheModel(new(said));

    [Theory]
    [InlineData("coloca maiúscula no nome")]
    [InlineData("troca o nome para maiúsculas")]
    [InlineData("preenche o nome com letra maiúscula")]
    [InlineData("coloca acento no nome")]
    [InlineData("coloca aspas no nome")]
    [InlineData("coloca o cursor no nome")]
    [InlineData("coloca o foco no nome")]
    [InlineData("coloca vazio no nome")]
    [InlineData("coloca Recife vírgula Pernambuco na cidade")]
    [InlineData("coloca sexta na data")]
    [InlineData("coloca sexta-feira na data")]
    [InlineData("coloca ontem na data")]
    [InlineData("coloca meio dia na data")]
    [InlineData("coloca dia 5 na data")]
    [InlineData("coloca fim do mês na data")]
    [InlineData("coloca semana passada na data")]
    [InlineData("coloca natal na data")]
    [InlineData("coloca quando eu voltar na data")]
    [InlineData("troca a data para final de semana")]
    [InlineData("coloca sexta no prazo")]
    [InlineData("coloca sexta na visita")]
    [InlineData("coloca sexta-feira na visita")]
    [InlineData("coloca sexta na entrega")]
    [InlineData("coloca segunda no dia")]
    public Task WhatHasToBeWorkedOutFirstIsNotTyped(string said) => ExpectOnlyTheModel(new(said));

    [Theory]
    [InlineData("coloca Ana Lima no nome", "Nome", "Ana Lima")]
    [InlineData("coloca a Ana Lima no nome", "Nome", "Ana Lima")]
    [InlineData("coloca ana lima no nome", "Nome", "Ana Lima")]
    [InlineData("coloca maria da silva no nome", "Nome", "Maria da Silva")]
    [InlineData("coloca Rio de Janeiro na cidade", "Cidade", "Rio de Janeiro")]
    [InlineData("coloca o Rio de Janeiro na cidade", "Cidade", "Rio de Janeiro")]
    [InlineData("coloca 15 na quantidade", "Quantidade", "15")]
    [InlineData("coloca um 5 na quantidade", "Quantidade", "5")]
    [InlineData("coloca cliente novo no recado", "Recado", "cliente novo")]
    [InlineData("coloca bom dia no recado", "Recado", "bom dia")]
    [InlineData("coloca oi Ana no recado", "Recado", "oi Ana")]
    [InlineData("coloca reunião sexta no título", "Título", "reunião sexta")]
    [InlineData("troca o título para Reunião de vendas", "Título", "Reunião de vendas")]
    [InlineData("muda o título para Orçamento revisado", "Título", "Orçamento revisado")]
    [InlineData("troca o endereço para Rua das Flores, 250", "Endereço", "Rua das Flores, 250")]
    [InlineData("coloca rua das Flores no endereço", "Endereço", "rua das Flores")]
    [InlineData("coloca pago no status", "Status", "pago")]
    [InlineData("coloca Domingos Neto no nome", "Nome", "Domingos Neto")]
    [InlineData("coloca por favor Ana no nome", "Nome", "Ana")]
    [InlineData("coloca, por favor, Ana no nome", "Nome", "Ana")]
    [InlineData("coloca lá Recife na cidade", "Cidade", "Recife")]
    [InlineData("coloca Ana no nome por favor", "Nome", "Ana")]
    [InlineData("coloca depois eu ligo no recado", "Recado", "depois eu ligo")]
    [InlineData("coloca eu também no recado", "Recado", "eu também")]
    [InlineData("coloca 15 na data", "Data", "15")]
    [InlineData("coloca ontem no recado", "Recado", "ontem")]
    [InlineData("coloca sexta no título", "Título", "sexta")]
    [InlineData("coloca confirmar endereço no recado", "Recado", "confirmar endereço")]
    [InlineData("coloca ligar para outro cliente no recado", "Recado", "ligar para outro cliente")]
    [InlineData("coloca liga depois do almoço no recado", "Recado", "liga depois do almoço")]
    public async Task APlainValueIsStillTypedRightAway(string said, string label, string text)
    {
        var (performed, requests) = await Run(new(said));
        Assert.Equal([Fill(label, text)], performed);
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData("coloca Ana no nome e depois Recife na cidade")]
    [InlineData("coloca Ana no nome e também Recife na cidade")]
    [InlineData("coloca Ana no nome, então Recife na cidade")]
    [InlineData("coloca Ana no nome e aí Recife na cidade")]
    [InlineData("coloca Ana no nome e Recife na cidade")]
    [InlineData("coloca Ana no nome, depois coloca Recife na cidade")]
    [InlineData("coloca Ana no nome e depois também Recife na cidade")]
    public async Task TheWordsBetweenTwoFieldsBelongToNeither(string said)
    {
        var (performed, requests) = await Run(new(said));
        Assert.Equal([Fill("Nome", "Ana"), Fill("Cidade", "Recife")], performed);
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData("coloca Ana no nome e depois eu ligo no recado", "Nome", "Ana")]
    [InlineData("coloca só a Ana no nome e depois eu ligo no recado", "Nome", "Ana")]
    [InlineData("coloca 15 na quantidade e depois eu ligo no recado", "Quantidade", "15")]
    [InlineData("preenche o nome com Ana e o recado com depois eu ligo", "Nome", "Ana")]
    public async Task WhatIsSaidAfterThenMayBeTheValueItself(string said, string label, string text)
    {
        var (performed, requests) = await Run(new(said));
        Assert.Equal([Fill(label, text), Fill("Recado", "depois eu ligo")], performed);
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData("digita Oliveira na busca")]
    [InlineData("digita notebook 16 gigas na busca")]
    [InlineData("digita receita de pão de queijo na barra de pesquisa")]
    [InlineData("digita Receita Federal na barra de endereço e dá enter")]
    [InlineData("digita quarenta e dois na quantidade")]
    [InlineData("digita na busca tênis azul")]
    [InlineData("digita no campo de busca músicas para relaxar")]
    [InlineData("digita Ana Lima no nome do cliente")]
    [InlineData("digita Recife na cidade")]
    [InlineData("digita 81999990000 no telefone")]
    [InlineData("digita reunião de alinhamento com o time de vendas no título")]
    [InlineData("digita contato arroba lojasilva ponto com ponto br")]
    [InlineData("digita contato arroba lojasilva")]
    [InlineData("digita Ana e clica em Salvar")]
    [InlineData("digita Ana, clica em Salvar")]
    [InlineData("digita Ana e escolhe retirar na loja")]
    [InlineData("digita bom dia e envia")]
    [InlineData("digita te amo no recado")]
    [InlineData("digita meu nome")]
    [InlineData("digita o meu e-mail")]
    [InlineData("digita minha cidade")]
    [InlineData("digita o nome dela")]
    [InlineData("digita o telefone da Ana")]
    [InlineData("digita esse endereço")]
    [InlineData("digita isso")]
    [InlineData("digita de novo")]
    [InlineData("digita isso de novo")]
    [InlineData("digita Oliveira na busca, por favor")]
    [InlineData("digita aí")]
    [InlineData("digita ela no sistema, por favor")]
    [InlineData("digita isso aí")]
    [InlineData("digita ele ali")]
    [InlineData("digita aqui bom dia")]
    [InlineData("digita contato@lojasilva.com.br no e-mail")]
    [InlineData("digita centro no bairro")]
    [InlineData("digita São José dos Campos na cidade")]
    [InlineData("digita Ana Maria de Souza Lima no bairro")]
    [InlineData("digita 350 reais por mês no preço")]
    [InlineData("digita vendas e contato e suporte@loja.com no bairro")]
    [InlineData("digita aprovado e continua")]
    [InlineData("digita aprovado e volta")]
    public Task AnOrderIsNotDictation(string said) => ExpectOnlyTheModel(new(said));

    [Theory]
    [InlineData("bom dia no domingo")]
    [InlineData("vou passar na cidade para pegar o presente")]
    [InlineData("amanhã de manhã eu passo na empresa")]
    [InlineData("o telefone da Ana é novo")]
    [InlineData("meu nome é Ana")]
    [InlineData("isso é ótimo")]
    [InlineData("estou no caminho")]
    [InlineData("oi, tudo bem com você")]
    [InlineData("de novo não deu certo")]
    [InlineData("aperta enter quando terminar")]
    [InlineData("largura da tab")]
    [InlineData("a festa da firma vai ser na empresa")]
    [InlineData("nome")]
    [InlineData("42")]
    [InlineData("a reunião ficou para as nove")]
    [InlineData("bom dia, te mando no e-mail")]
    [InlineData("te ligo no celular")]
    [InlineData("eu estou na cidade")]
    [InlineData("a loja abre e fecha cedo")]
    [InlineData("clica aqui para ver")]
    [InlineData("a")]
    [InlineData("ela chegou cedo")]
    [InlineData("a bola que ela me")]
    [InlineData("e aí tudo bem")]
    [InlineData("anotei errado no recado passado")]
    [InlineData("a data da reunião mudou para sexta de manhã")]
    public async Task DictationIsStillTypedAsItWasSaid(string text)
    {
        foreach (var withPause in new[] { false, true })
        {
            var (performed, requests) = await Run(new("digita " + text), withPause);
            Assert.Equal(text, Typed(performed));
            Assert.Equal(0, requests);
        }
    }

    private static string? Typed(HandAction[] actions) => actions.OfType<HandAction.Type>().ToArray() is var pieces && pieces.Length == actions.Length ? string.Concat(pieces.Select(piece => piece.Text)) : null;

    [Theory]
    [InlineData("oi, tudo bem?")]
    [InlineData("que ótimo!")]
    [InlineData("chego às nove, e você?")]
    public async Task TheMarkAtTheEndIsTypedOnlyOnce(string text)
    {
        foreach (var withPause in new[] { false, true }) Assert.Equal(text, Typed((await Run(new("digita " + text), withPause)).Performed));
    }

    [Theory]
    [InlineData("digita aí bom dia", "bom dia")]
    [InlineData("digita aí, bom dia", "bom dia")]
    [InlineData("digita pra mim bom dia", "bom dia")]
    [InlineData("digita por favor bom dia", "bom dia")]
    public async Task ACourtesyIsNotTyped(string said, string text)
    {
        foreach (var withPause in new[] { false, true })
        {
            var (performed, requests) = await Run(new(said), withPause);
            Assert.Equal([new HandAction.Type(text)], performed);
            Assert.Equal(0, requests);
        }
    }

    [Theory]
    [InlineData("digita Ana no campo nome", "Nome", "Ana")]
    [InlineData("digita Recife no campo cidade", "Cidade", "Recife")]
    [InlineData("digite 50030230 no campo CEP", "CEP", "50030230")]
    public async Task TheFieldThatWasNamedGetsTheText(string said, string label, string text)
    {
        foreach (var withPause in new[] { false, true })
        {
            var (performed, requests) = await Run(new(said), withPause);
            Assert.Equal([Fill(label, text)], performed);
            Assert.Equal(0, requests);
        }
    }

    [Fact] public Task OneReadingThatNamesTheFieldIsEnough() => ExpectOnlyTheModel(TwoReadings("Digita Oliveira na busca", 0.9, "Digita Oliveira na buska", 0.9));

    [Fact] public Task OneReadingThatGivesAnOrderIsEnoughToo() => ExpectOnlyTheModel(TwoReadings("Digita bom dia e clico em Salvar", 0.9, "Digita bom dia e clica em Salvar", 0.9));

    [Theory]
    [InlineData("bom dia, o telefone", " da Ana mudou")]
    [InlineData("bom dia", ", o que você quer?")]
    [InlineData("bom dia", " o que você quer de presente")]
    [InlineData("bateu", " o ponto")]
    public async Task WhatFollowsADictationThatHasBegunIsStillDictation(string typed, string rest)
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var engine = NewEngine(hands, brain);
        var first = engine.HeadStartOn(new("digita " + typed), hasPaused: true);
        Assert.Equal(new Outcome.Done(""), await engine.Run(new("digita " + typed + rest), first));
        Assert.Equal([new HandAction.Type(typed), new HandAction.Type(rest)], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Theory]
    [InlineData("digita o que ela mandou")]
    [InlineData("digita o que eu falar")]
    [InlineData("digita aquilo que ela mandou")]
    [InlineData("digita aí o que eu falar")]
    [InlineData("digita o que você quer de presente?")]
    public Task WhatWasSaidElsewhereIsNotTyped(string said) => ExpectOnlyTheModel(new(said));

    [Theory]
    [InlineData("digita www ponto google ponto com")]
    [InlineData("digita www google com")]
    [InlineData("digita google ponto com")]
    [InlineData("digita lojasilva ponto com ponto br")]
    [InlineData("digita prefeitura ponto br")]
    [InlineData("digita google ponto com, por favor")]
    public Task ASiteThatWasSpelledOutIsNotTyped(string said) => ExpectOnlyTheModel(new(said));

    [Theory]
    [InlineData("www.google.com.br")]
    [InlineData("o ponto fica ali na esquina")]
    [InlineData("bateu o ponto")]
    public async Task ASiteAlreadyWrittenIsTyped(string text)
    {
        foreach (var withPause in new[] { false, true })
        {
            var (performed, requests) = await Run(new("digita " + text), withPause);
            Assert.Equal(text, Typed(performed));
            Assert.Equal(0, requests);
        }
    }

    [Fact] public async Task TheSiteIsNotLeftInTheMiddleByAPause()
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var engine = NewEngine(hands, brain);
        var first = engine.HeadStartOn(new("digita google ponto"), hasPaused: true);
        await engine.Run(new("digita google ponto com"), first);
        Assert.Equal([new HandAction.Type("google")], hands.Performed);
        Assert.Equal(["digitar “google”"], brain.Requests[0].History);
    }

    [Theory]
    [InlineData("digita aprovado no status")]
    [InlineData("digita 350 no total")]
    [InlineData("digita 50 na linha 3")]
    [InlineData("digita cinquenta na linha três")]
    [InlineData("digita aprovado no status, por favor")]
    [InlineData("digita 350 no total e dá enter")]
    [InlineData("digita aprovado por todos os gerentes da nossa loja de Recife no status")]
    public Task AFieldThatIsOnTheScreenIsNotTyped(string said) => ExpectOnlyTheModel(new(said));

    [Theory]
    [InlineData("digita Oliveira na busca, por", "digita Oliveira na busca, por favor")]
    [InlineData("digita aprovado no status, por", "digita aprovado no status, por favor")]
    [InlineData("digita aprovado no status e", "digita aprovado no status e clica em Salvar")]
    [InlineData("digita 50 na linha", "digita 50 na linha 3")]
    [InlineData("digita oi e envia e", "digita oi e envia e clica em Salvar")]
    public async Task APauseAfterTheFieldDoesNotTypeIt(string untilThePause, string said)
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var engine = NewEngine(hands, brain);
        var first = engine.HeadStartOn(new(untilThePause), hasPaused: true);
        if (first is not null) await first.Finished();
        Assert.Empty(hands.Performed);
        await engine.Run(new(said), first);
        Assert.Empty(hands.Performed);
        Assert.NotEmpty(brain.Requests);
    }

    [Fact] public Task OneReadingThatEndsInAFieldOfTheScreenIsEnough() =>
        ExpectOnlyTheModel(TwoReadings("Digita aprovado no estatus", 0.9, "Digita aprovado no status", 0.8));

    [Fact] public async Task TheFieldOfTheScreenComesBeforeTheKey()
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Do(new Step.Fill(Array.IndexOf(Labels, "Total") + 1, "350")), Done("Ok.")]]));
        var engine = NewEngine(hands, brain);
        Heard said = new("digita 350 no total e dá enter");
        Assert.Equal(new Outcome.Done(""), await engine.Run(said, engine.HeadStartOn(said)));
        Assert.Equal([Fill("Total", "350"), new HandAction.Key("return")], hands.Performed);
        Assert.Equal(["digita 350 no total"], brain.Requests.Select(request => request.Utterance));
    }

    [Fact] public async Task TheFieldIsLookedForOnTheScreenOfTheAppThatWasOpened()
    {
        var (hands, brain) = (new FakeHands([new("outro", "Outro"), Form]), new FakeBrain([[Done("Ok.")]]));
        await NewEngine(hands, brain).Run(new("abre as Notas e digita aprovado no status"));
        Assert.Equal([new HandAction.OpenApp("Notas")], hands.Performed);
        Assert.NotEmpty(brain.Requests);
    }

    private sealed class Desk(Snapshot? screen) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<HandAction> performed = [];
        private int reads;

        public HandAction[] Performed { get { lock (guard) return [.. performed]; } }
        public int Reads => Volatile.Read(ref reads);

        public Task<string> FrontmostAppId() => Task.FromResult(screen?.AppId ?? "loja");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            Interlocked.Increment(ref reads);
            return Task.FromResult(screen ?? throw new HandsException("Não consegui ler a tela."));
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard) performed.Add(action);
            return Task.CompletedTask;
        }
    }

    [Theory]
    [InlineData("bom dia, tudo bem?", false)]
    [InlineData("em casa eu vejo", false)]
    [InlineData("eu estou na cidade", false)]
    [InlineData("vou passar no status", false)]
    [InlineData("a reunião ficou para as nove", false)]
    [InlineData("o pedido chegou no domingo", true)]
    public async Task OnlyADictationThatMayEndInAFieldReadsTheScreen(string text, bool reads)
    {
        foreach (var withPause in new[] { false, true })
        {
            var (desk, brain) = (new Desk(Form), new FakeBrain([[Done("Ok.")]]));
            Engine engine = new(new(["Safari", "Notas"]), desk, brain, new Nobody(), Milliseconds(10));
            Heard said = new("digita " + text);
            await engine.Run(said, withPause ? engine.HeadStartOn(said, hasPaused: true) : null);
            Assert.Equal(text, Typed(desk.Performed));
            Assert.Equal(reads, desk.Reads > 0);
            Assert.Empty(brain.Requests);
        }
    }

    [Fact] public async Task AScreenThatCannotBeReadDoesNotHoldTheDictation()
    {
        Desk desk = new(null);
        Assert.Equal(new Outcome.Done(""), await new Engine(new(["Safari", "Notas"]), desk, new FakeBrain([[Done("Ok.")]]), new Nobody(), Milliseconds(10)).Run(new("digita aprovado no status")));
        Assert.Equal([new HandAction.Type("aprovado no status")], desk.Performed);
    }

    [Theory]
    [InlineData("button", true)]
    [InlineData("text", true)]
    [InlineData("field", false)]
    public async Task OnlyAnEnabledFieldIsAPlaceToType(string role, bool isEnabled)
    {
        var (hands, brain) = (new FakeHands([new("loja", "Loja", elements: [new(1, role, "Status", IsEnabled: isEnabled)])]), new FakeBrain([[Done("Ok.")]]));
        await NewEngine(hands, brain).Run(new("digita aprovado no status"));
        Assert.Equal([new HandAction.Type("aprovado no status")], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Theory]
    [InlineData("digita aprovado no status", "Status do pedido")]
    [InlineData("digita 350 no total", "Valor total")]
    [InlineData("digita 350 no total e dá enter", "Valor total (R$)")]
    [InlineData("digita 50 na linha", "Linha 3")]
    [InlineData("digita Oliveira no nome do cliente, por favor", "Busque pelo nome do cliente ou CPF")]
    [InlineData("digita Oliveira no responsável", "Busque pelo responsável")]
    public async Task AFieldSaidByAPartOfItsNameIsNotTyped(string said, string label)
    {
        foreach (var withPause in new[] { false, true })
        {
            var (hands, brain) = (new FakeHands([new("loja", "Loja", elements: [new(1, "field", "Recado"), new(2, "field", label)])]), new FakeBrain([[Done("Ok.")]]));
            var engine = NewEngine(hands, brain);
            await engine.Run(new(said), withPause ? engine.HeadStartOn(new(said), hasPaused: true) : null);
            Assert.Empty(hands.Performed);
            Assert.NotEmpty(brain.Requests);
        }
    }

    [Theory]
    [InlineData("chego cedo no escritório", "Escritórios")]
    [InlineData("chego cedo no escritório da rua", "Escritório novo da rua")]
    [InlineData("a festa é no domingo", "Dom")]
    [InlineData("chego cedo no escritório", "Endereço do escritório")]
    [InlineData("a festa é no galpão", "Telefone do galpão")]
    [InlineData("almoço na praça", "Nome da praça")]
    [InlineData("almoço em casa", "Telefone de casa")]
    [InlineData("entrego a chave no portão", "Recado no portão")]
    [InlineData("chego cedo nos fundos", "Porta dos fundos")]
    [InlineData("volto nas férias", "Data das férias")]
    [InlineData("vou jantar em casa", "Telefone de casa")]
    [InlineData("te espero no portão", "Recado no portão")]
    public async Task APlaceThatIsNotInTheNameOfAFieldIsTyped(string text, string label)
    {
        var (hands, brain) = (new FakeHands([new("loja", "Loja", elements: [new(1, "field", label)])]), new FakeBrain([[Done("Ok.")]]));
        await NewEngine(hands, brain).Run(new("digita " + text));
        Assert.Equal([new HandAction.Type(text)], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Theory]
    [InlineData("Status e motivo", "digita aprovado no status e motivo")]
    [InlineData("Linha três", "digita 50 na linha 3")]
    public async Task TheNameOfTheFieldMayHaveALinkOrANumber(string label, string said)
    {
        var (hands, brain) = (new FakeHands([new("loja", "Loja", elements: [new(1, "field", label)])]), new FakeBrain([[Done("Ok.")]]));
        await NewEngine(hands, brain).Run(new(said));
        Assert.Empty(hands.Performed);
        Assert.NotEmpty(brain.Requests);
    }

    [Theory]
    [InlineData("Digita o que eu te falei", "Digita que eu te falei")]
    [InlineData("Digita meu nome", "Digita bem o nome")]
    [InlineData("Digita Oliveira na busca e dá enter", "Digita Oliveira na buska e dá enter")]
    public async Task BothReadingsHaveToBeOnlyText(string sentence, string dictation)
    {
        var (hands, brain) = (new FakeHands([new("loja", "Loja", elements: [new(1, "button", "Salvar")])]), new FakeBrain([[Done("Ok.")]]));
        await NewEngine(hands, brain).Run(TwoReadings(sentence, 0.9, dictation, 0.9));
        Assert.Empty(hands.Performed);
        Assert.NotEmpty(brain.Requests);
    }

    [Fact] public Task TheFieldNamedInOnlyOneReadingCountsBeforeAKeyToo() =>
        ExpectOnlyTheModel(TwoReadings("Digita Oliveira na busca e dá enter", 0.9, "Digita Oliveira na buska e dá enter", 0.9));

    [Theory]
    [InlineData("digita tênis e dá enter")]
    [InlineData("digita tênis e aperta enter")]
    [InlineData("digita tênis e dá um enter")]
    [InlineData("digita tênis, aperta a tecla enter")]
    [InlineData("digite tênis e depois aperta o enter.")]
    [InlineData("por favor digita tênis e dá enter")]
    [InlineData("por favor, digita tênis e dá enter")]
    [InlineData("agora digita tênis e dá enter")]
    [InlineData("pode digitar tênis e dá enter")]
    public async Task TheKeyAtTheEndIsPressedAndNotTyped(string said)
    {
        var (performed, requests) = await Run(new(said));
        Assert.Equal([new HandAction.Type("tênis"), new HandAction.Key("return")], performed);
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData("digita tênis azul")]
    [InlineData("digita tênis azul e")]
    [InlineData("digita tênis azul e dá")]
    [InlineData("digita tênis azul, e dá um")]
    [InlineData("digita tênis azul e dá enter")]
    public async Task TheKeySaidAfterAPauseIsPressedToo(string untilThePause)
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var engine = NewEngine(hands, brain);
        var first = engine.HeadStartOn(new(untilThePause), hasPaused: true);
        Assert.Equal(new Outcome.Done(""), await engine.Run(new("digita tênis azul e dá enter"), first));
        Assert.Equal([new HandAction.Type("tênis azul"), new HandAction.Key("return")], hands.Performed);
        Assert.Empty(brain.Requests);
    }

    [Theory]
    [InlineData("digita tênis e dá enter", "digita tênis e dá centro")]
    [InlineData("digita tênis e dá centro", "digita tênis e dá enter")]
    public async Task TheTextAndTheKeyComeFromTheSameReading(string sentence, string dictation)
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var engine = NewEngine(hands, brain);
        var first = engine.HeadStartOn(new("digita tênis"), hasPaused: true);
        await engine.Run(TwoReadings(sentence, 0.9, dictation, 0.8), first);
        Assert.Equal([new HandAction.Type("tênis"), new HandAction.Key("return")], hands.Performed);
    }

    [Fact] public async Task TheAppOpenedFirstTheTextAndTheKeyAreAllDirect()
    {
        var (performed, requests) = await Run(new("abre o Safari e digita tênis azul e dá enter"));
        Assert.Equal([new HandAction.OpenApp("Safari"), new HandAction.Type("tênis azul"), new HandAction.Key("return")], performed);
        Assert.Equal(0, requests);
    }

    [Fact] public async Task TheFieldAndTheKeyAreBothDirect()
    {
        var (performed, requests) = await Run(new("digita Ana no campo nome e dá enter"));
        Assert.Equal([Fill("Nome", "Ana"), new HandAction.Key("return")], performed);
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData("coloca deixar no portão e avisar no recado")]
    [InlineData("coloca deixar no portão e avisar na observação")]
    [InlineData("coloca ligar no telefone e avisar no recado")]
    [InlineData("coloca passar na cidade e pegar o presente no recado")]
    [InlineData("coloca também ligar para a Ana no telefone e avisar no recado")]
    public Task TheEndOfANoteIsNotTheWholeNote(string said) => ExpectOnlyTheModel(new(said));

    [Theory]
    [InlineData("Oliveira", " na busca")]
    [InlineData("Ana", " e clica em Salvar")]
    [InlineData("aprovado", " no status")]
    [InlineData("50", " na linha 3")]
    [InlineData("google", " ponto com")]
    public async Task AnOrderAfterADictationThatHasBegunIsForTheModel(string typed, string rest)
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        var engine = NewEngine(hands, brain);
        var first = engine.HeadStartOn(new("digita " + typed), hasPaused: true);
        await engine.Run(new("digita " + typed + rest), first);
        Assert.Equal([new HandAction.Type(typed)], hands.Performed);
        Assert.Equal([$"digitar “{typed}”"], brain.Requests[0].History);
    }

    [Fact] public void AReferenceIsNotPutBackInPlaceOfWhatTheModelFound()
    {
        const string Found = "telefone da Ana para contato: 81 98888-1111";
        Assert.Equal(Found, new SaidValues(["coloca o telefone da Ana no recado"]).AsSaid(Found, "Recado"));
        Assert.Equal("tudo certo com o pedido", new SaidValues(["coloca tudo no recado"]).AsSaid("tudo certo com o pedido", "Recado"));
        Assert.Equal("pão integral e leite", new SaidValues(["coloca pão integral e leite no recado"]).AsSaid("pão integral e leite desnatado", "Recado"));
        const string Long = "pão integral leite desnatado ovos caipira queijo minas café preto";
        Assert.Equal(Long, new SaidValues([$"coloca {Long} no recado"]).AsSaid(Long + " adoçado", "Recado"));
    }
}
