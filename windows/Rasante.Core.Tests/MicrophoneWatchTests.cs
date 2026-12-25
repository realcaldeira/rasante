using Move = Rasante.Core.MicrophoneWatch.Move;

namespace Rasante.Core.Tests;

public class MicrophoneWatchTests
{
    /// <summary>Um microfone aberto no instante zero e já mandando som.</summary>
    private static MicrophoneWatch Hearing()
    {
        var watch = new MicrophoneWatch();
        Assert.Equal(Move.Open, watch.Connected("fone", TimeSpan.Zero));
        watch.Sound(TimeSpan.Zero);
        return watch;
    }

    /// <summary>Foi o que travou o app: o fone Bluetooth muda de modo ao ser aberto, e cada aviso abria tudo de novo, 71 vezes em 50 s.</summary>
    [Fact] public void OpensOnceHoweverManyTimesTheSystemReportsTheSameDevice()
    {
        var watch = Hearing();
        for (var notice = 1; notice <= 71; notice++)
        {
            var time = Milliseconds(700 * notice);
            watch.Sound(time);
            Assert.Null(watch.Connected("fone", time));
            Assert.Null(watch.Next(time));
        }
    }

    [Fact] public void FollowsThePersonToAnotherMicrophone() => Assert.Equal(Move.Open, Hearing().Connected("mesa", Seconds(5)));

    [Fact] public void WaitsWithoutAMicrophoneAndStartsWhenOneArrives()
    {
        var watch = new MicrophoneWatch();
        Assert.Equal(Move.Close, watch.Connected(null, TimeSpan.Zero));
        Assert.Null(watch.Connected(null, Seconds(1)));
        Assert.Null(watch.Next(Seconds(60)));
        Assert.Equal(Move.Open, watch.Connected("fone", Seconds(61)));
    }

    [Fact] public void ClosesWhenTheMicrophoneLeaves()
    {
        var watch = Hearing();
        Assert.Equal(Move.Close, watch.Connected(null, Seconds(5)));
        Assert.Null(watch.Next(Seconds(60)));
    }

    /// <summary>O fone Bluetooth leva até uns segundos para mandar o primeiro som.</summary>
    [Fact] public void GivesASlowHeadsetTimeToWakeUp()
    {
        var watch = new MicrophoneWatch();
        watch.Connected("fone", TimeSpan.Zero);
        Assert.Null(watch.Next(Seconds(3)));
        Assert.Equal(Move.Open, watch.Next(Seconds(5)));
    }

    [Fact] public void ReopensAMicrophoneThatWentQuiet()
    {
        var watch = Hearing();
        watch.Sound(Seconds(10));
        Assert.Null(watch.Next(Seconds(11)));
        Assert.Equal(Move.Open, watch.Next(Seconds(13)));
    }

    [Fact] public void GivesUpAfterThreeTries()
    {
        var watch = new MicrophoneWatch();
        var moves = new List<Move?> { watch.Connected("fone", TimeSpan.Zero) };
        for (var second = 1; second <= 30; second++) moves.Add(watch.Next(Seconds(second)));
        Assert.Equal([Move.Open, Move.Open, Move.Open, Move.GiveUp], moves.OfType<Move>());
    }

    /// <summary>Uma ligação no celular emudece o fone por minutos. Quando ela acaba, ninguém deveria precisar religar a escuta.</summary>
    [Fact] public void KeepsTryingNowAndThenAfterGivingUp()
    {
        var watch = new MicrophoneWatch();
        watch.Connected("fone", TimeSpan.Zero);
        var retries = Enumerable.Range(1, 600).Where(second => watch.Next(Seconds(second)) == Move.Retry).ToArray();
        Assert.True(retries.Length >= 15);
        Assert.All(retries.Zip(retries.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 30));
        watch.Sound(Seconds(601));
        Assert.Null(watch.Next(Seconds(602)));
    }

    [Fact] public void SoundThatComesBackRestoresAllTheTries()
    {
        var watch = new MicrophoneWatch();
        watch.Connected("fone", TimeSpan.Zero);
        Assert.Equal(Move.Open, watch.Next(Seconds(5)));
        watch.Sound(Seconds(6));
        var moves = Enumerable.Range(7, 24).Select(second => watch.Next(Seconds(second))).OfType<Move>().ToArray();
        Assert.Equal([Move.Open, Move.Open, Move.GiveUp], moves);
    }

    [Fact] public void TriesAgainWhenAnotherMicrophoneArrivesAfterGivingUp()
    {
        var watch = new MicrophoneWatch();
        watch.Connected("fone", TimeSpan.Zero);
        for (var second = 1; second <= 60; second++) watch.Next(Seconds(second));
        Assert.Equal(Move.Open, watch.Connected("mesa", Seconds(61)));
    }
}
