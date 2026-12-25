namespace Rasante.Core.Tests;

public class PlanParserTests
{
    [Fact] public void DeliversEachStepAsSoonAsItsLineEnds()
    {
        var parser = new PlanParser();
        Assert.Empty(parser.Feed("""{"do":"click","ref":12}"""));
        Assert.Equal([Do(new Step.ClickRef(12))], parser.Feed("\n{\"do\":\"ty"));
        Assert.Equal([Do(new Step.Type("olá"))], parser.Feed("pe\",\"text\":\"olá\"}\n"));
    }

    public static readonly TheoryData<string, PlanLine> EveryKind = new()
    {
        { """{"do":"open","app":"Mail"}""", Do(new Step.OpenApp("Mail")) },
        { """{"do":"fill","ref":3,"text":"Ana"}""", Do(new Step.Fill(3, "Ana")) },
        { """{"do":"key","key":"ctrl+s"}""", Do(new Step.Key("ctrl+s")) },
        { """{"do":"scroll","to":"down"}""", Do(ScrollDown) },
        { """{"do":"show","name":"Salvar","ref":4}""", Do(new Step.PointRef(4)) },
        { """{"do":"look"}""", Look },
        { """{"do":"ignore"}""", Ignore },
        { """{"do":"ask","text":"Qual João?"}""", Ask("Qual João?") },
        { """{"do":"done","text":"Pronto."}""", Done("Pronto.") },
        { """{"do":"done"}""", Done() },
        // Um número inteiro, mesmo escrito com casa decimal, e um campo nulo.
        { """{"do":"click","ref":12.0,"name":null}""", Do(new Step.ClickRef(12)) },
    };

    [Theory, MemberData(nameof(EveryKind))]
    public void UnderstandsEveryKindOfLine(string line, PlanLine expected) => Assert.Equal([expected], new PlanParser().Feed(line + "\n"));

    [Theory]
    [InlineData(1, 2, 1)]
    [InlineData(1, 4, 3)]
    [InlineData(5, 3, 2)]
    [InlineData(2, 2, 0)]
    public void CountsTheClicksBetweenTwoNumbers(int from, int to, int clicks) =>
        Assert.Equal(Enumerable.Repeat(Do(new Step.ClickRef(7)), clicks), new PlanParser().Feed($"{{\"do\":\"click\",\"ref\":7,\"from\":{from},\"to\":{to}}}\n"));

    public static readonly TheoryData<(int From, int To, int Ref)[], int> SaidTwice = new()
    {
        { [(1, 3, 7), (1, 3, 7)], 2 }, { [(1, 3, 7), (2, 3, 7)], 2 }, { [(1, 3, 7), (3, 5, 7)], 4 }, { [(1, 2, 7), (1, 3, 7)], 2 }, { [(5, 3, 7), (5, 3, 7)], 2 }, { [(1, 3, 7), (1, 3, 8)], 4 }, { [(1, 3, 7), (4, 5, 7)], 3 },
    };

    [Theory, MemberData(nameof(SaidTwice))]
    public void ACountSaidTwiceIsNotAddedTwice((int From, int To, int Ref)[] lines, int clicks)
    {
        PlanParser parser = new();
        Assert.Equal(clicks, lines.Sum(line => parser.Feed($"{{\"do\":\"click\",\"ref\":{line.Ref},\"from\":{line.From},\"to\":{line.To}}}\n").Count));
    }

    [Fact] public void ACountStartsAgainAfterAnotherStep()
    {
        PlanParser parser = new();
        const string Count = """{"do":"click","ref":7,"from":1,"to":3}""", Other = """{"do":"click","ref":2}""";
        PlanLine add = Do(new Step.ClickRef(7));
        Assert.Equal([add, add, Do(new Step.ClickRef(2)), add, add], parser.Feed($"{Count}\n{Other}\n{Count}\n"));
    }

    [Theory]
    [InlineData("ignore")]
    [InlineData("`ignore`")]
    [InlineData(" Ignore.")]
    [InlineData("\"ignore\"")]
    public void TheWordAloneIsEnoughToIgnore(string answer)
    {
        PlanParser parser = new();
        Assert.Empty(parser.Feed(answer));
        Assert.Equal([Ignore], parser.Finish());
    }

    [Theory]
    [InlineData("ignore isso")]
    [InlineData("Vou ignorar")]
    [InlineData("done")]
    public void AnyOtherLooseTalkIsStillAMistake(string answer)
    {
        PlanParser parser = new();
        parser.Feed(answer);
        Assert.Throws<InvalidPlanLineException>(() => parser.Finish());
    }

