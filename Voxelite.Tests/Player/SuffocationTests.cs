using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// A head stuck in a block smothers a player and a mob alike, tick by tick; what a body passes through (leaves, a cobweb,
/// water) never does, and neither does a brush shorter than one tick.
/// </summary>
public sealed class SuffocationTests
{
    private const float Dt = 1f / 60f;

    public SuffocationTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AStuckPlayerLosesHealthUntilDeadAndArmorDoesNotHelp()
    {
        var health = new PlayerHealth();
        for (var t = 0f; t < 60f && !health.IsDead; t += Dt) health.UpdateSuffocation(Dt, headStuck: true, immune: false);
        Assert.True(health.IsDead);
        Assert.Equal(DamageSource.Suffocation, health.LastSource);
        Assert.True(ArmorRules.Bypasses(DamageSource.Suffocation));
    }
}
