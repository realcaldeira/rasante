namespace Rasante.Core.Tests;

/// <summary>"Abre a conversa com a Ana", com Ana Lima e Ana Souza na tela: o modelo rápido abria a primeira.</summary>
public class DoubtTests
{
    private static BrainRequest Request(string said, string[] labels, string? other = null, int failures = 0, int screens = 0, string[]? later = null, string[]? recent = null) =>
        new(said, new("a", "A", elements: [.. labels.Select((label, index) => new ScreenElement(index + 1, "text", label))]), [], other, failures, later, recent, screens: screens);

    private static bool Hesitates(string said, string[] labels, int choosing = 1, string? other = null) =>
        Request(said, labels, other).IsForTheStrongModel(Do(new Step.ClickRef(choosing)));

    private static readonly string[] Contracts = ["Contrato 2025.pdf", "Contrato 2026.pdf"], Anas = ["Ana Lima", "Ana Souza"];

    [Fact] public void NamesThatStartTheSameAreADoubt()
    {
        Assert.True(Hesitates("abre a conversa com a Ana", Anas));
        Assert.True(Hesitates("abre o contrato", ["Fotos", .. Contracts], choosing: 3));
        Assert.True(Hesitates("tira a camiseta", ["Remover camiseta azul", "Remover camiseta preta"]));
        // "Salva" e "Salvar" são a mesma palavra.
        Assert.True(Hesitates("salva", ["Salvar como…", "Salvar tudo"]));
    }

    [Fact] public void SayingWhichOneIsNotADoubt()
    {
        Assert.False(Hesitates("abre a conversa com a Ana Souza", Anas, choosing: 2));
        Assert.False(Hesitates("abre o contrato de 2026", Contracts, choosing: 2));
        Assert.False(Hesitates("aumenta a quantidade", ["Quantidade: aumentar", "Quantidade: diminuir"]));
        Assert.False(Hesitates("clica no botão B", ["Botão A", "Botão B"], choosing: 2));
        Assert.False(Hesitates("abre o pedido 2", ["Pedido 1", "Pedido 2"], choosing: 2));
        // Basta um dos dois ouvidos ter entendido o sobrenome.
        Assert.False(Hesitates("abre a conversa com a Ana", Anas, choosing: 2, other: "abre a conversa com a Ana Souza"));
        Assert.False(Request("abre a conversa com a Ana", Anas, later: ["a Souza"]).IsForTheStrongModel(Do(new Step.ClickRef(2))));
    }

    [Fact] public void ChoosingTheOtherNameIsADoubtToo() => Assert.True(Hesitates("abre a conversa com a Ana Souza", Anas, choosing: 1));

    [Theory]
    [InlineData("abre o primeiro contrato")]
    [InlineData("abre o último contrato")]
    [InlineData("abre o contrato de baixo")]
    [InlineData("abre o contrato mais recente")]
    [InlineData("abre qualquer contrato")]
    public void SayingThePlaceOrTheOrderChooses(string said) => Assert.False(Hesitates(said, Contracts));

    [Theory]
    [InlineData("abre os contratos")]
    [InlineData("abre cada contrato")]
    [InlineData("apaga todas as fotos dos contratos")]
    public void WantingAllOfThemIsNotADoubt(string said) => Assert.False(Hesitates(said, Contracts));

    [Fact] public void AWordInTheMiddleOfAnotherItemIsNotADoubt()
    {
        Assert.False(Hesitates("abre a conversa com a Ana", ["Ana Lima: oi", "Bruno: falei com a Ana"]));
        Assert.False(Hesitates("abre o contrato", ["Contrato", "Contrato 2025.pdf"]));
        Assert.False(Hesitates("clica em mais", ["+", "−"]));
    }

    /// <summary>O título da conversa aberta repete o nome da lista, e o que está apagado não pode ser clicado.</summary>
    [Fact] public void OnlyAnotherItemOfTheSameKindCounts()
    {
        static bool HesitatesWith(ScreenElement other) =>
            new BrainRequest("abre a Ana", new("a", "A", elements: [new(1, "row", "Ana Lima"), other]), []).IsForTheStrongModel(Do(new Step.ClickRef(1)));
        Assert.True(HesitatesWith(new(2, "row", "Ana Souza")));
        Assert.False(HesitatesWith(new(2, "row", "Ana Lima")));
        Assert.False(HesitatesWith(new(2, "text", "Ana Lima, online")));
        Assert.False(HesitatesWith(new(2, "row", "Ana Souza", IsEnabled: false)));
    }

