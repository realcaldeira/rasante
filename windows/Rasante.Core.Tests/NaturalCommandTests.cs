namespace Rasante.Core.Tests;

public class NaturalCommandTests
{
    private readonly ReflexParser parser = new(["Safari", "Notas"]);

    private sealed class Yes : ICompanion
    {
        public int Questions { get; private set; }

        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            Questions++;
            return Task.FromResult(true);
        }
    }

    private async Task<(HandAction[] Performed, int Requests, int Questions)> Run(string said, (string Role, string Label)[] items, string app = "loja")
    {
        FakeHands hands = new([new(app, "Loja", elements: [.. items.Select((item, index) => new ScreenElement(index + 1, item.Role, item.Label))])]);
        FakeBrain brain = new([[Ignore]]);
        Yes companion = new();
        await new Engine(parser, hands, brain, companion, Milliseconds(10)).Run(new(said));
        return (hands.Performed, brain.Requests.Length, companion.Questions);
    }

    private static readonly Step Save = new Step.Click("Salvar"), Safari = new Step.OpenApp("Safari"), Recife = new Step.FillField("cidade", "Recife", false);

    public static readonly TheoryData<string, Step> Polite = new()
    {
        { "por favor, clica em Salvar", Save }, { "pode clicar em Salvar", Save }, { "agora clica em Salvar, por favor", Save }, { "clica aí em Salvar", Save },
        { "clica ali no botão Salvar", Save }, { "agora pode clicar lá em Salvar", Save },
        { "aperta o botão Enter", new Step.Click("Enter") },
        { "me abre o Safari", Safari }, { "por favor, agora me abre o Safari", Safari }, { "abre o Safari pra mim", Safari }, { "abre pra mim o Safari", Safari }, { "pode abrir o Safari para mim, por favor", Safari }, { "abre aí o Safari", Safari },
        { "salva aí", new Step.Key("ctrl+s") }, { "pode salvar", new Step.Key("ctrl+s") }, { "salva isso", new Step.Key("ctrl+s") }, { "salva agora", new Step.Key("ctrl+s") },
        { "desfaz isso", new Step.Key("ctrl+z") }, { "desfaz aí", new Step.Key("ctrl+z") },
        { "para aí", new Step.Stop() }, { "pode parar", new Step.Stop() }, { "para agora", new Step.Stop() }, { "agora para", new Step.Stop() },
        { "coloca aí Recife na cidade", Recife }, { "coloca Recife na cidade pra mim", Recife }, { "agora preenche o nome com Ana", new Step.FillField("nome", "Ana", true) },
        { "preenche o nome com ana lima", new Step.FillField("nome", "Ana Lima", true) }, { "preenche o nome de usuário com ana", new Step.FillField("nome de usuario", "ana", true) },
        { "pode parar de olhar", new Step.StopWatching() }, { "para de vigiar agora", new Step.StopWatching() },
    };

    [Theory, MemberData(nameof(Polite))]
    public void PoliteWordsDoNotChangeAnOrder(string said, Step step) => Assert.Equal(step, parser.Parse(said));

    [Theory]
    [InlineData("rola", ScrollDirection.Down)]
    [InlineData("rola a página", ScrollDirection.Down)]
    [InlineData("rola um pouco", ScrollDirection.Down)]
    [InlineData("rola a tela para baixo", ScrollDirection.Down)]
    [InlineData("rola um pouco para cima", ScrollDirection.Up)]
    [InlineData("rola a página pra direita", ScrollDirection.Right)]
    [InlineData("pode descer", ScrollDirection.Down)]
    [InlineData("desce aí", ScrollDirection.Down)]
    [InlineData("sobe a página pra mim", ScrollDirection.Up)]
    [InlineData("rola mais um pouco pra cima", ScrollDirection.Up)]
    [InlineData("rola para baixo agora", ScrollDirection.Down)]
    public void ScrollingIsSaidInManyWays(string said, ScrollDirection direction) => Assert.Equal(new Step.Scroll(direction), parser.Parse(said));

    [Theory]
    [InlineData("aperta esc", "esc")]
    [InlineData("aperta o tab", "tab")]
    [InlineData("aperta a tecla espaço", "space")]
    [InlineData("dá um enter", "return")]
    [InlineData("aperta o enter", "return")]
    [InlineData("aperta esc aí", "esc")]
    [InlineData("abre uma nova guia", "ctrl+t")]
    [InlineData("abre uma aba nova", "ctrl+t")]
    [InlineData("nova guia", "ctrl+t")]
    [InlineData("fecha essa guia", "ctrl+w")]
    [InlineData("fecha a guia", "ctrl+w")]
    [InlineData("próxima aba", "ctrl+tab")]
    [InlineData("vai para a próxima aba", "ctrl+tab")]
    [InlineData("aba anterior", "ctrl+shift+tab")]
    [InlineData("volta para a aba anterior", "ctrl+shift+tab")]
    public void KeysAndTabsAreSaidInManyWays(string said, string keys)
    {
        Assert.Equal(new Step.Key(keys), parser.Parse(said));
        Assert.NotNull(KeyCombo.Parse(keys));
    }

    [Theory]
    [InlineData("rola mais")]
    [InlineData("rola até o fim")]
    [InlineData("vai descendo")]
    [InlineData("rola a foto")]
    [InlineData("rola a página para cima para baixo")]
    [InlineData("fecha o tab")]
    [InlineData("preenche o nome com Ana pra mim")]
    [InlineData("preenche o nome com Ana Clara Lima Souza Prado Reis Dias")]
    [InlineData("preenche ele com Ana")]
    [InlineData("copia isso")]
    [InlineData("pode")]
    [InlineData("agora")]
    [InlineData("por favor")]
    [InlineData("me ajuda")]
    [InlineData("quero abrir o Safari")]
    [InlineData("você pode salvar")]
    [InlineData("abre pra mim")]
    [InlineData("desce até o pedido de ontem")]
    [InlineData("salva o arquivo pra mim")]
    [InlineData("não salva agora")]
    public void WhatNeedsThinkingStaysWithTheModel(string said) => Assert.Null(parser.Parse(said));

    [Theory]
    [InlineData("agora digita bom dia pra mim", "bom dia pra mim")]
    [InlineData("por favor, digita me liga agora", "me liga agora")]
    [InlineData("pode digitar até logo, por favor", "até logo, por favor")]
    [InlineData("digita agora sim", "agora sim")]
    [InlineData("digita pode ser aí", "pode ser aí")]
    public void WhatIsDictatedIsNeverCut(string said, string text) => Assert.Equal(new Step.Type(text), parser.Parse(said));

    [Theory]
    [InlineData("Assistir por favor aí agora", "Assistir")]
    [InlineData("Agora", "Agora")]
    [InlineData("Por favor", "Por favor")]
    public void OnlyWhatComesAfterTheNameIsCourtesy(string text, string name) => Assert.Equal(name, ReflexParser.WithoutTail(text));

    [Theory]
    [InlineData("clica em Assistir agora", 2)]
    [InlineData("clica em Assistir", 1)]
    [InlineData("clica em Assistir pra mim", 1)]
    [InlineData("escolhe Retirar na loja pra mim", 3)]
    [InlineData("escolhe Entregar agora", 5)]
    [InlineData("clica aqui", 6)]
    public async Task ANameThatEndsLikeAPoliteWordIsKept(string said, int pressed) =>
        Assert.Equal([new HandAction.Press(pressed)], (await Run(said,
            [("button", "Assistir"), ("button", "Assistir agora"), ("radio", "Retirar na loja"), ("radio", "Entregar"), ("radio", "Entregar agora"), ("link", "Aqui")])).Performed);

    [Theory]
    [InlineData("marca como conferido", "Marcar como conferido")]
    [InlineData("Marque como conferido.", "Marcar como conferido")]
    [InlineData("marca isso como lido", "Marcar como lido")]
    [InlineData("marca ela como lida, por favor", "Marcar como lida")]
    [InlineData("adiciona ao carrinho", "Adicionar ao carrinho")]
    [InlineData("abre o relatório completo", "Abrir relatório completo")]
    [InlineData("cria um pedido novo", "Criar pedido novo")]
    [InlineData("responde a todos", "Responder a todos")]
    [InlineData("responda a todos", "Responder a todos")]
    [InlineData("imprime a etiqueta", "Imprimir etiqueta")]
    [InlineData("pode imprimir a etiqueta", "Imprimir etiqueta")]
    [InlineData("indique o cliente", "Indicar cliente")]
    [InlineData("verifique o cadastro", "Verificar cadastro")]
    [InlineData("carregue os pedidos", "Carregar pedidos")]
    [InlineData("salva", "Salvar")]
    [InlineData("pode salvar", "Salvar")]
    [InlineData("salva isso aí", "Salvar")]
    [InlineData("continua", "Continuar")]
    [InlineData("avança", "Avançar")]
    [InlineData("volta", "Voltar")]
    [InlineData("troca a senha por SMS", "Trocar senha por SMS")]
    public async Task AnOrderThatIsTheNameOfAButtonPressesIt(string said, string label)
    {
        var (performed, requests, questions) = await Run(said, [("text", label), ("button", "Outro"), ("button", label), ("button", label + " depois")]);
        Assert.Equal([new HandAction.Press(3)], performed);
        Assert.Equal((0, 0), (requests, questions));
    }

    [Theory]
    [InlineData("envia a mensagem")]
    [InlineData("exclui o cadastro")]
    [InlineData("confirma")]
    [InlineData("envia")]
    public async Task AnOrderThatCannotBeUndoneStillAsks(string said)
    {
        var (performed, _, questions) = await Run(said, [("button", "Enviar mensagem"), ("button", "Excluir cadastro"), ("button", "Confirmar"), ("button", "Enviar")]);
        Assert.Single(performed);
        Assert.Equal(1, questions);
    }

    public static readonly TheoryData<string, (string, string)[]> NotWhole = new()
    {
        { "marca o pedido 975 como conferido", [("button", "Marcar como conferido")] }, { "marca como conferido", [("button", "Marcar como conferido"), ("button", "Marcar como conferido")] },
        { "marca como urgente", [("checkbox", "Marcar como urgente")] }, { "marca como conferida", [("button", "Marcar como conferido")] }, { "não marca como conferido", [("button", "Marcar como conferido")] },
        { "marca como conferido se já foi pago", [("button", "Marcar como conferido")] }, { "entra", [("button", "Entrar")] }, { "busca", [("button", "Buscar")] }, { "liga", [("button", "Ligar")] },
        { "vê a nota", [("button", "Ver nota")] }, { "a marca do carro", [("button", "Marcar carro")] }, { "marco como conferido", [("button", "Marcar como conferido")] },
        { "pedidos novos", [("button", "Pedidos novos")] }, { "marca como conferido e desce", [("button", "Marcar como conferido"), ("button", "Marcar como conferido e avisar")] },
    };

    [Theory, MemberData(nameof(NotWhole))]
    public async Task AnythingLessIsForTheModel(string said, (string, string)[] items)
    {
        var (performed, requests, _) = await Run(said, items);
        Assert.Empty(performed);
        Assert.NotEqual(0, requests);
    }

    [Fact] public async Task SavingUsesTheButtonOfThePageAndOtherwiseTheKey()
    {
        Assert.Equal([new HandAction.Press(1)], (await Run("salva", [("button", "Salvar")])).Performed);
        Assert.Equal([new HandAction.Key("ctrl+s")], (await Run("salva", [("button", "Cancelar")])).Performed);
    }

    [Theory]
    [InlineData("Salvar", "Salvar")]
    [InlineData("Salvar rascunho", "Salvar cliente")]
    [InlineData("Salvar busca", "Voltar", "Gravar pedido")]
    public async Task WhichOfTheSaveButtonsIsForTheModel(params string[] labels)
    {
        (string, string)[] page = [.. labels.Select(label => ("button", label)), ("field", "Observação")];
        (string Said, HandAction[] Done)[] orders = [("salva", []), ("escreve ligar na observação e salva", [new HandAction.Fill(labels.Length + 1, "ligar")])];
        foreach (var (said, done) in orders)
        {
            var (performed, requests, _) = await Run(said, page);
            Assert.Equal(done, performed);
            Assert.NotEqual(0, requests);
        }
    }

    [Fact] public async Task WithTwoSaveButtonsNothingIsSavedWhileThePersonStillSpeaks()
    {
        FakeHands hands = new([new("loja", "Loja", elements: [new(1, "button", "Salvar rascunho"), new(2, "button", "Salvar cliente")])]);
        Engine engine = new(parser, hands, new FakeBrain([[Done()]]), new Yes(), Milliseconds(5));
        if (engine.HeadStartOn(new("salva e clica")) is { } start) await start.Finished();
        Assert.Empty(hands.Performed);
    }

    public static readonly TheoryData<string, (string, string)[]> OneSaver = new()
    {
        { "salva", [("button", "Salvar cliente"), ("button", "Voltar")] }, { "pode salvar", [("button", "Gravar pedido")] }, { "salva isso", [("button", "Save changes"), ("button", "Cancel")] },
        { "salva", [("button", "Salvar"), ("button", "Salvar rascunho")] }, { "salva", [("button", "Salvar alterações"), ("button", "Salvar como PDF")] },
    };

    [Theory, MemberData(nameof(OneSaver))]
    public async Task SavingUsesTheOnlyButtonThatSaves(string said, (string, string)[] items)
    {
        var (performed, requests, _) = await Run(said, items);
        Assert.Equal([new HandAction.Press(1)], performed);
        Assert.Equal(0, requests);
    }

    public static readonly TheoryData<(string, string)[]> OtherSavers = new(
        new[] { ("button", "Salvar como") }, new[] { ("button", "Salvar e enviar") },
        new[] { ("text", "Salvar cliente") }, new[] { ("link", "Salvar e compartilhar") });

    [Theory, MemberData(nameof(OtherSavers))]
    public async Task AnyOtherWayOfSavingIsNotGuessed((string, string)[] items) =>
        Assert.Equal([new HandAction.Key("ctrl+s")], (await Run("salva", items)).Performed);

    [Fact] public void ThePlainButtonThatIsOnComesFirst()
    {
        static int? Saver(params ScreenElement[] items) => new Snapshot("loja", "Loja", elements: items).SaveButton?.Ref;
        Assert.Equal(1, Saver(new(1, "button", "Salvar"), new(2, "button", "Salvar rascunho")));
        Assert.Equal(2, Saver(new(1, "button", "Salvar cliente", IsEnabled: false), new(2, "button", "Gravar pedido")));
    }

    [Fact] public async Task SavingAtTheEndOfTheSentenceUsesTheButtonToo()
    {
        (string Role, string Label)[] page = [("field", "Observação"), ("button", "Salvar cliente")];
        Assert.Equal([new HandAction.Fill(1, "ligar"), new HandAction.Press(2)], (await Run("escreve ligar na observação e salva", page)).Performed);
        Assert.Equal([new HandAction.Fill(1, "ligar"), new HandAction.Key("ctrl+s")], (await Run("escreve ligar na observação e salva", page[..1])).Performed);
        FakeHands hands = new([new("loja", "Loja", elements: [.. page.Select((item, index) => new ScreenElement(index + 1, item.Role, item.Label))])]);
        Engine engine = new(parser, hands, new FakeBrain([[Done()]]), new Yes(), Milliseconds(5));
        if (engine.HeadStartOn(new("salva e clica")) is { } start) await start.Finished();
        Assert.Equal([new HandAction.Press(2)], hands.Performed);
    }

    [Theory]
    [InlineData("volta")]
    [InlineData("Volta aí.")]
    [InlineData("pode voltar")]
    [InlineData("volta uma página")]
    [InlineData("volta para a página anterior")]
    [InlineData("página anterior")]
    public async Task GoingBackUsesTheButtonOrTheKeyOfTheBrowser(string said)
    {
        (string, string)[] page = [("link", "Voltar ao topo"), ("button", "Pedidos")];
        Assert.Equal([new HandAction.Press(3)], (await Run(said, [.. page, ("button", "Voltar")])).Performed);
        Assert.Equal([new HandAction.Key("alt+left")], (await Run(said, page, "chrome")).Performed);
        Assert.NotEqual(0, (await Run(said, page)).Requests);
    }

    [Fact] public async Task ThePlainWayBackComesFirst() =>
        Assert.Equal([new HandAction.Press(2)], (await Run("volta uma página", [("button", "Voltar para a lista"), ("button", "Voltar")])).Performed);

    [Fact] public void GoingBackIsTheWholeSentence()
    {
        Assert.True(ReflexParser.GoesBack(new("Volta aí.")));
        Assert.False(ReflexParser.GoesBack(TwoReadings("volta", 0.9, "solta", 0.9)));
        Assert.False(ReflexParser.GoesBack(new Heard("volta") with { Pending = new("Abre um cliente", "Qual?") }));
    }

    private static readonly string[] Labels = ["Marcar como conferido", "Salvar", "Imprimir etiqueta", "Imprimir etiqueta grande", "Assistir agora"];

    [Theory]
    [InlineData("marca como conferido", 200)]
    [InlineData("imprime a etiqueta", 600)]
    [InlineData("marca como", 500)]
    [InlineData("clica em Salvar pra mim", 200)]
    [InlineData("clica em Assistir agora", 200)]
    public void AWholeOrderEndsTheSentenceSooner(string said, int milliseconds) => Assert.Equal(Milliseconds(milliseconds), parser.NeededPause(new(said), Labels));

    [Theory]
    [InlineData("marca como conferido", false)]
    [InlineData("clica em Salvar pra mim", false)]
    [InlineData("escolhe Imprimir etiqueta agora", false)]
    [InlineData("marca como pago", true)]
    public void AWholeOrderSkipsTheModel(string said, bool isNeeded) => Assert.Equal(isNeeded, parser.NeedsModel(new(said), Labels));

    [Theory]
    [InlineData("rola a página", 500)]
    [InlineData("rola a página para cima", 200)]
    [InlineData("desce a página", 200)]
    public void AScrollWithoutASideWaitsForIt(string said, int milliseconds) => Assert.Equal(Milliseconds(milliseconds), parser.NeededPause(new(said)));

    [Fact] public void ASideThatOneOfThemHeardIsEnough() => Assert.Equal(Milliseconds(200), parser.NeededPause(TwoReadings("rola a página", 0.9, "rola para cima", 0.9)));

    [Fact] public async Task AWholeRequestMayBeDoneWithoutTheModel()
    {
        var (performed, requests, _) = await Run("Clica em Pedidos e marca como conferido", [("button", "Pedidos"), ("button", "Marcar como conferido")]);
        Assert.Equal([new HandAction.Press(1), new HandAction.Press(2)], performed);
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData("Preenche o nome com João Souza, a cidade com Recife e clica em Continuar", new[] { "Preenche o nome com João Souza", "Preenche a cidade com Recife", "clica em Continuar" })]
    [InlineData("coloca Ana Lima no nome, Recife na cidade e 3 na quantidade", new[] { "coloca Ana Lima no nome", "coloca Recife na cidade", "coloca 3 na quantidade" })]
    [InlineData("troca a cidade para Natal e o bairro para Centro", new[] { "troca a cidade para Natal", "troca o bairro para Centro" })]
    [InlineData("preenche o endereço com Rua das Flores, 123, a cidade com Recife", new[] { "preenche o endereço com Rua das Flores, 123", "preenche a cidade com Recife" })]
    [InlineData("preenche o nome com Ana e o campo cidade com Recife", new[] { "preenche o nome com Ana", "preenche o campo cidade com Recife" })]
    [InlineData("preenche o nome com João Souza a cidade com Recife o campo bairro com Centro", new[] { "preenche o nome com João Souza", "preenche a cidade com Recife", "preenche o campo bairro com Centro" })]
    public void TheVerbOfTheFirstFieldGoesForTheOthers(string said, string[] pieces) => Assert.Equal(pieces, new ReflexParser([]).Pieces(said));

    [Theory]
    [InlineData("preenche o recado com volto logo, a chave com o porteiro")]
    [InlineData("coloca Ana e Bia no nome")]
    [InlineData("preenche o nome com Ana, a irmã do Pedro")]
    [InlineData("preenche a cidade com Rio de Janeiro e Niterói")]
    [InlineData("Preenche o nome com João Souza, a cidade com")]
    [InlineData("Preenche o nome com João Souza, a cidade")]
    [InlineData("preenche a observação com entregar com cuidado, a rua com defeito")]
    [InlineData("preenche o nome com João Souza a cidade com")]
    [InlineData("preenche o título com o nome da cidade")]
    [InlineData("preenche o título com fotos da cidade com neve")]
    [InlineData("preenche o título com fotos de uma cidade com neve")]
    [InlineData("escreve Ana no nome, Recife na cidade")]
    public void WhatOnlyLooksLikeAnotherFieldStaysTogether(string said) => Assert.Equal([said], new ReflexParser([]).Pieces(said));

    [Fact] public async Task ManyFieldsInOneSentenceNeedNoModel()
    {
        var (performed, requests, _) = await Run("Preenche o nome com João Souza, a cidade com Recife e clica em Continuar", [("field", "Nome"), ("field", "Cidade"), ("button", "Continuar")]);
        Assert.Equal([new HandAction.Fill(1, "João Souza"), new HandAction.Fill(2, "Recife"), new HandAction.Press(3)], performed);
        Assert.Equal(0, requests);
    }

    private static readonly string[] Groceries =
    [
        "leite", "pão", "ovos", "arroz", "feijão", "café", "açúcar", "sal", "óleo", "macarrão", "queijo", "presunto", "manteiga", "banana", "maçã", "laranja", "tomate", "alface",
        "cebola", "batata", "cenoura", "frango", "peixe", "sabão", "papel",
    ];

    [Theory]
    [InlineData("coloca")]
    [InlineData("põe")]
    [InlineData("troca")]
    [InlineData("muda")]
    [InlineData("preenche")]
    public void ALongListIsReadAtOnce(string verb)
    {
        var said = $"{verb} na lista {string.Join(", ", Groceries)}";
        var start = Clock.Now;
        Assert.Equal([said], parser.Pieces(said));
        Assert.True(Clock.Now - start < Seconds(1));
    }

    [Fact] public void ALongListOfPlacesIsReadAtOnce()
    {
        var said = $"coloca {string.Join(", ", Groceries.Select(item => $"{item} na lista"))}";
        var start = Clock.Now;
        Assert.Equal([said], parser.Pieces(said));
        Assert.Null(parser.FirstClosedPiece(new(said)));
        Assert.True(Clock.Now - start < Seconds(1));
    }

    [Fact] public void ALongRouteIsReadAtOnce()
    {
        var said = $"muda a rota para {string.Join(", para ", Enumerable.Range(0, 34).Select(stop => Groceries[stop % Groceries.Length]))}";
        var start = Clock.Now;
        Assert.Equal([said], parser.Pieces(said));
        Assert.True(Clock.Now - start < Seconds(1));
    }

    [Fact] public async Task GoingBackMayBeTheFirstOfManyOrders()
    {
        var (performed, requests, _) = await Run("Volta e clica em Pedidos", [("button", "Voltar para a lista"), ("button", "Pedidos")]);
        Assert.Equal([new HandAction.Press(1), new HandAction.Press(2)], performed);
        Assert.Equal(0, requests);
    }
}
