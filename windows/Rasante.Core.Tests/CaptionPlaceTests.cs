namespace Rasante.Core.Tests;

public class CaptionPlaceTests
{
    private const double Width = 320, Height = 60;
    private static readonly Area Screen = new(0, 0, 1920, 1050);

    private static TextMap Map(params Area[] texts) => new(Screen, [new TextLayer(Screen, texts)]);

    [Fact] public void StaysInTheTopRightCornerWhenNothingIsThere() => Assert.Equal(new Area(1588, 978, 320, 60), Map().Place(Width, Height));

    public static readonly TheoryData<Area[], double, double> Corners = new()
    {
        { [new(1500, 950, 400, 60)], 1588, 12 },
        { [new(1500, 0, 400, 80)], 1588, 978 },
        { [new(1500, 950, 400, 60), new(1500, 0, 400, 80)], 12, 978 },
    };

    [Theory, MemberData(nameof(Corners))]
    public void MovesToAnotherCornerWhenThereIsTextInOne(Area[] texts, double x, double y) => Assert.Equal(new Area(x, y, Width, Height), Map(texts).Place(Width, Height));

    /// <summary>Os quatro cantos com texto e um vão no meio.</summary>
    [Fact] public void FindsAGapAwayFromTheCorners()
    {
        var gap = new Area(700, 400, 400, 120);
        var place = Map(
            new(0, 0, 1920, gap.Y), new(0, gap.MaxY, 1920, 1050 - gap.MaxY),
            new(0, 0, gap.X, 1050), new(gap.MaxX, 0, 1920 - gap.MaxX, 1050)).Place(Width, Height);
        Assert.NotNull(place);
        Assert.True(gap.Contains(place.Value));
    }

    /// <summary>Muitas telas inventadas: ou não há lugar, ou o lugar não encosta em texto nenhum.</summary>
    [Fact] public void NeverCoversAText()
    {
        var random = new Random(7);
        double Between(double least, double most) => least + random.NextDouble() * (most - least);
        var found = 0;
        for (var round = 0; round < 300; round++)
        {
            var texts = Enumerable.Range(0, random.Next(5, 161)).Select(_ => new Area(Between(-50, 1900), Between(-20, 1040), Between(10, 500), Between(8, 40))).ToArray();
            if (Map(texts).Place(Width, Height) is not { } place) continue;
            found++;
            Assert.True(Screen.Contains(place));
            Assert.DoesNotContain(texts, text => text.Intersects(place));
        }
        Assert.True(found > 100);
    }

    [Fact] public void HasNoPlaceWhenTheScreenIsFullOfText()
    {
        var everywhere = Map(Screen);
        Assert.Null(everywhere.Place(Width, Height));
        Assert.True(Screen.Contains(everywhere.LeastCovered(Width, Height)));
    }

    /// <summary>Uma pergunta aparece de qualquer jeito, e então cobre o mínimo.</summary>
    [Fact] public void AQuestionCoversAsLittleAsPossible() => Assert.Equal(1038, Map(new Area(0, 0, 1920, 1000)).LeastCovered(320, 100).MaxY);

    /// <summary>O texto de uma janela de trás, coberto pela da frente, não aparece na tela.</summary>
    [Fact] public void IgnoresTextHiddenBehindAnotherWindow()
    {
        var corner = new Area(1400, 800, 520, 250);
        TextLayer behind = new(Screen, [corner.Inset(40)]), front = new(corner, []);
        Assert.Equal(new Area(1588, 978, Width, Height), new TextMap(Screen, [front, behind]).Place(Width, Height));
        Assert.Equal(new Area(1588, 12, Width, Height), new TextMap(Screen, [behind, front]).Place(Width, Height));
    }

    /// <summary>A legenda não pula de lugar enquanto o dela continua livre.</summary>
    [Fact] public void StaysWhereItIsWhileThatPlaceIsFree()
    {
        var now = new Area(800, 500, 200, 60);
        Assert.True(Map().IsFree(now));
        Assert.False(Map(new Area(900, 520, 30, 10)).IsFree(now));
        Assert.False(Map().IsFree(new(1800, 500, 200, 60)));
    }

    [Fact] public void WorksOnASecondScreen()
    {
        var second = new Area(-1440, 200, 1440, 900);
        var place = new TextMap(second, []).Place(Width, Height);
        Assert.NotNull(place);
        Assert.True(second.Contains(place.Value));
    }
}