    /// <summary>Numa tela cheia, o modelo rápido às vezes ignorava "não, o Paulo" logo depois de escrever Pedro.</summary>
    [Fact] public void ANoAfterARequestIsNotIgnoredByTheFastModelAlone()
    {
        string[] pedro = ["“Coloca Pedro no campo nome” → Coloquei Pedro no campo Nome."], name = ["Nome"];
        var ignore = new PlanLine.Ignore();
        Assert.True(Request("Não o Paulo", name, recent: pedro).IsForTheStrongModel(ignore));
        Assert.False(Request("Não o Paulo", name, failures: 1, recent: pedro).IsForTheStrongModel(ignore));
        Assert.False(Request("Não sei o que ela disse", name).IsForTheStrongModel(ignore));
        Assert.False(Request("Amanhã eu não vou", name, recent: pedro).IsForTheStrongModel(ignore));
    }

    private static readonly string[] Report = ["Relatório", "Mensagens", "Ana Lima"];

    [Theory]
    [InlineData("Eu gráfico do relatório escreve no campo qual foi o melhor")]
    [InlineData("Milho relatório abre as mensagens")]
    [InlineData("Hoje a mensagem da Ana responde no campo que eu vou")]
    [InlineData("O preço do relatório anota na mensagem")]
    public void AnOrderAboutThisScreenIsNotDroppedAtOnce(string said)
    {
        var ignore = new PlanLine.Ignore();
        Assert.True(Request(said, Report).IsForTheStrongModel(ignore));
        Assert.True(Request("Tem mais", Report, other: said).IsForTheStrongModel(ignore));
        Assert.True(Request("Tem mais", Report, later: [said]).IsForTheStrongModel(ignore));
        Assert.False(Request(said, Report, failures: 1).IsForTheStrongModel(ignore));
    }

    [Theory]
    [InlineData("então amanhã a gente vê isso com o João")]
    [InlineData("ela escreve no relatório toda semana")]
    [InlineData("quem abre o relatório é o chefe")]
    [InlineData("o relatório ficou muito bom")]
    [InlineData("você viu as mensagens dela")]
    [InlineData("ele não anota o relatório")]
    [InlineData("abre a porta para o cachorro")]
    [InlineData("escreve para ele qualquer hora")]
    [InlineData("a gente manda o relatório amanhã")]
    [InlineData("abre a porta para a Ana")]
    [InlineData("abre a porta\no relatório ficou muito bom")]
    [InlineData("chegou mensagem da Rita, abre a porta para ela")]
    public void TalkNearbyDoesNotCallTheStrongModel(string said) => Assert.False(Request(said, Report).IsForTheStrongModel(new PlanLine.Ignore()));

    [Theory]
    [InlineData("escreve duas listas para a festa", "Lista de preços")]
    [InlineData("faz a lista do mercado", "Listas")]
    public void ACommonWordIsNotTheNameOfAnItem(string said, string label) => Assert.False(Request(said, [label]).IsForTheStrongModel(new PlanLine.Ignore()));

    [Theory]
    [InlineData("meu chefe pede o relatório e responde a mensagem sem ler")]
    [InlineData("a Carla abre as mensagens dela toda hora")]
    [InlineData("o gerente marca o pedido e some")]
    [InlineData("João fecha o relatório às seis")]
    [InlineData("eu falei para ela abrir o relatório")]
    [InlineData("ele mandou apagar as mensagens")]
    [InlineData("a gente combinou de fechar o relatório na sexta")]
    [InlineData("minha mãe pediu para abrir as mensagens")]
    [InlineData("na reunião o Pedro abre o relatório e mostra")]
    [InlineData("em casa a gente abre as mensagens cedo")]
    [InlineData("no mercado ela marca o pedido")]
    [InlineData("em casa meu irmão fecha o relatório")]
    [InlineData("em casa ninguém fecha o relatório")]
    [InlineData("lá no trabalho eles copia tudo")]
    [InlineData("no fim do mês o chefe abre o relatório")]
    [InlineData("na reunião de ontem ela mandou abrir o relatório")]
    [InlineData("na agenda a Ana cria um evento toda semana")]
    public void TalkThatNamesTheScreenIsDoubtedBeforeActing(string said)
    {
        string[] both = ["Relatório", "Mensagens"], report = ["Relatório"];
        var one = Request(said, both);
        Assert.True(one.IsForTheStrongModel(Do(new Step.ClickRef(1))));
        Assert.True(one.IsForTheStrongModel(Do(new Step.Key("ctrl+r"))));
        Assert.True(one.IsForTheStrongModel(new PlanLine.Tour(both)));
        Assert.True(one.IsForTheStrongModel(new PlanLine.YourTurn(new Step.ClickRef(1))));
        Assert.True(one.IsForTheStrongModel(new PlanLine.Seek(ScrollDirection.Down, report)));
        Assert.False(one.IsForTheStrongModel(Do(new Step.ClickRef(1)), hasActed: true));
        Assert.False(Request(said, report, failures: 1).IsForTheStrongModel(Do(new Step.ClickRef(1))));
        Assert.False(Request(said, report, screens: 1).IsForTheStrongModel(Do(new Step.ClickRef(1))));
        Assert.False(new BrainRequest(said, one.Snapshot, ["abrir Mail"]).IsForTheStrongModel(Do(new Step.ClickRef(1))));
        Assert.False(Request(said, both, later: ["abre o relatório"]).IsForTheStrongModel(Do(new Step.ClickRef(1))));
    }

