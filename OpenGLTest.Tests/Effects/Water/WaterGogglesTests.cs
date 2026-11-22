using System.Linq;
using System.Numerics;
using VoxelEngine.Effects.Water;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Effects.Water;

/// <summary>The rules of clear water sight: it only ever clears the view, and only for its wearer.</summary>
public sealed class WaterGogglesTests
{
    [Fact]
    public void AnEyeWithoutTheAbilityKeepsItsFogExactly()
    {
        var dim = DeepWaterFog.Dim(30f);
        Assert.Equal(96f, WaterGoggles.FogFar(96f, false));
        Assert.Equal(dim, WaterGoggles.Dim(dim, false));
    }

    [Fact]
    public void WornTheFogReachesFurtherAndTheDeepDarkensLessAtEveryDepth()
    {
        Assert.True(WaterGoggles.FogFar(96f, true) > 96f);
        Assert.Equal(Vector3.Zero, WaterGoggles.Dim(DeepWaterFog.Dim(0f), true));
        foreach (var depth in new[] { 1f, 8f, 30f, 120f })
        {
            var bare = DeepWaterFog.Dim(depth);
            var worn = WaterGoggles.Dim(bare, true);
            Assert.True(worn.X < bare.X && worn.Y < bare.Y && worn.Z < bare.Z);
            Assert.True(worn.X >= 0f && worn.Y >= 0f && worn.Z >= 0f);
        }
    }

    [Fact]
    public void TheGogglesItemGrantsClearWaterSight()
    {
        TestContent.EnsureLoaded();
        var goggles = Assert.Single(ItemRegistry.All.OfType<GearItem>(), g => g.SourceName == "goggles");
        Assert.True(goggles.Info.Abilities.HasFlag(GearAbility.ClearWaterSight));
    }
}
