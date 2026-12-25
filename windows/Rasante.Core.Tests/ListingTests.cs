namespace Rasante.Core.Tests;

public class ListingTests
{
    private sealed class Dice(ulong state)
    {
        private ulong Next()
        {
            state += 0x9E37_79B9_7F4A_7C15;
            var mixed = (state ^ (state >> 30)) * 0xBF58_476D_1CE4_E5B9;
            mixed = (mixed ^ (mixed >> 27)) * 0x94D0_49BB_1331_11EB;
            return mixed ^ (mixed >> 31);
        }

        public bool HasIt() => ((Next() >> 17) & 1) == 0;
        public int Within(int first, int last) => first + (int)Math.BigMul(Next(), (ulong)(last - first + 1), out _);
        public string Any(string[] texts) => texts[Within(0, texts.Length - 1)];
    }

    private sealed class Board
    {
        private static readonly string[] People = ["Ana Lima", "Bruno Reis", "Carla Dias", "Davi Rocha", "Elisa Prado", "Fábio Nunes", "Gil Moura", "Helena Sá"], States = ["Pago", "Pendente", "Vencido"];
        private readonly string[] header, footer;

        public Board(Dice dice)
        {
            var count = dice.Within(20, 90);
            bool hasCode = dice.HasIt(), hasState = dice.HasIt(), hasPrice = !hasCode || dice.HasIt();
            header = [.. Enumerable.Range(0, dice.Within(0, 14)).Select(index => $"Menu {index}")];
            footer = [.. Enumerable.Range(0, dice.Within(0, 3)).Select(index => $"Rodapé {index}")];
            Size = dice.Within(4, 12);
            Rows = [.. Enumerable.Range(0, count).Select(row => (string[])[.. hasCode ? [$"Pedido {2000 - row}"] : Array.Empty<string>(), dice.Any(People), .. hasState ? [dice.Any(States)] : Array.Empty<string>(), .. hasPrice ? [$"R$ {row * 37 + dice.Within(1, 30)},00"] : Array.Empty<string>()])];
        }

        public string[][] Rows { get; }
        public int Size { get; }
        public int Lowest => Rows.Length - Size;

        public Snapshot Page(int top, int notices = 0, HashSet<int>? changed = null)
        {
            static IEnumerable<ScreenElement> Fixed(IEnumerable<string> labels, int from) => labels.Select((label, index) => new ScreenElement(from - index, "link", label));
            var cells = Enumerable.Range(top, Math.Min(Size, Rows.Length - top)).SelectMany(row => Rows[row].Select((cell, index) =>
                new ScreenElement(row * 100 + index, index == 0 ? "button" : "text", changed?.Contains(row) == true && index > 0 && index == Rows[row].Length - 1 ? "Conferido" : cell)));
            return new("local.loja", "Loja", "Pedidos", [.. Fixed(header, -1), .. Fixed(Enumerable.Range(0, notices).Select(index => $"Aviso {index}"), -50), .. cells, .. Fixed(footer, -80)]);
        }

        public int[] Pages(int top, ScrollDirection direction, int turns, int step)
        {
            List<int> tops = [top];
            for (var turn = 0; turn < turns; turn++)
            {
                var next = Math.Clamp(tops[^1] + (direction == ScrollDirection.Down ? step : -step), 0, Lowest);
                if (next == tops[^1]) break;
                tops.Add(next);
            }
            return [.. tops];
        }
    }

    private static Snapshot Page(string title, IEnumerable<string> labels) => new("local.loja", "Loja", title, [.. labels.Prepend("Clientes").Select((label, index) => new ScreenElement(index, "button", label))]);
    private static Snapshot Orders(params string[] labels) => Page("Pedidos", labels);
    private static Snapshot Orders(int first, int last) => Page("Pedidos", Enumerable.Range(first, last - first + 1).Select(row => $"Pedido {row}"));
    private static Snapshot Bills(int first, int last) => Page("Pedidos", Enumerable.Range(first, last - first + 1).Select(row => $"Fatura {row}"));
    private static IEnumerable<string> LabelsOf(Listing list) => list.Rows.Select(row => row.Label);

    private static ScrollDirection? Way(Listing list, Snapshot screen, string item) => Array.FindIndex(list.Rows, row => row.Label == item) is >= 0 and var goal ? list.WayFrom(screen, goal) : null;

