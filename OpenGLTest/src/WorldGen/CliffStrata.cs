using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen;

/// <summary>
/// Wavy rock bands on the exposed rock of the non-arid land: a mountain's bare crest, a ravine wall and any
/// cliff face (a cell standing above a cardinal neighbor column's ground). The band is chosen from
/// <c>y + warp(x, z) + tilt</c> where the warp is one low-frequency 2D noise read per column, so the bands sweep
/// and tilt across a face instead of lying flat. Only the plain stone left after the carvers, ores, cave features
/// and the cave palettes is replaced (ores, air, fluids, soil and every feature keep their cells), and only
/// Dynamic worlds band, so flat ground keeps its normal layers and a Legacy world generates as it was saved. The
/// arid biomes keep their own stronger <see cref="TerrainStrata"/> bands. A pure function of position, biome and
/// the seed.
/// </summary>
internal static class CliffStrata
{
    private static readonly ushort Dirt = TerrainGenerator.SoilBlock;
    private static readonly ushort Stone = TerrainGenerator.RockBlock;
    private static readonly ushort OchreClay = ContentRegistry.RequireBlock("ochre_clay").Id;
    private static readonly ushort FrostStone = ContentRegistry.RequireBlock("frost_stone").Id;
    private static readonly ushort Permafrost = ContentRegistry.RequireBlock("permafrost").Id;

    /// <summary>Temperate bands, one entry per band index modulo its length; stone dominates so a face still
    /// reads as rock, the dirt and clay stripes are the contrast.</summary>
    private static readonly ushort[] Temperate = [Stone, Dirt, Stone, Stone, OchreClay, Stone];

    private static readonly ushort[] Cold = [Stone, FrostStone, Stone, Permafrost, Stone, FrostStone];

    /// <summary>Whether the biome's exposed rock wears these bands (the arid ones have their own, the sea floor
    /// and the Charred crust keep their rock).</summary>
    internal static bool Bands(Biome biome) =>
        biome is not (Biome.Ocean or Biome.Charred) && !TerrainStrata.IsArid(biome);

    /// <summary>The vertical shift of the bands at a column: the warp noise plus a slight tilt.</summary>
    internal static float OffsetAt(int x, int z) =>
        TerrainNoise.StrataNoise.GetNoise(x * WorldGenerationConfig.CliffStrataWarpScale, z * WorldGenerationConfig.CliffStrataWarpScale)
        * WorldGenerationConfig.CliffStrataWarpBlocks
        + x * WorldGenerationConfig.CliffStrataTiltX + z * WorldGenerationConfig.CliffStrataTiltZ;

    /// <summary>The band material at world height <paramref name="y"/> for a column whose
    /// <see cref="OffsetAt"/> is <paramref name="offset"/>.</summary>
    internal static ushort BlockAt(float offset, int y, Biome biome)
    {
        var palette = biome is Biome.Frozen or Biome.Taiga ? Cold : Temperate;
        var band = (int)MathF.Floor((y + offset) / WorldGenerationConfig.CliffStrataBandBlocks);
        return palette[((band % palette.Length) + palette.Length) % palette.Length];
    }

    /// <summary>Bands the chunk at world origin (worldX0, lowerBoundY, worldZ0).</summary>
    internal static void Stamp(ushort[] blocks, ColumnData column, CaveBiomeMap? caves,
        int worldX0, int lowerBoundY, int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || lowerBoundY > column.MaxHeight) return;

        var cx = worldX0 >> Chunk.SizeShift;
        var cz = worldZ0 >> Chunk.SizeShift;
        ColumnData? west = null, east = null, north = null, south = null;
        var chunkTop = lowerBoundY + Chunk.SizeMask;

        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var columnIndex = (x << Chunk.SizeShift) | z;
            var biome = column.Biomes[columnIndex];
            if (!Bands(biome)) continue;
            var height = column.Heights[columnIndex];
            if (height <= lowerBoundY) continue;

            // Bare rock bands to the full depth; a soiled column only where a neighbor's ground is lower, which
            // is where its rock shows as a cliff face
            var floor = height - WorldGenerationConfig.StrataMaxDepth;
            if (column.DirtDepth[columnIndex] != 0)
            {
                var lowest = height;
                lowest = Math.Min(lowest, x > 0 ? column.Heights[columnIndex - Chunk.Size]
                    : (west ??= ColumnCache.Get(cx - 1, cz)).Heights[columnIndex + (Chunk.SizeMask << Chunk.SizeShift)]);
                lowest = Math.Min(lowest, x < Chunk.SizeMask ? column.Heights[columnIndex + Chunk.Size]
                    : (east ??= ColumnCache.Get(cx + 1, cz)).Heights[columnIndex - (Chunk.SizeMask << Chunk.SizeShift)]);
                lowest = Math.Min(lowest, z > 0 ? column.Heights[columnIndex - 1]
                    : (north ??= ColumnCache.Get(cx, cz - 1)).Heights[columnIndex + Chunk.SizeMask]);
                lowest = Math.Min(lowest, z < Chunk.SizeMask ? column.Heights[columnIndex + 1]
                    : (south ??= ColumnCache.Get(cx, cz + 1)).Heights[columnIndex - Chunk.SizeMask]);
                if (height - lowest < WorldGenerationConfig.CliffStrataMinDrop) continue;
                floor = Math.Max(floor, lowest);
            }

            var firstY = Math.Max(lowerBoundY, floor);
            var lastY = Math.Min(chunkTop, height);
            if (firstY > lastY) continue;
            var offset = OffsetAt(worldX0 + x, worldZ0 + z);
            for (var y = firstY; y <= lastY; y++)
            {
                var index = Chunk.Idx(x, y & Chunk.SizeMask, z);
                if (blocks[index] != Stone
                    || caves is not null && caves.Cells[index] != (byte)CaveBiome.Plain) continue;
                blocks[index] = BlockAt(offset, y, biome);
            }
        }
    }
}
