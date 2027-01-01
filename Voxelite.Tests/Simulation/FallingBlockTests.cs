using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

public sealed class FallingBlockTests
{
    public FallingBlockTests() => TestContent.EnsureLoaded();

    private static (ChunkManager Chunks, FluidManager Fluids, DropManager Drops,
        FallingBlockManager Falling, ushort Stone, ushort Sand) Setup()
    {
        var chunks = new ChunkManager(null!);
        chunks.Chunks[Vector3.Zero] = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunks.Chunks[Vector3.Zero].IsBlockDataReady = true;
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var sand = ContentRegistry.RequireBlock("sand").Id;
        return (chunks, new FluidManager(), new DropManager(),
            new FallingBlockManager(), stone, sand);
    }

    private static void SettleAll(FallingBlockManager falling, ChunkManager chunks,
        DropManager drops, FluidManager fluids)
    {
        for (var i = 0; i < 600 && falling.Falling.Count > 0; i++)
            falling.Update(1f / 60f, chunks, drops, fluids);
    }

    [Fact]
    public void ToppledSandFallsAndLandsOnTheFloor()
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < 3; x++)
        for (var z = 0; z < 3; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        chunk.SetBlockRaw(1, 3, 1, sand, 0);

        Assert.True(falling.TryTopple(chunks, fluids, 1, 3, 1));
        Assert.Equal(BlockType.Air, chunks.GetBlockGlobal(1, 3, 1));
        Assert.Single(falling.Falling);

        SettleAll(falling, chunks, drops, fluids);

        Assert.Empty(falling.Falling);
        Assert.Equal(sand, chunks.GetBlockGlobal(1, 1, 1));
    }

    [Fact]
    public void ARingOverItsFrameBudgetGoesOnNextFrameAndLosesNothing()
    {
        // The same hanging sheet with all the time it wants and with none: only how long it takes may differ
        var (freeFrames, freeMost, freeLeft, freeKept) = Collapse(System.TimeSpan.MaxValue);
        var (tightFrames, tightMost, tightLeft, tightKept) = Collapse(System.TimeSpan.Zero);

        Assert.True(freeMost > 1, "the sheet has no ring of several blocks, so nothing was over budget");
        Assert.Equal(1, tightMost);
        Assert.True(tightFrames > freeFrames);
        Assert.Equal(0, freeLeft);
        Assert.Equal(0, tightLeft);
        Assert.Equal(freeKept, tightKept);
    }

    // Brings down a hanging 9x9 sheet: the frames until its last block came loose, the most that came loose in one
    // frame, the blocks still hanging, and the blocks on the floor plus those that popped into drops
    private static (int Frames, int Most, int Left, int Kept) Collapse(System.TimeSpan budget)
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        falling.Cascade.FrameBudget = budget;
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        for (var x = 3; x < 12; x++)
        for (var z = 3; z < 12; z++)
            chunk.SetBlockRaw(x, 10, z, sand, 0);

        falling.Disturb(chunks, fluids, 7, 9, 7);
        var hanging = Count(10);
        int frames = 0, most = 0;
        for (var i = 1; i <= 1200; i++)
        {
            falling.Update(1f / 60f, chunks, drops, fluids);
            var now = Count(10);
            if (now < hanging) frames = i;
            most = System.Math.Max(most, hanging - now);
            hanging = now;
        }
        Assert.Empty(falling.Falling);
        var kept = drops.Drops.Count;
        for (var y = 1; y < 10; y++) kept += Count(y);
        return (frames, most, hanging, kept);

        int Count(int y)
        {
            var count = 0;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                if (chunks.GetBlockGlobal(x, y, z) == sand) count++;
            return count;
        }
    }

    [Fact]
    public void ToppledTowerConservesEveryCube()
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 0; x < 7; x++)
        for (var z = 0; z < 7; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        chunk.SetBlockRaw(3, 1, 3, sand, 0);
        chunk.SetBlockRaw(3, 2, 3, sand, 0);
        chunk.SetBlockRaw(3, 3, 3, sand, 0);

        // Mine the bottom cube out from under the tower, like RemoveBlock does
        Assert.True(chunk.RemoveBlockAt(new Vector3(3, 1, 3), chunks));
        Assert.True(falling.TryTopple(chunks, fluids, 3, 2, 3));
        Assert.Equal(2, falling.Falling.Count);

        SettleAll(falling, chunks, drops, fluids);

        // Two cubes toppled together: the batch is flagged a chain collapse, so the upper
        // stacks on the sand base and the tower rebuilds exactly with nothing lost
        Assert.Empty(falling.Falling);
        Assert.Empty(drops.Drops);
        Assert.Equal(sand, chunks.GetBlockGlobal(3, 1, 3));
        Assert.Equal(sand, chunks.GetBlockGlobal(3, 2, 3));
        var placed = 0;
        for (var x = 0; x < 7; x++)
        for (var y = 1; y < 6; y++)
        for (var z = 0; z < 7; z++)
        {
            if (chunks.GetBlockGlobal(x, y, z) != sand) continue;
            placed++;
            Assert.True(BlockType.IsSolid(chunks.GetBlockGlobal(x, y - 1, z)),
                $"sand at ({x},{y},{z}) stands on air");
        }
        Assert.Equal(2, placed);
    }

    [Fact]
    public void WedgedCubeBreaksIntoDropsInsteadOfHovering()
    {
        var (chunks, fluids, drops, falling, stone, sand) = Setup();
        chunks.Chunks[Vector3.Zero].SetBlockRaw(1, 1, 1, stone, 0);
        falling.Spawn(new Vector3(1, 1, 1), sand);

        for (var i = 0; i < 400 && falling.Falling.Count > 0; i++)
            falling.Update(1f / 60f, chunks, drops, fluids);

        Assert.Empty(falling.Falling);
        var drop = Assert.Single(drops.Drops);
        Assert.Equal(sand, drop.BlockId);
    }
}
