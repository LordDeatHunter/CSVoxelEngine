using VoxelEngine.Lod;
using Xunit;

namespace VoxelEngine.Tests.Lod;

/// <summary>What the far LOD gives up when the GPU has no memory left (<see cref="LodReach"/>).</summary>
public sealed class LodReachTests
{
    [Fact]
    public void AShortageThatLastsTakesTheWholeFarLandAndItComesBackAfterwards()
    {
        var reach = new LodReach();
        var farthest = 2048f;
        for (var step = 0; step < 100 && reach.Blocks > 0; step++)
        {
            var before = reach.Blocks;
            reach.Shorten(farthest);
            Assert.True(reach.Blocks < before && reach.Blocks < farthest);
            farthest = reach.Blocks;
            reach.Advance(1);
        }
        Assert.Equal(0, reach.Blocks);

        for (var second = 0; second < 3600 && !float.IsPositiveInfinity(reach.Blocks); second++) reach.Advance(1);
        Assert.True(float.IsPositiveInfinity(reach.Blocks));
    }

    [Fact]
    public void ShortagesInOneFrameCountOnce()
    {
        var reach = new LodReach();
        reach.Shorten(2048);
        var once = reach.Blocks;
        reach.Shorten(2048);
        Assert.Equal(once, reach.Blocks);
    }
}
