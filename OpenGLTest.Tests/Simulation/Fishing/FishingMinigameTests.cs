using System;
using VoxelEngine.Simulation.Fishing;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fishing;

/// <summary>The reel minigame's rules.</summary>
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
    public void KeepingTheMarkerInTheZoneLandsTheFish()
    {
        var game = new FishingMinigame(SmallFish, new Random(4));

        Steer(game, 0f, FishingConfig.CatchSeconds * 3f);

        Assert.Equal(FishingOutcome.Caught, game.Outcome);
        Assert.Equal(1f, game.Progress);
    }
}
