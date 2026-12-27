using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Data;
using VoxelEngine.Lod;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Lod.Distant;
using VoxelEngine.Player;
using VoxelEngine.Settings;
using Xunit;
using static VoxelEngine.Tests.Support.LodTestRegions;

namespace VoxelEngine.Tests.Lod.Distant;

/// <summary>
/// The outermost far-LOD ring, a chunk a block: its tiles hold the world's chunks as the finer rings' cells halve on to,
/// survive the disk and take edits over; a region waits for its tile and builds once it is made; and it draws only where
/// no finer region does and never near the camera.
/// </summary>
public sealed class DistantRingTests
{
    private const int Distant = LodRegion.DistantLevel;
    private static readonly int RegionBlocks = LodRegion.Levels[Distant].RegionBlocks;

    public DistantRingTests() => TestContent.EnsureLoaded();

    // A floor with a tower of basalt far taller than a chunk in chunk column (3, 5)
    private static TestWorldSource TowerWorld()
    {
        using var document = JsonDocument.Parse("""
            {
              "floor": { "top": 0, "thickness": 4 },
              "shapes": [ { "shape": "box", "block": "basalt", "min": [48, 1, 80], "max": [63, 100, 95] } ]
            }
            """);
        return new TestWorldSource(TestWorldLayout.Parse(document.RootElement));
    }

    private static (DistantTileStore Tiles, LodCellStore Cells, DistantScanner Scanner) Scanner(string? folder = null)
    {
        var chunks = new ChunkManager(null!) { WorldSource = TowerWorld() };
        var focus = new StreamingFocus();
        focus.SetEye(Vector3.Zero);
        var tiles = new DistantTileStore(folder);
        var cells = new LodCellStore();
        var near = new LodFarScanner(cells, chunks, focus, () => true);
        return (tiles, cells, new DistantScanner(tiles, cells, new LodColumnReader(chunks), focus, () => true, near) { Radius = 4 });
    }

    private static void AssertSame(DistantTile expected, DistantTile actual)
    {
        for (var i = 0; i < DistantTile.Columns * DistantTile.Columns; i++)
        {
            Assert.Equal(expected.Floor(i), actual.Floor(i));
            Assert.Equal(expected.CellsOf(i).ToArray(), actual.CellsOf(i).ToArray());
        }
    }

    [Fact]
    public void ATallTowerStandsInTheTileAsHighAsItIsAndComesBackFromDisk()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lod-far-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (tiles, _, scanner) = Scanner(folder);
            scanner.Request(0, 0);
            Assert.True(scanner.MakeNext());
            Assert.True(tiles.TryGet(0, 0, out var tile));

            var tower = tile.CellsOf(3 * DistantTile.Columns + 5).ToArray();
            Assert.Equal(100 / Chunk.Size, tower[^1].Cy);
            Assert.Equal(Id("basalt"), tower[^1].Id);
            Assert.True(tile.CellsOf(20 * DistantTile.Columns + 20).ToArray().All(c => c.Cy <= 0), "bare floor grew something");

            Assert.True(new DistantTileStore(folder).TryGet(0, 0, out var read));
            AssertSame(tile, read);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ARecordedColumnReplacesItsCellsAndAnUnchangedOneLeavesTheTileAlone()
    {
        var (tiles, _, scanner) = Scanner();
        scanner.Request(0, 0);
        scanner.MakeNext();
        Assert.True(tiles.TryGet(0, 0, out var tile));

        var ash = LodChunkCells.FromBlocks(ChunkBlocks.Uniform(Id("ash")));
        var built = tile.With(new Dictionary<int, LodColumnRecord> { [7] = new(0, 7, 0, [ash, null, ash]) });
        Assert.Equal([0, 2], built.CellsOf(7).ToArray().Select(c => (int)c.Cy));
        Assert.Equal(tile.CellsOf(8).ToArray(), built.CellsOf(8).ToArray());

        Assert.Same(built, built.With(new Dictionary<int, LodColumnRecord> { [7] = new(0, 7, 0, [ash, null, ash]) }));
    }

    [Fact]
    public void ARequestOutOfRangeIsHandedBackAndTheNearestIsMadeFirst()
    {
        var (tiles, _, scanner) = Scanner();
        scanner.Request(100, 0);
        scanner.Request(-4, 0);
        scanner.Request(2, 0);
        Assert.True(scanner.MakeNext());
        Assert.True(scanner.TryDequeueDropped(out var dropped));
        Assert.Equal((100, 0), dropped);
        Assert.True(tiles.TryDequeueChanged(out var first));
        Assert.Equal((2, 0), first);
    }