    [Fact] public void TheWayIsOnlyKnownInsideTheListThatWasRolled()
    {
        var list = Listing.Of([Orders("1", "2", "3", "4"), Orders("4", "5", "6", "7"), Orders("7", "8", "9", "10")], ScrollDirection.Down);
        Assert.Equal(Enumerable.Range(1, 10).Select(row => $"{row}"), LabelsOf(list));
        Assert.Equal(ScrollDirection.Down, Way(list, Orders("3", "4", "5", "6"), "9"));
        Assert.Equal(ScrollDirection.Down, Way(list, Orders("3", "4", "5", "6"), "7"));
        Assert.Equal(ScrollDirection.Up, Way(list, Orders("5", "6", "7", "8"), "4"));
        Assert.Equal(ScrollDirection.Up, Way(list, Orders("5", "6", "7", "8"), "1"));
        Assert.Null(Way(list, Orders("5", "6", "8", "9"), "7"));
        Assert.Null(Way(list, Orders("5", "6", "7", "8"), "Clientes"));
        Assert.Null(Way(list, Orders(), "9"));
        Assert.Null(Way(list, Page("Faturas", ["3", "4", "5", "6"]), "9"));
        Assert.Null(Way(list, Orders("3", "4", "a", "b", "c"), "9"));
    }

    [Fact] public void EachRowIsKnownOnceHoweverTheListWasRolled()
    {
        Snapshot[] pages = [Orders(1, 10), Orders(9, 18), Orders(17, 26)], backwards = [.. Enumerable.Reverse(pages)];
        string[] whole = [.. Enumerable.Range(1, 26).Select(row => $"Pedido {row}")];
        Assert.Equal(whole, LabelsOf(Listing.Of(pages, ScrollDirection.Down)));
        Assert.Equal(whole, LabelsOf(Listing.Of(backwards, ScrollDirection.Up)));
        List<Listing> lists = [];
        lists.Remember(pages[..2], ScrollDirection.Down);
        lists.Remember(pages[1..], ScrollDirection.Down);
        lists.Remember(backwards, ScrollDirection.Up);
        Assert.Equal(whole, LabelsOf(Assert.Single(lists)));
        lists.Remember([Bills(60, 69), Bills(68, 77)], ScrollDirection.Down);
        Assert.Equal([26, 18], lists.Select(list => list.Rows.Length));
        lists.Remember(pages[..2], ScrollDirection.Right);
        Assert.Equal(2, lists.Count);
    }

    private static readonly Listing Ten = Listing.Of([Orders("1", "2", "3", "4"), Orders("4", "5", "6", "7"), Orders("7", "8", "9", "10")], ScrollDirection.Down);

    [Fact] public void TheWayNeedsTwoRowsOfTheListInTheirPlaces()
    {
        Assert.Null(Way(Ten, Orders("3"), "9"));
        Assert.Equal(ScrollDirection.Down, Way(Ten, Orders("3", "4"), "9"));
        Assert.Null(Way(Ten, Orders("3", "4", "a", "b"), "9"));
        Assert.Null(Way(Ten, Orders("4", "5", "6", "8", "9"), "7"));
        Assert.Equal(ScrollDirection.Up, Way(Ten, Orders("4", "5", "6", "7", "1"), "2"));
        Assert.Null(Way(Ten, new("local.outra", "Outra", "Pedidos", Orders("3", "4").Elements), "9"));
    }

    [Fact] public void ARowIsOnlyTheSameBetweenTheSameNeighbors()
    {
        static int? Row(string label, params string[] labels)
        {
            var screen = Orders(labels);
            return Ten.IndexOf(screen.Elements.First(item => item.Label == label), screen);
        }
        Assert.Equal(5, Row("6", "4", "x", "5", "6", "7", "8"));
        Assert.Null(Row("5", "4", "x", "5", "6", "7", "8"));
        Assert.Null(Row("6", "3", "4", "5", "6", "x", "8"));
    }

    [Fact] public void WhatIsAroundTheListIsNotARow()
    {
        static IEnumerable<string> Rows(params Snapshot[] pages) => LabelsOf(Listing.Of(pages, ScrollDirection.Down));
        Assert.Equal(["1", "2", "3", "4", "5", "6"], Rows(Orders("10:01", "Vendas", "Agenda", "Ajuda", "1", "2", "3", "4"), Orders("10:02", "Vendas", "Agenda", "Ajuda", "3", "4", "5", "6")));
        Assert.Equal(["1", "2", "3"], Rows(Orders("1", "", "2"), Orders("2", "", "3")));
        Assert.Equal(["a", "b", "c", "d", "e", "f", "g", "h", "a", "b", "c", "d"], Rows(Orders("a", "b", "c", "d"), Orders("e", "f", "g", "h"), Orders("a", "b", "c", "d")));
    }

