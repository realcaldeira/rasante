namespace Rasante.Core.Tests;

public class GlideTests
{
    [Fact] public void TheCurveStartsAndEndsWhereItShould()
    {
        Place start = new(100, 500), end = new(900, 500);
        foreach (var (from, to) in new[] { (start, end), (end, start) })
        {
            var curve = Glide.Curve(from, to);
            Assert.Equal(15, curve.Length);
            Assert.Equal((from, to), (curve[0], curve[^1]));
            // Sobe, para qualquer lado, sem ir longe.
            Assert.True(curve[7].Y < 440);
            Assert.All(curve, place => Assert.InRange(place.Y, 429, 500));
        }
        Assert.Equal([start, start], Glide.Curve(start, start));
        // Numa tela com zoom, ela sobe na mesma medida.
        Assert.True(Glide.Curve(start, end, scale: 2)[7].Y < 400);
    }

    [Fact] public void WalksThePathByItsLength()
    {
        Place[] path = [new(0, 0), new(10, 0), new(10, 30)];
        Assert.Equal(path[0], Glide.Along(path, 0));
        Assert.Equal(path[1], Glide.Along(path, 0.25));
        Assert.Equal(new(10, 10), Glide.Along(path, 0.5));
        Assert.Equal(path[2], Glide.Along(path, 1));
        Assert.Equal(path[1], Glide.Along([path[1], path[1]], 0.5));
    }

    [Fact] public void SlowsDownOnArrival()
    {
        Assert.Equal((0, 1, 1), (Glide.Pace(0), Glide.Pace(1), Glide.Pace(2)));
        Assert.True(Glide.Pace(0.5) > 0.8);
    }
}
