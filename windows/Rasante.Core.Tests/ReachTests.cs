namespace Rasante.Core.Tests;

public class ReachTests
{
    private const string Fast = "claude-haiku-5-5", Steady = "claude-sonnet-5-5", Strong = "claude-opus-5-6";

    private static Snapshot Screen(params (string Role, string Label)[] items) =>
        new("local.loja", "Loja", elements: [.. items.Select((item, index) => new ScreenElement(index + 1, item.Role, item.Label))]);

    private static readonly Snapshot Clients = Screen(
        ("button", "Clientes"), ("button", "Mensagens"), ("button", "Salvar rascunho"), ("text", "Ana Lima"), ("button", "Bruno Reis"), ("button", "Carla Dias"), ("link", "Elisa Prado"));
    private static readonly Snapshot Form = Screen(
        ("field", "Nome"), ("field", "Cidade"), ("radio", "Retirar na loja"), ("text", "Quantidade: 1"), ("button", "Aumentar"), ("button", "Salvar"), ("button", "Ana Lima"));

    private static string Model(string said, Snapshot? screen = null, int failures = 0, string[]? history = null, string[]? recent = null, string[]? later = null) =>
        ClaudeBrain.Model(new(said, screen ?? Clients, history ?? [], failures: failures, later: later, recent: recent));

    [Theory]
    [InlineData("Marca a Elisa Prado como urgente")]
    [InlineData("marca a Ana Lima como urgente")]
    [InlineData("Copia o telefone do Bruno Reis para a observação da Carla Dias")]
    [InlineData("Me conta o que o fornecedor escreveu")]
    [InlineData("Esse primeiro não, marca o segundo e o terceiro da lista como urgentes")]
    [InlineData("Marca os dois últimos da lista como urgentes")]
    [InlineData("Põe a Carla como urgente, mas espera, não salva ainda")]
    [InlineData("Vê qual cliente deve mais")]
    public void WhatThisScreenDoesNotHaveIsForTheSteadyModel(string said) => Assert.Equal(Steady, Model(said));

    [Theory]
    [InlineData("Pode marcar a Elisa Prado como urgente?")]
    [InlineData("Você pode marcar a Elisa Prado como urgente?")]
    [InlineData("Você poderia marcar a Elisa Prado como urgente?")]
    [InlineData("Quero que você marque a Elisa Prado como urgente")]
    [InlineData("Dá para marcar a Elisa Prado como urgente?")]
    [InlineData("Você pode, por favor, marcar a Elisa Prado como urgente?")]
    [InlineData("Corrige o telefone da Elisa Prado")]
    [InlineData("Pode ir marcando a Elisa Prado como urgente")]
    [InlineData("Tem como copiar o telefone do Bruno Reis para a observação da Carla Dias?")]
    [InlineData("Eu preciso que você copie o telefone do Bruno Reis para a observação da Carla Dias")]
    public void AskingNicelyIsStillAsking(string said) => Assert.Equal(Steady, Model(said));

    [Theory]
    [InlineData("Você pode abrir a Elisa Prado?")]
    [InlineData("Quero ver as mensagens")]
    [InlineData("Dá para clicar em Mensagens?")]
    [InlineData("Abre a compra do Bruno Reis")]
    [InlineData("Eu quero marcar um almoço com a minha mãe")]
    [InlineData("Preciso comprar pão")]
    public void AskingNicelyForWhatIsOnTheScreenStaysWithTheFastModel(string said) => Assert.Equal(Fast, Model(said));

