using System.Linq;
using System.Numerics;
using Xunit;

namespace VoxelEngine.Tests.Chunks;

/// <summary>The palette sweeps walk only the chunks indexed as holding a swept block (<see cref="ChunkMap.Swept"/>),
/// so the index must never miss one.</summary>
public sealed class PaletteSweepTests
{
    public PaletteSweepTests() => TestContent.EnsureLoaded();

    private static ushort Shaft => ContentRegistry.RequireBlock("shaft").Id;
    private static ushort ItemPipe => ContentRegistry.RequireBlock("item_pipe").Id;

    private static BlockIdMask Mask(params ushort[] ids) => new(ids);

    private static Chunk ReadyChunk(Vector3 pos) => new(null!, pos, generateBlockData: false) { IsBlockDataReady = true };

    private static (int X, int Y, int Z)[] Found(ChunkManager manager, params ushort[] ids) =>
        PaletteSweep.CellsHolding(manager, Mask(ids)).Select(c => c.Cell).OrderBy(c => c).ToArray();

    [Fact]
    public void FindsASweptBlockWrittenAfterTheChunkWasRegistered()
    {
        var manager = new ChunkManager(null!);
        var chunk = ReadyChunk(new Vector3(1, 0, -1));
        manager.Chunks[chunk.Position] = chunk;
        chunk.SetBlockRaw(3, 4, 5, Shaft, 0);

        Assert.Equal(new[] { (Chunk.Size + 3, 4, -Chunk.Size + 5) }, Found(manager, Shaft));
    }

    [Fact]
    public void FindsASweptBlockTheStorageBroughtBeforeRegistration()
    {
        var manager = new ChunkManager(null!);
        var dense = new ushort[Chunk.BlockCount];
        dense[Chunk.Idx(1, 2, 3)] = ItemPipe;
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { Storage = ChunkBlocks.FromDense(dense) };
        chunk.IsBlockDataReady = true;
        manager.Chunks[Vector3.Zero] = chunk;

        Assert.Equal(new[] { (1, 2, 3) }, Found(manager, ItemPipe));
        // Asking for another swept kind walks the same chunk and finds nothing of it
        Assert.Empty(Found(manager, Shaft));
    }
}