    [Fact]
    public void AClientsRequestReachesPastTheHostsOwnRing()
    {
        var (tiles, _, scanner) = Scanner();
        scanner.Radius = 2;
        scanner.Request(8, 0, forClient: true);
        scanner.Request(8, 0);
        Assert.True(scanner.MakeNext());
        Assert.True(tiles.TryGet(8, 0, out _));
    }

    [Fact]
    public void ARegionWaitsForItsTileAndBuildsOnceItIsThere()
    {
        var lod = new LodManager { DistantRadius = 2 };
        Assert.Null(lod.BuildRegion(Distant, 0, 0));

        var (tiles, _, scanner) = Scanner();
        scanner.Request(0, 0);
        scanner.MakeNext();
        Assert.True(tiles.TryGet(0, 0, out var tile));
        lod.Tiles.Put(tile);
        var mesh = lod.BuildRegion(Distant, 0, 0);

        Assert.NotNull(mesh);
        // The tower's top, a whole number of chunks over the one that holds its last block
        Assert.Equal((100 / Chunk.Size + 1) * Chunk.Size, mesh.YMax);
        Assert.All(mesh.Vertices, v => Assert.True(v.Position.X >= 0 && v.Position.X <= RegionBlocks
                                                                    && v.Position.X % Chunk.Size == 0));
    }

    [Fact]
    public void TheRingEndsWhereThePlayersOptionSaysAndIsGoneAtTheShortest()
    {
        var lod = new LodManager();
        for (var level = FarDistances.Shortest; level <= FarDistances.Farthest; level++)
        {
            lod.DistantRadius = FarDistances.DistantRadius(level);
            var regions = FarDistances.Blocks(level) / RegionBlocks;
            Assert.Equal(level != FarDistances.Shortest, lod.InRadius(Distant, (regions, 0)));
            Assert.False(lod.InRadius(Distant, (regions + 1, 0)));
            Assert.True(lod.RadiusOf(Distant) <= LodRegion.Levels[Distant].RegionRadius, "past the ring's most");
            // The clear air's fog closes before the last region can be seen to end
            Assert.True(LightingConfig.FogFarBlocks * FarDistances.FogScale(level) < FarDistances.Blocks(level));
        }
    }

    // A region of the outermost ring with one quad in every group
    private static LodRegion Region(int level, int x, int z)
    {
        var side = LodRegion.Levels[level].Groups;
        var groups = Enumerable.Range(0, side * side).Select(LodVoxelMesher.ColumnOfZOrder)
            .Select(c => new LodGroup((byte)c.Ci, (byte)c.Cj, 0, 4, 1)).ToArray();
        return new LodRegion(null, new LodMeshData(level, x, z, [], [], [], [], 0f, 16f, groups));
    }

    private static int DrawnQuarters(LodRegion region)
    {
        var drawn = 0;
        for (var r = 0; r < region.OpaqueRuns.Count; r++) drawn += region.OpaqueRuns.Length(r);
        return drawn * 4 / (region.Groups.Length * 6);
    }

    [Fact]
    public void ItStandsInForMissingFinerRegionsButNeverNearTheCamera()
    {
        var set = new LodRegionSet(new ConcurrentDictionary<(int, int, int), LodRegion>(), []);
        var pass = new LodCoverPass(set);
        var chunks = new ChunkManager(null!);
        var region = Region(Distant, 0, 0);
        set.AddRegion((Distant, 0, 0), region);

        // Level with the middle of the region's side
        Vector3 At(float blocksWest) => new(-blocksWest / Chunk.Size, 4, RegionBlocks / Chunk.Size / 2);
        pass.UpdateCoverFlags(chunks, At(LodConfig.DistantNearBlocks + 2 * Chunk.Size));
        Assert.Equal(4, DrawnQuarters(region));

        // Its near half comes too close, then all of it
        pass.UpdateCoverFlags(chunks, At(LodConfig.DistantNearBlocks - 2 * Chunk.Size));
        Assert.Equal(2, DrawnQuarters(region));
        pass.UpdateCoverFlags(chunks, At(0));
        Assert.Equal(0, DrawnQuarters(region));

        // Far off again, with one finer region in
        var finer = Region(Distant - 1, 1, 1);
        set.AddRegion((Distant - 1, 1, 1), finer);
        set.AdvanceFades(LodRegion.MAX_LIFETIME);
        pass.UpdateCoverFlags(chunks, At(4096));
        Assert.Equal(3, DrawnQuarters(region));
    }
}
