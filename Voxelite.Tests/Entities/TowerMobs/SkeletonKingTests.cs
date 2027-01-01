using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.TowerMobs;

/// <summary>The Skeleton King's own rules, driven headless.</summary>
public sealed class SkeletonKingTests
{
    public SkeletonKingTests() => TestContent.EnsureLoaded();

    private static EntityType Type => EntityRegistry.Require(SkeletonKing.EntityName);

    private static readonly Vector3 HomeFeet = new(8.5f, 1f, 8.5f);

    private static SkeletonKingHome Home => new((3, 4), HomeFeet, 6f);

    private static Vector3 CenterAt(Vector3 feet) => feet + new Vector3(0f, MobConfig.SkeletonKingHeight * 0.5f, 0f);

    [Fact]
    public void EnforceLeashPutsBackAKingThatFellOrWasKnockedFar()
    {
        var home = new SkeletonKing(Type, CenterAt(HomeFeet), Home, spawnIn: false);
        Assert.False(home.EnforceLeash());
        Assert.Equal(CenterAt(HomeFeet), home.Position);

        var fallen = new SkeletonKing(Type,
            CenterAt(HomeFeet - new Vector3(0f, MobConfig.SkeletonKingLeashDropBlocks * 2f, 0f)), Home, spawnIn: false);
        Assert.True(fallen.EnforceLeash());
        Assert.Equal(CenterAt(HomeFeet), fallen.Position);
        Assert.Equal(Vector3.Zero, fallen.Velocity);

        var knocked = new SkeletonKing(Type,
            CenterAt(HomeFeet + new Vector3(Home.LeashRadius + MobConfig.SkeletonKingLeashMarginBlocks * 2f, 0f, 0f)),
            Home, spawnIn: false);
        Assert.True(knocked.EnforceLeash());
        Assert.Equal(CenterAt(HomeFeet), knocked.Position);
    }
}
