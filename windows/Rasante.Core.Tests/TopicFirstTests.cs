namespace Rasante.Core.Tests;

public class TopicFirstTests
{
    private static readonly string[] Labels = ["Nome", "Cidade", "Telefone", "Recado", "Quantidade", "CEP", "Assunto", "Observação"];
    private static readonly Snapshot Form = new("loja", "Loja", elements:
        [.. Labels.Index().Select(item => new ScreenElement(item.Index + 1, "field", item.Item)), new(20, "button", "Salvar"), new(21, "button", "Continuar")]);
    private readonly ReflexParser parser = new(["Safari", "Notas"]);

    private static HandAction Fill(string label, string text) => new HandAction.Fill(Array.IndexOf(Labels, label) + 1, text);

    private sealed class Nobody : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    private Engine NewEngine(FakeHands hands, FakeBrain brain) => new(parser, hands, brain, new Nobody(), Milliseconds(10));

    private async Task<(HandAction[] Performed, BrainRequest[] Requests)> Hear(string[] parts, bool hasPaused = false, PlanLine[]? plan = null)
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([plan ?? [Done("Ok.")]]));
        var engine = NewEngine(hands, brain);
        Engine.HeadStart? start = null;
        foreach (var part in parts)
        {
            start = engine.HeadStartOn(new(part), start, hasPaused: hasPaused);
            if (start is not null) await start.Finished();
        }
        await engine.Run(new(parts[^1]), start);
        return (hands.Performed, brain.Requests);
    }

    [Theory]
    [InlineData("O botão Continuar, clica nele")]
    [InlineData("O botão continuar Clica nele.")]
    [InlineData("Botão continuar clica nele")]
    [InlineData("Esse link azul aí, abre")]
    [InlineData("Aquela aba do banco, vai nela")]
    [InlineData("No campo cidade escreve Belo Horizonte")]
    [InlineData("No nome, coloca Carla Mendes")]
    [InlineData("O telefone dele tá errado, coloca 11 98765 4321")]
    [InlineData("O nome da cliente é Rita Alves, preenche aí")]
    [InlineData("A quantidade aumenta pra três")]
    [InlineData("Essa ficha aí, abre pra mim")]
    [InlineData("Título do artigo, cola na referência")]
    [InlineData("Carlos Pereira, vinte e dois anos, Recife, preenche a próxima linha")]
    [InlineData("Embrulho pra presente, marca isso")]
    [InlineData("O nome da mãe vai no campo de baixo, passa pra lá")]
    [InlineData("Pro chefe escreve hoje não consigo entrar")]
    [InlineData("Aquela conta de luz, abre ela")]
    [InlineData("Na nossa busca digita tênis")]
    public void WhatComesBeforeTheOrderStaysWithIt(string said) => Assert.Equal([said], parser.Pieces(said));

    public static readonly TheoryData<string, string[]> AfterTheOrder = new()
    {
        { "Na cidade, bota Curitiba e clica em Salvar", ["Na cidade, bota Curitiba", "clica em Salvar"] },
        { "Essa foto da praia, coloca ela como papel de parede e fecha a galeria", ["Essa foto da praia, coloca ela como papel de parede", "fecha a galeria"] },
        { "Esse valor aí, coloca no campo de baixo, salva e fecha a aba", ["Esse valor aí, coloca no campo de baixo", "salva", "fecha a aba"] },
        { "A calculadora, abre ela também e clica no dois", ["A calculadora, abre ela", "clica no dois"] },
        { "No campo de busca digita músicas para relaxar e dá enter", ["No campo de busca digita músicas para relaxar", "dá enter"] },
        { "No recado escreve oi e clica em Salvar", ["No recado escreve oi e clica em Salvar"] },
        { "No CEP você coloca 30140 071 e clica em buscar", ["No CEP você coloca 30140 071", "clica em buscar"] },
    };

    [Theory, MemberData(nameof(AfterTheOrder))]
    public void WhatComesAfterTheOrderIsStillCut(string said, string[] pieces) => Assert.Equal(pieces, parser.Pieces(said));

    [Theory]
    [InlineData("Duplica esse slide, muda o título pra Resultados", 2)]
    [InlineData("Arquiva essas três conversas e marca o resto como lido", 2)]
    [InlineData("Pega o nome desse cliente e pesquisa no Google", 2)]
    [InlineData("Atualiza a página e clica em Salvar", 2)]
    [InlineData("Entra no Spotify, procura Gilberto Gil e toca a primeira", 3)]
    [InlineData("Pode abrir o Safari e clica em Salvar", 2)]
    [InlineData("Clicar em Salvar e abre o menu", 2)]
    [InlineData("Minimiza essa janela e abre o Safari", 2)]
    [InlineData("Pausa o vídeo e volta dez segundos", 2)]
    [InlineData("Recorta isso e cola lá embaixo", 2)]
    [InlineData("Me mostra o relatório e clica em Salvar", 2)]
    [InlineData("Por favor abre as notas e clica em Salvar", 2)]
    [InlineData("Quanto a Ana deve? Abre a conta dela", 2)]
    public void AKnownOrderIsStillCutFromTheNext(string said, int count) => Assert.Equal(count, parser.Pieces(said).Count);

    public static readonly TheoryData<string[]> Unfinished = new(new[] { "O botão continuar", "O botão continuar clica", "O botão continuar clica nele" }, new[] { "Botão continuar", "Botão continuar clica nele" }, new[] { "O continuar. Clica", "O continuar. Clica nele." });

    [Theory, MemberData(nameof(Unfinished))]
    public async Task TheThingIsNotTouchedBeforeTheOrderIsHeard(string[] parts)
    {
        foreach (var hasPaused in new[] { false, true })
        {
            var (performed, requests) = await Hear(parts, hasPaused, [Do(new Step.ClickRef(21)), Done("Cliquei em Continuar.")]);
            Assert.Equal([new HandAction.Press(21)], performed);
            Assert.Equal([parts[^1]], requests.Select(request => request.Utterance).Distinct());
        }
    }

    [Theory]
    [InlineData("No campo cidade escreve Belo Horizonte", "Cidade", "Belo Horizonte")]
    [InlineData("No campo cidade, escreve Belo Horizonte", "Cidade", "Belo Horizonte")]
    [InlineData("Na cidade bota Recife", "Cidade", "Recife")]
    [InlineData("No nome, coloca Carla Mendes", "Nome", "Carla Mendes")]
    [InlineData("No nome. Coloca a Carla Mendes.", "Nome", "Carla Mendes")]
    [InlineData("No campo o nome. Coloca Paulo Reis.", "Nome", "Paulo Reis")]
    [InlineData("na quantidade bota 5", "Quantidade", "5")]
    [InlineData("no campo quantidade digita 15", "Quantidade", "15")]
    [InlineData("Nesse campo de CEP, escreve 01310100", "CEP", "01310100")]
    [InlineData("No campo do assunto coloca Relatório mensal", "Assunto", "Relatório mensal")]
    [InlineData("No assunto, põe Relatório de março, por favor", "Assunto", "Relatório de março")]
    [InlineData("aí na cidade bota Recife", "Cidade", "Recife")]
    [InlineData("e na cidade bota Recife", "Cidade", "Recife")]
    [InlineData("no campo observação coloca cliente novo", "Observação", "cliente novo")]
    [InlineData("na cidade coloca também Recife", "Cidade", "Recife")]
    [InlineData("No telefone você põe 81999990000", "Telefone", "81999990000")]
    public async Task AFieldSaidFirstIsFilledRightAway(string said, string label, string text)
    {
        var (performed, requests) = await Hear([said]);
        Assert.Equal([Fill(label, text)], performed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("coloca Relatório mensal no campo do assunto", "Assunto", "Relatório mensal")]
    [InlineData("coloca Ana no campo o nome", "Nome", "Ana")]
    [InlineData("preenche o campo de CEP com 01310100", "CEP", "01310100")]
    public async Task TheSameFieldSaidAtTheEnd(string said, string label, string text)
    {
        var (performed, requests) = await Hear([said]);
        Assert.Equal([Fill(label, text)], performed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("No campo nome coloca o meu")]
    [InlineData("No nome coloca o nome dela")]
    [InlineData("No CEP põe o da Ana")]
    [InlineData("No nome coloca Ana no final")]
    [InlineData("Na cidade escreve o mesmo do anterior")]
    [InlineData("No canto de cima coloca um título")]
    [InlineData("Na célula B4 coloca 350")]
    [InlineData("No lugar de Santos coloca São Vicente")]
    [InlineData("Na quantidade bota cinco")]
    [InlineData("No fim da observação coloca obrigado")]
    [InlineData("No nome troca Ana por Bruna")]
    [InlineData("No e-mail coloca carla arroba loja ponto com")]
    [InlineData("No campo data coloca sexta")]
    [InlineData("Na cidade bota Recife no lugar de Olinda")]
    [InlineData("No nome coloca Ana e Recife na cidade")]
    [InlineData("No recado escreve que eu chego às nove")]
    [InlineData("Nesse campo de CEP, escreve 01310-100")]
    public async Task AFieldSaidFirstWithAnythingElseIsForTheModel(string said)
    {
        var (performed, requests) = await Hear([said]);
        Assert.Empty(performed);
        Assert.NotEmpty(requests);
    }

    [Fact] public void TheTwoReadingsHaveToAgreeOnTheFieldAndTheValue()
    {
        IReadOnlyList<Step> Steps(string sentence, string dictation) => parser.Commands(TwoReadings(sentence, 0.9, dictation, 0.9));
        Assert.Equal([new Step.FillField("cidade", "Curitiba", false)], Steps("Na cidade. Bota a Curitiba", "Na cidade bota Curitiba"));
        Assert.Empty(Steps("No nome. Coloca a Carla Mendes.", "Meu nome coloca Carla Mendes"));
        Assert.Empty(Steps("Na cidade bota Curitiba", "Na cidade bota Coritiba"));
    }

    public static readonly TheoryData<string, string[]> PlacesInTheMiddle = new()
    {
        { "Coloca Ana no nome e na cidade bota Recife", ["Coloca Ana no nome", "na cidade bota Recife"] },
        { "Coloca Ana no nome, na cidade bota Recife", ["Coloca Ana no nome", "na cidade bota Recife"] },
        { "coloca Ana no nome na cidade coloca Recife", ["coloca Ana no nome", "na cidade coloca Recife"] },
        { "No nome coloca Ana e na cidade coloca Recife", ["No nome coloca Ana", "na cidade coloca Recife"] },
        { "clica em Salvar e no recado escreve entregue", ["clica em Salvar", "no recado escreve entregue"] },
        { "clica em Salvar, no recado escreve entregue", ["clica em Salvar", "no recado escreve entregue"] },
        { "abre o pedido da Ana e na observação põe entregue", ["abre o pedido da Ana", "na observação põe entregue"] },
        { "coloca Ana no nome e depois na cidade bota Recife e clica em Salvar", ["coloca Ana no nome", "na cidade bota Recife", "clica em Salvar"] },
    };

    [Theory, MemberData(nameof(PlacesInTheMiddle))]
    public void APlaceBeforeTheNextOrderBelongsToIt(string said, string[] pieces) => Assert.Equal(pieces, parser.Pieces(said));

    public static readonly TheoryData<string, string[]> PlacesOfTheOrderBefore = new()
    {
        { "coloca Ana na cidade coloca Recife", ["coloca Ana na cidade", "coloca Recife"] },
        { "coloca Ana no nome e no recado, coloca Recife na cidade", ["coloca Ana no nome e no recado", "coloca Recife na cidade"] },
        { "seleciona o primeiro e o segundo, clica em excluir", ["seleciona o primeiro e o segundo", "clica em excluir"] },
        { "coloca Ana no nome e clica em Salvar", ["coloca Ana no nome", "clica em Salvar"] },
        { "clica no menu e no botão de baixo clica também", ["clica no menu e no botão de baixo", "clica"] },
    };

    [Theory, MemberData(nameof(PlacesOfTheOrderBefore))]
    public void APlaceOfTheOrderBeforeStaysWithIt(string said, string[] pieces) => Assert.Equal(pieces, parser.Pieces(said));

    [Fact] public async Task BothFieldsAreFilledWithoutTheModel()
    {
        var (performed, requests) = await Hear(["Coloca Ana no nome e na cidade", "Coloca Ana no nome e na cidade bota", "Coloca Ana no nome e na cidade bota Recife"]);
        Assert.Equal([Fill("Nome", "Ana"), Fill("Cidade", "Recife")], performed);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("No campo nome")]
    [InlineData("na cidade")]
    [InlineData("No recado,")]
    [InlineData("e no campo de busca")]
    [InlineData("Nesse campo de CEP")]
    [InlineData("Na parte do endereço")]
    public void APlaceAloneWaitsForTheOrder(string said)
    {
        Assert.Equal(Milliseconds(1000), parser.NeededPause(new(said), Pace.Quick, Labels));
        Assert.Equal(Milliseconds(600), parser.NeededPause(new(said), Pace.Quick, Labels, Moment.Asking));
    }

    [Theory]
    [InlineData("O de baixo")]
    [InlineData("Esse link azul")]
    [InlineData("O nome dela é Fernanda Oliveira")]
    [InlineData("Recife")]
    [InlineData("no Safari abre uma aba nova")]
    [InlineData("no Safari abre o menu")]
    [InlineData("No caminho de casa eu vejo isso")]
    public void WhatMayBeWholeDoesNotWaitMore(string said) => Assert.True(parser.NeededPause(new(said), Pace.Quick, Labels) is null or { TotalMilliseconds: <= 600 });

    [Fact] public void APlaceAloneIsNotWorthAQuestion()
    {
        var engine = NewEngine(new([Form]), new([[Done("Ok.")]]));
        using var alone = engine.Anticipate(new("No campo telefone do cliente"), labels: Labels);
        using var topic = engine.Anticipate(new("O telefone do cliente"), labels: Labels);
        Assert.Null(alone);
        Assert.NotNull(topic);
    }

    [Fact] public void AFieldSaidFirstEndsLikeAnyValue() => Assert.Equal(Milliseconds(500), parser.NeededPause(new("No campo cidade escreve Belo Horizonte"), Labels));

    private static readonly Snapshot Page = new("loja", "Loja", elements: [.. new[] { "Relatório", "Mensagens", "Resposta", "Salvar" }.Index().Select(item => new ScreenElement(item.Index + 1, "link", item.Item))]);
    private static readonly PlanLine Click = Do(new Step.ClickRef(1));

    private static BrainRequest Request(string said, int failures = 0, string[]? history = null) => new(said, Page, history: history ?? [], failures: failures);

    [Theory]
    [InlineData("O botão continuar clica nele")]
    [InlineData("A quantidade aumenta para três")]
    [InlineData("Esse relatório abre ele")]
    [InlineData("A opção retirar na loja marca ela")]
    [InlineData("A ficha da Ana abre para mim")]
    [InlineData("Esse pedido aí marca como urgente")]
    [InlineData("Essa aba do banco fecha")]
    [InlineData("O telefone dela copia")]
    [InlineData("O nome da cliente é Rita Alves preenche aí")]
    [InlineData("O título muda para relatório de vendas")]
    [InlineData("essas fotos manda tudo pra Viagem Bahia")]
    [InlineData("a margem tá muito grande diminui pra 2 centímetros")]
    [InlineData("o nome tá errado apaga e escreve de novo")]
    [InlineData("o que tá selecionado você cola lá embaixo")]
    [InlineData("esse número que tá na tela cola na resposta")]
    [InlineData("O CEP também coloca 80020 310")]
    [InlineData("essa mensagem da Fernanda responde que sim")]
    [InlineData("aquele arquivo ali renomeia o título dele")]
    [InlineData("o telefone dele tá errado coloca 11 98765 4321")]
    [InlineData("guarda o que eu falei antes numa nota")]
    [InlineData("também avisa o chefe que ele falou certo")]
    [InlineData("finaliza a compra aí pra mim")]
    [InlineData("aquele arquivo que eu falei arrasta pra pasta Fiscal")]
    [InlineData("O protocolo copia e manda pro Rafael")]
    [InlineData("embaixo do título bota Relatório Mensal de Vendas")]
    [InlineData("Dentro de Trabalho faz mais uma pasta")]
    [InlineData("Nessa nota aqui acrescenta leite e ovos")]
    [InlineData("o nome da cliente é Rita Alves preenche o cadastro")]
    [InlineData("pro João Pedro digita chego às três")]
    [InlineData("dá um clique com o botão direito nessa foto")]
    [InlineData("Os lembretes atrasados passa todos pra amanhã")]
    [InlineData("O pedido da Ana põe no relatório")]
    public void AnOrderThatNamesTheThingFirstIsReadOnceByABetterModel(string said)
    {
        var request = Request(said);
        Assert.True(request.SoundsLikeTalk());
        Assert.Equal("claude-sonnet-5-5", ClaudeBrain.Model(request));
        Assert.False(request.IsForTheStrongModel(Click));
    }

    [Theory]
    [InlineData("meu chefe fecha o relatório às seis")]
    [InlineData("a Carla abre as mensagens dela toda hora")]
    [InlineData("o gerente marca o pedido e some")]
    [InlineData("a Ana abre a porta e sai correndo")]
    [InlineData("essa ficha abre sozinha quando eu entro")]
    [InlineData("minha mãe manda mensagem toda manhã")]
    [InlineData("o preço aumenta todo mês")]
    [InlineData("a quantidade aumenta no fim do ano")]
    [InlineData("esse botão fecha a janela")]
    [InlineData("o relatório a Carla manda na sexta")]
    [InlineData("ela marca a consulta e depois esquece")]
    [InlineData("na reunião o Pedro abre o relatório e mostra")]
    [InlineData("o meu irmão coloca açúcar em tudo")]
    [InlineData("a minha chefe responde na hora")]
    [InlineData("o site abre devagar hoje")]
    [InlineData("o menino apaga a luz e dorme")]
    [InlineData("a loja fecha às dez")]
    [InlineData("ele fecha a janela toda vez que o chefe passa")]
    [InlineData("eu virei para ela e falei liga pro seu irmão")]
    [InlineData("você salva o telefone do encanador no seu celular")]
    [InlineData("a Juliana apaga tudo e depois fica procurando")]
    [InlineData("nossa esqueci de salvar aquele arquivo ontem")]
    [InlineData("ele tentou abrir o relatório e não conseguiu")]
    [InlineData("o relatório ela manda")]
    [InlineData("ela todo dia marca aqui")]
    [InlineData("o sistema salva tudo")]
    [InlineData("pro chefe ela manda tudo na sexta")]
    [InlineData("embaixo do prédio o seu João abre a loja")]
    [InlineData("o João abre a porta e entra")]
    [InlineData("a moça que me falou escreve para a revista")]
    [InlineData("a Bia apaga todos na sexta")]
    public void TalkIsStillDoubtedBeforeActing(string said)
    {
        var request = Request(said);
        Assert.Equal("claude-haiku-5-5", ClaudeBrain.Model(request));
        Assert.True(request.IsForTheStrongModel(Click));
    }

    [Fact] public void OnlyTheFirstLookAtTheRequestChanges()
    {
        const string Said = "O botão continuar clica nele";
        Assert.Equal("claude-opus-5-6", ClaudeBrain.Model(Request(Said, failures: 1)));
        Assert.Equal("claude-haiku-5-5", ClaudeBrain.Model(Request(Said, history: ["clicar em “Continuar”"])));
        Assert.Equal("claude-haiku-5-5", ClaudeBrain.Model(Request("clica no botão continuar")));
    }

    [Fact] public async Task WhoActsOnItIsNotAskedTwice()
    {
        var (hands, brain) = (new FakeHands([Page]), new FakeBrain([[Click, Done("Abri.")]]));
        await NewEngine(hands, brain).Run(new("Esse relatório abre ele"));
        Assert.Equal([new HandAction.Press(1)], hands.Performed);
        Assert.Equal([0], brain.Requests.Select(request => request.Failures));
    }
}