    [Theory]
    [InlineData("double", MouseClick.Double)]
    [InlineData("right", MouseClick.Right)]
    public void TheKindOfClickMayComeAsTheAction(string action, MouseClick expected) =>
        Assert.Equal([Do(new Step.ClickRef(2, expected))],
            new PlanParser([new(2, "text", "Contrato 2026.pdf")]).Feed($"{{\"do\":\"{action}\",\"name\":\"Contrato 2026.pdf\",\"ref\":2}}\n"));

    [Theory]
    [InlineData("Cidade", "natal", "Natal")]
    [InlineData("Nome completo", "maria clara da silva", "Maria Clara da Silva")]
    [InlineData("Cidade", "Rio de Janeiro", "Rio de Janeiro")]
    [InlineData("Assunto", "reunião", "reunião")]
    [InlineData("Nome de usuário", "ana.lima", "ana.lima")]
    [InlineData("Nome do arquivo", "orçamento final", "orçamento final")]
    [InlineData("Buscar ou digitar endereço", "telefone da farmácia", "telefone da farmácia")]
    [InlineData("Endereço de e-mail", "ana", "ana")]
    [InlineData("Cidade", "São José dos campos", "São José dos campos")]
    public void NamesOfPeopleAndPlacesAreWrittenWithACapital(string field, string said, string expected)
    {
        PlanParser parser = new([new(2, "field", field)]);
        Assert.Equal([Do(new Step.Fill(2, expected))], parser.Feed($"{{\"do\":\"fill\",\"ref\":2,\"text\":\"{said}\"}}\n"));
        Assert.Equal([Do(new Step.FillField(field, expected, true))], parser.Feed($"{{\"do\":\"fill\",\"name\":\"{field}\",\"text\":\"{said}\"}}\n"));
    }

    public static readonly TheoryData<string[], string, string> SaidForAField = new()
    {
        { ["coloca reunião no assunto", "coloca a união no assunto"], "reunião de equipe", "reunião" },
        { ["Coloca reunião no assunto e clica em Enviar"], "Reunião de equipe", "reunião" },
        { ["coloca reunião no assunto", "não, coloca reunião de equipe"], "reunião de equipe", "reunião de equipe" },
        { ["coloca reunião no assunto interno"], "reunião de equipe", "reunião de equipe" },
        { ["coloca a pedra no assunto"], "Pedro", "Pedro" },
        { ["Coloca deixar com o porteiro no assunto"], "Com o porteiro deixar", "deixar com o porteiro" },
        { ["Coloca deixar amanhã com o porteiro no assunto"], "Deixar com o porteiro amanhã", "deixar amanhã com o porteiro" },
        { ["Coloca ligar amanhã no assunto"], "25/12/2026", "25/12/2026" },
        { ["coloca Ana Lima no assunto"], "Lima, Ana", "Ana Lima" },
        { ["coloca Ana no assunto"], "Ana Lima", "Ana Lima" },
        { ["coloca Maria no assunto"], "Maria da Silva", "Maria da Silva" },
        { ["coloca Ana no assunto"], "Ana e equipe", "Ana" },
        { ["coloca ana no assunto"], "ana@loja.com", "ana@loja.com" },
        { ["coloca pedido no assunto"], "pedido-974/final", "pedido-974/final" },
        { ["coloca reunião no assunto"], "reunião (equipe)", "reunião" },
        { ["coloca Ana no nome e escreve um recado educado no assunto"], "Olá, Ana! Tudo bem?", "Olá, Ana! Tudo bem?" },
        { ["responde que eu vou"], "Olá! Eu vou, sim.", "Olá! Eu vou, sim." },
    };

    [Theory, MemberData(nameof(SaidForAField))]
    public void AFieldGetsOnlyWhatWasSaidForIt(string[] said, string written, string expected) =>
        Assert.Equal([Do(new Step.Fill(2, expected))],
            new PlanParser([new(2, "field", "Assunto")], said: said).Feed($"{{\"do\":\"fill\",\"ref\":2,\"text\":\"{written}\"}}\n"));

    [Fact] public void ReadsTheLastLineWithoutLineBreak()
    {
        var parser = new PlanParser();
        parser.Feed("""{"do":"look"}""");
        Assert.Equal([Look], parser.Finish());
        Assert.Empty(parser.Finish());
    }

    [Fact] public void IgnoresBlankLinesAndCodeFences() => Assert.Equal([Look], new PlanParser().Feed("```json\n\n{\"do\":\"look\"}\r\n```\n"));

    [Theory]
    [InlineData("""{"do":"rm"}""")]
    [InlineData("""{"do":"click"}""")]
    [InlineData("""{"do":"click","ref":1,"from":1,"to":9999}""")]
    [InlineData("""{"do":"click","ref":1,"from":-9223372036854775808,"to":9223372036854775807}""")]
    [InlineData("""{"do":"click","ref":1,"from":-2147483648,"to":2147483647}""")]
    [InlineData("""{"do":"scroll","to":"longe"}""")]
    [InlineData("""{"do":"click","ref":"12"}""")]
    [InlineData("""{"do":"click","ref":1.5}""")]
    [InlineData("""{"do":"look"} e pronto""")]
    [InlineData("""{"do":"type","text":"\ud83d"}""")]
    [InlineData("""{"do":"look" """)]
    public void RefusesWhatIsNotAStep(string line) =>
        Assert.Equal(line.Trim(), Assert.Throws<InvalidPlanLineException>(() => new PlanParser().Feed(line + "\n")).Line);

