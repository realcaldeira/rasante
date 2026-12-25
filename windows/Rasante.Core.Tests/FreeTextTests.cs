namespace Rasante.Core.Tests;

public class FreeTextTests
{
    private static readonly string[] Labels = ["Nome", "Cidade", "Recado", "Observação", "Busca", "Título", "Status", "Quantidade", "Linha 3"];
    private static readonly string[] Choices = ["Ida e volta", "Código copia e cola", "Corta e cola", "Liga e desliga"];
    private static readonly Snapshot Form = new("loja", "Loja", elements:
    [
        .. Labels.Index().Select(item => new ScreenElement(item.Index + 1, "field", item.Item)),
        new(20, "button", "Salvar"), new(21, "button", "Consulta"), new(22, "button", "Voltar"),
        .. Choices.Index().Select(item => new ScreenElement(item.Index + 23, "radio", item.Item)),
    ]);
    private readonly ReflexParser parser = new(["Safari", "Notas"]);

    private static HandAction Fill(string label, string text) => new HandAction.Fill(Array.IndexOf(Labels, label) + 1, text);

    private sealed class Nobody : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    private static Heard Start(Heard heard, int count, int behind)
    {
        static Reading Cut(Reading reading, int count) => new(string.Join(' ', reading.Text.Split(' ').Take(Math.Max(count, 0))), reading.Confidence);
        return new(Cut(heard.Sentence, count), Cut(heard.Dictation, count - behind));
    }

    private static int EndOf(string text) => (Array.FindIndex(text.Split(' '), word => word == "e" || word.EndsWith(',')) is var place and >= 0 ? place : 1) + 1;

    private async Task<(HandAction[] Performed, BrainRequest[] Requests)> Hear(Heard said, int? pausingFrom = null, int behind = 0)
    {
        var (hands, brain) = (new FakeHands([Form]), new FakeBrain([[Done("Ok.")]]));
        Engine engine = new(parser, hands, brain, new Nobody(), Milliseconds(5));
        var length = Math.Max(said.Sentence.Text.Split(' ').Length, said.Dictation.Text.Split(' ').Length);
        Engine.HeadStart? start = null;
        for (var count = pausingFrom ?? EndOf(said.Sentence.Text); count <= length; count++)
        {
            start = engine.HeadStartOn(Start(said, count, behind), start, hasPaused: true);
            if (start is not null) await start.Finished();
        }
        await engine.Run(said, start);
        return (hands.Performed, brain.Requests);
    }

    private async Task ExpectOnlyTheModel(Heard said, int? pausingFrom = null, int behind = 0)
    {
        var (performed, requests) = await Hear(said, pausingFrom, behind);
        Assert.Empty(performed);
        Assert.Equal([said.Readings[0].Text], requests.Select(request => request.Utterance).Distinct());
    }

    [Theory]
    [InlineData("Na busca digita tinta e cola")]
    [InlineData("preenche a busca com tinta e cola")]
    [InlineData("troca o título para corta e cola")]
    [InlineData("No título coloca ida e volta")]
    [InlineData("muda o título para liga e desliga")]
    [InlineData("No recado escreve cliente vai ligar e marca a consulta")]
    [InlineData("preenche o recado com cliente vai ligar e marca a consulta")]
    [InlineData("Na observação coloca pediu desconto e manda amanhã")]
    [InlineData("Na observação coloca pediu desconto, manda amanhã")]
    [InlineData("preenche o recado com deixa no portão e toca a campainha")]
    [InlineData("No recado escreve chego tarde e me avisa")]
    [InlineData("No recado escreve chego tarde e depois me liga")]
    [InlineData("No recado escreve fechado hoje e volta amanhã")]
    [InlineData("No recado coloca fechado hoje e volta amanhã")]
    [InlineData("preenche o recado com fechado hoje e depois me liga")]
    [InlineData("No recado coloca entra no site e clica em Consulta")]
    [InlineData("No recado coloca cliente vem amanhã e escolhe a consulta")]
    [InlineData("No recado coloca chega no portão e aperta a campainha")]
    [InlineData("No recado coloca deixar na portaria e na sexta coloca o lixo")]
    [InlineData("No título coloca corre e salva vidas")]
    [InlineData("No recado coloca chega cedo e abre as notas fiscais")]
    [InlineData("No status coloca pago e manda")]
    [InlineData("No campo de observação do pedido novo coloca cliente vai ligar e marca a consulta")]
    [InlineData("preenche o nome da empresa com Corta e Cola")]
    [InlineData("No recado coloca cliente ligou e muda a consulta para sexta")]
    [InlineData("No recado coloca rua estreita e desce")]
    public Task ATextThatGoesOnIsForTheModel(string said) => ExpectOnlyTheModel(new(said));

