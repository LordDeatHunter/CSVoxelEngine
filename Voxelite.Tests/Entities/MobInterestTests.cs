using VoxelEngine.Entities;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>Taking and losing interest (<see cref="MobInterest"/>, <see cref="Mob.PickTarget"/>).</summary>
public sealed class MobInterestTests
{
    public MobInterestTests() => TestContent.EnsureLoaded();

    [Fact]
    public void OnlyALongIdleFarFromEveryTargetDespawns()
    {
        var far = MobConfig.MobIdleDespawnMinDistanceBlocks + 1f;
        var near = MobConfig.MobIdleDespawnMinDistanceBlocks - 1f;
        var long_ = MobConfig.MobIdleDespawnSeconds + 0.1f;
        var short_ = MobConfig.MobIdleDespawnSeconds - 0.1f;
        Assert.True(MobInterest.ShouldIdleDespawn(long_, far * far));
        Assert.False(MobInterest.ShouldIdleDespawn(short_, far * far));
        Assert.False(MobInterest.ShouldIdleDespawn(long_, near * near));
    }
}