    [Fact] public void WhatIsLearnedLaterDoesNotSpoilTheList()
    {
        string[] whole = [.. Enumerable.Range(1, 12).Select(row => $"{row}")];
        List<Listing> lists = [];
        lists.Remember([Orders("1", "2", "3", "4", "5", "6"), Orders("Ordenar", "7", "8", "9")], ScrollDirection.Down);
        lists.Remember([Orders("Ordenar", "7", "8", "9"), Orders("Ordenar", "10", "11", "12")], ScrollDirection.Down);
        Assert.Equal(whole, LabelsOf(Assert.Single(lists)));
        lists.Remember([Orders("Ordenar", "7", "8", "9"), Orders("Ordenar", "7", "8", "9")], ScrollDirection.Down);
        Assert.Equal(whole, LabelsOf(Assert.Single(lists)));
        List<Listing> sideways = [];
        sideways.Remember([Orders("1", "2"), Orders("3", "4")], ScrollDirection.Right);
        Assert.Empty(sideways);
    }

    [Fact] public void OnlyANameThatRepeatsInThatListCanBeAnother()
    {
        var screen = Orders("4", "x", "5", "6", "7", "8");
        var item = screen.Elements.First(element => element.Label == "5");
        Assert.False(new Bearing(Ten, 4, false).IsAnother(item, screen));
        Assert.True(new Bearing(Ten, 4, true).IsAnother(item, screen));
        Assert.True(new Bearing(Ten, null, true).IsAnother(item, screen));
        Assert.False(new Bearing(Ten, null, true).IsAnother(item, Page("Ficha", ["4", "5", "6"])));
    }

    [Fact] public void ARowThatRepeatsANameIsToldFromTheOther()
    {
        Dice dice = new(24);
        int known = 0, asked = 0, ways = 0, away = 0;
        for (var round = 0; round < 300; round++)
        {
            Board board = new(dice);
            var step = dice.Within(Math.Max(1, board.Size / 2), board.Size);
            List<Listing> lists = [];
            HashSet<int> seen = [], changed = [];
            var top = dice.Within(0, board.Lowest);
            for (var times = dice.Within(1, 3); times > 0; times--)
            {
                var direction = dice.HasIt() ? ScrollDirection.Down : ScrollDirection.Up;
                var tops = board.Pages(top, direction, dice.Within(1, 6), step);
                if (tops.Length < 2) continue;
                lists.Remember([.. tops.Select(place => board.Page(place, changed: changed))], direction);
                seen.UnionWith(tops.SelectMany(place => Enumerable.Range(place, board.Size)));
                top = tops[^1];
                if (dice.HasIt()) changed.Add(dice.Within(top, top + board.Size - 1));
            }
            if (lists is not [.., var list]) continue;
            int now = dice.Within(0, board.Lowest), notices = dice.Within(0, 2);
            var screen = board.Page(now, notices, changed);
            var isWithin = Enumerable.Range(now, board.Size).All(seen.Contains);
            foreach (var item in screen.Elements.Where(item => item.Ref >= 0))
            {
                var row = item.Ref / 100;
                var isPlain = isWithin && !changed.Overlaps(Enumerable.Range(row - 1, 3)) && (row > now || notices == 0);
                if (isPlain) asked++;
                if (list.IndexOf(item, screen) is not { } place) continue;
                if (isPlain) known++;
                Assert.Equal(item.Ref, list.Rows[place].Ref);
            }
            for (var goal = 0; goal < list.Rows.Length; goal++)
            {
                var row = list.Rows[goal].Ref / 100;
                var isAway = row < now || row >= now + board.Size;
                if (isWithin && isAway) away++;
                if (list.WayFrom(screen, goal) is not { } way) continue;
                if (isWithin && isAway) ways++;
                if (isAway) Assert.Equal(row < now ? ScrollDirection.Up : ScrollDirection.Down, way);
                else Assert.True(board.Rows[row].Length > 1);
            }
        }
        Assert.True(asked > 2000 && known * 100 >= asked * 90, $"{known} de {asked}");
        Assert.True(away > 2000 && ways * 100 >= away * 90, $"{ways} de {away}");
    }
}
