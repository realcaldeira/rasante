namespace Rasante.Core.Tests;

public class PaintedTests
{
    private sealed class PaintingHands(Snapshot screen, bool sees, PaintedItem[] items, Area[] areas, Exception? problem) : IHands
    {
        public List<HandAction> Performed { get; } = [];
        public int Looks { get; private set; }

        public Task<string> FrontmostAppId() => Task.FromResult(screen.AppId);
        public Task<string> WindowTitle() => Task.FromResult("");
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(screen);
        public Task<bool> CanSee() => Task.FromResult(sees);

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            Performed.Add(action);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<PaintedItem>> Painted(IReadOnlyList<int> refs, CancellationToken cancel = default) => Look([.. items.Where(item => refs.Contains(item.Ref))]);
        public Task<IReadOnlyList<Area>> Shapes(ShapeName name, CancellationToken cancel = default) => Look(areas);

        private Task<IReadOnlyList<T>> Look<T>(T[] found)
        {
            Looks++;
            return problem is null ? Task.FromResult<IReadOnlyList<T>>(found) : Task.FromException<IReadOnlyList<T>>(problem);
        }
    }

    private sealed class Answers : ICompanion
    {
        public List<string> Questions { get; } = [];

        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            Questions.Add(question);
            return Task.FromResult(true);
        }
    }

    private sealed record Result(HandAction[] Performed, bool IsAsked, string[] Questions, int Looks);

    private static readonly Snapshot Shop = new("local.loja", "Loja", elements:
    [
        new(1, "button", "Continuar"), new(2, "button", "Detalhes"), new(3, "button", "Enviar"), new(4, "text", "Total"), new(5, "item", "Pedido 9"),
        new(6, "button", "Sair", IsEnabled: false),
    ]);

    private static PaintedItem Item(int reference, Tones tones, double x = 100, double y = 100) => new(reference, new(x, y, 80, 28), tones);

    private static Task<Result> Run(string said, params PaintedItem[] items) => Run(new Heard(said), items);

    private static async Task<Result> Run(Heard said, PaintedItem[] items, Area[]? areas = null, Snapshot? screen = null, bool sees = true, Exception? problem = null)
    {
        PaintingHands hands = new(screen ?? Shop, sees, items, areas ?? [], problem);
        FakeBrain brain = new([[Done("Ok.")]]);
        Answers answers = new();
        await new Engine(new([]), hands, brain, answers, TimeSpan.Zero).Run(said);
        return new([.. hands.Performed], brain.Requests.Length > 0, [.. answers.Questions], hands.Looks);
    }

    private static void IsPressed(int reference, Result result)
    {
        Assert.Equal([new HandAction.Press(reference)], result.Performed);
        Assert.False(result.IsAsked);
    }

    private static void IsForTheModel(Result result)
    {
        Assert.Empty(result.Performed);
        Assert.True(result.IsAsked);
    }

    [Theory]
    [InlineData("clica no botão azul")]
    [InlineData("clica no azul")]
    [InlineData("clica naquele botão azul")]
    [InlineData("aperta o botão azul")]
    public async Task TheOnlyOneOfThatColorIsClicked(string said) => IsPressed(1, await Run(said, Item(1, Tones.Blue), Item(2, Tones.Gray), Item(3, Tones.Gray)));

    [Theory]
    [InlineData("clica no link azul")]
    [InlineData("clica na aba azul")]
    [InlineData("clica na opção azul")]
    [InlineData("clica no menu azul")]
    [InlineData("clica no link azul da direita")]
    [InlineData("clica naquele link azul")]
    public async Task AnotherKindOfItemIsNotAButton(string said) => IsForTheModel(await Run(said, Item(1, Tones.Blue), Item(2, Tones.Gray)));

    [Fact] public async Task TheSecondPartMayNameAnotherKindOfItem()
    {
        var result = await Run("clica em Detalhes e clica no link azul", Item(1, Tones.Blue));
        Assert.Equal([new HandAction.Press(2)], result.Performed);
        Assert.True(result.IsAsked);
    }

    [Fact] public async Task TwoOfThatColorAreLeftToTheModel() => IsForTheModel(await Run("clica no botão azul", Item(1, Tones.Blue), Item(2, Tones.Blue, x: 300)));

    [Fact] public async Task AnotherThatCouldAlsoBeCalledSoIsADoubt() =>
        IsForTheModel(await Run("clica no botão azul", Item(1, Tones.Blue), Item(2, Tones.Blue | Tones.Purple, x: 300)));

    [Fact] public async Task AColorBetweenTwoNamesIsNotEnough() => IsForTheModel(await Run("clica no botão azul", Item(1, Tones.Green | Tones.Blue)));

    [Theory]
    [InlineData("clica no botão azul da direita", 2)]
    [InlineData("clica no botão azul da esquerda", 1)]
    [InlineData("clica naquele botão azul ali embaixo", 2)]
    [InlineData("clica no botão azul lá em cima", 1)]
    public async Task TheSideDecidesBetweenThem(string said, int reference) =>
        IsPressed(reference, await Run(said, Item(1, Tones.Blue), Item(2, Tones.Blue, x: 300, y: 400), Item(3, Tones.Gray, x: 200, y: 250)));

    [Fact] public async Task TheSideMustBeClear() => IsForTheModel(await Run("clica no botão azul da direita", Item(1, Tones.Blue, x: 300), Item(2, Tones.Blue, x: 304, y: 400)));

    [Theory]
    [InlineData("clica no botão azul da direita", 39, 400, false)]
    [InlineData("clica no botão azul da direita", 40, 400, true)]
    [InlineData("clica no botão azul de baixo", 400, 13, false)]
    [InlineData("clica no botão azul de baixo", 400, 14, true)]
    public async Task HalfOfItsSizeIsClear(string said, double across, double down, bool isClear)
    {
        var result = await Run(said, Item(1, Tones.Blue), Item(2, Tones.Blue, x: 100 + across, y: 100 + down));
        if (isClear) IsPressed(2, result);
        else IsForTheModel(result);
    }

    [Fact] public async Task TheOnlyOneOnTheScreenIsItOnAnySide() => IsPressed(1, await Run("clica no botão azul da direita", Item(1, Tones.Blue)));

    [Fact] public async Task TheOnlyOneOnTheOtherSideIsNotIt() =>
        IsForTheModel(await Run("clica naquele botão azul ali embaixo", Item(1, Tones.Blue), Item(2, Tones.Gray, y: 700)));

    [Fact] public async Task WhatIsWrittenComesFirst()
    {
        Snapshot screen = new("local.loja", "Loja", elements: [new(1, "button", "Continuar"), new(2, "button", "Azul")]);
        var result = await Run(new Heard("clica no azul"), [Item(1, Tones.Blue), Item(2, Tones.Gray)], screen: screen);
        Assert.Equal([new HandAction.Press(2)], result.Performed);
        Assert.Equal(0, result.Looks);
    }

    [Fact] public async Task TheRealNameIsWhatNeedsAYes()
    {
        var result = await Run("clica no botão azul", Item(1, Tones.Gray), Item(3, Tones.Blue));
        Assert.Equal(["Posso clicar em “Enviar”?"], result.Questions);
        Assert.Equal([new HandAction.Press(3)], result.Performed);
    }

    [Fact] public async Task OnlyWhatCanBeClickedCounts()
    {
        var result = await Run("clica no azul", Item(1, Tones.Blue), Item(4, Tones.Blue), Item(5, Tones.Blue), Item(6, Tones.Blue));
        Assert.Equal([new HandAction.Press(1)], result.Performed);
    }

    [Fact] public async Task WithoutSightItIsForTheModel()
    {
        var result = await Run(new Heard("clica no botão azul"), [Item(1, Tones.Blue)], sees: false);
        Assert.Equal(0, result.Looks);
        IsForTheModel(result);
    }

    [Fact] public async Task AScreenThatWasNotReadWholeIsForTheModel() =>
        IsForTheModel(await Run(new Heard("clica no botão azul"), [Item(1, Tones.Blue)], screen: new("local.loja", "Loja", elements: Shop.Elements, isCut: true)));

    [Theory]
    [InlineData("clica no botão azul")]
    [InlineData("clica no círculo azul")]
    public async Task ALookThatFailsIsForTheModel(string said)
    {
        var result = await Run(new Heard(said), [Item(1, Tones.Blue)], [new(40, 60, 30, 30)], problem: new SightRefusedException(SightRefusal.Passwords));
        Assert.Equal(1, result.Looks);
        IsForTheModel(result);
    }

    [Theory]
    [InlineData("clica no botão azul")]
    [InlineData("clica no círculo azul")]
    public async Task LookingForTheColorCountsAsAPhoto(string said)
    {
        Trace trace = new(MeasureMode.Text);
        trace.Begin();
        await Trace.With(trace, () => Run(new Heard(said), [Item(1, Tones.Blue)], [new(40, 60, 30, 30)]));
        Assert.Equal(1, trace.Finish(new Outcome.Done("")).Stages["photo"].Times);
    }

    [Fact] public async Task TwoReadingsWithDifferentColorsAreADoubt() =>
        IsForTheModel(await Run(TwoReadings("clica no botão azul", 0.9, "clica no botão verde", 0.9), [Item(1, Tones.Blue)]));

    [Fact] public async Task TheOtherReadingMayBeWrittenOnTheScreen()
    {
        var result = await Run(TwoReadings("clica no azul", 0.9, "clica em detalhes", 0.9), [Item(1, Tones.Blue)]);
        Assert.Equal([new HandAction.Press(2)], result.Performed);
    }

    [Fact] public async Task AShapeIsFoundInThePicture()
    {
        var result = await Run(new Heard("clica no círculo azul"), [Item(1, Tones.Blue)], [new(40, 60, 30, 30)]);
        Assert.Equal([new HandAction.ClickAt(new(55, 75), MouseClick.Single)], result.Performed);
        Assert.False(result.IsAsked);
    }

    [Fact] public async Task TwoShapesNeedASide()
    {
        Area[] areas = [new(40, 60, 30, 30), new(240, 60, 30, 30)];
        Assert.Empty((await Run(new Heard("clica no círculo azul"), [], areas)).Performed);
        Assert.Equal([new HandAction.ClickAt(new(255, 75), MouseClick.Single)], (await Run(new Heard("clica no círculo azul da direita"), [], areas)).Performed);
    }

    [Fact] public async Task ThePartOfASentenceIsAlsoFoundByItsColor()
    {
        var result = await Run("clica no botão azul e clica em Detalhes", Item(1, Tones.Blue));
        Assert.Equal([new HandAction.Press(1), new HandAction.Press(2)], result.Performed);
        Assert.False(result.IsAsked);
    }

    [Fact] public async Task ItsColorIsEnoughToStartWhileTheRestIsForTheModel()
    {
        var result = await Run("clica no botão azul e escreve no recado o que ficou faltando", Item(1, Tones.Blue));
        Assert.Equal([new HandAction.Press(1)], result.Performed);
        Assert.True(result.IsAsked);
    }

    [Theory]
    [InlineData("azul claro")]
    [InlineData("azul verde")]
    [InlineData("círculo amarelo")]
    [InlineData("azul do João")]
    [InlineData("nesse azul")]
    [InlineData("azul e verde")]
    [InlineData("azul daqui")]
    [InlineData("azul de cima à direita")]
    [InlineData("círculo rosa")]
    [InlineData("Continuar")]
    [InlineData("botão")]
    [InlineData("")]
    [InlineData("azul grande")]
    public void AnythingElseIsNotAColor(string name) => Assert.Null(PaintedName.Of(name));

    [Theory]
    [InlineData(13, 110, 253, Tones.Blue)]
    [InlineData(0, 122, 255, Tones.Blue)]
    [InlineData(79, 70, 229, Tones.Blue | Tones.Purple)]
    [InlineData(20, 184, 166, Tones.Green | Tones.Blue)]
    [InlineData(40, 167, 69, Tones.Green)]
    [InlineData(52, 199, 89, Tones.Green)]
    [InlineData(220, 53, 69, Tones.Red)]
    [InlineData(255, 59, 48, Tones.Red)]
    [InlineData(249, 115, 22, Tones.Orange)]
    [InlineData(245, 158, 11, Tones.Orange | Tones.Yellow)]
    [InlineData(255, 193, 7, Tones.Yellow)]
    [InlineData(168, 85, 247, Tones.Purple)]
    [InlineData(0, 0, 0, Tones.Black)]
    [InlineData(17, 24, 39, Tones.Black)]
    [InlineData(255, 255, 255, Tones.White)]
    [InlineData(128, 128, 128, Tones.Gray)]
    [InlineData(219, 234, 254, Tones.None)]
    [InlineData(236, 72, 153, Tones.Pink)]
    public void EachColorHasTheNamesPeopleGiveIt(byte red, byte green, byte blue, Tones tones) => Assert.Equal(tones, Paint.TonesOf(red, green, blue));
}
