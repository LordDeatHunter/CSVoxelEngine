using VoxelEngine.Map;
using Xunit;

namespace VoxelEngine.Tests.Map;

/// <summary>The minimap's layer change: when the new layer's circle starts, how it grows, and what a second change, a cut
/// and the first layer do.</summary>
public sealed class MapRevealTests
{
    private const float Step = 1f / 60f;
    private static readonly MapLayer Cave = MapLayer.CaveAt(-40f);
    private static readonly MapLayer Deeper = MapLayer.CaveAt(-60f);

    private static MapReveal On(MapLayer layer)
    {
        var reveal = new MapReveal();
        reveal.Update(layer, 0f, tilesReady: false, cut: false);
        return reveal;
    }

    private static void Run(MapReveal reveal, MapLayer layer, float seconds, bool ready = true)
    {
        for (var t = 0f; t < seconds; t += Step)
            reveal.Update(layer, Step, ready, cut: false);
    }

    [Fact]
    public void TheFirstLayerShowsWholeAtOnce()
    {
        var reveal = On(Cave);
        Assert.Equal(1, reveal.Count);
        Assert.Equal(1f, reveal.ShareOf(0));
        Assert.Equal(Cave, reveal.ShownLayer);
    }

    [Fact]
    public void ANewLayerGrowsOverTheOldOneAndThenStandsAlone()
    {
        var reveal = On(MapLayer.Surface);
        var surface = reveal.CurrentId;
        reveal.Update(Cave, Step, tilesReady: true, cut: false);
        var cave = reveal.CurrentId;
        Assert.NotEqual(surface, cave);

        var last = 0f;
        var elapsed = 0f;
        while (reveal.Count > 1)
        {
            Assert.Equal(surface, reveal.IdOf(0));
            var share = reveal.ShareOf(1);
            Assert.InRange(share, last, 1f);
            last = share;
            reveal.Update(Cave, Step, tilesReady: true, cut: false);
            elapsed += Step;
            Assert.True(elapsed < MapConfig.RevealSeconds + 2f * Step, "the circle never filled the map");
        }
        Assert.True(last > 0.9f, $"the circle jumped from {last} to the end");
        Assert.Equal(cave, reveal.CurrentId);
        Assert.False(reveal.Holds(surface));
    }

    [Fact]
    public void TheCircleWaitsForTheTilesNearThePlayerButNotForever()
    {
        var reveal = On(MapLayer.Surface);
        Run(reveal, Cave, MapConfig.RevealMaxWaitSeconds * 0.5f, ready: false);
        Assert.Equal(0f, reveal.ShareOf(1));
        // The mobs on the map change with the picture, not before it
        Assert.Equal(MapLayer.Surface, reveal.ShownLayer);

        reveal.Update(Cave, Step, tilesReady: true, cut: false);
        reveal.Update(Cave, Step, tilesReady: false, cut: false);
        Assert.True(reveal.ShareOf(1) > 0f);
        Assert.Equal(Cave, reveal.ShownLayer);

        var starved = On(MapLayer.Surface);
        Run(starved, Cave, MapConfig.RevealMaxWaitSeconds + 3f * Step, ready: false);
        Assert.True(starved.ShareOf(1) > 0f);
    }

    [Fact]
    public void AChangeMidwayStartsAtTheCenterWhileTheCircleUnderItGrowsOn()
    {
        var reveal = On(MapLayer.Surface);
        Run(reveal, Cave, MapConfig.RevealSeconds * 0.5f);
        var surface = reveal.IdOf(0);
        var cave = reveal.IdOf(1);
        var grown = reveal.ShareOf(1);

        reveal.Update(Deeper, Step, tilesReady: true, cut: false);
        Assert.Equal((surface, cave), (reveal.IdOf(0), reveal.IdOf(1)));
        Assert.True(reveal.ShareOf(1) >= grown);
        Assert.Equal(0f, reveal.ShareOf(2));

        // The first circle fills the map and drops the surface; the second is still on its way over it
        Run(reveal, Deeper, MapConfig.RevealSeconds * 0.6f);
        Assert.Equal(2, reveal.Count);
        Assert.Equal(cave, reveal.IdOf(0));
        Run(reveal, Deeper, MapConfig.RevealSeconds);
        Assert.Equal(1, reveal.Count);
        Assert.Equal(Deeper, reveal.ShownLayer);
    }

    [Fact]
    public void ALayerThatNeverOpenedLeavesNoTrace()
    {
        var reveal = On(MapLayer.Surface);
        var surface = reveal.CurrentId;
        reveal.Update(Cave, Step, tilesReady: false, cut: false);
        reveal.Update(Deeper, Step, tilesReady: false, cut: false);
        Assert.Equal(2, reveal.Count);

        reveal.Update(MapLayer.Surface, Step, tilesReady: false, cut: false);
        Assert.Equal(1, reveal.Count);
        Assert.Equal(surface, reveal.CurrentId);
    }

    /// <summary>A long fall changes the slice faster than a circle grows, or than its tiles are scanned.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFallThroughManySlicesKeepsOpeningNewOnesAndEndsOnTheLast(bool ready)
    {
        var reveal = On(MapLayer.Surface);
        var opened = 0;
        var layer = MapLayer.Surface;
        for (var i = 0; i < 60; i++)
        {
            layer = MapLayer.CaveAt(-20f - i * MapConfig.CaveSliceStep);
            var shown = reveal.ShownLayer;
            reveal.Update(layer, Step * 3f, ready, cut: false);
            if (reveal.ShownLayer != shown) opened++;
            Assert.InRange(reveal.Count, 1, MapReveal.MaxPictures);
            for (var p = 2; p < reveal.Count; p++)
                Assert.True(reveal.ShareOf(p) <= reveal.ShareOf(p - 1));
        }
        Assert.True(opened > 1, "the map stood still through the whole fall");

        Run(reveal, layer, MapConfig.RevealMaxWaitSeconds + MapConfig.RevealSeconds + 3f * Step, ready);
        Assert.Equal(1, reveal.Count);
        Assert.Equal(layer, reveal.ShownLayer);
    }

    [Fact]
    public void ACutShowsTheNewLayerAtOnceEvenMidway()
    {
        var reveal = On(MapLayer.Surface);
        reveal.Update(Cave, Step, tilesReady: true, cut: true);
        Assert.Equal(1, reveal.Count);
        Assert.Equal(Cave, reveal.ShownLayer);

        Run(reveal, Deeper, MapConfig.RevealSeconds * 0.5f);
        Assert.Equal(2, reveal.Count);
        reveal.Finish();
        Assert.Equal(1, reveal.Count);
        Assert.Equal(1f, reveal.ShareOf(0));
        Assert.Equal(Deeper, reveal.ShownLayer);
    }
}
