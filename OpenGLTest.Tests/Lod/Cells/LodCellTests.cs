using System;
using System.IO;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Chunks.Streaming;
using VoxelEngine.Lod.Cells;
using Xunit;

namespace VoxelEngine.Tests.Lod.Cells;

/// <summary>
/// The far LOD's data layer (plans/LOD.md): a group of real blocks becomes one cell by <see cref="LodCellRules"/>
/// (thin features survive the finest level, a lone block does not, a grass top stays grass, a fluid cell remembers
/// its real surface), the <see cref="LodCellStore"/> gives back exactly what it was given across a disk round trip and
/// an eviction, and the <see cref="LodFarScanner"/> records a column's real blocks, a tall structure included, and
/// re-reads an edited chunk.
/// </summary>
public sealed class LodCellTests
{
    public LodCellTests() => TestContent.EnsureLoaded();

    private static ushort Id(string name) =>
        ContentRegistry.TryResolveBlock(name, out var id) ? id : throw new InvalidOperationException(name);

    private static LodChunkCells Cells(Action<ushort[]> fill)
    {
        var dense = new ushort[Chunk.BlockCount];
        fill(dense);
        return LodChunkCells.FromBlocks(ChunkBlocks.FromDense(dense))!;
    }

    private static void Set(ushort[] dense, int x, int y, int z, ushort id) => dense[Chunk.Idx(x, y, z)] = id;

    [Fact]
    public void AOneBlockTrunkSurvivesTheFinestLevelButALoneBlockDoesNot()
    {
        var log = Id("oak_log");
        var cells = Cells(d =>
        {
            for (var y = 0; y < Chunk.Size; y++) Set(d, 4, y, 4, log);
            Set(d, 12, 6, 12, Id("ash"));
        });

        for (var y = 0; y < 8; y++)
            Assert.Equal(log, cells.Get(0, 2, y, 2));
        Assert.Equal(0, cells.Get(0, 6, 3, 6));
    }

    [Fact]
    public void ACellTakesTheBlockItShowsOnTopRatherThanTheOneBuriedUnderIt()
    {
        ushort dirt = Id("dirt"), grass = Id("grass");
        var cells = Cells(d =>
        {
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                for (var y = 0; y < 7; y++) Set(d, x, y, z, dirt);
                Set(d, x, 7, z, grass);
            }
        });

