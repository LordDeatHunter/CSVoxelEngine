using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Chunks;

/// <summary>
/// A deferred batch of block edits (<see cref="ChunkManager.DeferRemesh"/>) against the same edits made one by one: it may
/// only change when the chunks are meshed, never what the world, its light, its journal or its wakes end up as.
/// </summary>
public sealed class DeferredRemeshTests
{
    public DeferredRemeshTests() => TestContent.EnsureLoaded();

    private const int Radius = 2;
    private static readonly Vector3 Base = MeshTestWorld.HighAbove;

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    private static Vector3 Cell(int x, int y, int z) => Base * Chunk.Size + new Vector3(x, y, z);

    // A headless world of empty chunks round Base (the outermost lack neighbors and never mesh) with a lit, walled
    // gravel shelf across a chunk border, meshed and settled
    private static ChunkManager World()
    {
        var chunks = new ChunkManager(null!) { Headless = true };
        for (var x = -Radius; x <= Radius; x++)
        for (var y = -Radius; y <= Radius; y++)
        for (var z = -Radius; z <= Radius; z++)
        {
            var pos = Base + new Vector3(x, y, z);
            chunks.Chunks[pos] = new Chunk(null!, pos, generateBlockData: false) { IsBlockDataReady = true };
        }
        for (var x = 10; x < 22; x++)
        for (var z = 4; z < 12; z++)
        {
            Write(chunks, Cell(x, 2, z), Id("stone"));
            Write(chunks, Cell(x, 9, z), Id("gravel"));
        }
        Write(chunks, Cell(15, 12, 8), Id("lamp"));
        Settle(chunks);
        return chunks;
    }

    private static void Write(ChunkManager chunks, Vector3 cell, ushort id) =>
        chunks.ChunkAt((int)cell.X, (int)cell.Y, (int)cell.Z)!.SetBlockRaw((int)cell.X & Chunk.SizeMask,
            (int)cell.Y & Chunk.SizeMask, (int)cell.Z & Chunk.SizeMask, id, 0);

    // Marks everything once and runs the mesh pipeline until nothing is left to build or apply
    private static void Settle(ChunkManager chunks)
    {
        foreach (var chunk in chunks.Chunks.Values) chunks.MarkDirty(chunk.Position);
        Drain(chunks);
    }