    [Theory]
    [InlineData("abre o relatório")]
    [InlineData("Pega o telefone da Elisa e coloca na observação")]
    [InlineData("Mostra os três botões e escreve do lado")]
    [InlineData("o primeiro não, abre o segundo")]
    [InlineData("Recife")]
    [InlineData("Quero três unidades")]
    [InlineData("você pode abrir o relatório")]
    [InlineData("Prefiro buscar no balcão")]
    [InlineData("agora o segundo")]
    [InlineData("por favor, abre o relatório")]
    [InlineData("Só os que são de Recife: marca como urgente")]
    [InlineData("eu quero que você abra o relatório")]
    [InlineData("o relatório, abre ele")]
    [InlineData("Circula o relatório e abre")]
    [InlineData("Ana Lima no nome")]
    [InlineData("dá para fechar o relatório?")]
    [InlineData("abre as mensagens que ela mandou")]
    [InlineData("fecha o relatório que a Ana pediu")]
    [InlineData("grava e escreve")]
    [InlineData("Turbina o relatório e depois abre as mensagens")]
    [InlineData("a soma dos três no campo total")]
    [InlineData("a Carla fecha a loja às seis, então abre as mensagens")]
    [InlineData("a Carla abre a loja às nove, mostra o relatório dela")]
    [InlineData("em arquivos cria as pastas faturas fotos e notas e move cada arquivo")]
    [InlineData("no Chrome abre uma aba nova")]
    [InlineData("nas mensagens responde o Fábio")]
    [InlineData("na lista de clientes marca a Ana como urgente")]
    [InlineData("na página do pedido clica em conferir")]
    [InlineData("no e-mail da Ana copia o telefone")]
    [InlineData("lá em cima clica em Ajuda")]
    [InlineData("ali do lado abre o menu")]
    [InlineData("na agenda cria um evento amanhã às dez")]
    [InlineData("agora em vendas escreve Recife na cidade")]
    [InlineData("aqui em cima clica em Ajuda")]
    [InlineData("nos pedidos abre o da Ana")]
    public void ARequestIsNotTalk(string said) => Assert.False(Request(said, ["Relatório", "Mensagens"]).IsForTheStrongModel(Do(new Step.ClickRef(1))));

    private static readonly string[] Elisa = ["Elisa Prado"];

    [Fact] public void PointingAtSomethingNobodyAskedToSeeIsADoubt()
    {
        var point = Do(new Step.PointRef(1));
        Assert.True(Request("Marca a Elisa Prado como urgente", Elisa).IsForTheStrongModel(point));
        Assert.False(Request("Marca a Elisa Prado como urgente", Elisa, failures: 1).IsForTheStrongModel(point));
    }

    public static readonly TheoryData<Step> OtherWaysToPoint = [new Step.PointAt(new("Elisa Prado", new(0, 0, 100, 20))), new Step.Draw(Sketch.Of(SketchShape.Circle, [new(0, 0), new(100, 20)])!)];

    [Theory, MemberData(nameof(OtherWaysToPoint))]
    public void PointingOnThePhotoOrDrawingIsTheSameDoubt(Step step)
    {
        Assert.True(Request("Marca a Elisa Prado como urgente", Elisa).IsForTheStrongModel(Do(step)));
        Assert.False(Request("circula a Elisa Prado", Elisa).IsForTheStrongModel(Do(step)));
    }

