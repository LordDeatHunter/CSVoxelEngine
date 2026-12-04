using System;
using System.IO;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Fishing;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fishing;

/// <summary>
/// The reel minigame's rules: the marker leaving the bar snaps the line, staying out of the zone past the limit lets the
/// fish go, keeping it in the zone lands it, the outside timer drains back inside, a bigger fish pulls harder, and the bar
/// a client is sent survives the wire.
/// </summary>
public sealed class FishingMinigameTests
{
    private const float Dt = 1f / 60f;
    private static readonly float SmallFish = FishingMinigame.PullOf(0.3f);

    // Steers the marker toward target with the buttons, as a player would, for up to seconds
    private static void Steer(FishingMinigame game, float target, float seconds)
    {
        for (var t = 0f; t < seconds && game.Outcome == FishingOutcome.Playing; t += Dt)
            game.Step(Dt, left: game.Marker > target, right: game.Marker < target);
    }

    [Fact]
    public void TheMarkerStartsInTheMiddleOfTheZone()
    {
        var game = new FishingMinigame(SmallFish, new Random(1));

        Assert.Equal(0f, game.Marker);
        Assert.True(game.InZone);
        Assert.Equal(FishingOutcome.Playing, game.Outcome);
    }

    [Fact]
    public void PushingTheMarkerOffTheBarSnapsTheLine()
    {
        var game = new FishingMinigame(SmallFish, new Random(2));

        for (var t = 0f; t < 10f && game.Outcome == FishingOutcome.Playing; t += Dt)
            game.Step(Dt, left: false, right: true);

        Assert.Equal(FishingOutcome.Snapped, game.Outcome);
        Assert.True(game.Marker > 1f);
    }

    [Fact]
    public void StayingOutsideTheZoneTooLongLetsTheFishGo()
    {
        var game = new FishingMinigame(SmallFish, new Random(3));
        var between = (FishingConfig.ZoneHalfWidth + 1f) / 2f;

        Steer(game, between, FishingConfig.OutsideLimitSeconds * 4f);

        Assert.Equal(FishingOutcome.Escaped, game.Outcome);
        Assert.InRange(MathF.Abs(game.Marker), FishingConfig.ZoneHalfWidth, 1f);
        Assert.True(game.OutsideSeconds >= FishingConfig.OutsideLimitSeconds);
        Assert.True(game.Progress < 1f);
    }

    [Fact]
    public void KeepingTheMarkerInTheZoneLandsTheFish()
    {
        var game = new FishingMinigame(SmallFish, new Random(4));

        Steer(game, 0f, FishingConfig.CatchSeconds * 3f);

        Assert.Equal(FishingOutcome.Caught, game.Outcome);
        Assert.Equal(1f, game.Progress);
    }

    [Fact]
    public void TheOutsideTimerDrainsBackWhileTheMarkerIsInTheZone()
    {
        var game = new FishingMinigame(SmallFish, new Random(5));
        Steer(game, (FishingConfig.ZoneHalfWidth + 1f) / 2f, FishingConfig.OutsideLimitSeconds * 0.6f);
        var outside = game.OutsideSeconds;
        Assert.True(outside > 0f);

        Steer(game, 0f, FishingConfig.OutsideLimitSeconds);

        Assert.Equal(FishingOutcome.Playing, game.Outcome);
        Assert.True(game.OutsideSeconds < outside);
    }

    [Fact]
    public void AnEndedGameNoLongerMoves()
    {
        var game = new FishingMinigame(SmallFish, new Random(6));
        for (var t = 0f; t < 10f && game.Outcome == FishingOutcome.Playing; t += Dt)
            game.Step(Dt, left: true, right: false);
        var marker = game.Marker;

        game.Step(Dt, left: false, right: true);

        Assert.Equal(FishingOutcome.Snapped, game.Outcome);
        Assert.Equal(marker, game.Marker);
    }

    [Fact]
    public void ABiggerFishPullsHarderAndDragsTheMarkerFurther()
    {
        Assert.True(FishingMinigame.PullOf(1f) > FishingMinigame.PullOf(0.3f));

        var small = new FishingMinigame(FishingMinigame.PullOf(0.3f), new Random(7));
        var big = new FishingMinigame(FishingMinigame.PullOf(1f), new Random(7));
        for (var t = 0f; t < 0.3f; t += Dt)
        {
            small.Step(Dt, false, false);
            big.Step(Dt, false, false);
        }

        Assert.True(MathF.Abs(big.Marker) > MathF.Abs(small.Marker));
    }

    [Fact]
    public void ThePullStartsTowardEitherEnd()
    {
        var sides = new bool[2];
        for (var seed = 0; seed < 32; seed++)
            sides[new FishingMinigame(SmallFish, new Random(seed)).PullSide > 0 ? 1 : 0] = true;

        Assert.True(sides[0] && sides[1], "every game pulled the same way");
    }

    [Fact]
    public void TheBarSurvivesTheWireAndNoneReadsAsNone()
    {
        var sent = new FishingBarState(-0.4f, 0.25f, 0.6f, -1, FishingOutcome.Playing);
        using var writer = new PacketWriter(NetMessage.FishingState);
        FishingBarState.WriteNet(writer, sent);
        FishingBarState.WriteNet(writer, null);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.FishingState, reader.Message);

        Assert.Equal(sent, FishingBarState.ReadNet(reader));
        Assert.Null(FishingBarState.ReadNet(reader));
    }

    [Fact]
    public void ABarThatIsNotANumberIsABadFrame()
    {
        using var writer = new PacketWriter(NetMessage.FishingState);
        FishingBarState.WriteNet(writer, new FishingBarState(float.NaN, 0f, 0f, 1, FishingOutcome.Playing));
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.FishingState, reader.Message);

        Assert.Throws<InvalidDataException>(() => FishingBarState.ReadNet(reader));
    }
}
