using VoxelEngine.Rendering;
using Xunit;

namespace VoxelEngine.Tests.Rendering;

/// <summary>
/// <see cref="WaterSight"/>, the rules behind the water mirror's pixel gate: water counts as visible
/// until a query says otherwise, the latest answer of the current epoch wins, and a frame without near
/// water starts a new epoch, so an answer issued before it can never hide the water after it.
/// </summary>
public sealed class WaterSightTests
{
    [Fact]
    public void WaterCountsAsVisibleUntilAQueryLands()
    {
        var sight = new WaterSight();
        Assert.True(sight.MayBeVisible);

        sight.NoNearWater();
        Assert.True(sight.MayBeVisible);
    }

    [Fact]
    public void TheLatestAnswerOfTheEpochWins()
    {
        var sight = new WaterSight();
        var epoch = sight.Epoch;

        sight.Landed(epoch, anyPassed: false);
        Assert.False(sight.MayBeVisible);
        sight.Landed(epoch, anyPassed: true);
        Assert.True(sight.MayBeVisible);
        sight.Landed(epoch, anyPassed: false);
        Assert.False(sight.MayBeVisible);
    }

    [Fact]
    public void AFrameWithoutNearWaterForgetsTheAnswerAndIgnoresQueriesIssuedBeforeIt()
    {
        var sight = new WaterSight();
        var before = sight.Epoch;
        sight.Landed(before, anyPassed: false);

        sight.NoNearWater();
        Assert.True(sight.MayBeVisible);

        // A query still in flight across the gap comes back saying nothing showed
        sight.Landed(before, anyPassed: false);
        Assert.True(sight.MayBeVisible);

        // One issued after the gap counts
        sight.Landed(sight.Epoch, anyPassed: false);
        Assert.False(sight.MayBeVisible);
    }
}