    [Theory]
    [InlineData("pode marcar a Ana", "marca")]
    [InlineData("você pode me mandar a nota", "manda")]
    [InlineData("e depois por favor você poderia escrever oi", "escreve")]
    [InlineData("quero que você exclua o rascunho", "exclua")]
    [InlineData("queria que você escrevesse oi", "escreve")]
    [InlineData("gostaria de fazer um pedido", "faz")]
    [InlineData("será que dá pra você me abrir a Ana", "abri")]
    [InlineData("daria para marcar a Ana", "marca")]
    [InlineData("tem como copiar o telefone", "copia")]
    [InlineData("teria como copiar o telefone", "copia")]
    [InlineData("pode ir marcando a Ana", "marca")]
    [InlineData("pode já marcar a Ana", "marca")]
    [InlineData("pode ir fazendo o pedido", "faz")]
    [InlineData("você pode corrigir o telefone", "corrige")]
    [InlineData("dá para conferir a conta", "confere")]
    [InlineData("pode pôr a Ana como urgente", "poe")]
    [InlineData("marca a Ana", null)]
    [InlineData("quero marcas famosas", null)]
    [InlineData("a Ana pode marcar", null)]
    [InlineData("pode", null)]
    [InlineData("pode ser", null)]
    [InlineData("pode r", null)]
    [InlineData("pode ir", null)]
    [InlineData("pode ir para a lista", null)]
    [InlineData("", null)]
    public void TheOrderInsideANiceWayOfAsking(string said, string? verb) => Assert.Equal(verb, Reach.OrderIn(Folding.Words(said))?.Verb);

    [Fact] public void WhatComesAfterTheOrderIsKept() =>
        Assert.Equal(["a", "ana", "como", "urgente"], Reach.OrderIn(Folding.Words("Você pode me marcar a Ana como urgente"))!.Value.What);

    [Theory]
    [InlineData("Manda um lembrete para quem ainda não pagou")]
    [InlineData("Marca como urgente quem deve mais de cem")]
    [InlineData("Arquiva os que já foram respondidos")]
    [InlineData("Coloca desconto em todos que compraram em maio")]
    public void WhoeverMeetsAConditionThatThisScreenDoesNotShowIsForTheSteadyModel(string said) => Assert.Equal(Steady, Model(said));

    [Theory]
    [InlineData("Marca quem é Ana Lima")]
    [InlineData("Abre os que venceram")]
    [InlineData("Os que moram longe chegam tarde")]
    [InlineData("Arquiva os antigos")]
    public void WhatTheScreenShowsOrIsNoOrderStaysWithTheFastModel(string said) => Assert.Equal(Fast, Model(said));

    [Theory]
    [InlineData("Tira a urgência de quem não deve nada")]
    [InlineData("Vê quem deve mais e marca como urgente")]
    [InlineData("Por favor, escreve oi no recado")]
    [InlineData("A Ana não, marca o Bruno")]
    [InlineData("Agora arquiva os antigos")]
    [InlineData("Pode marcar a Elisa como urgente?")]
    [InlineData("Você pode marcar a Elisa como urgente?")]
    [InlineData("Quero que você marque a Elisa como urgente")]
    [InlineData("Dá para marcar a Elisa como urgente?")]
    [InlineData("Agora eu queria que você escrevesse oi no recado")]
    [InlineData("Preciso responder a Ana")]
    [InlineData("Será que você consegue excluir o rascunho?")]
    [InlineData("Me faz um pedido de três bonés")]
    [InlineData("Me marca a Ana como urgente")]
    [InlineData("Responde a Ana")]
    [InlineData("Faz o pedido e a conta")]
    [InlineData("Envia o resumo para a Ana")]
    [InlineData("Corrige o telefone da Ana")]
    [InlineData("Altera o endereço do Bruno")]
    [InlineData("Atualiza o telefone da Ana")]
    [InlineData("Inclui um boné no pedido")]
    [InlineData("Encaminha a mensagem para o Bruno")]
    [InlineData("Registra o pagamento da Ana")]
    [InlineData("Você pode, por favor, marcar a Elisa como urgente?")]
    [InlineData("Você pode por favor marcar a Elisa como urgente?")]
    [InlineData("Você pode POR FAVOR marcar a Elisa como urgente?")]
    [InlineData("Teria como marcar a Elisa como urgente?")]
    [InlineData("Pode ir marcando a Elisa como urgente")]
    [InlineData("Pode já marcar a Elisa como urgente")]
    [InlineData("Você pode corrigir o telefone da Ana?")]
    [InlineData("Marca a Elisa, por favor")]
    [InlineData("Você pode, por favor,marcar a Elisa como urgente?")]
    public void TheseAskForAChange(string said) => Assert.True(new BrainRequest(said, Clients, []).AsksForAChange());

