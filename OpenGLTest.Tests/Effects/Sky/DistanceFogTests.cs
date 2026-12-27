using VoxelEngine.Effects.Sky;
using Xunit;

namespace VoxelEngine.Tests.Effects.Sky;

/// <summary>The distance fog's two ramps (<see cref="DistanceFog"/>).</summary>
public sealed class DistanceFogTests
{
    [Theory]
    [InlineData(1f)]
    [InlineData(4f)]
    public void TheFogOnlyGrowsWithDistanceAndHidesTheLastTerrainWhateverTheFarDistance(float scale)
    {
        const float near = 200f, haze = 1800f;
        var far = haze * scale;
        Assert.Equal(0f, DistanceFog.Amount(near, near, far, haze));
        var last = 0f;
        for (var d = near; d <= far; d += 50f)
        {
            var amount = DistanceFog.Amount(d, near, far, haze);
            Assert.True(amount >= last);
            last = amount;
        }
        Assert.Equal(1f, DistanceFog.Amount(far, near, far, haze));
    }

    [Fact]
    public void AFartherFarDistanceClearsTheAirWithoutLosingTheHaze()
    {
        const float near = 200f, haze = 1800f, at = 1500f;
        var shortest = DistanceFog.Amount(at, near, haze, haze);
        var farther = DistanceFog.Amount(at, near, haze * 4f, haze);
        Assert.InRange(farther, shortest * LightingConfig.FogHazeShare, shortest);
    }
}