    [Theory]
    [InlineData("mostra a Elisa Prado")]
    [InlineData("onde fica a Elisa Prado")]
    [InlineData("cadê a Elisa Prado")]
    [InlineData("qual é a Elisa Prado?")]
    [InlineData("circula a Elisa Prado")]
    public void PointingAtWhatWasAskedForIsNotADoubt(string said) => Assert.False(Request(said, Elisa).IsForTheStrongModel(Do(new Step.PointRef(1))));

    [Fact] public void SayingItIsDoneWithNothingDoneIsADoubt()
    {
        var request = Request("Marca a Elisa Prado como urgente", Elisa);
        Assert.True(request.IsForTheStrongModel(Done("Marquei.")));
        Assert.False(request.IsForTheStrongModel(Done("Marquei."), hasActed: true));
    }

    [Theory]
    [InlineData("quanto a Elisa deve")]
    [InlineData("a Elisa está em dia?")]
    [InlineData("me diz o telefone da Elisa")]
    [InlineData("lê a mensagem da Elisa")]
    [InlineData("quem deve mais")]
    [InlineData("resume essa página")]
    [InlineData("o que falta pagar")]
    [InlineData("como eu pago")]
    public void AnsweringAQuestionIsNotADoubt(string said) => Assert.False(Request(said, Elisa).IsForTheStrongModel(Done("Deve 200.")));

    [Theory]
    [InlineData("Marca a conta da Elisa como paga")]
    [InlineData("Apaga a soma da planilha")]
    [InlineData("Coloca essa conta como vencida")]
    [InlineData("Corrige a fala do João")]
    public void ANounThatLooksLikeAQuestionIsNotOne(string said) => Assert.True(Request(said, Elisa).IsForTheStrongModel(Done("Pronto.")));

    [Theory]
    [InlineData("me conta o que a Elisa escreveu")]
    [InlineData("soma as contas da Elisa")]
    [InlineData("a conta da Elisa está paga?")]
    [InlineData("qual a soma das contas")]
    [InlineData("Elisa, conta quantos pedidos tem")]
    public void TheSameWordAsAVerbStillAsks(string said) => Assert.False(Request(said, Elisa).IsForTheStrongModel(Done("São três.")));

    [Fact] public void AQuestionThatOnlyOneOfThemHeardOrThatCameLaterCounts()
    {
        Assert.False(Request("Marca a Elisa Prado", Elisa, other: "quanto a Elisa Prado deve").IsForTheStrongModel(Done("Deve 200.")));
        Assert.False(Request("Abre a Elisa Prado", Elisa, later: ["quanto ela deve"]).IsForTheStrongModel(Done("Deve 200.")));
    }

    [Theory]
    [InlineData("Não, confere a Elisa")]
    [InlineData("Confere a Elisa também")]
    [InlineData("Olha a mesma coisa na Elisa")]
    [InlineData("Lê o mesmo da Elisa")]
    [InlineData("Vê se está igual na Elisa")]
    [InlineData("Eu quis dizer para ler, lê a Elisa")]
    public void AQuestionThatLeansOnTheLastRequestIsADoubt(string said)
    {
        Assert.True(Request(said, Elisa, recent: ["“Confere o Bruno” → Está em dia."]).IsForTheStrongModel(Done("Está em dia.")));
        Assert.False(Request(said, Elisa).IsForTheStrongModel(Done("Está em dia.")));
    }

    [Fact] public void OnlyTheFastModelOnTheFirstScreenHesitates()
    {
        PlanLine click = Do(new Step.ClickRef(1)), ask = new PlanLine.Ask("Qual Ana?");
        Assert.False(Request("abre a Ana", Anas, failures: 1).IsForTheStrongModel(click));
        Assert.False(Request("abre a Ana", Anas, screens: 1).IsForTheStrongModel(click));
        Assert.False(Request("abre a Ana", Anas, screens: 1).IsForTheStrongModel(Done("Abri.")));
        Assert.True(Request("abre a Ana", Anas).IsForTheStrongModel(ask));
        Assert.False(Request("abre a Ana", Anas, failures: 1).IsForTheStrongModel(ask));
        Assert.False(Request("mostra a Ana", Anas).IsForTheStrongModel(Do(new Step.PointRef(1))));
        Assert.False(Request("abre a Ana", Anas).IsForTheStrongModel(Do(new Step.ClickRef(9))));
    }
}