    [Theory]
    [InlineData("Vê quem deve mais")]
    [InlineData("Abre a Elisa Prado")]
    [InlineData("Acha quem deve menos")]
    [InlineData("Me conta o que a marca nova escreveu")]
    [InlineData("Quem marca a reunião?")]
    [InlineData("Onde eu clico para trocar a senha?")]
    [InlineData("Procura a nota de ontem")]
    [InlineData("Me responde uma coisa: quanto ela deve?")]
    [InlineData("Faz a conta de quanto falta para mil")]
    [InlineData("Me passa o telefone da Ana")]
    [InlineData("Me manda o telefone dela aqui")]
    [InlineData("Faz um resumo do que está na tela")]
    [InlineData("Você pode me dizer quem deve mais?")]
    [InlineData("Dá para ver quanto falta?")]
    [InlineData("Que marca é essa?")]
    [InlineData("Da marca nova, quanto vendeu?")]
    [InlineData("Quero marcas famosas")]
    [InlineData("Faça a média dos três")]
    [InlineData("Abre a compra do Bruno")]
    [InlineData("Mostra a página pública")]
    [InlineData("Você pode conferir quem deve mais?")]
    [InlineData("Você pode, por favor, conferir quem deve mais?")]
    [InlineData("Você pode POR FAVOR conferir quem deve mais?")]
    [InlineData("Dá para resumir a página?")]
    [InlineData("Vamos ver a conta ativa")]
    public void TheseOnlyAskOrOpen(string said) => Assert.False(new BrainRequest(said, Clients, []).AsksForAChange());

    [Theory]
    [InlineData("Clica em Mensagens")]
    [InlineData("Abre a Elisa Prado")]
    [InlineData("Abre a conversa com a Ana Lima")]
    [InlineData("Abre o cliente mais recente")]
    [InlineData("Abre o segundo")]
    [InlineData("Rola a página para baixo")]
    [InlineData("Salva o rascunho")]
    [InlineData("Onde eu clico para ver as mensagens da Ana?")]
    [InlineData("Mostra o Bruno Reis para mim")]
    public void APlainOrderStaysWithTheFastModel(string said) => Assert.Equal(Fast, Model(said));

    [Theory]
    [InlineData("Coloca Ana Lima no nome")]
    [InlineData("Escolhe retirar na loja")]
    [InlineData("Bota quatro na quantidade")]
    [InlineData("Aumenta a quantidade para três")]
    [InlineData("Aumenta a quantidade para três, clica em Salvar e rola para baixo")]
    [InlineData("Preenche o nome com João Souza e a cidade com Recife")]
    public void FillingWhatIsOnTheScreenStaysWithTheFastModel(string said) => Assert.Equal(Fast, Model(said, Form));

    [Theory]
    [InlineData("A Ana Lima falou que amanhã não vem")]
    [InlineData("Acho que o Bruno ficou de ligar mais tarde")]
    [InlineData("Os clientes de Recife são os mais legais")]
    [InlineData("Cara, a Elisa é muito engraçada")]
    public void TalkAboutSomeoneOnTheScreenStaysWithTheFastModel(string said) => Assert.Equal(Fast, Model(said));

    [Fact] public void LeaningOnTheLastRequestAboutSomethingOnTheScreenIsForTheSteadyModel()
    {
        string[] recent = ["“Marca a Ana como urgente” → Marquei a Ana Lima como urgente."];
        Assert.Equal(Steady, Model("Não, eu quis dizer a Elisa", recent: recent));
        Assert.Equal(Steady, Model("Agora faz a mesma coisa com o Bruno", recent: recent));
        Assert.Equal(Fast, Model("Não, é Paula", Form, recent: recent));
        Assert.Equal(Fast, Model("Não, eu quis dizer a Elisa"));
    }

    [Fact] public void WhatIsSaidLaterCounts()
    {
        Assert.Equal(Steady, Model("Abre a Elisa Prado", later: ["marca ela como urgente"]));
        Assert.True(new BrainRequest("Abre a Elisa Prado", Clients, [], later: ["marca ela como urgente"]).AsksForAChange());
        Assert.False(new BrainRequest("Abre a Elisa Prado", Clients, [], later: ["e a Ana Lima também"]).AsksForAChange());
    }

