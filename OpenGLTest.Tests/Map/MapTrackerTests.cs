using System.Linq;
using System.Numerics;
using VoxelEngine.Map;
using Xunit;

namespace VoxelEngine.Tests.Map;

[Collection("Map scanner")]
public sealed class MapTrackerTests
{
    private readonly ushort _stone;
    private readonly ushort _dirt;

    public MapTrackerTests()
    {
        TestContent.EnsureLoaded();
        _stone = ContentRegistry.RequireBlock("stone").Id;
        _dirt = ContentRegistry.RequireBlock("dirt").Id;
    }

    // Flat stone ground at y 0..10 over chunk columns -1..1, all of it loaded, the player standing on it
    private FakeMapCells Ground()
    {
        var cells = new FakeMapCells();
        for (var cx = -1; cx <= 1; cx++)
        for (var cz = -1; cz <= 1; cz++)
        for (var cy = -1; cy <= 12; cy++)
            cells.Load(cx, cy, cz);
        for (var x = -16; x < 32; x++)
        for (var z = -16; z < 32; z++)
            cells.Column(x, z, 0, 10, _stone);
        return cells;
    }

    private static readonly Vector3 Eye = new(8.5f, 12.6f, 8.5f);

    // Enough updates to scan every column the tracker queued around the player
    private static void Settle(MapTracker tracker)
    {
        const int r = MapConfig.ScanRadiusChunks;
        var updates = (2 * r + 1) * (2 * r + 1) / MapConfig.TilesPerFrame + 1;
        for (var i = 0; i < updates; i++)
            tracker.Update(Eye, 0.016f);
    }

    [Fact]
    public void EveryLoadedColumnAroundThePlayerGetsATileAndNoOtherDoes()
    {
        var tracker = new MapTracker(Ground());
        Settle(tracker);

        for (var cx = -1; cx <= 1; cx++)
        for (var cz = -1; cz <= 1; cz++)
            Assert.True(tracker.TryGetTile(cx, cz, out _), $"no tile at {cx}, {cz}");
        Assert.False(tracker.TryGetTile(2, 0, out _));
        Assert.Equal(9, tracker.TileCount);
    }

    [Fact]
    public void ARemeshedColumnIsRescannedAndShowsTheEdit()
    {
        var cells = Ground();
        var tracker = new MapTracker(cells);
        Settle(tracker);
        tracker.TryGetTile(1, 0, out var before);
        var texelBefore = before.Texels[MapTile.IndexOf(4, 5)];

        // A block placed on the ground in chunk column (1, 0): its chunk remeshes, which marks the column
        cells.Set(16 + 4, 11, 5, _dirt);
        tracker.MarkChunkDirty(1, 0, 0);
        tracker.Update(Eye, 0.016f);

        var changed = Assert.Single(tracker.Changed);
        Assert.Equal((1, 0), (changed.ChunkX, changed.ChunkZ));
        tracker.TryGetTile(1, 0, out var after);
        Assert.NotEqual(texelBefore, after.Texels[MapTile.IndexOf(4, 5)]);
        Assert.Equal(11, after.Heights[MapTile.IndexOf(4, 5)]);
    }

    [Fact]
    public void ARescanThatFindsNothingKeepsTheExploredTile()
    {
        var cells = Ground();
        var tracker = new MapTracker(cells);
        Settle(tracker);
        tracker.TryGetTile(1, 1, out var explored);
        var texels = explored.Texels.ToArray();

        for (var cy = -1; cy <= 12; cy++) cells.Unload(1, cy, 1);
        tracker.MarkChunkDirty(1, 0, 1);
        tracker.Update(Eye, 0.016f);

        Assert.Empty(tracker.Changed);
        Assert.True(tracker.TryGetTile(1, 1, out var kept));
        Assert.Equal(texels, kept.Texels);
    }

    /// <summary>A streamed column meshes a dozen chunks and an edit may be deep underground: only a change the tile could
    /// show costs a rescan, and none it could show is missed.</summary>
    [Fact]
    public void AChangeDeeperThanTheTileLookedIsNotRescannedAndEveryOtherIs()
    {
        var cells = Ground();
        // Chunk column (0, 0) has a shaft down to chunk y -1, the others solid ground in chunk y 0
        for (var y = 0; y <= 10; y++) cells.Set(6, y, 6, BlockType.Air);
        cells.Set(6, -5, 6, _dirt);
        var tracker = new MapTracker(cells);
        Settle(tracker);

        int RescannedBy(int cx, int cy, int cz)
        {
            tracker.MarkChunkDirty(cx, cy, cz);
            tracker.Update(Eye, 0.016f);
            return tracker.Changed.Count;
        }

        Assert.Equal(0, RescannedBy(1, -1, 0));
        Assert.Equal(1, RescannedBy(1, 0, 0));
        Assert.Equal(1, RescannedBy(1, 3, 0));
        Assert.Equal(1, RescannedBy(0, -1, 0));
        Assert.Equal(0, RescannedBy(0, -2, 0));

        // A block missing at the surface now shows what lies below, so the tile looks deeper from then on
        cells.Column(16 + 4, 5, 0, 10, BlockType.Air);
        cells.Set(16 + 4, -5, 5, _dirt);
        Assert.Equal(1, RescannedBy(1, 0, 0));
        Assert.Equal(1, RescannedBy(1, -1, 0));
    }

