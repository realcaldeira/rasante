namespace Rasante.Core.Tests;

public class RoutineTests
{
    private readonly ReflexParser parser = new(["Mail", "Notas"]);

    private sealed class Answers(params bool[] answers) : ICompanion
    {
        private readonly Queue<bool> answers = new(answers);
        public List<string> Questions { get; } = [];
        public Action WhenAsked { get; init; } = () => { };

        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            Questions.Add(question);
            WhenAsked();
            return Task.FromResult(!answers.TryDequeue(out var answer) || answer);
        }
    }

    private static readonly Snapshot Shop = new("loja", "Loja", elements: [new(1, "button", "Salvar"), new(2, "radio", "Entregar"), new(3, "button", "Enviar")]);

    private Engine NewEngine(FakeHands hands, ICompanion? companion = null) => new(parser, hands, new FakeBrain([[Done()]]), companion ?? new Answers(), TimeSpan.Zero);

    private Task<Outcome> Run(FakeHands hands, params string[] commands) => NewEngine(hands).RunRoutine(new("Teste", commands), CancellationToken.None);

    [Fact] public void KeepsOnlyWhatWasWritten()
    {
        Routine routine = new("  Bom  Dia! \n", [" Abre o Mail ", "", "   ", "Rola para baixo"]);
        Assert.Equal("Bom  Dia!", routine.Name);
        Assert.Equal("bom dia", routine.Key);
        Assert.Equal(["Abre o Mail", "Rola para baixo"], routine.Commands);
        Assert.Equal(new Routine("Bom  Dia!", ["Abre o Mail", "Rola para baixo"]), routine);
        Assert.Equal(new Routine("Bom  Dia!", ["Abre o Mail", "Rola para baixo"]).GetHashCode(), routine.GetHashCode());
        Assert.NotEqual(new Routine("Bom  Dia!", ["Rola para baixo", "Abre o Mail"]), routine);
    }

    [Theory]
    [InlineData("Abre o Mail")]
    [InlineData("Rola para baixo")]
    [InlineData("desce mais um pouco")]
    [InlineData("Clica em Salvar")]
    [InlineData("Marca Entregar")]
    [InlineData("Janela à esquerda")]
    [InlineData("janela a direita")]
    [InlineData("MAXIMIZA  A JANELA")]
    public void TheseStepsAreLocal(string command) => Assert.True(new Routine("Teste", [command]).IsValid(parser));

    [Theory]
    [InlineData("digita segredo")]
    [InlineData("salva")]
    [InlineData("aperta Enter")]
    [InlineData("para")]
    [InlineData("Abre o Mail e clica em Salvar")]
    [InlineData("não clica em Salvar")]
    [InlineData("clica em Não salvar")]
    [InlineData("clica em Salvar e clica em Enviar")]
    [InlineData("troca a cidade para Natal")]
    [InlineData("janela no meio")]
    [InlineData("abre o Photoshop")]
    [InlineData("me mostra a página")]
    [InlineData("Clica em Salvar\nClica em Enviar")]
    [InlineData("Clica em Salvar\u2028agora")]
    public void TheseStepsAreNot(string command) => Assert.False(new Routine("Teste", ["Rola para baixo", command]).IsValid(parser));

    [Fact] public void NameAndSizeHaveLimits()
    {
        bool IsValid(string name, int steps, string command = "Rola para baixo") => new Routine(name, [.. Enumerable.Repeat(command, steps)]).IsValid(parser);
        Assert.True(IsValid("Teste", 1) && IsValid("Teste", 12) && IsValid(new('a', 48), 1) && IsValid("Teste", 1, "Clica em " + new string('a', 91)));
        Assert.False(IsValid("Teste", 0) || IsValid("Teste", 13) || IsValid(new('a', 49), 1) || IsValid("Teste", 1, "Clica em " + new string('a', 92)));
        Assert.False(IsValid("", 1) || IsValid(" . ", 1) || IsValid("um\ndois", 1));
        Assert.True(IsValid(string.Concat(Enumerable.Repeat("a\u0301", 48)), 1));
    }

    public static readonly TheoryData<Heard, string?> Calls = new()
    {
        { new("rotina trabalho"), "trabalho" }, { new("Rotina, Bom Dia."), "bom dia" }, { new("executar rotina trabalho"), "trabalho" }, { new("rotina"), "" }, { new("executar rotina"), "" },
        { TwoReadings("rotina trabalho", 0.9, "Executar rotina trabalho", 0.9), "trabalho" }, { TwoReadings("rotina trabalho", 0.9, "rotina trabalhos", 0.9), "" },
        { TwoReadings("rotina trabalho", 0.9, "retina trabalho", 0.9), "" }, { TwoReadings("retina trabalho", 0.9, "rotina trabalho", 0.9), "" },
        { new("abre a rotina"), null }, { new("minha rotina trabalho"), null }, { new("executar trabalho"), null }, { new("executar a rotina trabalho"), null }, { new("rotinas"), null }, { new(""), null },
    };

    [Theory, MemberData(nameof(Calls))]
    public void OnlyTheWordRoutineCallsOne(Heard heard, string? name) => Assert.Equal(name, Routine.Trigger(heard));

    [Fact] public async Task DoesEachStepInOrderAfterAYes()
    {
        FakeHands hands = new([Shop, Shop]);
        Answers person = new();
        Routine routine = new("Manhã", ["Abre o Mail", "Janela à esquerda", "Rola para baixo", "Clica em Salvar", "Marca Entregar", "Maximiza a janela", "Janela à direita"]);
        Assert.Equal(new Outcome.Done("Rotina concluída."), await NewEngine(hands, person).RunRoutine(routine, CancellationToken.None));
        Assert.Equal(["Executar “Manhã”? Abre o Mail → Janela à esquerda → Rola para baixo → Clica em Salvar → Marca Entregar → Maximiza a janela → Janela à direita"], person.Questions);
        Assert.Equal([new HandAction.OpenApp("Mail"), new HandAction.Scroll(ScrollDirection.Down), new HandAction.Press(1), new HandAction.Press(2)], hands.Performed);
        Assert.Equal([WindowPlacement.Left, WindowPlacement.Full, WindowPlacement.Right], hands.Placed);
    }

    [Fact] public async Task WithoutAYesNothingIsDone()
    {
        FakeHands hands = new([Shop]);
        Assert.Equal(new Outcome.Declined(), await NewEngine(hands, new Answers(false)).RunRoutine(new("Teste", ["Rola para baixo", "Janela à esquerda"]), CancellationToken.None));
        Assert.Empty(hands.Performed);
        Assert.Empty(hands.Placed);
    }

    [Fact] public async Task ABrokenRoutineIsNotEvenOffered()
    {
        FakeHands hands = new([Shop]);
        Answers person = new();
        Assert.Equal(new Outcome.Failed("Revise os passos da rotina nos ajustes."), await NewEngine(hands, person).RunRoutine(new("Teste", ["Rola para baixo", "digita segredo"]), CancellationToken.None));
        Assert.Empty(person.Questions);
        Assert.Empty(hands.Performed);
    }

    public static readonly TheoryData<ScreenElement[]> UnclearShops =
    [
        Array.Empty<ScreenElement>(), new ScreenElement[] { new(1, "button", "Salvar"), new(2, "link", "Salvar") }, new ScreenElement[] { new(1, "button", "Salvar", IsEnabled: false) },
        new ScreenElement[] { new(1, "button", "Salvar como") },
    ];

    [Theory, MemberData(nameof(UnclearShops))]
    public async Task AButtonThatIsNotTheOnlyOneStopsIt(ScreenElement[] items)
    {
        FakeHands hands = new([new("loja", "Loja", elements: items)]);
        Assert.Equal(new Outcome.Failed("Parei no passo 2. Confira a tela antes de repetir."), await Run(hands, "Rola para baixo", "Clica em Salvar", "Rola para cima"));
        Assert.Equal([new HandAction.Scroll(ScrollDirection.Down)], hands.Performed);
    }

    [Fact] public async Task AButtonThatIsOffDoesNotCount()
    {
        FakeHands hands = new([new("loja", "Loja", elements: [new(1, "button", "Salvar", IsEnabled: false), new(2, "button", "Salvar")])]);
        Assert.Equal(new Outcome.Done("Rotina concluída."), await Run(hands, "Clica em Salvar"));
        Assert.Equal([new HandAction.Press(2)], hands.Performed);
    }

    [Theory]
    [InlineData("Rola para baixo")]
    [InlineData("Janela à esquerda")]
    public async Task AStepThatFailsStopsIt(string command)
    {
        FakeHands hands = new([Shop], new HandsException("Não deu."));
        Assert.Equal(new Outcome.Failed("Parei no passo 1. Confira a tela antes de repetir."), await Run(hands, command, "Rola para cima", "Janela à direita"));
        Assert.Empty(hands.Performed);
        Assert.Empty(hands.Placed);
    }

    [Fact] public async Task AnotherAppInFrontEndsIt()
    {
        FakeHands hands = new([Shop]);
        Answers person = new() { WhenAsked = () => { if (hands.Performed.Length > 0) hands.BringToFront(new("notepad", "Notas", elements: Shop.Elements)); } };
        Assert.Equal(new Outcome.Failed("Parei no passo 2. Confira a tela antes de repetir."), await NewEngine(hands, person).RunRoutine(new("Teste", ["Rola para baixo", "Clica em Enviar", "Rola para cima"]), CancellationToken.None));
        Assert.Equal([new HandAction.Scroll(ScrollDirection.Down)], hands.Performed);
    }

    private sealed class Restless(int calm) : IHands
    {
        private int asked;
        public List<HandAction> Performed { get; } = [];
        public Task<string> FrontmostAppId() => Task.FromResult(asked++ < calm ? "loja" : "notepad");
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(Shop);
        public Task Perform(HandAction action, CancellationToken cancel = default) { Performed.Add(action); return Task.CompletedTask; }
    }

    [Fact] public async Task AnotherAppBetweenTwoStepsEndsIt()
    {
        Restless hands = new(calm: 3);
        Assert.Equal(new Outcome.Cancelled(), await new Engine(parser, hands, new FakeBrain([[Done()]]), new Answers()).RunRoutine(new("Teste", ["Rola para baixo", "Rola para cima"]), CancellationToken.None));
        Assert.Equal([new HandAction.Scroll(ScrollDirection.Down)], hands.Performed);
    }

    [Fact] public async Task TheNextStepsAreForTheAppThatOpened()
    {
        FakeHands hands = new([Shop, new("outlook", "Mail", elements: [new(7, "button", "Responder")])]);
        Assert.Equal(new Outcome.Done("Rotina concluída."), await Run(hands, "Abre o Mail", "Clica em Responder", "Janela à direita"));
        Assert.Equal([new HandAction.OpenApp("Mail"), new HandAction.Press(7)], hands.Performed);
        Assert.Equal([WindowPlacement.Right], hands.Placed);
    }

    [Theory]
    [InlineData("Janela à esquerda")]
    [InlineData("Rola para baixo")]
    [InlineData("Clica em Salvar")]
    public async Task ABlockedAppIsLeftAlone(string command)
    {
        FakeHands hands = new([new("1password", "1Password", elements: Shop.Elements)]);
        Assert.Equal(new Outcome.Blocked(), await Run(hands, command));
        Assert.Empty(hands.Performed);
        Assert.Empty(hands.Placed);
    }

    [Theory]
    [InlineData("Rola para baixo", "Janela à esquerda")]
    [InlineData("Janela à esquerda", "Rola para baixo")]
    public async Task StoppingEndsItBeforeTheNextStep(params string[] commands)
    {
        FakeHands hands = new([Shop]);
        using CancellationTokenSource stop = new();
        Answers person = new() { WhenAsked = stop.Cancel };
        Assert.Equal(new Outcome.Cancelled(), await NewEngine(hands, person).RunRoutine(new("Teste", commands), stop.Token));
        Assert.Empty(hands.Performed);
        Assert.Empty(hands.Placed);
    }

    [Fact] public async Task HandsThatCannotMoveWindowsSaySo() =>
        await Assert.ThrowsAsync<HandsException>(() => ((IHands)new Restless(9)).PlaceWindow(WindowPlacement.Left));
}