    /// <summary>O modelo rápido às vezes pensa em voz alta antes do comando. Jogar tudo fora custava uma ida ao modelo lento.</summary>
    [Theory]
    [InlineData("Quantidade is currently 1; need 4. Click Aumentar.\n\n{\"do\":\"click\",\"ref\":7}\n")]
    [InlineData("Vou clicar: {\"do\":\"click\",\"ref\":7}\n")]
    [InlineData("{\"do\":\"click\",\"ref\":7}\nIsso aumenta um.\n")]
    public void SkipsLooseTalkAroundTheSteps(string answer)
    {
        var parser = new PlanParser();
        Assert.Equal([Do(new Step.ClickRef(7))], [.. parser.Feed(answer), .. parser.Finish()]);
    }

    [Fact] public void WhatWasSeenInAPictureIsKept()
    {
        ScreenPhoto picture = new([1], 100, 100, new(0, 0, 0, 0), []);
        PlanParser parser = new(photos: [picture]), talk = new(photos: [picture]);
        const string answer = "A barra mais baixa é março.\nVou à ficha.\n{\"do\":\"click\",\"ref\":7}\nIsso abre a ficha.\n";
        Assert.Equal([new PlanLine.Sight("A barra mais baixa é março."), new PlanLine.Sight("Vou à ficha."), Do(new Step.ClickRef(7))], [.. parser.Feed(answer), .. parser.Finish()]);
        talk.Feed("vou clicar\ne pronto");
        Assert.Equal("vou clicar", Assert.Throws<InvalidPlanLineException>(() => talk.Finish()).Line);
    }

    [Fact] public void OnlyTalkIsNotAPlan()
    {
        var parser = new PlanParser();
        Assert.Empty(parser.Feed("vou clicar\ne pronto"));
        Assert.Equal("vou clicar", Assert.Throws<InvalidPlanLineException>(() => parser.Finish()).Line);
    }

    private static readonly ScreenElement[] Shop =
    [
        new(3, "text", "Quantidade: 1"), new(4, "button", "Aumentar"), new(5, "button", "Diminuir"), new(6, "button", ""),
        new(7, "text", "Relatório de vendas do trimestre"), new(8, "button", "Editar"),
        new(20, "text", "Ata"), new(21, "button", "Editar"), new(22, "field", "Cidade"),
    ];

    /// <summary>Numa tela cheia, o modelo escolhia o botão certo e copiava o número do vizinho.</summary>
    [Theory]
    [InlineData("Aumentar", 4, 4)]
    [InlineData("Aumentar", 5, 4)]
    [InlineData("aumentar", 3, 4)]
    // Só as primeiras palavras de um nome comprido, ou o nome com algo a mais.
    [InlineData("Relatório de vendas", 7, 7)]
    [InlineData("botão Aumentar", 4, 4)]
    // De dois iguais, o mais perto do número.
    [InlineData("Editar", 20, 21)]
    [InlineData("Editar", 7, 8)]
    // Sem como conferir, vale o número.
    [InlineData("Fechar", 6, 6)]
    [InlineData("Remover", 5, 5)]
    [InlineData("", 5, 5)]
    [InlineData("Aumentar", 99, 4)]
    public void TheNameCorrectsTheNumber(string name, int number, int expected) =>
        Assert.Equal([Do(new Step.ClickRef(expected))], new PlanParser(Shop).Feed($"{{\"do\":\"click\",\"name\":\"{name}\",\"ref\":{number}}}\n"));

    private static ScreenElement[] Counter(params (string Role, string Label)[] items) => [.. items.Index().Select(item => new ScreenElement(item.Index + 4, item.Item.Role, item.Item.Label))];
    private static readonly ScreenElement[] Quantity = Counter(("text", "Total"), ("text", "Quantidade: 1"), ("button", "Diminuir"), ("button", "Aumentar"), ("button", "Continuar"));

    public static readonly TheoryData<ScreenElement[], int, int, int, int> CountsOnTheNumber = new()
    {
        { Quantity, 5, 1, 3, 7 },
        { Quantity, 5, 3, 1, 6 },
        { Counter(("button", "-"), ("text", "2"), ("button", "+")), 5, 2, 5, 6 },
        { Counter(("button", "-"), ("text", "2"), ("button", "+")), 5, 2, 1, 4 },
        { Counter(("button", "Remover um"), ("text", "2 itens"), ("button", "Adicionar mais um")), 5, 2, 4, 6 },
        { Counter(("text", "Quantity 1"), ("button", "Decrease quantity"), ("button", "Increase quantity")), 4, 1, 2, 6 },
    };