    [Theory]
    [InlineData("coloca no recado cliente vai ligar e marca a consulta")]
    [InlineData("bota no recado cliente vai ligar amanhã")]
    [InlineData("coloca na observação pediu desconto e manda amanhã")]
    [InlineData("coloca no título ida e volta")]
    [InlineData("bota no campo recado cliente vai ligar e volta amanhã")]
    [InlineData("coloca o cliente pediu desconto e manda amanhã na observação")]
    [InlineData("coloca cliente novo vai ligar e marca a consulta no recado")]
    [InlineData("bota passagem ida e volta no título")]
    [InlineData("adiciona no recado cliente vai ligar e marca a consulta")]
    [InlineData("acrescenta na observação pediu desconto e manda amanhã")]
    [InlineData("inclui no título ida e volta")]
    [InlineData("adiciona uma tarefa liga para a Ana e marca a consulta")]
    [InlineData("preenche o recado cliente vai ligar e marca a consulta")]
    [InlineData("deixa um recado cliente vai ligar e marca a consulta")]
    [InlineData("renomeia a pasta para corta e cola")]
    [InlineData("altera o título para corta e cola")]
    [InlineData("altera o título para fechado hoje e volta amanhã")]
    [InlineData("preenche a legenda com fechado hoje e volta amanhã")]
    [InlineData("preenche o nome da empresa com Tinta e Cola")]
    [InlineData("preenche o campo Google com tinta e cola")]
    [InlineData("acrescenta na mensagem pediu desconto e manda amanhã")]
    [InlineData("adiciona no complemento casa dos fundos e toca a campainha")]
    [InlineData("substitui o título por corta e cola")]
    [InlineData("busca por passagem ida e volta")]
    [InlineData("pesquisa passagem ida e volta para Recife")]
    [InlineData("busca por tinta e cola")]
    [InlineData("procura por tinta e cola na Amazon")]
    [InlineData("No Google pesquisa tinta e cola")]
    [InlineData("manda pra Ana que é só entrar e aperta enter")]
    public Task NorIsItCutForTheModel(string said) => ExpectOnlyTheModel(new(said), pausingFrom: 2);

    public static readonly TheoryData<string, string[]> OtherOrders = new()
    {
        { "coloca no recado oi e clica em Salvar", ["coloca no recado oi", "clica em Salvar"] },
        { "coloca cliente novo no recado e clica em Salvar", ["coloca cliente novo no recado", "clica em Salvar"] },
        { "coloca dois desse no carrinho e finaliza, volta para a loja", ["coloca dois desse no carrinho e finaliza", "volta para a loja"] },
        { "coloca 2 e marca a caixa", ["coloca 2", "marca a caixa"] },
        { "adiciona leite e ovos na lista e volta", ["adiciona leite e ovos na lista", "volta"] },
        { "coloca o volume no máximo e volta", ["coloca o volume no máximo", "volta"] },
        { "procura boleto e abre o mais recente", ["procura boleto", "abre o mais recente"] },
        { "pesquisa tênis azul e clica no primeiro", ["pesquisa tênis azul", "clica no primeiro"] },
        { "busca Gilberto Gil e toca a primeira", ["busca Gilberto Gil", "toca a primeira"] },
        { "seleciona tudo, copia e cola no recado", ["seleciona tudo", "copia", "cola no recado"] },
        { "clica na busca e cola", ["clica na busca", "cola"] },
        { "clica no botão pesquisa e volta", ["clica no botão pesquisa", "volta"] },
        { "coloca o título em negrito e volta", ["coloca o título em negrito", "volta"] },
        { "deixa o volume no máximo e volta", ["deixa o volume no máximo", "volta"] },
    };