        // The top cell holds as much dirt as grass, but only the grass is exposed
        Assert.Equal(grass, cells.Get(0, 3, 3, 3));
        Assert.Equal(dirt, cells.Get(0, 3, 2, 3));
        Assert.Equal(grass, cells.Get(1, 1, 1, 1));
    }

    // A column of ground with its top at block y top, a layer of snow on it, scanned from a two-chunk world
    private static (LodFarScanner Scanner, LodCellStore Store, ChunkManager Chunks) SnowedGround(int top)
    {
        var source = Source("{ \"floor\": { \"top\": " + top + ", \"thickness\": 4 }, \"shapes\": [ { \"shape\": \"box\", \"block\": \"snow\", "
            + "\"min\": [0, " + (top + 1) + ", 0], \"max\": [15, " + (top + 1) + ", 15] } ] }");
        var manager = new ChunkManager(null!) { WorldSource = source };
        var store = new LodCellStore();
        var scanner = new LodFarScanner(store, manager, new StreamingFocus(), () => true);
        manager.CellWrites.LodStale = scanner.Enqueue;
        return (scanner, store, manager);
    }

    // The highest filled cell of a recorded column and the world height of its top
    private static (ushort Id, int Top) Surface(LodColumnRecord record, int level)
    {
        var size = LodChunkCells.CellBlocks(level);
        for (var cy = record.CyMax; cy >= record.CyMin; cy--)
        for (var y = LodChunkCells.Side(level) - 1; y >= 0; y--)
            if (record.Get(cy)?.Get(level, 0, y, 0) is { } id and not 0) return (id, cy * Chunk.Size + (y + 1) * size);
        throw new InvalidOperationException("an empty column");
    }

    [Fact]
    public void SnowedGroundIsSnowFromAfarWhereverItsTopLiesAndIsNoTallerForIt()
    {
        var snow = Id("snow");
        for (var top = 8; top < 8 + Chunk.Size; top++)
        {
            var (scanner, store, _) = SnowedGround(top);
            scanner.ScanColumn(0, 0, () => false);
            Assert.True(store.TryGet(0, 0, out var record));
            for (var level = 0; level < LodChunkCells.Levels; level++)
            {
                var size = LodChunkCells.CellBlocks(level);
                var surface = Surface(record, level);
                Assert.True(surface.Id == snow, $"ground at {top} is not snow at level {level}");
                Assert.True(surface.Top <= (top / size + 1) * size, $"ground at {top} stands to {surface.Top} at level {level}");
            }
        }
    }

    [Fact]
    public void MeltedSnowLeavesTheFarViewEvenWhenItLayInTheNextChunkUp()
    {
        const int top = Chunk.Size - 1;
        var (scanner, store, chunks) = SnowedGround(top);
        for (var cy = 0; cy <= 1; cy++) chunks.QueueChunk(new Vector3(0, cy, 0));
        scanner.ScanColumn(0, 0, () => false);

        Assert.True(chunks.Chunks.TryGetValue(0, 1, 0, out var above));
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            above.SetBlockRaw(x, 0, z, BlockType.Air, 0);
        Assert.True(scanner.RefreshStale());

        Assert.True(store.TryGet(0, 0, out var record));
        for (var level = 0; level < LodChunkCells.Levels; level++)
            Assert.NotEqual(Id("snow"), Surface(record, level).Id);
    }

    [Fact]
    public void AFluidCellRemembersItsRealSurfaceAtEveryLevel()
    {
        var water = Id("water");
        const int surface = 4; // the highest water block
        var cells = Cells(d =>
        {
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            for (var y = 0; y <= surface; y++)
                Set(d, x, y, z, water);
        });

        for (var level = 0; level < LodChunkCells.Levels; level++)
        {
            var size = LodChunkCells.CellBlocks(level);
            var cy = surface / size;
            Assert.Equal(water, cells.Get(level, 0, cy, 0));
            Assert.Equal(surface - cy * size, cells.FluidTop(level, 0, cy, 0));
        }
    }

    [Fact]
    public void AnAllAirChunkStoresNothingAndAUniformOneJustItsBlock()
    {
        Assert.Null(LodChunkCells.FromBlocks(ChunkBlocks.Air));
        var stone = Id("stone");
        var cells = LodChunkCells.FromBlocks(ChunkBlocks.Uniform(stone))!;
        Assert.True(cells.IsUniform(out var id));
        Assert.Equal(stone, id);
        Assert.Equal(stone, cells.Get(2, 1, 1, 1));
    }

    private static LodColumnRecord SampleColumn(int cx, int cz) => new(cx, cz, -1,
    [
        LodChunkCells.FromBlocks(ChunkBlocks.Uniform(Id("stone"))),
        null,
        Cells(d =>
        {
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                Set(d, x, 0, z, Id("dirt"));
                Set(d, x, 1, z, x < 8 ? Id("grass") : Id("water"));
                Set(d, x, 2, z, x < 8 ? Id("oak_log") : Id("water"));
            }
        }),
    ]);

    private static void AssertSameCells(LodColumnRecord expected, LodColumnRecord actual)
    {
        Assert.Equal(expected.CyMin, actual.CyMin);
        Assert.Equal(expected.CyMax, actual.CyMax);
        for (var cy = expected.CyMin; cy <= expected.CyMax; cy++)
        {
            var a = expected.Get(cy);
            var b = actual.Get(cy);
            Assert.Equal(a == null, b == null);
            if (a == null) continue;
            for (var level = 0; level < LodChunkCells.Levels; level++)
            {
                var side = LodChunkCells.Side(level);
                for (var x = 0; x < side; x++)
                for (var y = 0; y < side; y++)
                for (var z = 0; z < side; z++)
                {
                    Assert.Equal(a.Get(level, x, y, z), b!.Get(level, x, y, z));
                    Assert.Equal(a.FluidTop(level, x, y, z), b.FluidTop(level, x, y, z));
                }
            }
        }
    }

    [Fact]
    public void TheStoreGivesBackWhatItWasGivenAcrossADiskRoundTripAndAnEviction()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lod-cells-" + Guid.NewGuid().ToString("N"));
        try
        {
            var near = SampleColumn(1, -2);
            var far = SampleColumn(5000, 5000);
            var store = new LodCellStore(folder);
            store.Put(near);
            store.Put(far);
            store.SaveDirty();

            // An evicted column loads back from disk on the next ask
            store.EvictBeyond([Vector3.Zero], LodFarScanner.RadiusColumns);
            Assert.True(store.TryGet(5000, 5000, out var reloaded));
            AssertSameCells(far, reloaded);

            var reopened = new LodCellStore(folder);
            Assert.True(reopened.TryGet(1, -2, out var read));
            AssertSameCells(near, read);
            Assert.False(reopened.TryGet(2, -2, out _));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static TestWorldSource Source(string json)
    {
        using var document = JsonDocument.Parse(json);
        return new TestWorldSource(TestWorldLayout.Parse(document.RootElement));
    }

    [Fact]
    public void TheScannerRecordsAColumnsRealBlocksUpToTheTopOfATallStructure()
    {
        var source = Source("""
            {
              "floor": { "top": 0, "thickness": 4 },
              "shapes": [ { "shape": "box", "block": "stone", "min": [2, 1, 2], "max": [5, 200, 5] } ]
            }
            """);
        var store = new LodCellStore();
        var scanner = new LodFarScanner(store, new ChunkManager(null!) { WorldSource = source }, new StreamingFocus(),
            () => true);
        scanner.ScanColumn(0, 0, () => false);

        Assert.True(store.TryGet(0, 0, out var record));
        Assert.True(record.TryGetFilledRange(out _, out var highest));
        Assert.True((highest + 1) * Chunk.Size > 200, "the band stopped under the top of the pillar");
        for (var cy = record.CyMin; cy <= record.CyMax; cy++)
        {
            var chunk = new Chunk(null!, new Vector3(0, cy, 0), generateBlockData: false);
            source.Fill(chunk);
            var expected = LodChunkCells.FromBlocks(chunk.Storage);
            AssertSameCells(new LodColumnRecord(0, 0, cy, [expected]), new LodColumnRecord(0, 0, cy, [record.Get(cy)]));
        }
    }

    [Fact]
    public void AnEditToALoadedChunkReachesItsColumnRecord()
    {
        var source = Source("""{ "floor": { "top": 0, "thickness": 4 } }""");
        var manager = new ChunkManager(null!) { WorldSource = source };
        var store = new LodCellStore();
        var scanner = new LodFarScanner(store, manager, new StreamingFocus(), () => true);
        manager.CellWrites.LodStale = scanner.Enqueue;
        manager.QueueChunk(new Vector3(0, 0, 0));
        scanner.ScanColumn(0, 0, () => false);

        var ash = Id("ash");
        Assert.True(manager.Chunks.TryGetValue(0, 0, 0, out var chunk));
        for (var x = 4; x < 8; x++)
        for (var y = 4; y < 8; y++)
            chunk.SetBlockRaw(x, y, 6, ash, 0);
        Assert.True(scanner.RefreshStale());

        Assert.True(store.TryGet(0, 0, out var record));
        Assert.Equal(ash, record.Get(0)!.Get(0, 2, 2, 3));
    }

    [Fact]
    public void AHelperRecordsEveryColumnInReachButThoseWhereChunksLoad()
    {
        var focus = new StreamingFocus();
        focus.SetEye(Vector3.Zero);
        var store = new LodCellStore();
        var scanner = new LodFarScanner(store,
            new ChunkManager(null!) { WorldSource = Source("""{ "floor": { "top": 0, "thickness": 4 } }""") }, focus, () => true);

        const int reach = StreamingConfig.ChunkRadius + 6;
        while (scanner.Help(reach, () => false)) { }

        var recorded = 0;
        for (var cx = -reach - 2; cx <= reach + 2; cx++)
        for (var cz = -reach - 2; cz <= reach + 2; cz++)
        {
            var distSq = cx * cx + cz * cz;
            var has = store.TryGet(cx, cz, out _);
            if (has) recorded++;
            // An edit there is only caught by the thread that also re-reads the edited chunks
            if (distSq <= StreamingConfig.ChunkRadiusSq) Assert.False(has, $"({cx}, {cz}) may hold a loaded chunk");
            if (distSq > reach * reach) Assert.False(has, $"({cx}, {cz}) is out of reach");
            if (distSq > (reach - 2) * (reach - 2) && distSq <= reach * reach) Assert.True(has, $"({cx}, {cz}) was left out");
        }

        Assert.True(recorded > 0);
    }

    [Fact]
    public void AReplacedChunkReportsOnlyTheLevelsWhoseCellsChanged()
    {
        ushort stone = Id("stone"), ash = Id("ash");
        var floor = Cells(d =>
        {
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            for (var y = 0; y < 8; y++)
                Set(d, x, y, z, stone);
        });
        var store = new LodCellStore();
        store.Put(new LodColumnRecord(0, 0, 0, [floor]));
        while (store.TryDequeueChanged(out _, out _, out _)) { }

        // The same cells again: nothing to rebuild
        store.ReplaceChunk(0, 0, 0, Cells(d =>
        {
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            for (var y = 0; y < 8; y++)
                Set(d, x, y, z, stone);
        }));
        Assert.False(store.TryDequeueChanged(out _, out _, out _));

        // A 2x2x2 ash cube on the floor is one fine cell, too small to sway a coarse one
        store.ReplaceChunk(0, 0, 0, Cells(d =>
        {
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            for (var y = 0; y < 8; y++)
                Set(d, x, y, z, stone);
            for (var x = 4; x < 6; x++)
            for (var y = 8; y < 10; y++)
            for (var z = 4; z < 6; z++)
                Set(d, x, y, z, ash);
        }));
        Assert.True(store.TryDequeueChanged(out _, out _, out var levels));
        Assert.Equal(1, levels);
    }
}
