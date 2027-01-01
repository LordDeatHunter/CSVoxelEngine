using System;
using System.Text.Json;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Lod;
using VoxelEngine.Lod.Cells;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// Recorded far-LOD columns for the region tests: a block function over world coordinates stands in for the world the
/// scanner would have seen, and <see cref="Source"/> supplies the climate the mesher tints with.
/// </summary>
internal static class LodTestRegions
{
    public static ushort Id(string name) =>
        ContentRegistry.TryResolveBlock(name, out var id) ? id : throw new InvalidOperationException(name);

    public static IWorldSource Source()
    {
        using var document = JsonDocument.Parse("""{ "floor": { "top": 0, "thickness": 4 } }""");
        return new TestWorldSource(TestWorldLayout.Parse(document.RootElement));
    }

    /// <summary>Records column (cx, cz) from a block function over world coordinates, chunks cyMin..cyMax.</summary>
    public static void Record(LodCellStore store, int cx, int cz, int cyMin, int cyMax, Func<int, int, int, ushort> block)
    {
        var chunks = new LodChunkCells?[cyMax - cyMin + 1];
        for (var cy = cyMin; cy <= cyMax; cy++)
        {
            var dense = new ushort[Chunk.BlockCount];
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
                dense[Chunk.Idx(x, y, z)] = block(cx * Chunk.Size + x, cy * Chunk.Size + y, cz * Chunk.Size + z);
            chunks[cy - cyMin] = LodChunkCells.FromBlocks(ChunkBlocks.FromDense(dense));
        }

        store.Put(new LodColumnRecord(cx, cz, cyMin, chunks));
    }

    /// <summary>Records every column of region (level, rx, rz) as one chunk of stone at chunk y 0, so a build of it
    /// need not wait for a scanner.</summary>
    public static void RecordStoneRegion(LodCellStore store, int level, int rx, int rz)
    {
        var span = LodRegion.Levels[level].RegionBlocks / Chunk.Size;
        var stone = LodChunkCells.FromBlocks(ChunkBlocks.Uniform(Id("stone")));
        for (var ci = 0; ci < span; ci++)
        for (var cj = 0; cj < span; cj++)
            store.Put(new LodColumnRecord(rx * span + ci, rz * span + cj, 0, [stone]));
    }

    /// <summary>A store holding every column of region (level, 0, 0), chunks 0..cyMax.</summary>
    public static LodCellStore RegionStore(int level, Func<int, int, int, ushort> block, int cyMax = 1)
    {
        var span = LodRegion.Levels[level].RegionBlocks / Chunk.Size;
        var store = new LodCellStore();
        for (var cx = 0; cx < span; cx++)
        for (var cz = 0; cz < span; cz++)
            Record(store, cx, cz, 0, cyMax, block);
        return store;
    }
}