    [Theory]
    [InlineData("Wagner Dias")]
    [InlineData("Walter Reis")]
    [InlineData("César Souza")]
    [InlineData("Valdir Prado")]
    [InlineData("Jair Lopes")]
    [InlineData("Oscar Neves")]
    [InlineData("Esther Lima")]
    public void ANameThatLooksLikeAVerbIsStillAName(string name)
    {
        var screen = Screen(("button", "Clientes"), ("button", "Salvar rascunho"), ("button", name));
        Assert.Equal(Steady, Model($"Marca {name} como urgente", screen));
        Assert.Equal(Steady, Model($"Marca {name.Split(' ')[0]} como urgente", screen));
    }

    [Fact] public void OpeningAnAccountIsStillJustOpening()
    {
        Assert.Equal(Fast, Model("Abre a conta atrasada da Elisa Prado"));
        Assert.Equal(Steady, Model("Abre a Elisa Prado e conta os pedidos atrasados"));
    }

    private static Snapshot Orders(params ScrollDirection[] goesOn) => new("local.loja", "Loja", goesOn: goesOn, elements: Screen(
        ("button", "Mensagens"), ("field", "Recado"), ("button", "Aumentar"), ("button", "Pedido 981"), ("text", "Ana Lima"), ("button", "Pedido 980"), ("text", "Elisa Prado"), ("button", "Pedido 979"), ("text", "Bruno Reis")).Elements);

    [Theory]
    [InlineData("Qual é o maior pedido?")]
    [InlineData("Quantos pedidos são da Ana Lima?")]
    [InlineData("Quais pedidos são da Elisa?")]
    [InlineData("Tem pedido do Davi Rocha?")]
    [InlineData("Tem algum pedido acima de três mil reais?")]
    [InlineData("Quem fez mais pedidos?")]
    [InlineData("Qual é o pedido mais barato?")]
    [InlineData("Me diz os três maiores pedidos")]
    [InlineData("Quem comprou menos?")]
    [InlineData("Qual foi o menos vendido?")]
    [InlineData("Existe pedido de novembro?")]
    [InlineData("Me mostra o mais antigo")]
    [InlineData("Marca todos como conferidos")]
    [InlineData("Quem ainda não pagou?")]
    [InlineData("Marca os que são da Elisa Prado")]
    [InlineData("Abre as que venceram")]
    public void WhatDependsOnTheWholeListIsForTheSteadyModelWhenTheListGoesOn(string said)
    {
        Assert.Equal(Steady, Model(said, Orders(ScrollDirection.Down)));
        Assert.Equal(Steady, Model(said, Orders(ScrollDirection.Up)));
        Assert.Equal(Model(said, Orders()), Model(said, Orders(ScrollDirection.Right)));
    }

    [Theory]
    [InlineData("Acha o último pedido da lista")]
    [InlineData("Abre o penúltimo")]
    [InlineData("Mostra os últimos")]
    public void TheLastOnesMatterOnlyWhenTheListGoesOnBelow(string said)
    {
        Assert.Equal(Steady, Model(said, Orders(ScrollDirection.Down)));
        Assert.Equal(Fast, Model(said, Orders(ScrollDirection.Up)));
    }

    [Theory]
    [InlineData("Acha o primeiro pedido da lista")]
    [InlineData("Abre o primeiro")]
    [InlineData("Mostra os primeiros")]
    public void TheFirstOnesMatterOnlyWhenTheListGoesOnAbove(string said)
    {
        Assert.Equal(Steady, Model(said, Orders(ScrollDirection.Up)));
        Assert.Equal(Fast, Model(said, Orders(ScrollDirection.Down)));
    }

