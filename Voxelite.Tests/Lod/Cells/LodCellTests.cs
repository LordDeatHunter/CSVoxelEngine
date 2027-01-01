using System;
using System.IO;
using System.Numerics;
using VoxelEngine.Lod.Cells;
using Xunit;

namespace VoxelEngine.Tests.Lod.Cells;

/// <summary>The far LOD's data layer (plans/LOD.md).</summary>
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
}
