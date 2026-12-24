using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fluids;

/// <summary>
/// Hot water (<see cref="HotWater"/>, <see cref="ChunkManager.IsHotWater"/>): a <c>heatsWater</c> block (a hot spring's
/// sulfur) keeps the freezing water touching it, or standing within its reach over it, hot, wherever it lies, so a
/// player's own sulfur under water makes a spring and digging it out ends one; and frost never freezes hot water.
/// </summary>
public sealed class HotWaterTests
{
    public HotWaterTests() => TestContent.EnsureLoaded();

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    // One loaded chunk at the origin with a stone floor at y = 0
    private static ChunkManager Pool(out Chunk chunk)
    {
        var chunks = new ChunkManager(null!);
        chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false);
        chunk.IsBlockDataReady = true;
        chunks.Chunks[Vector3.Zero] = chunk;
        var stone = Id("stone");
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, 0, z, stone, 0);
        return chunks;
    }

    // A water column at (x, z) from y = 1 up to top
    private static void Column(Chunk chunk, int x, int z, int top)
    {
        for (var y = 1; y <= top; y++)
            chunk.SetBlockRaw(x, y, z, Id("water"), FluidState.Source);
    }

    [Fact]
    public void SulfurHeatsTheWaterOverItWithinItsReachAndTakingItAwayEndsThat()
    {
        var chunks = Pool(out var chunk);
        var sulfur = Id("sulfur_block");
        var reach = BlockType.HeatsWaterReachOf(sulfur);
        Assert.True(reach > 0);
        Assert.True(reach < Chunk.Size);
        Column(chunk, 5, 5, reach + 2);
        Assert.False(chunks.IsHotWater(5, 1, 5));

        // The player lays sulfur under the water: everything within its reach turns hot, the rest does not
        chunk.SetBlockRaw(5, 1, 5, sulfur, 0);
        for (var y = 2; y <= 1 + reach; y++)
            Assert.True(chunks.IsHotWater(5, y, 5), $"water {y - 1} over the sulfur is not hot");
        Assert.False(chunks.IsHotWater(5, 2 + reach, 5));

        // Dug out again (water fills its cell): the column is cold
        chunk.SetBlockRaw(5, 1, 5, Id("water"), FluidState.Source);
        for (var y = 1; y <= reach + 2; y++)
            Assert.False(chunks.IsHotWater(5, y, 5));
    }

    [Fact]
    public void SulfurHeatsOnlyTheWaterTouchingItsSides()
    {
        var chunks = Pool(out var chunk);
        chunk.SetBlockRaw(5, 1, 5, Id("sulfur_block"), 0);
        Column(chunk, 6, 5, 1);
        Column(chunk, 7, 5, 1);

        Assert.True(chunks.IsHotWater(6, 1, 5));
        Assert.False(chunks.IsHotWater(7, 1, 5));
        // Ordinary rock heats nothing
        Assert.False(chunks.IsHotWater(5, 1, 6));
        chunk.SetBlockRaw(5, 1, 5, Id("stone"), 0);
        Assert.False(chunks.IsHotWater(6, 1, 5));
    }

    [Fact]
    public void FrostFreezesTheColdWaterAndLeavesTheHotWaterLiquid()
    {
        var chunks = Pool(out var chunk);
        var water = Id("water");
        for (var x = 3; x <= 7; x++)
        for (var z = 3; z <= 7; z++)
            chunk.SetBlockRaw(x, 1, z, water, FluidState.Source);
        // Sulfur under the pool's near half
        for (var x = 3; x <= 5; x++)
        for (var z = 3; z <= 7; z++)
            chunk.SetBlockRaw(x, 0, z, Id("sulfur_block"), 0);

        var writer = new StatusEffectBlockWriter(chunks, new FluidManager(), new LeafDecayManager(), new FallingBlockManager());
        for (var i = 0; i < 20; i++)
        {
            writer.BeginFrame();
            writer.ApplyAt(new Vector3(5, 1, 5), 3, StatusEffectBlockAction.Freeze);
        }

        var frozen = BlockType.FreezesToById[water];
        for (var z = 3; z <= 7; z++)
        {
            Assert.Equal(water, chunks.GetBlockGlobal(4, 1, z));
            Assert.Equal(frozen, chunks.GetBlockGlobal(7, 1, z));
        }
    }

    [Fact]
    public void AHeaterSwapRemeshesTheChunksItsReachClimbsIntoAndNoOtherSwapDoes()
    {
        // A heater in a chunk's top cell: its reach crosses into the chunk above, whose water tops it starts or stops
        // heating; every write path (an edit, a fluid or tick write, a client's streamed cell) reads this one rule
        var sulfur = Id("sulfur_block");
        var reach = BlockType.HeatsWaterReachOf(sulfur);
        Assert.True(reach > 0);
        Assert.True(reach < Chunk.Size);
        var y = Chunk.Size - 1;
        foreach (var (previous, id) in new[] { (BlockType.Air, sulfur), (sulfur, BlockType.Air) })
        {
            var heated = new HashSet<long>();
            ChunkCellCache.AddHeatedChunks(3, y, 5, previous, id, heated);
            Assert.Contains(ChunkKey.Pack(0, 1, 0), heated);
            Assert.DoesNotContain(ChunkKey.Pack(0, 0, 0), heated);
            Assert.DoesNotContain(ChunkKey.Pack(0, 2, 0), heated);
        }

        var none = new HashSet<long>();
        ChunkCellCache.AddHeatedChunks(3, y, 5, Id("stone"), BlockType.Air, none);
        Assert.Empty(none);
    }
}