    [Theory, MemberData(nameof(OtherOrders))]
    public void OtherOrdersAreCutAsBefore(string said, string[] pieces) => Assert.Equal(pieces, parser.Pieces(said));

    [Theory]
    [InlineData("clica em ida e volta", 23)]
    [InlineData("marca a opção ida e volta", 23)]
    [InlineData("escolhe código copia e cola", 24)]
    [InlineData("clica na opção código copia e cola", 24)]
    [InlineData("clica em corta e cola", 25)]
    [InlineData("clica em liga e desliga", 26)]
    public async Task ANameOfTwoVerbsIsOneThing(string said, int number)
    {
        var (performed, requests) = await Hear(new(said), pausingFrom: 2);
        Assert.Equal([new HandAction.Press(number)], performed);
        Assert.Empty(requests);
    }

    public static readonly TheoryData<string, HandAction[]> ClearOrders = new()
    {
        { "No recado escreve oi, clica em Salvar", [Fill("Recado", "oi"), new HandAction.Press(20)] },
        { "No recado escreve oi e no nome coloca Ana", [Fill("Recado", "oi"), Fill("Nome", "Ana")] },
        { "No recado coloca oi e clica em Salvar", [Fill("Recado", "oi"), new HandAction.Press(20)] },
        { "No recado coloca oi, no nome coloca Ana e clica em Salvar", [Fill("Recado", "oi"), Fill("Nome", "Ana"), new HandAction.Press(20)] },
        { "No recado coloca, marca a consulta", [Fill("Recado", "marca a consulta")] },
        { "coloca pago no recado e entregue na observação", [Fill("Recado", "pago"), Fill("Observação", "entregue")] },
        { "No recado coloca oi e coloca Ana no nome", [Fill("Recado", "oi"), Fill("Nome", "Ana")] },
        { "No recado coloca oi e troca a cidade para Recife", [Fill("Recado", "oi"), Fill("Cidade", "Recife")] },
        { "preenche o recado com oi e preenche o nome com Ana", [Fill("Recado", "oi"), Fill("Nome", "Ana")] },
        { "preenche o recado com oi e o nome com Ana", [Fill("Recado", "oi"), Fill("Nome", "Ana")] },
        { "No título coloca Relatório mensal e salva", [Fill("Título", "Relatório mensal"), new HandAction.Press(20)] },
        { "preenche o recado com cliente vai ligar e clica em Salvar", [Fill("Recado", "cliente vai ligar"), new HandAction.Press(20)] },
        { "Na busca digita tênis azul e aperta enter", [Fill("Busca", "tênis azul"), new HandAction.Key("return")] },
        { "No recado coloca oi e aperta enter, clica em Salvar", [Fill("Recado", "oi"), new HandAction.Key("return"), new HandAction.Press(20)] },
        { "preenche a busca com tênis e dá enter", [Fill("Busca", "tênis"), new HandAction.Key("return")] },
        { "No recado coloca oi e abre o Safari", [Fill("Recado", "oi"), new HandAction.OpenApp("Safari")] },
        { "Na busca coloca tênis e desce a página", [Fill("Busca", "tênis"), new HandAction.Scroll(ScrollDirection.Down)] },
        { "No título coloca Vendas e na linha 3 coloca pago", [Fill("Título", "Vendas"), Fill("Linha 3", "pago")] },
        { "No título coloca Vendas e no status coloca 30", [Fill("Título", "Vendas"), Fill("Status", "30")] },
        { "No status coloca 5 e volta", [Fill("Status", "5"), new HandAction.Press(22)] },
        { "No recado, coloca oi e no nome, coloca Ana", [Fill("Recado", "oi"), Fill("Nome", "Ana")] },
    };