    [Theory, MemberData(nameof(CountsOnTheNumber))]
    public void ACountOnTheNumberIsForTheButtonBesideIt(ScreenElement[] screen, int number, int from, int to, int button)
    {
        var name = screen.Single(element => element.Ref == number).Label;
        Assert.Equal(Enumerable.Repeat(Do(new Step.ClickRef(button)), Math.Abs(to - from)),
            new PlanParser(screen).Feed($"{{\"do\":\"click\",\"name\":\"{name}\",\"ref\":{number},\"from\":{from},\"to\":{to}}}\n"));
    }

    [Fact] public void TheNumberAndTheButtonAreTheSameCount() => Assert.Equal([Do(new Step.ClickRef(7)), Do(new Step.ClickRef(7))], new PlanParser(Quantity).Feed(
        """{"do":"click","name":"Quantidade: 1","ref":5,"from":1,"to":3}""" + "\n" + """{"do":"click","name":"Aumentar","ref":7,"from":1,"to":3}""" + "\n"));

    public static readonly TheoryData<ScreenElement[]> WithoutTheButton = new(
        Counter(("button", "Quantidade: 1"), ("button", "Diminuir"), ("button", "Aumentar")),
        Counter(("text", "Quantidade: 1"), ("button", "Continuar"), ("button", "Salvar")),
        Counter(("text", "Quantidade: 1"), ("button", "Continuar"), ("text", "Cor"), ("text", "Tamanho"), ("button", "Aumentar")));

    [Theory, MemberData(nameof(WithoutTheButton))]
    public void WithoutSuchAButtonTheClickStaysWhereItWas(ScreenElement[] screen) =>
        Assert.Equal([Do(new Step.ClickRef(4))], new PlanParser(screen).Feed("""{"do":"click","name":"Quantidade: 1","ref":4,"from":1,"to":2}""" + "\n"));

    [Fact] public void AButtonThatIsOffDoesNotCount()
    {
        ScreenElement[] screen = [new(4, "button", "Aumentar", IsEnabled: false), new(5, "text", "Quantidade: 1"), new(6, "button", "Diminuir"), new(7, "button", "Aumentar")];
        Assert.Equal([Do(new Step.ClickRef(7))], new PlanParser(screen).Feed("""{"do":"click","name":"Quantidade: 1","ref":5,"from":1,"to":2}""" + "\n"));
    }

    [Fact] public void TheNumberMayBeKnownOnlyByItsName() =>
        Assert.Equal([Do(new Step.ClickRef(7))], new PlanParser(Quantity).Feed("""{"do":"click","name":"Quantidade: 1","ref":99,"from":1,"to":2}""" + "\n"));

    [Fact] public void OnlyAButtonCounts()
    {
        var screen = Counter(("text", "Aumentar"), ("text", "Quantidade: 1"), ("button", "Diminuir"), ("button", "Aumentar"));
        Assert.Equal([Do(new Step.ClickRef(7))], new PlanParser(screen).Feed("""{"do":"click","name":"Quantidade: 1","ref":5,"from":1,"to":2}""" + "\n"));
    }

    [Fact] public void TheNearestButtonCounts()
    {
        var screen = Counter(("text", "2"), ("button", "+"), ("text", "Suco"), ("text", "5"), ("button", "+"));
        Assert.Equal([Do(new Step.ClickRef(8))], new PlanParser(screen).Feed("""{"do":"click","name":"5","ref":7,"from":5,"to":6}""" + "\n"));
    }

    [Fact] public void APlainClickOnTheNumberStaysThere() =>
        Assert.Equal([Do(new Step.ClickRef(5))], new PlanParser(Quantity).Feed("""{"do":"click","name":"Quantidade: 1","ref":5}""" + "\n"));

    [Fact] public void TheNameAlsoCorrectsAField() =>
        Assert.Equal([Do(new Step.Fill(22, "Natal"))], new PlanParser(Shop).Feed("""{"do":"fill","name":"Cidade","ref":21,"text":"Natal"}""" + "\n"));

    /// <summary>O registro do sistema guarda o tipo da linha, nunca o que ela diz.</summary>
    [Fact] public void TheKindOfALineCarriesNothingOfWhatItSays()
    {
        Assert.Equal("fill", Do(new Step.Fill(3, "segredo")).Kind);
        Assert.Equal("openApp", Do(new Step.OpenApp("Mail")).Kind);
        Assert.Equal("ask", Ask("Qual Ana?").Kind);
        Assert.Equal("failed", new Outcome.Failed("segredo").Kind);
    }
}
