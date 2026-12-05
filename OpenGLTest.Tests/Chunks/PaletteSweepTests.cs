using System;
using System.Linq;
using System.Numerics;
using Xunit;

namespace VoxelEngine.Tests.Chunks;

/// <summary>
/// The palette sweeps walk only the chunks indexed as holding a swept block (<see cref="ChunkMap.Swept"/>), so the
/// index must never miss one: a swept block brought by a chunk's storage or by a later write is found, a chunk that
/// leaves the table is not, a chunk whose last swept block was broken drops out and comes back with the next one, and
/// a chunk of plain terrain is never walked at all.
/// </summary>
public sealed class PaletteSweepTests
{
    public PaletteSweepTests() => TestContent.EnsureLoaded();

    private static ushort Shaft => ContentRegistry.RequireBlock("shaft").Id;
    private static ushort ItemPipe => ContentRegistry.RequireBlock("item_pipe").Id;
    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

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

    [Fact]
    public void AChunkThatLeftTheTableIsNotSwept()
    {
        var manager = new ChunkManager(null!);
        var kept = ReadyChunk(Vector3.Zero);
        var gone = ReadyChunk(new Vector3(2, 0, 0));
        manager.Chunks[kept.Position] = kept;
        manager.Chunks[gone.Position] = gone;
        kept.SetBlockRaw(0, 0, 0, Shaft, 0);
        gone.SetBlockRaw(0, 0, 0, Shaft, 0);

        Assert.True(manager.Chunks.TryRemove(gone.Position, out _));
        Assert.Equal(new[] { (0, 0, 0) }, Found(manager, Shaft));

        // A chunk replaced at its position leaves with it
        manager.Chunks[kept.Position] = ReadyChunk(kept.Position);
        Assert.Empty(Found(manager, Shaft));
    }

    [Fact]
    public void AChunkWhoseLastSweptBlockBrokeDropsOutAndComesBackWithTheNext()
    {
        var manager = new ChunkManager(null!);
        var chunk = ReadyChunk(Vector3.Zero);
        manager.Chunks[Vector3.Zero] = chunk;
        chunk.SetBlockRaw(5, 5, 5, Shaft, 0);
        chunk.SetBlockRaw(5, 5, 5, Stone, 0);

        // The palette still lists the shaft: the sweep walks the cells once, finds none and drops the chunk
        Assert.Empty(Found(manager, Shaft));
        Assert.Equal(0, manager.Chunks.Swept.Count);

        chunk.SetBlockRaw(6, 5, 5, Shaft, 0);
        Assert.Equal(new[] { (6, 5, 5) }, Found(manager, Shaft));
    }

    [Fact]
    public void PlainTerrainIsNeverIndexed()
    {
        var manager = new ChunkManager(null!);
        var chunk = ReadyChunk(Vector3.Zero);
        manager.Chunks[Vector3.Zero] = chunk;
        chunk.SetBlockRaw(0, 0, 0, Stone, 0);

        Assert.Equal(0, manager.Chunks.Swept.Count);
    }

    [Fact]
    public void ASweepForABlockTheIndexDoesNotTrackIsRefused() =>
        Assert.Throws<InvalidOperationException>(() => Found(new ChunkManager(null!), Stone));
}
