namespace Rasante.Core.Tests;

public class SeekTests
{
    private sealed class LongList(string[] rows, int from = 0, int? available = null, TimeSpan loading = default, Func<int, string>? app = null, Func<int, string>? glimpse = null, Func<string>? title = null, int ignored = 0, int shown = 10, int stride = 8) : IHands
    {
        private readonly Lock guard = new();
        private int place = from, available = available ?? rows.Length, reads, scrolls;
        private TimeSpan? reachedTheEnd;

        public int Scrolls { get { lock (guard) return scrolls; } }
        private string App => app?.Invoke(scrolls) ?? "loja";

        public Task<string> FrontmostAppId() { lock (guard) return Task.FromResult(App); }
        public Task<string> WindowTitle() => Task.FromResult("");

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            lock (guard)
            {
                reads++;
                if (place + shown >= available && available < rows.Length)
                {
                    var start = reachedTheEnd ??= Clock.Now;
                    if (Clock.Now - start >= loading) (available, reachedTheEnd) = (Math.Min(rows.Length, available + shown), null);
                }
                string[] labels = ["Pedidos", .. rows[place..Math.Min(place + shown, available)], "Total do mês"];
                return Task.FromResult(new Snapshot(glimpse?.Invoke(scrolls) ?? App, "Loja", title?.Invoke() ?? "Pedidos",
                    [.. labels.Select((label, index) => new ScreenElement(reads * 1000 + index, "text", label)), new(reads * 1000 + 900, "button", "Novo pedido")]));
            }
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            if (action is not HandAction.Scroll(var direction)) return Task.CompletedTask;
            lock (guard)
            {
                if (scrolls++ < ignored) return Task.CompletedTask;
                place = Math.Max(0, Math.Min(Math.Max(0, available - shown), place + (direction is ScrollDirection.Down or ScrollDirection.Right ? stride : -stride)));
            }
            return Task.CompletedTask;
        }
    }

    private sealed class TickingPage(int rows) : IHands
    {
        private readonly TimeSpan start = Clock.Now;
        private int scrolls;

        public int Scrolls => Volatile.Read(ref scrolls);
        public Task<string> FrontmostAppId() => Task.FromResult("loja");
        public Task<string> WindowTitle() => Task.FromResult("");

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            var left = 3600 - (int)((Clock.Now - start) / Milliseconds(25));
            string[] labels = [$"Oferta termina em {left / 60}:{left % 60}", .. Enumerable.Range(0, rows).Select(row => $"Plano {row}")];
            return Task.FromResult(new Snapshot("loja", "Loja", elements: [.. labels.Select((label, index) => new ScreenElement(index + 1, "text", label))]));
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            Interlocked.Increment(ref scrolls);
            return Task.CompletedTask;
        }
    }

    private sealed class OrderList(IEnumerable<string> rows, int notices = 0, bool keepsPlace = false, int home = 0, string[]? footer = null, string? lost = null, int? start = null, string wayOut = "Voltar", Action<int>? onScroll = null) : IHands
    {
        private readonly Lock guard = new();
        private readonly List<string> rows = [.. rows], path = [];
        private readonly List<int> openedRows = [];
        private string[] labels = [];
        private string? opened;
        private int place = start ?? home, reads, scrolls;
        private bool hasReturned;

        public string[] Path { get { lock (guard) return [.. path]; } }
        public int[] OpenedRows { get { lock (guard) return [.. openedRows]; } }
        public int Scrolls { get { lock (guard) return scrolls; } }
        public Task<string> FrontmostAppId() => Task.FromResult("loja");
        public Task<string> WindowTitle() => Task.FromResult("");

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            lock (guard)
            {
                reads++;
                labels = opened is not null ? [opened, "Marcar", wayOut] : [.. Enumerable.Range(0, hasReturned ? notices : 0).Select(index => $"Aviso {index}"), .. rows.Skip(place).Take(10), .. footer ?? []];
                List<ScrollDirection> ways = [];
                if (opened is null && place > 0) ways.Add(ScrollDirection.Up);
                if (opened is null && place + 10 < rows.Count) ways.Add(ScrollDirection.Down);
                return Task.FromResult(new Snapshot("loja", "Loja", opened ?? "Pedidos", [.. labels.Select((label, index) => new ScreenElement(reads * 1000 + index, "button", label))], goesOn: ways));
            }
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard)
            {
                if (action is HandAction.Scroll(var direction))
                {
                    place = Math.Max(0, Math.Min(rows.Count - 10, place + (direction == ScrollDirection.Down ? 8 : -8)));
                    scrolls++;
                    onScroll?.Invoke(scrolls);
                }
                if (action is not HandAction.Press(var number, _)) return Task.CompletedTask;
                if (number / 1000 != reads || number % 1000 >= labels.Length) throw new StaleElement();
                var label = labels[number % 1000];
                path.Add(label);
                if (label == wayOut || label == "Voltar")
                {
                    (opened, hasReturned, place) = (opened is null ? "Início" : null, true, keepsPlace ? place : home);
                    rows.RemoveAll(row => row == lost);
                }
                else if (label != "Marcar")
                {
                    if (opened is null) openedRows.Add(place + number % 1000);
                    opened = label;
                }
            }
            return Task.CompletedTask;
        }
    }

    private sealed class Feed(string[] authors, int shown = 4) : IHands
    {
        private readonly Lock guard = new();
        private readonly string[] lines = [.. authors.SelectMany(author => new[] { author, $"Foto de {author}", "Curtir" })];
        private readonly List<string> pressed = [];
        private int place, reads;

        public string[] Pressed { get { lock (guard) return [.. pressed]; } }
        public Task<string> FrontmostAppId() => Task.FromResult("feed");
        public Task<string> WindowTitle() => Task.FromResult("");

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            lock (guard)
            {
                reads++;
                return Task.FromResult(new Snapshot("feed", "Feed", "Início", [.. lines.Skip(place).Take(shown).Select((line, index) => new ScreenElement(reads * 1000 + place + index, "button", line))]));
            }
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            lock (guard)
            {
                if (action is HandAction.Scroll(var direction)) place = Math.Max(0, Math.Min(lines.Length - shown, place + (direction == ScrollDirection.Down ? 3 : -3)));
                if (action is not HandAction.Press(var number, _)) return Task.CompletedTask;
                if (number / 1000 != reads) throw new StaleElement();
                var row = number % 1000;
                pressed.Add(row % 3 == 0 ? lines[row] : $"{lines[row]}: {lines[row - row % 3]}");
            }
            return Task.CompletedTask;
        }
    }

    private sealed class Quiet : ICompanion
    {
        public Task<bool> Confirm(string question, CancellationToken cancel = default) => Task.FromResult(false);
    }

    private static readonly string[] Orders = [.. Enumerable.Range(0, 60).Select(row => $"Pedido {1088 - row}")];

    private static Engine NewEngine(IHands hands, IBrain brain) => new(new([]), hands, brain, new Quiet(), Milliseconds(20));
    private static PlanLine Down(params string[] until) => new PlanLine.Seek(ScrollDirection.Down, until);
    private static PlanLine Up(params string[] until) => new PlanLine.Seek(ScrollDirection.Up, until);
    private static FakeBrain Finding(PlanLine first, string summary) => new([[first], [Done(summary)], [Done(summary)]]);

    private static string[] Rows(IEnumerable<string> lines) => [.. lines.Where(line => line.StartsWith("text \"Pedido ", StringComparison.Ordinal)).Select(line => line[6..^1])];
    private static string[] Rows(Snapshot screen) => [.. screen.Elements.Select(element => element.Label).Where(label => label.StartsWith("Pedido ", StringComparison.Ordinal))];

    private static IEnumerable<PlanLine> Clicks(params string[] names) => names.Select(name => Do(new Step.Click(name)));
    private static PlanLine[][] Marking(string first, string second, ScrollDirection direction = ScrollDirection.Down) =>
        [[new PlanLine.Seek(direction, [first])], [.. Clicks(first, "Marcar", "Voltar", second, "Marcar"), Look], [Done("Marquei os dois.")], [Done("Marquei os dois.")]];
    private static readonly string[] Twins = [.. Enumerable.Range(0, 60).Select(row => row switch { 4 or 29 => "Ana Lima", 5 or 30 => "Elisa Prado", 6 or 31 => "Rui Melo", _ => $"Cliente {row}" })];
    private static string[] Clients(params int[] elisas) => [.. Enumerable.Range(0, 60).Select(row => elisas.Contains(row) ? "Elisa Prado" : $"Cliente {row}")];

    [Theory]
    [InlineData(0, false, 0, "Pedido 1070", "Pedido 1066")]
    [InlineData(2, false, 0, "Pedido 1070", "Pedido 1066")]
    [InlineData(0, false, 0, "Pedido 1052", "Pedido 1074")]
    [InlineData(0, false, 50, "Pedido 1052", "Pedido 1048")]
    [InlineData(0, true, 0, "Pedido 1052", "Pedido 1074")]
    [InlineData(0, true, 0, "Pedido 1052", "Pedido 1088")]
    [InlineData(2, true, 50, "Pedido 1070", "Pedido 1048")]
    public async Task TheNextItemOfTheListIsFoundAgain(int notices, bool keepsPlace, int home, string first, string second)
    {
        OrderList list = new(Orders, notices, keepsPlace, home);
        FakeBrain brain = new(Marking(first, second, home == 0 ? ScrollDirection.Down : ScrollDirection.Up));
        Assert.Equal(new Outcome.Done("Marquei os dois."), await NewEngine(list, brain).Run(new("marca os dois pedidos da Elisa")));
        Assert.Equal([first, "Marcar", "Voltar", second, "Marcar"], list.Path);
        Assert.Equal(3, brain.Requests.Length);
        Assert.DoesNotContain(brain.Requests.SelectMany(request => request.History), line => line.StartsWith("falhou", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Pedido 1066")]
    [InlineData("Pedido 1061")]
    [InlineData("Pedido 1050")]
    [InlineData("Pedido 1036")]
    public async Task FromBetweenTwoScreensOfTheListTheItemIsFoundToo(string second)
    {
        OrderList list = new(Orders[..54], keepsPlace: true);
        FakeBrain brain = new([[Down()], .. Marking("Pedido 1054", second, ScrollDirection.Up)]);
        Assert.Equal(new Outcome.Done("Marquei os dois."), await NewEngine(list, brain).Run(new("marca os dois pedidos da Elisa")));
        Assert.Equal(["Pedido 1054", "Marcar", "Voltar", second, "Marcar"], list.Path);
        Assert.DoesNotContain(brain.Requests.SelectMany(request => request.History), line => line.StartsWith("falhou", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(15, false)]
    [InlineData(15, true)]
    [InlineData(5, false)]
    [InlineData(5, true)]
    [InlineData(33, false)]
    public async Task AnotherRowWithTheSameNameIsPassedBy(int twin, bool keepsPlace)
    {
        OrderList list = new(Clients(twin, 30), keepsPlace: keepsPlace);
        FakeBrain brain = new([[Down("Cliente 31")], [.. Clicks("Cliente 31", "Marcar", "Voltar", "Cliente 29", "Marcar", "Voltar", "Elisa Prado", "Marcar"), Look], [Done("Marquei os três.")], [Done("Marquei os três.")]]);
        await NewEngine(list, brain).Run(new("marca os clientes 29 e 31 e a Elisa que está entre eles"));
        Assert.Equal(twin == 33 ? [31, 29] : [31, 29, 30], list.OpenedRows);
        Assert.DoesNotContain(brain.Requests, request => request.History.Contains("falhou: clicar em “Elisa Prado”. Há mais de um com esse nome na lista"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANameThatIsTwiceInTheListIsNotClickedWithoutLooking(bool keepsPlace)
    {
        OrderList list = new(Clients(5, 30), keepsPlace: keepsPlace);
        FakeBrain brain = new([[Down()], [Up("Cliente 17")], [.. Clicks("Cliente 17", "Marcar", "Voltar", "Elisa Prado", "Marcar"), Look], [Done("Só marquei um.")], [Done("Só marquei um.")]]);
        await NewEngine(list, brain).Run(new("marca o cliente 17 e a Elisa"));
        Assert.Equal([17], list.OpenedRows);
        Assert.All(brain.Requests, request => Assert.Equal(0, request.Failures));
        Assert.Equal(keepsPlace, brain.Requests[^1].IsInDoubt);
    }

    [Fact] public async Task AnotherRowWithTheSameNeighborsIsPassedByToo()
    {
        OrderList list = new(Twins);
        FakeBrain brain = new([[Down("Cliente 33")], [.. Clicks("Cliente 33", "Marcar", "Voltar", "Elisa Prado", "Marcar"), Look], [Done("Marquei os dois.")], [Done("Marquei os dois.")]]);
        await NewEngine(list, brain).Run(new("marca o cliente 33 e a Elisa que está perto dele"));
        Assert.Equal([33, 30], list.OpenedRows);
    }

    [Fact] public async Task ATourDoesNotReadAnotherRowWithTheSameNeighbors()
    {
        OrderList list = new(Twins);
        FakeBrain brain = new([[Down("Cliente 33")], [new PlanLine.Tour(["Cliente 33", "Elisa Prado"])], [Done("Li os dois.")]]);
        await NewEngine(list, brain).Run(new("qual dos dois deve mais?"));
        Assert.Equal([33, 30], list.OpenedRows);
    }

    [Fact] public async Task ARowOfTheSameNameBeforeWhatIsKnownIsPassedByToo()
    {
        OrderList list = new(Clients(7, 30), home: 6, start: 8);
        FakeBrain brain = new([[Down("Cliente 31")], [.. Clicks("Cliente 31", "Marcar", "Voltar", "Elisa Prado", "Marcar"), Look], [Done("Marquei os dois.")], [Done("Marquei os dois.")]]);
        await NewEngine(list, brain).Run(new("marca o cliente 31 e a Elisa"));
        Assert.Equal([31, 30], list.OpenedRows);
    }

    [Fact] public async Task TheListIsNotLeftWhenTheItemIsFurtherDown()
    {
        OrderList list = new(Orders, footer: ["Aplicar", "Voltar"]);
        await NewEngine(list, new FakeBrain(Marking("Pedido 1070", "Pedido 1066"))).Run(new("marca os dois pedidos da Elisa"));
        Assert.Equal(["Pedido 1070", "Marcar", "Voltar", "Pedido 1066", "Marcar"], list.Path);
    }

    [Fact] public async Task ANameWithoutThePunctuationIsFoundOnTheWayToo()
    {
        OrderList list = new(Orders.Select(row => $"{row} – Elisa"));
        FakeBrain brain = new(Marking("Pedido 1070", "Pedido 1066 Elisa"));
        await NewEngine(list, brain).Run(new("marca os dois pedidos da Elisa"));
        Assert.Equal(["Pedido 1070 – Elisa", "Marcar", "Voltar", "Pedido 1066 – Elisa", "Marcar"], list.Path);
        Assert.DoesNotContain(brain.Requests[^1].History, line => line.Contains("não achei", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Cliente 12", "Cliente 4")]
    [InlineData("Cliente 12", "Cliente 9")]
    [InlineData("Cliente 17", "Cliente 11")]
    public async Task AListWithRepeatedCellsIsRolledTheRightWay(string first, string second)
    {
        string[] states = ["Pago", "Pago", "Pendente", "Pago", "Pendente", "Vencido", "Pendente", "Pago", "Vencido", "Pendente", "Pago", "Pago", "Pendente", "Vencido", "Pago", "Pendente", "Pendente", "Pago", "Vencido", "Pago"];
        OrderList list = new(states.SelectMany((state, row) => new[] { $"Cliente {row}", state }));
        await NewEngine(list, new FakeBrain(Marking(first, second))).Run(new("marca os dois clientes"));
        Assert.Equal([first, "Marcar", "Voltar", second, "Marcar"], list.Path);
    }

    [Fact] public async Task ARowThatLeftTheListIsNotLookedForToTheEnd()
    {
        OrderList list = new(Orders, keepsPlace: true, lost: "Pedido 1066");
        FakeBrain brain = new([[Down()], .. Marking("Pedido 1046", "Pedido 1066", ScrollDirection.Up)]);
        await NewEngine(list, brain).Run(new("marca os dois pedidos da Elisa"));
        Assert.Equal(["Pedido 1046", "Marcar", "Voltar"], list.Path);
        Assert.True(list.Scrolls <= 14, $"{list.Scrolls}");
        Assert.Contains(brain.Requests[^1].History, line => line.StartsWith("falhou: clicar em “Pedido 1066”", StringComparison.Ordinal));
    }

    [Fact] public async Task ATourDoesNotReadAnotherRowWithTheSameName()
    {
        OrderList list = new(Clients(5, 30));
        FakeBrain brain = new([[Down("Cliente 31")], [new PlanLine.Tour(["Cliente 31", "Elisa Prado", "Cliente 28"])], [Done("Li os três.")]]);
        await NewEngine(list, brain).Run(new("qual dos três deve mais?"));
        Assert.Equal([31, 30, 28], list.OpenedRows);
    }

    [Theory]
    [InlineData(3, false, "Pedido 1066")]
    [InlineData(3, true, "Pedido 1088")]
    [InlineData(0, true, "Pedido 2000")]
    [InlineData(0, false, "Pedido 2000")]
    public async Task AListIsNotRolledWithoutKnowingWhereTheItemIs(int notices, bool keepsPlace, string second)
    {
        OrderList list = new(Orders, notices, keepsPlace);
        FakeBrain brain = new(Marking("Pedido 1070", second));
        await NewEngine(list, brain).Run(new("marca os dois pedidos da Elisa"));
        Assert.Equal(["Pedido 1070", "Marcar", "Voltar"], list.Path);
        Assert.Equal(2, list.Scrolls);
        Assert.StartsWith($"falhou: clicar em “{second}”", brain.Requests[2].History[^1], StringComparison.Ordinal);
    }

    [Fact] public async Task WhatYouSayStopsTheWayToTheNextItem()
    {
        FollowUps followUps = new();
        OrderList list = new(Orders, onScroll: scrolls => { if (scrolls == 5) followUps.Add(new("esse outro não precisa")); });
        FakeBrain brain = new(Marking("Pedido 1052", "Pedido 1056"));
        await NewEngine(list, brain).Run(new("marca os dois pedidos da Elisa"), followUps: followUps);
        Assert.Equal(["Pedido 1052", "Marcar", "Voltar"], list.Path);
        Assert.Equal(["esse outro não precisa"], brain.Requests[^1].Later);
    }

    private static PlanLine[][] MarkingTwo(bool hasNumbers, string wayOut, string summary) =>
    [
        [Do(hasNumbers ? new Step.ClickRef(1007) : new Step.Click("Cliente 31")), .. Clicks("Marcar", wayOut), Do(hasNumbers ? new Step.ClickRef(1006) : new Step.Click("Elisa Prado")), .. Clicks("Marcar"), Look],
        [Done(summary)], [Done(summary)],
    ];

    [Theory]
    [InlineData(false, "Voltar")]
    [InlineData(true, "Voltar")]
    [InlineData(false, "Salvar")]
    [InlineData(true, "Salvar")]
    public async Task ARowOfTheSameNameAtTheTopIsNotTheOneThatWasSeen(bool hasNumbers, string wayOut)
    {
        OrderList list = new(Clients(5, 30), start: 24, wayOut: wayOut);
        FakeBrain brain = new(MarkingTwo(hasNumbers, wayOut, "Só marquei o 31."));
        await NewEngine(list, brain).Run(new("marca o cliente 31 e a Elisa"));
        Assert.Equal([31], list.OpenedRows);
        Assert.Equal("falhou: clicar em “Elisa Prado”. A lista mudou de lugar, e esse nome pode ser de outro item", brain.Requests[1].History[^1]);
        Assert.Equal(0, brain.Requests[1].Failures);
        Assert.False(brain.Requests[1].IsInDoubt);
    }

    [Fact] public async Task TheWayBackOfTheListItselfIsPressed()
    {
        OrderList list = new(Clients(5, 30), footer: ["Voltar"], start: 24, wayOut: "Salvar");
        string[] steps = ["Cliente 31", "Marcar", "Salvar", "Voltar"];
        FakeBrain brain = new([[.. Clicks(steps), Look], [Done("Marquei e voltei.")], [Done("Marquei e voltei.")]]);
        await NewEngine(list, brain).Run(new("marca o cliente 31 e volta"));
        Assert.Equal(steps, list.Path);
    }

    [Fact] public async Task TheSaveButtonOfTheListItselfIsPressed()
    {
        OrderList list = new(Clients(5, 30), footer: ["Salvar"], start: 24);
        string[] steps = ["Cliente 31", "Marcar", "Voltar", "Salvar"];
        FakeBrain brain = new([[.. Clicks(steps), Look], [Done("Marquei e salvei.")], [Done("Marquei e salvei.")]]);
        await NewEngine(list, brain).Run(new("marca o cliente 31 e salva a lista"));
        Assert.Equal(steps, list.Path);
    }

    [Fact] public async Task ATourDoesNotReadTheRowOfTheSameNameAtTheTop()
    {
        OrderList list = new(Clients(5, 30), start: 24);
        FakeBrain brain = new([[new PlanLine.Tour(["Cliente 31", "Elisa Prado"])], [Done("Li só um.")]]);
        await NewEngine(list, brain).Run(new("qual dos dois deve mais?"));
        Assert.Equal([31], list.OpenedRows);
        Assert.Equal("percorri e só li, sem mudar nada: “Cliente 31”. “Elisa Prado” não abriu. A lista mudou de lugar, e esse nome pode ser de outro item. Falta: “Elisa Prado”", brain.Requests[^1].History[^1]);
    }

    [Fact] public async Task TheRestOfTheListIsNotForgotten()
    {
        const string said = "Nenhum pedido da Elisa passou de mil reais.";
        OrderList list = new(Orders);
        FakeBrain brain = new([[new PlanLine.Tour(["Pedido 1088", "Pedido 1086"])], [Done(said)], [.. Clicks("Voltar"), Down()], [Done(said)]]);
        Assert.Equal(new Outcome.Done(said), await NewEngine(list, brain).Run(new("dos pedidos da Elisa, marca os que passaram de mil reais")));
        Assert.Equal(4, brain.Requests.Length);
        Assert.Equal("falta: a lista de “Pedido 1088” continua mais abaixo, e o resto dela ainda não foi visto.", brain.Requests[2].History[^1]);
        Assert.True(list.Scrolls > 6);
    }

    [Fact] public async Task TheLargestIsNotToldFromAPartOfTheList()
    {
        const string said = "O maior é o pedido 1088.";
        FakeBrain brain = new([[new PlanLine.Tour(["Pedido 1088", "Pedido 1086"])], [Done(said)], [Done(said)]]);
        Assert.Equal(new Outcome.Done(said), await NewEngine(new OrderList(Orders), brain).Run(new("qual é o maior pedido da Elisa?")));
        Assert.Equal(3, brain.Requests.Length);
        Assert.Equal("falta: a lista de “Pedido 1088” continua mais abaixo, e o resto dela ainda não foi visto.", brain.Requests[2].History[^1]);
    }

    private const string Few = "percorri e só li, sem mudar nada: “Pedido 9”, “Pedido 7”. A tela de “Pedido 7” ficou aberta";

    public static TheoryData<string, string[], ScrollDirection[], string?> Leftovers => new()
    {
        { "marca os que passaram de mil reais", [Few], [ScrollDirection.Down], "mais abaixo" },
        { "marca os que passaram de mil reais", [Few], [ScrollDirection.Up], "mais acima" },
        { "abre os três que mais devem", [Few], [ScrollDirection.Up, ScrollDirection.Down], "mais acima e mais abaixo" },
        { "marca todos da Elisa", ["clicar em “Pedidos”", Few], [ScrollDirection.Down], "mais abaixo" },
        { "marca os que passaram de mil reais", [Few], [], null },
        { "marca o 9 e o 7", [Few], [ScrollDirection.Down], null },
        { "abre o pedido 9 | não, marca todos", [Few], [ScrollDirection.Down], "mais abaixo" },
        { "marca os que passaram de mil reais", ["rolei até o fim. A lista termina em “Pedido 1”", Few], [ScrollDirection.Down], null },
        { "marca os que passaram de mil reais", [Few, "falhou: rolar até o fim. A tela não se mexeu"], [ScrollDirection.Down], null },
        { "marca os que passaram de mil reais", [Few, "a tela já está no fim"], [ScrollDirection.Down], null },
        { "marca os que passaram de mil reais", ["clicar em “Pedido 9”"], [ScrollDirection.Down], null },
        { "marca os que passaram de mil reais", ["percorri e só li, sem mudar nada: “Pedido 9”, “Pedido 2”. A tela de “Pedido 2” ficou aberta"], [ScrollDirection.Down], null },
        { "marca os que passaram de mil reais", [Few, "percorri e só li, sem mudar nada: “Pedido 2”. A tela de “Pedido 2” ficou aberta"], [ScrollDirection.Down], null },
    };

    [Theory, MemberData(nameof(Leftovers))]
    public void WhatIsLeftOfAList(string said, string[] history, ScrollDirection[] goesOn, string? sides)
    {
        static Snapshot Page(string[] labels, params ScrollDirection[] goesOn) => new("a", "A", elements: [.. labels.Select((label, index) => new ScreenElement(index, "button", label))], goesOn: goesOn);
        Snapshot[] screens = [Page(["Pedidos"]), Page(["Pedido 9", "Pedido 8", "Pedido 7"], goesOn), Page(["Pedido 9", "Total: R$ 90,00"]), Page(["Pedido 7", "Total: R$ 70,00"]), new("a", "A", elements: [new(1, "text", "Pedido 9"), new(2, "text", "Pedido 7")])];
        var spoken = said.Split(" | ");
        Assert.Equal(sides is null ? null : $"falta: a lista de “Pedido 9” continua {sides}, e o resto dela ainda não foi visto.", new BrainRequest(spoken[0], screens[3], history, later: spoken[1..]).UnseenRest(history, screens));
    }

    [Fact] public async Task TheOneThatWasLookedForIsPressedEvenWithAnotherOfItsName()
    {
        OrderList list = new(Clients(5, 30));
        FakeBrain brain = new([[Down()], [Up("Elisa Prado"), .. Clicks("Elisa Prado", "Marcar"), Look], [Done("Marquei.")], [Done("Marquei.")]]);
        await NewEngine(list, brain).Run(new("marca a última Elisa da lista"));
        Assert.Equal([30], list.OpenedRows);
        Assert.Equal(["Elisa Prado", "Marcar"], list.Path);
    }

    [Theory]
    [InlineData(new[] { "1", "2", "3", "Elisa" }, new[] { "Elisa", "1", "2", "3" }, false)]
    [InlineData(new[] { "Elisa", "5", "6" }, new[] { "4", "5", "Elisa" }, false)]
    [InlineData(new[] { "1", "2", "3", "Elisa" }, new[] { "1", "2", "3", "Aviso", "Elisa" }, true)]
    [InlineData(new[] { "3", "Elisa", "5" }, new[] { "5", "3", "Elisa" }, true)]
    [InlineData(new[] { "Elisa", "5", "6" }, new[] { "6", "Elisa", "Aviso", "6" }, true)]
    public void AnItemThatPassedTheOthersIsAnother(string[] before, string[] after, bool isSame)
    {
        static Snapshot Screen(string[] labels, int first, params ScrollDirection[] goesOn) => new("a", "A", elements: [.. labels.Select((label, index) => new ScreenElement(first + index, "button", label))], goesOn: goesOn);
        int? now = isSame ? 100 + Array.IndexOf(after, "Elisa") : null;
        Assert.Equal(now, Screen(after, 100).NumberOf(Array.IndexOf(before, "Elisa"), Screen(before, 0)));
        Assert.Equal(now, Screen(after, 100).NumberOf(Array.IndexOf(before, "Elisa"), Screen(before, 0, ScrollDirection.Up)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheRowOfTheSameNameIsNotPressedWhenTheListRolledOnlyALittle(bool hasNumbers)
    {
        OrderList list = new(Clients(0, 10), start: 1);
        Step[] steps = [hasNumbers ? new Step.ClickRef(1002) : new Step.Click("Cliente 3"), new Step.Click("Marcar"), new Step.Click("Voltar"), hasNumbers ? new Step.ClickRef(1009) : new Step.Click("Elisa Prado"), new Step.Click("Marcar")];
        FakeBrain brain = new([[.. steps.Select(step => new PlanLine.Step(step)), Look], [Done("Marquei os dois.")], [Done("Marquei os dois.")]]);
        await NewEngine(list, brain).Run(new("marca o cliente 3 e a Elisa"));
        Assert.Equal([3], list.OpenedRows);
        Assert.Contains(brain.Requests[1].History, line => line.Contains("A lista mudou de lugar", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Fechar")]
    [InlineData("Arquivar")]
    public async Task TheRowOfTheSameNameIsNotPressedWhateverClosedThePage(string wayOut)
    {
        OrderList list = new(Clients(5, 30), start: 24, wayOut: wayOut);
        FakeBrain brain = new([[.. Clicks("Cliente 31", "Marcar", wayOut, "Elisa Prado", "Marcar"), Look], [Done("Marquei os dois.")], [Done("Marquei os dois.")]]);
        await NewEngine(list, brain).Run(new("marca o cliente 31 e a Elisa"));
        Assert.Equal([31], list.OpenedRows);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSameRowIsStillPressedWhenTheListMovedALittle(bool hasNumbers)
    {
        OrderList list = new(Clients(5, 30), home: 28, start: 24);
        await NewEngine(list, new FakeBrain(MarkingTwo(hasNumbers, "Voltar", "Marquei os dois."))).Run(new("marca o cliente 31 e a Elisa"));
        Assert.Equal([31, 30], list.OpenedRows);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheListGoesOnAfterTheItemThatWasLookedFor(bool keepsPlace)
    {
        OrderList list = new(Orders, keepsPlace: keepsPlace);
        string[] steps = ["Pedido 1070", "Marcar", "Voltar", "Pedido 1066", "Marcar", "Voltar", "Pedido 1074", "Marcar"];
        FakeBrain brain = new([[Down("Pedido 1070"), .. Clicks(steps), Look], [Done("Marquei os três.")], [Done("Marquei os três.")]]);
        await NewEngine(list, brain).Run(new("desce até os pedidos da Elisa e marca os três"));
        Assert.Equal(steps, list.Path);
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(2, 3)]
    public void WhichOfManyAlikeIsUnknownWhenTheirNumberChanges(int before, int after)
    {
        static Snapshot Screen(int count, int first) => new("a", "A", elements: [.. Enumerable.Range(0, count).Select(index => new ScreenElement(first + index, "button", "Curtir"))]);
        Assert.Equal(101, Screen(before, 100).NumberOf(1, Screen(before, 0)));
        Assert.Null(Screen(after, 100).NumberOf(1, Screen(before, 0)));
    }

    public static TheoryData<string[], string[], string, bool> Surroundings => new()
    {
        { ["Início", "Vendas", "Clientes", "a", "b", "c"], ["Início", "Vendas", "Clientes", "d", "e", "f"], "Clientes", true },
        { ["Nome", "Cidade", "Salvar"], ["Nome", "Cidade", "Natal", "Nazaré", "Navegantes", "Salvar"], "Salvar", true },
        { ["1", "2", "3", "Elisa", "5", "6", "7"], ["3", "Elisa", "5", "6", "7", "8", "9", "10"], "Elisa", true },
        { ["1", "2", "3", "Elisa", "5", "6", "7"], ["20", "21", "Elisa", "23", "24"], "Elisa", false },
        { ["1", "2", "3", "Elisa", "5", "6", "7"], ["3", "x", "w", "Elisa", "y", "5"], "Elisa", false },
        { ["1", "Elisa", "3"], ["8", "Elisa", "9"], "Elisa", true },
        { ["Elisa"], ["1", "2", "3", "Elisa"], "Elisa", true },
        { ["P29", "Davi", "Aberto", "P30", "Elisa", "Aberto", "P31", "Rui", "Aberto"], ["P5", "Elisa", "Aberto", "P6", "Rui", "Aberto", "P7", "Téo", "Aberto"], "Elisa", false },
        { ["P29", "Davi", "Aberto", "P30", "Elisa", "Aberto", "P31", "Rui", "Aberto"], ["P30", "Elisa", "Aberto", "P31", "Rui", "Pago", "P32", "Téo", "Pago"], "Elisa", true },
        { ["1", "2", "3", "Elisa", "5", "6", "7"], ["a", "b", "c", "Elisa", "5"], "Elisa", true },
        { ["1", "2", "3", "Elisa", "5", "6", "7"], ["a", "Elisa"], "Elisa", true },
        { ["1", "2", "3", "", "Elisa", "5", "6"], ["a", "3", "b", "Elisa", "c", "d"], "Elisa", true },
        { ["a", "a", "b", "b", "c", "c", "Elisa"], ["d", "e", "f", "Elisa"], "Elisa", true },
        { ["1", "2", "=Abrir", "Elisa", "Abrir", "6", "7"], ["a", "=Abrir", "Elisa", "b", "c"], "Elisa", true },
        { ["=Elisa", "Elisa"], ["Elisa"], "Elisa", true },
    };

    [Theory, MemberData(nameof(Surroundings))]
    public void AnItemIsTheSameWhileWhatIsAroundItIs(string[] before, string[] after, string name, bool isSame)
    {
        static Snapshot Screen(string[] labels, int first, params ScrollDirection[] goesOn) => new("a", "A", elements: [.. labels.Select((label, index) => new ScreenElement(first + index, label.StartsWith('=') ? "text" : "button", label.TrimStart('=')))], goesOn: goesOn);
        int place = Array.IndexOf(before, name), next = 100 + Array.IndexOf(after, name);
        Assert.Equal(isSame ? next : null, Screen(after, 100, ScrollDirection.Up).NumberOf(place, Screen(before, 0, ScrollDirection.Up)));
        Assert.Equal(next, Screen(after, 100, ScrollDirection.Up).NumberOf(place, Screen(before, 0)));
    }

    public static TheoryData<string[], string[]> Likes => new() { { ["Curtir"], [] }, { ["Ana Lima", "Curtir"], ["Ana Lima"] }, { ["Ana Lima", "Foto de Carla Dias"], ["Ana Lima"] } };

    [Theory, MemberData(nameof(Likes))]
    public async Task TheButtonOfAnotherPostIsNotPressedAfterRolling(string[] steps, string[] pressed)
    {
        Feed feed = new(["Bruno Reis", "Carla Dias", "Ana Lima", "Davi Rocha", "Elisa Prado"]);
        FakeBrain brain = new([[Down("Ana Lima"), .. Clicks(steps), Look], [Done("Está aqui.")], [Done("Está aqui.")]]);
        await NewEngine(feed, brain).Run(new("desce até a publicação da Ana e curte"));
        Assert.Equal(pressed, feed.Pressed);
        Assert.Equal(["Carla Dias", "Foto de Carla Dias", "Curtir", "Ana Lima"], brain.Requests[1].Snapshot.Elements.Select(element => element.Label));
    }

    [Fact] public async Task TheButtonOfAnotherPostIsNotPressedWhenNothingOpens()
    {
        Feed feed = new(["Bruno Reis", "Carla Dias", "Ana Lima", "Davi Rocha", "Elisa Prado"]);
        FakeBrain brain = new([[Down()], [Up("Bruno Reis")], [.. Clicks("Bruno Reis", "Ana Lima", "Curtir"), Look], [Done("Está aqui.")], [Done("Está aqui.")]]);
        await NewEngine(feed, brain).Run(new("abre o Bruno e a Ana e curte a da Ana"));
        Assert.Equal(["Bruno Reis", "Ana Lima"], feed.Pressed);
    }

    [Fact] public async Task WhatWasPlannedAfterTheItemIsDone()
    {
        OrderList list = new(Orders);
        FakeBrain brain = new([[Down("Pedido 1070"), .. Clicks("Pedido 1070", "Marcar"), Look], [Done("Marquei.")], [Done("Marquei.")]]);
        Assert.Equal(new Outcome.Done("Marquei."), await NewEngine(list, brain).Run(new("vai descendo até o pedido 1070 e marca")));
        Assert.Equal(["Pedido 1070", "Marcar"], list.Path);
        Assert.Equal(["rolei 2 vezes e achei “Pedido 1070”", "clicar em “Pedido 1070”", "clicar em “Marcar”"], brain.Requests[1].History.Take(3));
    }

    public static readonly TheoryData<PlanLine> Hasty = new(Do(new Step.Key("tab")), Do(new Step.ClickRef(1003)), Do(new Step.Scroll(ScrollDirection.Down)), Done("Está aqui."));

    [Theory, MemberData(nameof(Hasty))]
    public async Task OnlyTheItemIsTouchedRightAfterRolling(PlanLine next)
    {
        OrderList list = new(Orders);
        FakeBrain brain = new([[Down("Pedido 1070"), next, Look], [Done("Está na tela.")], [Done("Está na tela.")]]);
        Assert.Equal(new Outcome.Done("Está na tela."), await NewEngine(list, brain).Run(new("desce até o pedido 1070")));
        Assert.Empty(list.Path);
        Assert.Equal(2, list.Scrolls);
        Assert.Equal(["rolei 2 vezes e achei “Pedido 1070”"], brain.Requests[1].History);
    }

    [Fact] public async Task WhatWasNotFoundIsNotPressed()
    {
        FakeBrain brain = new([[Down("Pedido 2000"), .. Clicks("Pedido 2000"), Look], [Done("Não achei.")], [Done("Não achei.")]]);
        await NewEngine(new OrderList(Orders), brain).Run(new("vai descendo até o pedido 2000 e abre"));
        Assert.DoesNotContain(brain.Requests.SelectMany(request => request.History), line => line.StartsWith("falhou", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Elisa Prado", "Elisa", true)]
    [InlineData("Elisa", "Elisa Prado", true)]
    [InlineData("Marcar", "Elisa Prado", false)]
    public void AStepNamesWhatWasLookedFor(string name, string sought, bool isTheOne) => Assert.Equal(isTheOne, new Step.Click(name).Names([sought]));

    public static readonly TheoryData<string[]> Unseen = new(new[] { "Pedido 2000" }, Array.Empty<string>());

    [Theory, MemberData(nameof(Unseen))]
    public async Task NothingIsDoneWithoutSeeingWhatAppeared(string[] texts)
    {
        OrderList list = new(Orders);
        FakeBrain brain = new([[Down(texts), .. Clicks("Pedido 1030"), Look], [Done("Não achei.")]]);
        Assert.Equal(new Outcome.Done("Não achei."), await NewEngine(list, brain).Run(new("vai descendo até o pedido 2000 e abre")));
        Assert.Empty(list.Path);
        Assert.Equal(2, brain.Requests.Length);
    }

    [Fact] public async Task WhatYouSayStopsWhatWasPlannedAfterTheItem()
    {
        FollowUps followUps = new();
        OrderList list = new(Orders, onScroll: scrolls => { if (scrolls == 2) followUps.Add(new("só mostra")); });
        FakeBrain brain = new([[Down("Pedido 1070"), .. Clicks("Pedido 1070"), Look], [Done("Está aqui.")]]);
        await NewEngine(list, brain).Run(new("vai descendo até o pedido 1070 e abre"), followUps: followUps);
        Assert.Empty(list.Path);
        Assert.Equal(["só mostra"], brain.Requests[^1].Later);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATourGoesOnThroughALongList(bool keepsPlace)
    {
        OrderList list = new(Orders, keepsPlace: keepsPlace);
        FakeBrain brain = new([[Down("Pedido 1070")], [new PlanLine.Tour(["Pedido 1070", "Pedido 1066", "Pedido 1074"])], [Done("O 1066.")]]);
        Assert.Equal(new Outcome.Done("O 1066."), await NewEngine(list, brain).Run(new("qual dos três é da Elisa?")));
        Assert.Equal(["Pedido 1070", "Voltar", "Pedido 1066", "Voltar", "Pedido 1074"], list.Path);
        Assert.Single(brain.Requests[^1].History, line => line.StartsWith("rolei", StringComparison.Ordinal));
        Assert.Equal("percorri e só li, sem mudar nada: “Pedido 1070”, “Pedido 1066”, “Pedido 1074”. A tela de “Pedido 1074” ficou aberta", brain.Requests[^1].History[^1]);
    }

    [Fact] public void ReadsTheLine()
    {
        var parser = new PlanParser();
        IReadOnlyList<PlanLine> Read(string line) => parser.Feed(line + "\n");
        Assert.Equal([Down("23/12", "ontem")], Read("""{"do":"scroll","to":"down","until":["23/12","ontem"]}"""));
        Assert.Equal([Up("Pedido 4")], Read("""{"do":"scroll","to":"up","until":"Pedido 4"}"""));
        Assert.Equal([Down()], Read("""{"do":"scroll","to":"down","until":"end"}"""));
        Assert.Equal([Do(ScrollDown)], Read("""{"do":"scroll","to":"down"}"""));
        Assert.Throws<InvalidPlanLineException>(() => Read("""{"do":"scroll","to":"down","until":[" "]}"""));
        Assert.Throws<InvalidPlanLineException>(() => Read("""{"do":"scroll","until":["23/12"]}"""));
        Assert.Throws<InvalidPlanLineException>(() => Read("""{"do":"scroll","to":"down","until":3}"""));
        Assert.Throws<InvalidPlanLineException>(() => Read("""{"do":"scroll","to":"down","until":["23/12",null]}"""));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(40)]
    public async Task AClockOnTheScreenDoesNotHideTheEnd(int rows)
    {
        TickingPage page = new(rows);
        var brain = Finding(Down(), "São esses.");
        using CancellationTokenSource stop = new();
        var run = NewEngine(page, brain).Run(new("vê quantos planos tem nessa página"), cancel: stop.Token);
        for (var tries = 0; tries < 100 && brain.Requests.Length < 2; tries++) await Task.Delay(100);
        Assert.True(page.Scrolls < 8);
        Assert.True(brain.Requests.Length > 1);
        stop.Cancel();
        await run;
    }

    private static Snapshot Panel(string title, params ScreenElement[] elements) => new("loja", "Loja", title, elements);
    private static ScreenElement Label(string text, string value = "") => new(1, "text", text, value);

    [Fact] public void OnlyTheNumbersThatChangedAreNamed()
    {
        var before = Panel("Pedidos (3)", Label("Termina em 10:59"), Label("Pedidos"), Label("Fila", "7"));
        string? Changed(Snapshot now) => now.NumbersThatChanged(before) is { } names ? string.Join('|', names) : null;
        Assert.Equal("text\nTermina em :\n", Changed(Panel("Pedidos (3)", Label("Termina em 10:58"), Label("Pedidos"), Label("Fila", "7"))));
        Assert.Equal("text\nFila\n", Changed(Panel("Pedidos (4)", Label("Termina em 10:59"), Label("Pedidos"), Label("Fila", "8"))));
        Assert.Equal("", Changed(before));
    }

    public static readonly TheoryData<Snapshot> OtherScreens =
    [
        new Snapshot("agenda", "Loja", "Pedidos", [Label("Termina em 10:58")]), Panel("Entregas", Label("Termina em 10:58")),
        Panel("Pedidos", Label("Termina em 10:58"), Label("Pedidos")), Panel("Pedidos", Label("Começa em 10:58")), Panel("Pedidos", Label("Termina em 10:58", "hoje")),
    ];

    [Theory, MemberData(nameof(OtherScreens))]
    public void AnythingElseIsAnotherScreen(Snapshot now) => Assert.Null(now.NumbersThatChanged(Panel("Pedidos", Label("Termina em 10:59"))));

    private static Snapshot Counting(int first, int second = 0, int third = 0) =>
        Panel("", Label($"Termina em {first}"), Label($"Restam {second}"), Label($"Vistos {third}"), Label("Pedidos"));

    private static async Task<(bool IsStill, int Looks)> Settled(Clocks clocks, Snapshot screen, Snapshot before, Func<int, Snapshot> later)
    {
        var looks = 0;
        var (_, isStill) = await clocks.Settle(screen, before, () => Task.FromResult(later(++looks)), CancellationToken.None);
        return (isStill, looks);
    }

    [Fact] public async Task AKnownClockIsNotWaitedForAgain()
    {
        Clocks clocks = new();
        Assert.Equal((true, 1), await Settled(clocks, Counting(8), Counting(9), look => Counting(8 - look)));
        Assert.Equal((true, 0), await Settled(clocks, Counting(4), Counting(5), look => Counting(4 - look)));
    }

    [Fact] public async Task TwoClocksAreStillClocks() =>
        Assert.Equal((true, 2), await Settled(new(), Counting(8, 8), Counting(9, 9), look => Counting(8 - look, look > 1 ? 7 : 8)));

    [Fact] public async Task ManyNumbersAtOnceAreAnotherPage() =>
        Assert.Equal((false, 0), await Settled(new(), Counting(8, 8, 8), Counting(9, 9, 9), look => Counting(8 - look, 8 - look, 8 - look)));

    [Fact] public async Task AClockThatTicksOncePerSecondIsNoticed() =>
        Assert.True((await Settled(new(), Counting(8), Counting(9), look => Counting(look < 8 ? 8 : 7))).IsStill);

    [Fact] public async Task ANumberThatStaysIsWhatScrolled()
    {
        Clocks clocks = new();
        var (isStill, looks) = await Settled(clocks, Counting(8), Counting(9), _ => Counting(8));
        Assert.False(isStill);
        Assert.True(looks > 5);
        Assert.Equal((false, 0), await Settled(clocks, Counting(7), Counting(8), look => Counting(7 - look)));
    }

    [Fact] public async Task ThePageThatOnlyMovedLaterIsTheOneThatCounts()
    {
        var next = Panel("", Label("Outra página"));
        var (screen, isStill) = await new Clocks().Settle(Counting(8), Counting(9), () => Task.FromResult(next), CancellationToken.None);
        Assert.False(isStill);
        Assert.Same(next, screen);
    }

    [Fact] public async Task ANumberedListIsNotAClock()
    {
        var brain = Finding(Down("Linha 40"), "Achei.");
        await NewEngine(new LongList([.. Enumerable.Range(0, 60).Select(row => $"Linha {row}")], shown: 4, stride: 1), brain).Run(new("desce até a linha 40 aí"));
        Assert.Contains("achei “Linha 40”", brain.Requests[1].History[^1]);
    }

    [Theory]
    [InlineData("Pedido 1030")]
    [InlineData(null)]
    public async Task WhyTheWalkStoppedIsTold(string? goal)
    {
        var brain = Finding(goal is null ? Down() : Down(goal), "Parei.");
        await NewEngine(new LongList(Orders, app: scrolls => scrolls > 2 ? "agenda" : "loja"), brain).Run(new("vê aí o pedido 1030"));
        var last = brain.Requests[1].History[^1];
        Assert.StartsWith("rolei ", last, StringComparison.Ordinal);
        Assert.EndsWith("O app da frente deixou de ser Loja.", last, StringComparison.Ordinal);
        Assert.DoesNotContain("A lista continua", last);
    }

    [Fact] public async Task ScrollsByItselfUntilItShowsUp()
    {
        LongList list = new(Orders);
        var brain = Finding(Down("Pedido 1050"), "Achei.");
        Assert.Equal(new Outcome.Done("Achei."), await NewEngine(list, brain).Run(new("desce até o pedido 1050 aí")));
        Assert.Equal(4, list.Scrolls);
        var next = brain.Requests[1];
        Assert.Contains("Pedido 1050", Rows(next.Snapshot));
        Assert.Equal(["rolei 4 vezes e achei “Pedido 1050”"], next.History);
        Assert.Equal(1, next.Screens);
    }

    [Fact] public async Task SaysInWhichItemItWasFound()
    {
        var brain = Finding(Down("1050"), "Achei.");
        await NewEngine(new LongList(Orders), brain).Run(new("desce até o pedido 1050 aí"));
        Assert.Equal(["rolei 4 vezes e achei “1050”, em “Pedido 1050”"], brain.Requests[1].History);
    }

    [Fact] public async Task AScrollThatDidNothingIsTriedOnceMore()
    {
        var brain = Finding(Down("Pedido 1070"), "Achei.");
        await NewEngine(new LongList(Orders, ignored: 1), brain).Run(new("desce até o pedido 1070 aí"));
        Assert.Contains("Pedido 1070", Rows(brain.Requests[1].Snapshot));
    }

    [Fact] public async Task ASearchGoesOnAfterThereIsTooMuchToRemember()
    {
        var brain = Finding(Down("Pedido 150"), "Achei.");
        await NewEngine(new LongList([.. Enumerable.Range(0, 400).Select(row => $"Pedido {row} {new string('x', 100)}")]), brain).Run(new("desce até o pedido 150 aí"));
        Assert.Contains("e achei “Pedido 150”", brain.Requests[1].History[0]);
    }

    [Fact] public async Task EachRowThatPassedByIsRememberedOnce()
    {
        var brain = Finding(Down(), "Li.");
        await NewEngine(new LongList(Orders), brain).Run(new("vê qual desses pedidos é o maior"));
        var next = brain.Requests[1];
        Assert.Equal(Orders, Rows(next.Earlier).Concat(Rows(next.Snapshot)));
        Assert.Equal(["rolei até o fim. A lista termina em “Pedido 1032”, “Pedido 1031”, “Pedido 1030”, “Pedido 1029”"], next.History);
    }

    [Theory]
    [InlineData(ScrollDirection.Down)]
    [InlineData(ScrollDirection.Right)]
    public async Task TheEndIsToldWithShortNamesAndWithoutTheNameless(ScrollDirection direction)
    {
        var longest = "Pedido 1 " + new string('x', 200);
        var brain = Finding(new PlanLine.Seek(direction, []), "Li.");
        await NewEngine(new LongList([.. Orders, longest, ""]), brain).Run(new("vê qual desses pedidos é o maior"));
        Assert.Equal([$"rolei até o fim. A lista termina em “Pedido 1030”, “Pedido 1029”, “{Snapshot.ShortName(longest)}”"], brain.Requests[1].History);
        Assert.True(Snapshot.ShortName(longest).Length < longest.Length);
    }

    private static Snapshot PageOf(int first, int last, int columns)
    {
        (string Role, string Label)[] Row(int number) => [("button", $"Pedido {number}"), .. Enumerable.Range(1, columns).Select(column => ("text", column == 1 ? "Ana Lima" : $"{number},{column}"))];
        (string Role, string Label)[] items = [("text", "Número"), .. Enumerable.Range(first, last - first + 1).SelectMany(Row), ("button", "Novo pedido")];
        return new("a", "Loja", elements: [.. items.Select((item, index) => new ScreenElement(index, item.Role, item.Label))]);
    }

    [Fact] public void TheWholeLastRowIsToldAtTheEnd()
    {
        Assert.Equal(["Pedido 12", "Ana Lima", "12,2", "12,3"], PageOf(8, 12, 3).Edge(ScrollDirection.Down, PageOf(1, 5, 3)));
        Assert.Equal(["Pedido 12", "Ana Lima", "12,2", "12,3", "12,4", "12,5", "12,6"], PageOf(8, 12, 6).Edge(ScrollDirection.Down, PageOf(1, 5, 6)));
        Assert.Equal(["Pedido 12", "Ana Lima", "12,2", "12,3", "12,4", "12,5", "12,6", "12,7"], PageOf(8, 12, 7).Edge(ScrollDirection.Down, PageOf(1, 5, 7)));
        Assert.Equal(["12,5", "12,6", "12,7", "12,8"], PageOf(8, 12, 8).Edge(ScrollDirection.Down, PageOf(1, 5, 8)));
        Assert.Equal(["Pedido 1", "Ana Lima", "1,2", "1,3"], PageOf(1, 5, 3).Edge(ScrollDirection.Up, PageOf(8, 12, 3)));
        Assert.Empty(PageOf(1, 5, 3).Edge(ScrollDirection.Down, PageOf(1, 5, 3)));
    }

    [Fact] public async Task ComingBackUpDoesNotCountTheRowsAgain()
    {
        FakeBrain brain = new([[Down()], [Up("Pedido 1070")], [Done("Pronto.")], [Done("Pronto.")]]);
        await NewEngine(new LongList(Orders), brain).Run(new("vê qual desses pedidos é o maior"));
        var last = brain.Requests[2];
        var remembered = Rows(last.Earlier);
        Assert.Contains("Pedido 1070", Rows(last.Snapshot));
        Assert.Equal(remembered.Length, remembered.Distinct().Count());
        Assert.Equal(Orders.ToHashSet(), [.. remembered, .. Rows(last.Snapshot)]);
    }

    [Fact] public async Task TheSameRowsInAnotherWindowAreAnotherList()
    {
        FakeBrain brain = new([[Down()], [Up()], [Done("Pronto.")], [Done("Pronto.")]]);
        await NewEngine(new LongList(Orders, title: () => brain.Requests.Length == 0 ? "Pedidos" : "Entregas"), brain).Run(new("vê qual desses pedidos é o maior"));
        Assert.Equal(2, Rows(brain.Requests[2].Earlier).Count(row => row == "Pedido 1060"));
    }

    [Fact] public async Task GoingUpRemembersTheRowsInOrder()
    {
        var brain = Finding(Up(), "Li.");
        await NewEngine(new LongList(Orders, from: 50), brain).Run(new("vê qual desses pedidos é o maior"));
        var next = brain.Requests[1];
        Assert.Equal(Orders, Rows(next.Snapshot).Concat(Rows(next.Earlier)));
        Assert.Equal(["rolei até o fim. A lista começa em “Pedido 1088”, “Pedido 1087”, “Pedido 1086”, “Pedido 1085”"], next.History);
    }

    [Fact] public async Task SaysWhenItIsNotThere()
    {
        var brain = Finding(Down("23/12", "ontem"), "Não há.");
        await NewEngine(new LongList(Orders), brain).Run(new("desce até o pedido de ontem aí"));
        Assert.Equal(["rolei até o fim e não achei “23/12” nem “ontem”"], brain.Requests[1].History);
        Assert.Equal(0, brain.Requests[1].Failures);
    }

    [Fact] public async Task AListThatLoadsMoreIsFollowedToTheEnd()
    {
        var brain = Finding(Down("Pedido 1031"), "Achei.");
        await NewEngine(new LongList(Orders, available: 20, loading: Milliseconds(12)), brain).Run(new("desce até o pedido 1031 aí"));
        Assert.Contains("Pedido 1031", Rows(brain.Requests[1].Snapshot));
    }

    [Fact] public async Task AScreenThatDoesNotScrollIsAFailure()
    {
        var brain = Finding(Down("Pedido 9"), "Não há.");
        await NewEngine(new LongList(Orders[..5]), brain).Run(new("desce até o pedido 9 aí"));
        Assert.Equal(["falhou: rolar até “Pedido 9”. A tela não se mexeu"], brain.Requests[1].History);
        Assert.Equal(1, brain.Requests[1].Failures);
    }

    [Fact] public async Task SaysWhyItCouldNotScroll()
    {
        var brain = Finding(Down("Pedido 9"), "Não deu.");
        FakeHands hands = new([new("loja", "Loja", elements: [new(1, "text", "Pedido 1")])], new HandsException("O Windows não deixou."));
        await NewEngine(hands, brain).Run(new("desce até o pedido 9 aí"));
        Assert.Equal(["falhou: rolar até “Pedido 9”. O Windows não deixou."], brain.Requests[1].History);
    }

    [Fact] public async Task BeingAtTheEndAlreadyIsNotAFailure()
    {
        var brain = Finding(Down(), "Li.");
        await NewEngine(new LongList(Orders, from: 50), brain).Run(new("vê qual desses pedidos é o maior"));
        Assert.Equal(["a tela já está no fim"], brain.Requests[1].History);
        Assert.Equal(0, brain.Requests[1].Failures);
    }

    [Fact] public async Task LookingForWhatIsAlreadyThereDoesNotGoOnForever()
    {
        FakeBrain brain = new([[Down("Pedido 1085")]]);
        Assert.IsType<Outcome.Asked>(await NewEngine(new LongList(Orders), brain).Run(new("desce até o pedido 1085 aí")));
        Assert.Equal([0, 0, 1, 2], brain.Requests.Select(request => request.Failures));
    }

    [Fact] public async Task ScrollingInBetweenStartsThatCountAgain()
    {
        FakeBrain brain = new([[Down("Pedido 1085")], [Down("Pedido 1050")], [Down("Pedido 1050")], [Done("Achei.")], [Done("Achei.")]]);
        await NewEngine(new LongList(Orders), brain).Run(new("desce até o pedido 1050 aí"));
        Assert.Equal([0, 0, 0, 0], brain.Requests.Take(4).Select(request => request.Failures));
    }

    [Fact] public async Task WhatIsAlreadyThereNeedsNoScrolling()
    {
        LongList list = new(Orders);
        var brain = Finding(Down("pedido 1085"), "Está aí.");
        await NewEngine(list, brain).Run(new("desce até o pedido 1085 aí"));
        Assert.Equal(0, list.Scrolls);
        Assert.Equal(["“pedido 1085” já está na tela, em “Pedido 1085”"], brain.Requests[1].History);
    }

    [Theory]
    [InlineData("22/12", "Pedido 9, 22/12/2026", true)]
    [InlineData("22/12", "R$ 22,12", false)]
    [InlineData("22/12", "122/12", false)]
    [InlineData("2/12", "22/12", false)]
    [InlineData("ONTEM", "Ontem, 14:32", true)]
    [InlineData("reunião", "Reuniao de sexta", true)]
    [InlineData("Pedido 98", "Pedido 981", false)]
    [InlineData("Pedido 98", "Pedido 981 e Pedido 98", true)]
    [InlineData(" ", "Pedido 9", false)]
    public void FindsWholeWords(string wanted, string label, bool isThere) =>
        Assert.Equal(isThere, new Snapshot("a", "A", elements: [new(1, "text", label)]).Mention([wanted]) is not null);

    [Fact] public void ItIsAlsoFoundInTheValueOfAnItem() =>
        Assert.Equal(("ontem", "Ontem, 14:32"), new Snapshot("a", "A", elements: [new(1, "text", "Pedido 9"), new(2, "field", "Data", "Ontem, 14:32")]).Mention(["22/12", "ontem"]));

    [Fact] public async Task WhatYouSayStopsTheScrolling()
    {
        LongList list = new([.. Enumerable.Range(0, 4000).Select(row => $"Pedido {row}")]);
        FollowUps followUps = new();
        var brain = Finding(Down("Pedido 3999"), "Certo.");
        var run = NewEngine(list, brain).Run(new("desce até o último pedido aí"), followUps: followUps);
        await WaitUntil(() => list.Scrolls >= 2);
        followUps.Add(new("tá bom aí"));
        await run;
        Assert.True(list.Scrolls < 60);
        Assert.Equal(["tá bom aí"], brain.Requests[1].Later);
        Assert.Equal(0, brain.Requests[1].Screens);
    }

    [Fact] public async Task WaitsWhileItIsPaused()
    {
        LongList list = new(Orders);
        FollowUps followUps = new();
        var brain = Finding(Down("Pedido 1030"), "Certo.");
        followUps.Pause();
        var run = NewEngine(list, brain).Run(new("desce até o pedido 1030 aí"), followUps: followUps);
        await Task.Delay(80);
        Assert.Equal(0, list.Scrolls);
        followUps.Resume();
        await run;
        Assert.Contains("Pedido 1030", Rows(brain.Requests[1].Snapshot));
    }

    [Fact] public async Task APauseInTheMiddleHoldsTheScrolling()
    {
        LongList list = new([.. Enumerable.Range(0, 4000).Select(row => $"Pedido {row}")]);
        FollowUps followUps = new();
        var brain = Finding(Down("Pedido 150"), "Achei.");
        var run = NewEngine(list, brain).Run(new("desce até o pedido 150 aí"), followUps: followUps);
        await WaitUntil(() => list.Scrolls >= 2);
        followUps.Pause();
        await Task.Delay(80);
        var held = list.Scrolls;
        await Task.Delay(150);
        Assert.Equal(held, list.Scrolls);
        followUps.Resume();
        await run;
        Assert.Contains("Pedido 150", Rows(brain.Requests[1].Snapshot));
    }

    [Fact] public async Task APauseBetweenTwoTriesIsNotTheEndOfTheList()
    {
        LongList list = new(Orders, ignored: 1);
        FollowUps followUps = new();
        var brain = Finding(Down("Pedido 1050"), "Achei.");
        var run = new Engine(new([]), list, brain, new Quiet(), Milliseconds(600)).Run(new("desce até o pedido 1050 aí"), followUps: followUps);
        await WaitUntil(() => list.Scrolls == 1);
        await Task.Delay(400);
        followUps.Pause();
        await Task.Delay(700);
        Assert.Equal(1, list.Scrolls);
        followUps.Resume();
        Assert.Equal(new Outcome.Done("Achei."), await run);
        Assert.EndsWith("achei “Pedido 1050”", brain.Requests[1].History[^1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "rolei 1 vez e achei “Pedido 1050”")]
    [InlineData(false, "esperei e achei “Pedido 1050”")]
    public async Task WhatThePersonScrolledToInThePauseIsFound(bool hasScrolled, string found)
    {
        LongList list = new(Orders);
        FollowUps followUps = new();
        var brain = Finding(Down("Pedido 1050"), "Achei.");
        Wanderer companion = new(followUps, () => { while (list.Scrolls < 4) _ = list.Perform(new HandAction.Scroll(ScrollDirection.Down)); }, hasScrolled ? "Rolar" : null);
        await new Engine(new([]), list, hasScrolled ? brain : new Pondering(brain, followUps.Pause), companion, Milliseconds(20)).Run(new("desce até o pedido 1050 aí"), followUps: followUps);
        Assert.Equal(4, list.Scrolls);
        Assert.Equal([found], brain.Requests[1].History);
    }

    [Fact] public async Task WhatPassedByInThePauseIsRemembered()
    {
        LongList list = new(Orders);
        FollowUps followUps = new();
        var brain = Finding(Down(), "Li.");
        Wanderer companion = new(followUps, () => { while (list.Scrolls < 4) _ = list.Perform(new HandAction.Scroll(ScrollDirection.Down)); }, "Rolar");
        await new Engine(new([]), list, brain, companion, Milliseconds(20)).Run(new("vê qual desses pedidos é o maior"), followUps: followUps);
        var next = brain.Requests[1];
        Assert.Equal([.. Orders[..18], .. Orders[32..]], Rows(next.Earlier).Concat(Rows(next.Snapshot)));
        Assert.Equal(["rolei até o fim. A lista termina em “Pedido 1032”, “Pedido 1031”, “Pedido 1030”, “Pedido 1029”"], next.History);
    }

    [Fact] public async Task AnotherAppInFrontAfterThePauseIsNotWhereToLook()
    {
        LongList list = new(Orders, app: scrolls => scrolls > 1 ? "agenda" : "loja");
        FollowUps followUps = new();
        var brain = Finding(Down("Pedido 1050"), "Parei.");
        Wanderer companion = new(followUps, () => { while (list.Scrolls < 4) _ = list.Perform(new HandAction.Scroll(ScrollDirection.Down)); }, "Rolar");
        await new Engine(new([]), list, brain, companion, Milliseconds(20)).Run(new("desce até o pedido 1050 aí"), followUps: followUps);
        Assert.Equal(["rolei 1 vez e ainda não achei “Pedido 1050”. O app da frente deixou de ser Loja."], brain.Requests[1].History);
    }

    [Fact] public async Task NeverReadsABlockedAppThatCameToTheFront()
    {
        LongList list = new(Orders, app: scrolls => scrolls > 1 ? "1password" : "loja");
        FakeBrain brain = new([[Down("Pedido 1030")]]);
        Assert.Equal(new Outcome.Blocked(), await NewEngine(list, brain).Run(new("desce até o pedido 1030 aí")));
        Assert.Single(brain.Requests);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task ABlockedAppSeenForAnInstantEndsTheSearch(int turn)
    {
        LongList list = new(Orders, glimpse: scrolls => scrolls == turn ? "1password" : "loja");
        FakeBrain brain = new([[Do(ScrollDown), Down("Pedido 1030")]]);
        Assert.Equal(new Outcome.Blocked(), await NewEngine(list, brain).Run(new("desce até o pedido 1030 aí")));
        Assert.Equal(turn, list.Scrolls);
        Assert.Single(brain.Requests);
    }

    [Fact] public async Task AListWithoutEndIsLeftForLater()
    {
        var brain = Finding(Down(), "Li parte.");
        await NewEngine(new LongList([.. Enumerable.Range(0, 9000).Select(row => $"Pedido {row} de um cliente com nome comprido")]), brain).Run(new("vê qual desses pedidos é o maior"));
        var next = brain.Requests[1];
        var told = Assert.Single(next.History);
        Assert.StartsWith("rolei ", told);
        Assert.EndsWith("A lista continua: anote o que importa antes de seguir", told);
        string[] remembered = Rows(next.Earlier), all = [.. remembered, .. Rows(next.Snapshot)];
        Assert.Equal("Pedido 0 de um cliente com nome comprido", remembered[0]);
        Assert.Equal(all.Length, all.Distinct().Count());
    }
}
