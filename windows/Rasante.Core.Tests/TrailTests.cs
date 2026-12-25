namespace Rasante.Core.Tests;

public class TrailTests
{
    private static Snapshot Screen(params string[] labels) => new("loja", "Loja", "Pedidos", [.. labels.Select((label, index) => new ScreenElement(index, "text", label))]);

    private static string[] Passed(ScrollDirection direction, Snapshot[] pages, bool isWhole = true, params Snapshot[] known)
    {
        Trail trail = new(direction, pages[0], isWhole);
        foreach (var page in pages[1..]) trail.Add(page);
        return [.. trail.Rows(known).Select(row => row.Label)];
    }

    private static string[][] Table(Random dice)
    {
        string[] cities = ["Recife", "Natal", "Olinda"], states = ["Pago", "Aberto"];
        int cells = dice.Next(1, 5), rows = dice.Next(30, 71);
        var startsWithState = dice.Next(2) == 0;
        return [.. Enumerable.Range(0, rows).Select(row =>
        {
            string[] all = [$"Pedido {row}", cities[dice.Next(3)], states[dice.Next(2)], cities[dice.Next(3)]];
            return startsWithState ? [states[dice.Next(2)], .. all[..cells]] : all[..cells];
        })];
    }

    [Fact] public void EveryCellPassesByOnce() => Assert.All(Enumerable.Range(0, 400), seed =>
    {
        Random dice = new(seed);
        var table = Table(dice);
        string[] header = [.. new[] { "Pedidos", "Recife" }.Take(dice.Next(3))], footer = [.. new[] { "Pago", "Total" }.Take(dice.Next(3))];
        int shown = dice.Next(5, 21), stride = dice.Next(1, shown), last = table.Length - shown;
        var isUpward = seed % 2 == 1;
        string[] Cells(int place) => [.. table[place..(place + shown)].SelectMany(row => row)];
        List<int> places = [.. Enumerable.Range(0, last).Where(place => place % stride == 0), last];
        if (isUpward) places.Reverse();
        string[] end = Cells(places[^1]), passed = Passed(isUpward ? ScrollDirection.Up : ScrollDirection.Down, [.. places.Select(place => Screen([.. header, .. Cells(place), .. footer]))]);
        string[] whole = [.. header, .. table.SelectMany(row => row), .. footer];
        var extra = passed.Length + end.Length + (isUpward ? header : footer).Length - whole.Length;
        Assert.InRange(extra, 0, table[0].Length - 1);
        Assert.Equal(whole, isUpward ? [.. header, .. end, .. passed[extra..]] : [.. passed[..^extra], .. end, .. footer]);
    });

    [Fact] public void NothingIsLostWhenTwoPagesShareNothing() =>
        Assert.Equal(["Pedido 1", "Recife", "Pedido 2", "Recife"],
            Passed(ScrollDirection.Down, [Screen("Pedido 1", "Recife", "Pedido 2", "Recife"), Screen("Pedido 3", "Recife", "Pedido 4", "Recife")]));

    [Fact] public void OnlyTheNewestRowsStayWhenTheyDoNotFit()
    {
        static Snapshot Page(int place) => Screen([.. Enumerable.Range(place, 20).Select(row => $"Pedido {row} de um cliente com um nome bem comprido")]);
        var rows = Passed(ScrollDirection.Down, [.. Enumerable.Range(0, 112).Select(turn => Page(turn * 18))], isWhole: false);
        Assert.Equal("Pedido 1997 de um cliente com um nome bem comprido", rows[^1]);
        Assert.InRange(rows.Length, 51, 399);
    }

    [Theory]
    [InlineData(28, 60, 50, 60)]
    [InlineData(10, 30, 0, 0)]
    [InlineData(60, 80, 60, 80)]
    public void WhatWasAlreadyRememberedIsNotRepeated(int from, int to, int first, int end)
    {
        static string[] Orders(int from, int to) => [.. Enumerable.Range(from, to - from).Select(row => $"Pedido {row}")];
        Assert.Equal(Orders(first, end), Passed(ScrollDirection.Up, [Screen(Orders(from, to)), Screen("Outra coisa")], known: Screen(Orders(0, 50))));
    }

    [Fact] public void TheRowsThatEndWhereTheKnownOnesBeginAreNotRepeated()
    {
        string[] known = [.. Enumerable.Range(0, 50).Select(row => $"Pedido {row}")];
        Assert.Equal(["Pedido 90", "Pedido 91"], Passed(ScrollDirection.Up, [Screen(["Pedido 90", "Pedido 91", .. known[..20]]), Screen("Outra coisa")], known: Screen(known)));
    }

    [Fact] public void WhatStaysInPlaceDoesNotFillTheMemory()
    {
        static Snapshot Page(int row) => Screen(new string('a', 2000), $"Pedido {row}");
        Trail trail = new(ScrollDirection.Down, Page(0), isWhole: true);
        foreach (var row in Enumerable.Range(1, 100)) trail.Add(Page(row));
        Assert.False(trail.IsFull);
    }

    [Fact] public void ALoneCellThatLooksTheSameIsNotForgotten() =>
        Assert.Equal(["Pedido 7", "Recife"], Passed(ScrollDirection.Down, [Screen("Pedido 7", "Recife"), Screen("Outra coisa")], known: Screen("Pedido 1", "Recife")));
}