    [Fact]
    public void ARoofOverTheEyeMeansTheCaveSliceAndOpenSkyTheSurface()
    {
        var cells = Ground();
        Assert.False(MapTracker.IsRoofed(cells, Eye));

        cells.Set(8, 20, 8, _stone);
        Assert.True(MapTracker.IsRoofed(cells, Eye));

        // A roof beyond the probe is open sky as far as the map is concerned
        cells.Set(8, 20, 8, BlockType.Air);
        cells.Set(8, (int)Eye.Y + MapConfig.RoofProbeCells + 2, 8, _stone);
        Assert.False(MapTracker.IsRoofed(cells, Eye));
    }

    [Fact]
    public void LeavingACaveSliceDropsItsTilesButKeepsTheSurfaceOnes()
    {
        var cells = Ground();
        var tracker = new MapTracker(cells);
        Settle(tracker);
        var surfaceTiles = tracker.TileCount;

        cells.Set(8, 20, 8, _stone);
        tracker.Update(Eye, MapConfig.LayerSwitchSeconds * 2f);
        Assert.Equal(MapLayerKind.Cave, tracker.Layer.Kind);
        Settle(tracker);
        Assert.True(tracker.TileCount > surfaceTiles);

        cells.Set(8, 20, 8, BlockType.Air);
        tracker.Update(Eye, MapConfig.LayerSwitchSeconds * 2f);
        Assert.Equal(MapLayerKind.Surface, tracker.Layer.Kind);
        Assert.Equal(surfaceTiles, tracker.TileCount);
    }

    // Steps of a frame until the eye's layer is the map's, at most the switch hold and a little
    private static void StepUntilLayerChanges(MapTracker tracker, Vector3 eye)
    {
        for (var t = 0f; t < MapConfig.LayerSwitchSeconds * 2f; t += 0.016f)
        {
            tracker.Update(eye, 0.016f);
            if (tracker.LayerChanged) return;
        }
        Assert.Fail("the layer never changed");
    }

    [Fact]
    public void GoingUnderARoofOpensTheCaveOverTheSurfaceOnceTheTilesNearThePlayerAreThere()
    {
        var cells = Ground();
        const int r = MapConfig.RevealReadyChunks;
        for (var cx = -r; cx <= r; cx++)
        for (var cz = -r; cz <= r; cz++)
        for (var cy = -1; cy <= 12; cy++)
            cells.Load(cx, cy, cz);
        var tracker = new MapTracker(cells);
        Settle(tracker);
        cells.Set(8, 20, 8, _stone);
        StepUntilLayerChanges(tracker, Eye);
        Assert.Equal(2, tracker.Reveal.Count);

        while (tracker.Reveal.ShownLayer.Kind == MapLayerKind.Surface)
            tracker.Update(Eye, 0.001f);
        for (var cx = -r; cx <= r; cx++)
        for (var cz = -r; cz <= r; cz++)
            if (cx * cx + cz * cz <= r * r)
                Assert.True(tracker.TryGetTile(cx, cz, out _), $"opened with no tile at {cx}, {cz}");
    }

    [Fact]
    public void AWorldOpenedInACaveATeleportAndAHiddenMapShowTheirLayerWithNoCircle()
    {
        var cells = Ground();
        cells.Set(8, 20, 8, _stone);
        var tracker = new MapTracker(cells);
        tracker.Update(Eye, 0f);
        Assert.Equal(MapLayerKind.Cave, tracker.Layer.Kind);
        Assert.Equal(1, tracker.Reveal.Count);

        // A slice change is at once, so a jump far off lands on it in the same step
        var far = Eye + new Vector3(MapConfig.RevealCutBlocks * 4f, WorldGenerationConfig.HellTopY - 40f, 0f);
        tracker.Update(far, 0.016f);
        Assert.True(tracker.LayerChanged);
        Assert.Equal(1, tracker.Reveal.Count);

        // The HUD was hidden while the player climbed
        tracker.Update(far + new Vector3(0f, MapConfig.CaveSliceStep * 2f, 0f), MapConfig.RevealCutSeconds * 3f);
        Assert.True(tracker.LayerChanged);
        Assert.Equal(1, tracker.Reveal.Count);
    }
}
