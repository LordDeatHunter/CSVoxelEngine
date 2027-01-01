using System;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>The barrier band (L-5).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BarrierTests
{
    private const int Volume = Chunk.Size * Chunk.Size * Chunk.Size;

    public BarrierTests() => TestContent.EnsureLoaded();

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    [Fact]
    public void TheCoreIsGaplessThroughCavesAndFluids()
    {
        // A synthetic chunk entirely inside the core, holding air, water and lava: all of it walls up
        var coreFloor = (WorldGenerationConfig.BarrierFullTopY >> Chunk.SizeShift) * Chunk.Size - Chunk.Size;
        Assert.True(BarrierGenerator.InCore(coreFloor) && BarrierGenerator.InCore(coreFloor + Chunk.Size - 1),
            "the test chunk must lie in the core");
        ushort[] fills = [BlockType.Air, Id("water"), Id("lava"), Id("stone")];
        var blocks = new ushort[Volume];
        for (var i = 0; i < Volume; i++)
            blocks[i] = fills[i % fills.Length];
        BarrierGenerator.Stamp(blocks, 48, coreFloor, -16);
        Assert.All(blocks, b => Assert.Equal(BarrierGenerator.BarrierBlock, b));

        // And a real generated chunk there, caves and all: barrier, or the vulcanite veined into it, which the same
        // pickaxe gate holds (VulcaniteTests, MiningTests)
        var chunk = new Chunk(null!, new Vector3(3, coreFloor >> Chunk.SizeShift, -2), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        Assert.All(chunk.Storage.ToDense(),
            b => Assert.True(b == BarrierGenerator.BarrierBlock || b == VulcaniteGenerator.OreBlock, $"block {b} in the core"));
    }

    [Fact]
    public void TheStampEqualsThePointQueryAcrossChunkSeams()
    {
        var stone = Id("stone");
        var barrier = BarrierGenerator.BarrierBlock;
        var blocks = new ushort[Volume];
        var sawBarrier = false;
        var sawStone = false;

        // Two ramp chunks (one per ramp) over a 3x3 block of chunk columns, plus one carved cell
        int[] floors =
        [
            (WorldGenerationConfig.BarrierFullTopY + 10) >> Chunk.SizeShift << Chunk.SizeShift,
            (WorldGenerationConfig.BarrierFullBottomY - 10) >> Chunk.SizeShift << Chunk.SizeShift,
        ];
        foreach (var y0 in floors)
        for (var x0 = -Chunk.Size; x0 <= Chunk.Size; x0 += Chunk.Size)
        for (var z0 = -Chunk.Size; z0 <= Chunk.Size; z0 += Chunk.Size)
        {
            Array.Fill(blocks, stone);
            blocks[Chunk.Idx(5, 5, 5)] = BlockType.Air;
            BarrierGenerator.Stamp(blocks, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var wy = y0 + y;
                var got = blocks[Chunk.Idx(x, y, z)];
                if (x == 5 && y == 5 && z == 5 && !BarrierGenerator.InCore(wy))
                {
                    Assert.Equal(BlockType.Air, got);
                    continue;
                }

                Assert.Equal(BarrierGenerator.IsBarrier(x0 + x, wy, z0 + z) ? barrier : stone, got);
                sawBarrier |= got == barrier;
                sawStone |= got == stone;
            }
        }

        Assert.True(sawBarrier && sawStone, "the ramp chunks hold no mix of barrier and stone");
    }

    [Fact]
    public void OnlyTheIronPickaxeMinesTheBarrier()
    {
        var barrier = BarrierGenerator.BarrierBlock;
        Assert.True(Mining.CanMine(barrier, ContentRegistry.RequireItem("iron_pickaxe")));
        Assert.False(Mining.CanMine(barrier, ContentRegistry.RequireItem("bronze_pickaxe")));
        Assert.False(Mining.CanMine(barrier, null));
        Assert.True(Mining.CanMine(Id("stone"), ContentRegistry.RequireItem("bronze_pickaxe")),
            "the bronze pickaxe must still mine the stone around the band");
    }
}
