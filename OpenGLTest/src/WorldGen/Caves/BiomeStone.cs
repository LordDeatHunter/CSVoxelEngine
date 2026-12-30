using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// Each biome's own stone where the cave biomes leave plain rock, a material-only pass that never changes a cave's
/// shape, its ores or its atmosphere (those keep reading the cave biome map): under a frozen or taiga column the plain
/// stone of the echo cover (the top <see cref="ShallowDepth"/> blocks under the column's top, which the frozen echo
/// leaves alone) becomes the frozen echo's palette (frost stone, permafrost floors), under a desert column the desert
/// echo's (sandstone), so a shallow cave, a cave mouth or a ravine wall wears its biome's rock as the deeper caves
/// already did; and under a Charred column every plain stone cell down to the echo band's mean bottom
/// (<see cref="WorldGenerationConfig.CaveEchoBottomY"/>) becomes charred stone, the province's own rock. Like the cave
/// palette it rewrites only cells that are exactly stone, so soil, sand, snow, ores, pockets, fluids and plants keep
/// theirs. A bare Dynamic desert column (<see cref="TerrainStrata.OwnsColumn"/>) is left to the strata. A pure
/// function of the column and the chunk's own cells.
/// </summary>
internal static class BiomeStone
{
    // A cliff prow is its land's stone down to its belly, like the wall it grows from
    private static int BottomOf(ColumnData column, int index, int bottom) =>
        column.IsProw(index) ? Math.Min(bottom, column.Funky!.Base[index]) : bottom;

    /// <summary>How deep under its column's top the shallow rule reaches: the echo's deepest cover.</summary>
    public const int ShallowDepth = WorldGenerationConfig.CaveEchoCoverBlocks + WorldGenerationConfig.CaveEchoCoverJitterBlocks;

    private static readonly ushort RockBlock = ContentRegistry.RequireBlock("stone").Id;

    private static readonly CaveBiomePalette Charred = new(TerrainGenerator.CharredStoneBlock,
        TerrainGenerator.CharredStoneBlock, TerrainGenerator.CharredStoneBlock, TerrainGenerator.CharredStoneBlock,
        TerrainGenerator.CharredStoneBlock, 0);

    /// <summary>The cave palette a column of <paramref name="surface"/> wears from <paramref name="bottom"/> up to its
    /// top <paramref name="height"/>; false for a biome whose stone is plain stone.</summary>
    public static bool RuleOf(Biome surface, int height, out CaveBiomePalette palette, out int bottom)
    {
        switch (surface)
        {
            case Biome.Frozen or Biome.Taiga:
                palette = CaveBiomes.Palette(CaveBiome.FrozenEcho);
                bottom = height - ShallowDepth;
                return true;
            case Biome.Desert:
                palette = CaveBiomes.Palette(CaveBiome.DesertEcho);
                bottom = height - ShallowDepth;
                return true;
            case Biome.Charred:
                palette = Charred;
                bottom = Math.Min(WorldGenerationConfig.CaveEchoBottomY, height - ShallowDepth);
                return true;
            default:
                palette = default;
                bottom = height;
                return false;
        }
    }

    /// <summary>The world y band <see cref="Stamp"/> can write over <paramref name="column"/>: from the deepest bottom
    /// of a column with a rule up to the tallest such top; empty when no column has one.</summary>
    public static StampBand WriteBand(ColumnData column)
    {
        var min = int.MaxValue;
        var max = int.MinValue;
        for (var i = 0; i < column.Heights.Length; i++)
        {
            var height = column.Heights[i];
            if (!RuleOf(column.Biomes[i], height, out _, out var bottom)) continue;
            min = Math.Min(min, BottomOf(column, i, bottom));
            max = Math.Max(max, height);
        }
        return new StampBand(min, max);
    }

    /// <summary>Rewrites the plain stone of the chunk at world origin (worldX0, worldY0, worldZ0) that its column's
    /// biome owns (<see cref="RuleOf"/>) with that biome's palette, each cell's role read in place.</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        var chunkTop = worldY0 + Chunk.SizeMask;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            var height = column.Heights[i];
            if (!RuleOf(column.Biomes[i], height, out var palette, out var bottom)) continue;
            // An exposed arid wall wears the strata bands (TerrainStrata stamps it later)
            if (TerrainStrata.OwnsColumn(column, i, worldX0 + x, worldZ0 + z)) continue;
            var from = Math.Max(BottomOf(column, i, bottom), worldY0);
            var to = Math.Min(height, chunkTop);
            for (var wy = from; wy <= to; wy++)
            {
                var idx = Chunk.Idx(x, wy - worldY0, z);
                if (blocks[idx] != RockBlock) continue;
                blocks[idx] = CaveBiomes.BlockFor(palette, CaveBiomes.RoleAt(blocks, x, wy - worldY0, z),
                    worldX0 + x, wy, worldZ0 + z);
            }
        }
    }
}