    [Theory]
    [InlineData("Abre o Pedido 981")]
    [InlineData("Rola mais um pouco")]
    [InlineData("Desce mais")]
    [InlineData("Sobe mais")]
    [InlineData("Clica em Mensagens")]
    [InlineData("Escreve mais tarde no recado")]
    [InlineData("Aumenta mais um")]
    [InlineData("Aumenta mais dois")]
    [InlineData("Não quero mais isso")]
    [InlineData("Vai mais para baixo")]
    [InlineData("Abre o primeiro da lista")]
    [InlineData("Volta para as mensagens")]
    [InlineData("Escreve no recado que tem que ligar")]
    [InlineData("O que é isso?")]
    [InlineData("Mais devagar")]
    [InlineData("Mostra mais detalhes")]
    [InlineData("Escreve no recado dizendo que é o maior cliente")]
    public void WhatDoesNotDependOnTheWholeListStaysWithTheFastModel(string said) => Assert.Equal(Fast, Model(said, Orders(ScrollDirection.Down)));

    [Fact] public void OnlyWhatIsStillToBeDoneCountsForTheWholeList()
    {
        var list = Orders(ScrollDirection.Down);
        Assert.True(new BrainRequest("Abre os pedidos e me diz quantos são", list, ["clicar em “Pedidos”"], left: "me diz quantos são").IsAboutTheWholeList());
        Assert.False(new BrainRequest("Me diz quantos são e abre a Ana", list, ["anotado: são 40"], left: "abre a Ana").IsAboutTheWholeList());
        Assert.False(new BrainRequest("Me diz quantos são", list, ["clicar em “Pedidos”"]).IsAboutTheWholeList());
        Assert.True(new BrainRequest("Abre os pedidos", list, [], later: ["e me diz quantos são"]).IsAboutTheWholeList());
    }

    [Fact] public void AStumbleStillGoesToTheStrongModel() => Assert.Equal(Strong, Model("Marca a Elisa Prado como urgente", failures: 1));

    [Fact] public void WhatIsLeftOfASentenceAlreadyStartedStaysWithTheFastModel() =>
        Assert.Equal(Fast, Model("Marca a Elisa Prado como urgente", history: ["abrir Loja"]));

    [Theory]
    [InlineData("marca como urgente", false)]
    [InlineData("marca a Carla como urgente", true)]
    public void WhatWasAlreadyDoneDoesNotCount(string left, bool isBeyond)
    {
        var open = Screen(("text", "Cliente"), ("button", "Marcar como urgente"), ("button", "Voltar"));
        Assert.Equal(isBeyond, new BrainRequest($"Abre a Elisa Prado e {left}", open, ["clicar em “Elisa Prado”"], left: left).IsBeyondTheScreen());
    }

    [Fact] public void AnAnswerAWatchOrSomethingToShowStaysWithTheFastModel()
    {
        const string said = "Marca a Elisa Prado como urgente";
        Assert.Equal(Fast, ClaudeBrain.Model(new(said, Clients, [], pending: new("Marca a Elisa", "Como?"))));
        Assert.Equal(Fast, ClaudeBrain.Model(new(said, Clients, [], watching: new("a Elisa responder"))));
        Assert.Equal(Fast, Model($"{said} e mostra"));
    }

    [Theory]
    [InlineData("button", "Ana Lima", true, Steady)]
    [InlineData("tab", "Ana Lima", true, Fast)]
    [InlineData("button", "Ana Lima", false, Fast)]
    [InlineData("button", "Ana Lima pediu para ligar amanhã", true, Fast)]
    [InlineData("button", "Procurar Ana Lima", true, Fast)]
    public void OnlyWhatCanBePickedByItsNameCounts(string role, string label, bool isEnabled, string model) =>
        Assert.Equal(model, Model("Marca a Ana Lima como urgente", new("local.loja", "Loja", elements: [new(1, role, label, IsEnabled: isEnabled)])));

    [Fact] public void AControlNamedInTheOrderKeepsItWithTheFastModel() =>
        Assert.Equal(Fast, Model("Marca a Ana Lima como urgente hoje", Screen(("button", "Ana Lima"), ("radio", "Urgente"))));

    [Fact] public void TheTextToWriteIsNotLookedForOnTheScreen() => Assert.Equal(Fast, Model("Escreve para a Ana Lima dizendo que o pedido chegou"));
}