    private static void Drain(ChunkManager chunks)
    {
        Vector3[] foci = [Base];
        var clock = Stopwatch.StartNew();
        do
        {
            chunks.Update(foci);
            Thread.Sleep(1);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "the mesh pipeline never came to rest");
        } while (chunks.DirtyCount > 0 || chunks.GeneratingMeshCount > 0 || chunks.PendingMeshWorkCount > 0
                 || chunks.ActiveMeshRunnerCount > 0 || chunks.MeshSchedulerForTests.CompletedMeshCount > 0);
    }

    // Takes the shelf's middle out and builds a step under it, across the border between two chunks
    private static void Edit(ChunkManager chunks)
    {
        for (var x = 13; x < 19; x++)
        {
            var hole = Cell(x, 9, 7);
            Assert.True(chunks.ChunkAt((int)hole.X, (int)hole.Y, (int)hole.Z)!.RemoveBlockAt(hole, chunks));
            var step = Cell(x, 3, 7);
            Assert.True(chunks.ChunkAt((int)step.X, (int)step.Y, (int)step.Z)!.PlaceBlockAt(step, Id("gravel"), chunks));
        }
    }

    [Fact]
    public void ADeferredBatchEndsInTheSameCellsLightJournalAndPlacements()
    {
        var single = World();
        var batch = World();
        List<(int, int, int, ushort, byte)> singleWrites = [], batchWrites = [];
        single.CellWrites.Written += (x, y, z, id, state) => singleWrites.Add((x, y, z, id, state));
        batch.CellWrites.Written += (x, y, z, id, state) => batchWrites.Add((x, y, z, id, state));

        Edit(single);
        using (batch.DeferRemesh()) Edit(batch);
        Assert.Equal(singleWrites, batchWrites);

        Drain(single);
        Drain(batch);
        // A world lit from nothing after the edits is what both must have come to
        var fresh = World();
        Edit(fresh);
        Settle(fresh);

        var lit = 0;
        for (var x = -Chunk.Size; x < 2 * Chunk.Size; x++)
        for (var y = -Chunk.Size; y < 2 * Chunk.Size; y++)
        for (var z = -Chunk.Size; z < 2 * Chunk.Size; z++)
        {
            var cell = Cell(x, y, z);
            int cx = (int)cell.X, cy = (int)cell.Y, cz = (int)cell.Z;
            Assert.Equal(single.GetBlockGlobal(cx, cy, cz), batch.GetBlockGlobal(cx, cy, cz));
            Assert.Equal(single.IsPlayerPlaced(cx, cy, cz), batch.IsPlayerPlaced(cx, cy, cz));
            var expected = Light(fresh, cx, cy, cz);
            if (expected.Block > 0) lit++;
            Assert.Equal(expected, Light(single, cx, cy, cz));
            Assert.Equal(expected, Light(batch, cx, cy, cz));
        }
        Assert.True(lit > 0, "the lamp lit nothing, so the light proves nothing");
    }

    private static (bool Known, byte Sun, byte Block) Light(ChunkManager chunks, int x, int y, int z)
    {
        var known = chunks.ChunkAt(x, y, z)!.TryGetLocalLight(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask,
            out var sun, out var block);
        return (known, sun, block);
    }

    [Fact]
    public void ADeferredBatchMeshesNothingUntilItClosesAndThenQueuesEachChunkItTouched()
    {
        var chunks = World();
        var center = chunks.Chunks[Base];
        var next = chunks.Chunks[Base + Vector3.UnitX];
        var shown = center.ShownEdits;

        using (chunks.DeferRemesh())
        {
            // An immediate batch inside it (a torch the edit pops) defers too
            using (chunks.BatchRemesh()) Edit(chunks);
            Assert.Equal(shown, center.ShownEdits);
            Assert.Equal(0, chunks.DirtyCount);
        }

        Assert.Equal(shown, center.ShownEdits);
        Assert.True(chunks.IsChunkDirty(ChunkKey.Pack(center.Position)));
        Assert.True(chunks.IsChunkDirty(ChunkKey.Pack(next.Position)));
        Drain(chunks);
        Assert.Equal(center.Edits, center.ShownEdits);
        Assert.Equal(next.Edits, next.ShownEdits);
    }

    [Fact]
    public void ACollapseNeverMeshesOnItsOwnThread()
    {
        var chunks = World();
        var fluids = new FluidManager();
        var falling = new FallingBlockManager();
        var shown = chunks.Chunks.Values.ToDictionary(chunk => chunk, chunk => chunk.ShownEdits);

        var hit = Cell(15, 9, 8);
        falling.Disturb(chunks, fluids, (int)hit.X, (int)hit.Y, (int)hit.Z);
        for (var i = 0; i < 600 && (i == 0 || falling.Falling.Count > 0); i++)
            falling.Update(1f / 60f, chunks, new DropManager(), fluids);

        Assert.Equal(BlockType.Air, chunks.GetBlockGlobal((int)hit.X, (int)hit.Y, (int)hit.Z));
        Assert.All(shown, before => Assert.Equal(before.Value, before.Key.ShownEdits));
    }

    [Fact]
    public void ACubeIsDrawnFromTheMeshThatLosesItsBlockToTheMeshThatHoldsItAgain()
    {
        var chunks = World();
        var fluids = new FluidManager();
        var drops = new DropManager();
        var falling = new FallingBlockManager();
        // A lone grain over the stone, beside the shelf
        var from = Cell(12, 6, 6);
        Write(chunks, from, Id("gravel"));
        Drain(chunks);

        Assert.True(falling.TryTopple(chunks, fluids, (int)from.X, (int)from.Y, (int)from.Z));
        falling.Update(0.001f, chunks, drops, fluids);
        // The mesh on screen still holds the block: drawing the cube too would show it twice
        Assert.Single(falling.Falling);
        Assert.Empty(falling.Drawn);

        Drain(chunks);
        falling.Update(0.001f, chunks, drops, fluids);
        Assert.Same(falling.Falling[0], Assert.Single(falling.Drawn));

        for (var i = 0; i < 300 && falling.Falling.Count > 0; i++)
            falling.Update(1f / 60f, chunks, drops, fluids);
        // A block again, which no mesh shows yet: the cube stands in for it, exactly in its cell
        Assert.Empty(falling.Falling);
        var stand = Assert.Single(falling.Drawn);
        var cell = stand.Position - new Vector3(0.5f);
        Assert.Equal(Id("gravel"), chunks.GetBlockGlobal((int)cell.X, (int)cell.Y, (int)cell.Z));

        Drain(chunks);
        falling.Update(0.001f, chunks, drops, fluids);
        Assert.Empty(falling.Drawn);
    }

    [Fact]
    public void AClientStandsInForTheCubeTheServerLandedUntilItsMeshHoldsTheBlock()
    {
        var chunks = World();
        var falling = new FallingBlockManager();
        var cell = Cell(8, 3, 6);
        var chunk = chunks.Chunks[Base];
        // The server's cell update arrives, and its next snapshot no longer lists the cube
        Write(chunks, cell, Id("gravel"));
        chunks.MarkDirty(chunk.Position);
        falling.ShowLanded(chunk, cell, Id("gravel"));

        falling.AnimateMirrors(0.001f, chunks);
        Assert.Empty(falling.Falling);
        Assert.Equal(cell + new Vector3(0.5f), Assert.Single(falling.Drawn).Position);

        Drain(chunks);
        falling.AnimateMirrors(0.001f, chunks);
        Assert.Empty(falling.Drawn);
    }

    [Fact]
    public void ACubeWhoseChunkCannotMeshIsShownAfterAWhile()
    {
        // A chunk without its neighbors never meshes again, so nothing would ever let the cube go
        var chunks = new ChunkManager(null!) { Headless = true };
        var chunk = new Chunk(null!, Base, generateBlockData: false) { IsBlockDataReady = true };
        chunks.Chunks[Base] = chunk;
        var cell = Cell(8, 14, 8);
        Write(chunks, cell, Id("gravel"));
        var falling = new FallingBlockManager();
        var fluids = new FluidManager();

        Assert.True(falling.TryTopple(chunks, fluids, (int)cell.X, (int)cell.Y, (int)cell.Z));
        falling.Update(0.001f, chunks, new DropManager(), fluids);
        Assert.Empty(falling.Drawn);
        falling.Update(SimulationConfig.FallingCubeMeshWaitSeconds, chunks, new DropManager(), fluids);
        Assert.Single(falling.Drawn);
    }
}
