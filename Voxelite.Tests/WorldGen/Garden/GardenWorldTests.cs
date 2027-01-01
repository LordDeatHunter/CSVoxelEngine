using System.Collections.Generic;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden;

/// <summary>The gardens as the world generates them.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenWorldTests
{
    [Fact]
    public void Every_generated_chunk_holds_the_cells_the_point_query_answers_and_one_whole_waystone() => TestGardens.WithFirst(site =>
    {
        // The whole hill with the path before it, from under the boss's floor to over the hill's top
        const int reach = (int)(GardenConfig.RimMinBlocks - GardenConfig.BlendBlocks);
        var stones = new List<(int X, int Y, int Z)>();
        var written = 0;
        for (var cx = site.CenterX - reach >> Chunk.SizeShift; cx <= site.CenterX + reach >> Chunk.SizeShift; cx++)
        for (var cz = site.CenterZ - reach >> Chunk.SizeShift; cz <= site.CenterZ + reach >> Chunk.SizeShift; cz++)
        for (var cy = site.BaseY - GardenConfig.BossFloorDrop - GardenConfig.ShellBlocks >> Chunk.SizeShift;
             cy <= site.BaseY + GardenConfig.HillMaxRows >> Chunk.SizeShift; cy++)
        {
            var chunk = new Chunk(null!, new System.Numerics.Vector3(cx, cy, cz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            for (var lx = 0; lx < Chunk.Size; lx++)
            for (var ly = 0; ly < Chunk.Size; ly++)
            for (var lz = 0; lz < Chunk.Size; lz++)
            {
                int x = cx * Chunk.Size + lx, y = cy * Chunk.Size + ly, z = cz * Chunk.Size + lz;
                var block = chunk.GetLocalBlock(lx, ly, lz);
                if (block == GardenPalette.Waystone) stones.Add((x, y, z));
                var cell = GardenCells.CellAt(site, x, y, z);
                if (cell < 0) continue;
                written++;
                // Generation seals every loot chest after all stamps
                var state = StructureCell.StateOf(cell);
                if (BlockType.ById[StructureCell.BlockOf(cell)]?.Chest is { HasLoot: true }) state |= ChestProfile.SealedBit;
                if (StructureCell.BlockOf(cell) != block || state != chunk.GetLocalState(lx, ly, lz))
                    Assert.Fail($"({x}, {y}, {z}) holds {BlockType.ById[block]?.Name ?? "air"} where the garden puts "
                                + $"{BlockType.ById[StructureCell.BlockOf(cell)]?.Name ?? "air"}");
            }
        }
        Assert.True(written > 0);
        var stone = Assert.Single(stones);
        Assert.Equal(GardenMouth.WaystoneCell(site), stone);
        // Both halves in one chunk, so a player never finds half a stone at the edge of the loaded world
        Assert.Equal(stone.Y >> Chunk.SizeShift, stone.Y + 1 >> Chunk.SizeShift);
    });
}
