namespace Rasante.Core.Tests;

public class OpenByNameTests
{
    private readonly ReflexParser parser = new(["Safari", "Notes", "Contacts"]);
    private static readonly string[] Labels = ["Clientes", "Mensagens", "Elisa Prado", "Ana Lima", "Ana Lima Souza", "Relatório"];

    private sealed class Yes : ICompanion
    {
        public int Questions { get; private set; }

        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            Questions++;
            return Task.FromResult(true);
        }
    }

    private async Task<(HandAction[] Performed, int Requests, int Questions)> Run(Heard said, params (string Role, string Label, bool IsEnabled)[] items)
    {
        FakeHands hands = new([new("loja", "Loja", elements: [.. items.Select((item, index) => new ScreenElement(index + 1, item.Role, item.Label, IsEnabled: item.IsEnabled))])]);
        FakeBrain brain = new([[Ignore]]);
        Yes companion = new();
        await new Engine(parser, hands, brain, companion, Milliseconds(10)).Run(said);
        return (hands.Performed, brain.Requests.Length, companion.Questions);
    }

    [Theory]
    [InlineData("abre a Elisa Prado")]
    [InlineData("Abre Elisa Prado.")]
    [InlineData("abra o link Elisa Prado")]
    [InlineData("vai para Elisa Prado")]
    [InlineData("entra na Elisa Prado")]
    [InlineData("vai no botão Elisa Prado, por favor")]
    [InlineData("volta para a Elisa Prado")]
    [InlineData("muda para Elisa Prado")]
    public async Task TheOnlyItemWithThatNameIsOpenedWithoutTheModel(string said)
    {
        var (performed, requests, _) = await Run(new(said), ("button", "Clientes", true), ("link", "Elisa Prado", true), ("text", "Elisa Prado", true));
        Assert.Equal([new HandAction.Press(2)], performed);
        Assert.Equal(0, requests);
    }

    [Fact] public async Task TheNameMayBeginWithAnArticleOrANoun()
    {
        Assert.Equal([new HandAction.Press(1)], (await Run(new("abre a casa"), ("button", "A Casa", true))).Performed);
        Assert.Equal([new HandAction.Press(1)], (await Run(new("abre o menu principal"), ("button", "Menu principal", true), ("button", "Principal", true))).Performed);
        Assert.Equal([new HandAction.Press(1)], (await Run(new("abre a segunda via"), ("button", "Segunda via", true))).Performed);
    }

    [Fact] public async Task AnItemThatIsOffDoesNotCompeteForTheName()
    {
        var (performed, requests, _) = await Run(new("abre a Elisa Prado"), ("button", "Elisa Prado", false), ("button", "Elisa Prado", true));
        Assert.Equal([new HandAction.Press(2)], performed);
        Assert.Equal(0, requests);
    }

    public static readonly TheoryData<(string, string, bool)[]> OtherScreens = new()
    {
        new[] { ("button", "Elisa Prado", true), ("link", "Elisa Prado", true) }, new[] { ("button", "Elisa Prado Lima", true) }, new[] { ("text", "Elisa Prado", true) },
        new[] { ("button", "Elisa Prado", false) }, new[] { ("checkbox", "Elisa Prado", true) }, new[] { ("field", "Elisa Prado", true) }, new[] { ("button", "Clientes", true) },
    };

    [Theory, MemberData(nameof(OtherScreens))]
    public async Task AnythingElseIsForTheModel((string, string, bool)[] items)
    {
        var (performed, requests, _) = await Run(new("abre a Elisa Prado"), items);
        Assert.Empty(performed);
        Assert.NotEqual(0, requests);
    }

    [Theory]
    [InlineData("abre o primeiro")]
    [InlineData("abre a segunda")]
    [InlineData("abre esse")]
    [InlineData("não abre a Elisa Prado")]
    [InlineData("abre a Elisa Prado, não, a Ana")]
    [InlineData("abre a conversa com a Elisa Prado")]
    [InlineData("vê a Elisa Prado")]
    public async Task WhatIsNotJustANameIsForTheModel(string said)
    {
        var (performed, requests, _) = await Run(new(said), ("button", "Elisa Prado", true), ("button", "Primeiro", true), ("button", "Segunda", true), ("button", "Esse", true));
        Assert.Empty(performed);
        Assert.NotEqual(0, requests);
    }

    public static readonly TheoryData<Heard> Unsettled =
    [
        TwoReadings("abre a Elisa Prado", 0.9, "não abre a Elisa Prado", 0.9), TwoReadings("abre a Elisa Prado", 0.9, "abre Elisa sem salvar", 0.9),
        new Heard("abre a Elisa Prado") with { Pending = new("Abre um cliente", "Qual?") },
    ];

    [Theory, MemberData(nameof(Unsettled))]
    public async Task WhatMayMeanSomethingElseIsForTheModel(Heard said)
    {
        var (performed, requests, _) = await Run(said, ("button", "Elisa Prado", true));
        Assert.Empty(performed);
        Assert.NotEqual(0, requests);
    }

    [Fact] public async Task TheModelNeverSeesTheScreenFromBeforeAStep()
    {
        FakeHands hands = new([new("loja", "Loja", elements: [new(1, "field", "Cidade", "Recife")])], new UnexpectedValueException("Nata")) { Renumbers = true };
        FakeBrain brain = new([[Ignore]]);
        await new Engine(parser, hands, brain, new Yes(), Milliseconds(10)).Run(new("troca a cidade para Natal"));
        var request = brain.Requests[0];
        Assert.Single(request.History);
        Assert.NotEqual(101, request.Snapshot.Elements[0].Ref);
    }

    [Fact] public async Task TheScreenIsNotReadTwiceWhenTheNameIsNotThere()
    {
        FakeHands hands = new([new("loja", "Loja", elements: [new(1, "button", "Clientes")])]) { Renumbers = true };
        FakeBrain brain = new([[Ignore]]);
        await new Engine(parser, hands, brain, new Yes(), Milliseconds(10)).Run(new("abre a Elisa Prado"));
        Assert.Equal([101], Assert.Single(brain.Requests).Snapshot.Elements.Select(element => element.Ref));
    }

    [Fact] public async Task TheTwoReadingsMustNotPointToDifferentItems()
    {
        (string, string, bool)[] items = [("button", "Ana", true), ("button", "Eva", true)];
        Assert.Equal([new HandAction.Press(1)], (await Run(TwoReadings("abre a Ana", 0.9, "abre a Hana", 0.9), items)).Performed);
        Assert.Empty((await Run(TwoReadings("abre a Ana", 0.9, "abre a Eva", 0.9), items)).Performed);
    }

    [Fact] public async Task WhatCannotBeUndoneStillAsks()
    {
        var (performed, _, questions) = await Run(new("abre Finalizar compra"), ("button", "Finalizar compra", true));
        Assert.Equal([new HandAction.Press(1)], performed);
        Assert.Equal(1, questions);
    }

    [Fact] public async Task AnAppWithThatNameWins()
    {
        (string, string, bool)[] items = [("button", "Safari", true), ("button", "Notes", true)];
        Assert.Equal([new HandAction.OpenApp("Safari")], (await Run(new("abre o Safari"), items)).Performed);
        Assert.Equal([new HandAction.OpenApp("Notes")], (await Run(TwoReadings("abre a snotas", 0.9, "abre as Notes", 0.9), items)).Performed);
    }

    [Fact] public void OnlyTheWholeNameOnTheScreenSkipsTheModel()
    {
        Assert.False(parser.NeedsModel(new("abre a Elisa Prado"), Labels));
        Assert.False(parser.NeedsModel(new("abre a Ana Lima"), Labels));
        Assert.True(parser.NeedsModel(new("abre a Elisa"), Labels));
        Assert.True(parser.NeedsModel(new("abre a conversa com a Ana"), Labels));
        Assert.True(parser.NeedsModel(new("abre a Elisa Prado"), [.. Labels, "Elisa Prado"]));
        Assert.True(parser.NeedsModel(new("abre a Elisa Prado")));
    }

    public static readonly TheoryData<Heard, int> Pauses = new()
    {
        { new("abre a Elisa Prado"), 200 }, { new("abre a Ana Lima"), 600 }, { new("abre a conversa com a Ana"), 600 }, { new("abre a conversa com a"), 1000 },
        { TwoReadings("abre a Elisa Prado", 0.9, "abre a Elisa Prado e", 0.9), 600 },
    };

    [Theory, MemberData(nameof(Pauses))]
    public void ANameThatIsCompleteEndsTheSentenceSooner(Heard said, int milliseconds) => Assert.Equal(Milliseconds(milliseconds), parser.NeededPause(said, Labels));

    [Fact] public void AnAnswerStaysAnAnswerAndARoutineStaysPlain()
    {
        Assert.False(parser.IsDirect(new("abre a Elisa Prado")));
        Assert.Empty(parser.Sequence(new Heard("abre a Elisa Prado e clica em Salvar")));
        Assert.False(new Routine("Conferir", ["abre a Elisa Prado"]).IsValid(parser));
    }
}
