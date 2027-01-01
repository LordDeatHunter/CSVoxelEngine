using System.Collections.Generic;
using VoxelEngine.Content.Loot;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>The wild wheat fields (<see cref="WheatFields"/>).</summary>
public sealed class WheatFieldTests
{
    public WheatFieldTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AFieldsWheatGivesFarLessThanAClumps()
    {
        int field = Harvest("field_wheat"), clump = Harvest("wild_wheat");
        Assert.True(field > 0, "a cleared field gives nothing to start a farm with");
        Assert.True(field * 10 < clump, $"{field} from a field against {clump} from as many clump plants");
    }

    [Fact]
    public void AFieldColorsTheFarLandWithoutRaisingIt()
    {
        ushort wheat = ContentRegistry.RequireBlock("field_wheat").Id, grass = ContentRegistry.RequireBlock("grass").Id;
        var dense = new ushort[Chunk.BlockCount];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            for (var y = 0; y < 8; y++) dense[Chunk.Idx(x, y, z)] = grass;
            dense[Chunk.Idx(x, 8, z)] = wheat;
        }

        var cells = LodChunkCells.FromBlocks(ChunkBlocks.FromDense(dense))!;
        for (var level = 0; level < LodChunkCells.Levels; level++)
        {
            var top = 8 / LodChunkCells.CellBlocks(level);
            Assert.Equal(wheat, cells.Get(level, 0, top - 1, 0));
            Assert.Equal(BlockType.Air, cells.Get(level, 0, top, 0));
        }
    }

    // What breaking a plant in each column of a 64x64 stand drops
    private static int Harvest(string block)
    {
        var id = ContentRegistry.RequireBlock(block).Id;
        var drops = new List<ushort>();
        for (var x = 0; x < 64; x++)
        for (var z = 0; z < 64; z++)
            DropManager.RollLoot(id, new LootContext(x, 20, z), drops);
        return drops.Count;
    }
}