    [Theory, MemberData(nameof(ClearOrders))]
    public async Task AClearOrderStillEndsTheText(string said, HandAction[] actions)
    {
        var (performed, requests) = await Hear(new(said));
        Assert.Equal(actions, performed);
        Assert.Empty(requests);
    }

    [Fact] public void WhatGoesOnIsAsSureAsItsWeakestPart()
    {
        var whole = parser.Joined(TwoReadings("No recado coloca oi", 0.9, "No recado coloca oi", 0.4), TwoReadings("E volta amanhã", 0.5, "e volta amanhã", 0.8));
        Assert.Equal(("No recado coloca oi e volta amanhã", 0.5, 0.4), (whole?.Sentence.Text, whole?.Sentence.Confidence, whole?.Dictation.Confidence));
    }

    [Fact] public void AnOrderWithAnotherAfterItIsAlreadyWhole()
    {
        Assert.Null(parser.FirstClosedPiece(new("No recado coloca oi e abre o Safari")));
        Assert.Equal("No recado coloca oi", parser.FirstClosedPiece(new("No recado coloca oi e abre o Safari e clica"))?.Sentence.Text);
    }

    [Fact] public async Task AnAppOpenedForSomethingEndsTheTextToo()
    {
        var (performed, requests) = await Hear(new("No recado coloca oi e abre o Safari procura gatos"));
        Assert.Equal([Fill("Recado", "oi"), new HandAction.OpenApp("Safari")], performed);
        Assert.Equal("procura gatos", requests[0].Left);
    }

    public static readonly TheoryData<string, HandAction> PlainValues = new()
    {
        { "No nome coloca Ana e volta", Fill("Nome", "Ana") },
        { "Na quantidade coloca 5 e volta", Fill("Quantidade", "5") },
        { "troca a cidade para Recife e volta", Fill("Cidade", "Recife") },
    };

    [Theory, MemberData(nameof(PlainValues))]
    public async Task AValueThatIsNotAFreeTextEndsWithAnyOrder(string said, HandAction first) =>
        Assert.Equal([first, new HandAction.Press(22)], (await Hear(new(said))).Performed);

    [Theory]
    [InlineData("No recado coloca oi e marca a consulta", "No recado coloca oi e clica na consulta")]
    [InlineData("No recado coloca oi e clica na consulta", "No recado coloca oi e marca a consulta")]
    [InlineData("preenche a busca com tinta e cola", "preenche a busca com tinta e clica em cola")]
    [InlineData("preenche o recado com chego tarde e clica em Salvar", "preenche o recado com chego tarde e salvo")]
    [InlineData("coloca cliente vai ligar e marca a consulta no recado", "coloca cliente vai ligar e clica na consulta no recado")]
    public async Task TheTwoReadingsHaveToAgreeThatTheTextEnded(string sentence, string dictation)
    {
        foreach (var behind in new[] { 0, 3 }) await ExpectOnlyTheModel(TwoReadings(sentence, 0.9, dictation, 0.9), behind: behind);
    }

    [Theory]
    [InlineData("digita aprovado no status e me avisa")]
    [InlineData("digita aprovado no status, e depois me liga")]
    [InlineData("digita chego cedo em observação")]
    public Task APlaceOfTheScreenIsWaitedForFromItsFirstWord(string said) =>
        ExpectOnlyTheModel(new(said), pausingFrom: Array.FindIndex(said.Split(' '), word => word is "no" or "em") + 1);

    [Theory]
    [InlineData("cheguei no domingo e vou sair")]
    [InlineData("a reunião ficou na sala dois e começa às nove")]
    [InlineData("pão na chapa e café")]
    public async Task APlaceThatIsNotOnTheScreenIsStillDictation(string text)
    {
        var (performed, requests) = await Hear(new("digita " + text), pausingFrom: 2);
        Assert.Equal(text, string.Concat(performed.Select(action => action is HandAction.Type(var typed) ? typed : "?")));
        Assert.Empty(requests);
    }
}
