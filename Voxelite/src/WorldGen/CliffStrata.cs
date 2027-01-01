using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Alps;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Ranges;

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
    private static readonly ushort RedSandstone = ContentRegistry.RequireBlock("red_sandstone").Id;
    private static readonly ushort FrostStone = ContentRegistry.RequireBlock("frost_stone").Id;
    private static readonly ushort Permafrost = ContentRegistry.RequireBlock("permafrost").Id;
    private static readonly ushort Limestone = ContentRegistry.RequireBlock("limestone").Id;
    private static readonly ushort Overgrown = ContentRegistry.RequireBlock("overgrown_stone").Id;

    /// <summary>Temperate bands, one entry per band index modulo its length; stone dominates so a face still
    /// reads as rock, the dirt and clay stripes are the contrast.</summary>
    private static readonly ushort[] Temperate = [Stone, Dirt, Stone, Stone, OchreClay, Stone];

    private static readonly ushort[] Cold = [Stone, FrostStone, Stone, Permafrost, Stone, FrostStone];

    /// <summary>A rock tower's faces (<see cref="RockTowers"/>): pale limestone with gray beds on a Dolomite, and
    /// mossy, overgrown beds on a karst tower.</summary>
    private static readonly ushort[] Dolomite = [Limestone, Limestone, Stone, Limestone, Limestone, Limestone, Stone];

    /// <summary>A craggy range's faces (<see cref="CraggyRanges"/>): the biome's own bands far apart in gray stone, so a
    /// big wall reads as one mass of rock.</summary>
    private static readonly ushort[] CraggyTemperate =
        [Stone, Stone, Stone, Stone, Stone, OchreClay, Stone, Stone, Stone, Stone, Stone, Stone, Stone];

    private static readonly ushort[] CraggyArid =
        [Stone, Stone, Stone, Stone, RedSandstone, Stone, Stone, Stone, Stone, Stone, OchreClay, Stone, Stone, Stone];

    private static readonly ushort[] CraggyCold =
        [Stone, Stone, FrostStone, Stone, Stone, Stone, Stone, Permafrost, Stone, Stone, Stone, Stone];

    private static readonly ushort[] Karst = [Limestone, Limestone, Overgrown, Limestone, Limestone, Stone, Limestone];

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
    internal static ushort BlockAt(float offset, int y, Biome biome) => BandOf(PaletteOf(biome), offset, y);

    private static ushort[] PaletteOf(Biome biome) => biome is Biome.Frozen or Biome.Taiga ? Cold : Temperate;

    private static ushort[] CraggyPaletteOf(Biome biome) =>
        biome is Biome.Frozen or Biome.Taiga ? CraggyCold
        : TerrainStrata.IsArid(biome) ? CraggyArid
        : CraggyTemperate;

    private static ushort BandOf(ushort[] palette, float offset, int y)
    {
        var band = (int)MathF.Floor((y + offset) / WorldGenerationConfig.CliffStrataBandBlocks);
        return palette[((band % palette.Length) + palette.Length) % palette.Length];
    }

    // The lowest ground of the four cardinal neighbor columns, reading a neighbor chunk column only when the
    // column sits on this one's edge (each neighbor fetched once per chunk)
    private static int LowestNeighbor(ColumnData column, int cx, int cz, int x, int z, ref ColumnData? west,
        ref ColumnData? east, ref ColumnData? north, ref ColumnData? south)
    {
        var columnIndex = (x << Chunk.SizeShift) | z;
        var lowest = column.Heights[columnIndex];
        lowest = Math.Min(lowest, x > 0 ? column.Heights[columnIndex - Chunk.Size]
            : (west ??= ColumnCache.Get(cx - 1, cz)).Heights[columnIndex + (Chunk.SizeMask << Chunk.SizeShift)]);
        lowest = Math.Min(lowest, x < Chunk.SizeMask ? column.Heights[columnIndex + Chunk.Size]
            : (east ??= ColumnCache.Get(cx + 1, cz)).Heights[columnIndex - (Chunk.SizeMask << Chunk.SizeShift)]);
        lowest = Math.Min(lowest, z > 0 ? column.Heights[columnIndex - 1]
            : (north ??= ColumnCache.Get(cx, cz - 1)).Heights[columnIndex + Chunk.SizeMask]);
        lowest = Math.Min(lowest, z < Chunk.SizeMask ? column.Heights[columnIndex + 1]
            : (south ??= ColumnCache.Get(cx, cz + 1)).Heights[columnIndex - Chunk.SizeMask]);
        return lowest;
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
            var craggy = column.Craggy?[columnIndex] == true;
            var alpine = column.Alpine?[columnIndex] ?? CraggySurface.Land;
            if (!Bands(biome) && !craggy && alpine == CraggySurface.Land) continue;
            var height = column.Heights[columnIndex];
            if (height <= lowerBoundY) continue;
            if (alpine != CraggySurface.Land)
            {
                var beside = LowestNeighbor(column, cx, cz, x, z, ref west, ref east, ref north, ref south);
                AlpineSkin.Lay(blocks, x, z, lowerBoundY, height, beside, OffsetAt(worldX0 + x, worldZ0 + z), alpine);
                continue;
            }

            // Bare rock bands to the full depth; a soiled column only where a neighbor's ground is lower, which
            // is where its rock shows as a cliff face. A rock tower's face bands all the way down to its foot.
            var worldX = worldX0 + x;
            var worldZ = worldZ0 + z;
            var tower = RockTowers.KindAt(worldX, worldZ);
            var floor = height - WorldGenerationConfig.StrataMaxDepth;
            if (column.DirtDepth[columnIndex] != 0 || tower is not null)
            {
                var lowest = LowestNeighbor(column, cx, cz, x, z, ref west, ref east, ref north, ref south);
                if (tower is not null) floor = Math.Min(floor, lowest);
                else if (height - lowest < WorldGenerationConfig.CliffStrataMinDrop) continue;
                else floor = Math.Max(floor, lowest);
            }

            var firstY = Math.Max(lowerBoundY, floor);
            var lastY = Math.Min(chunkTop, height);
            if (firstY > lastY) continue;
            var offset = OffsetAt(worldX, worldZ);
            var palette = tower switch
            {
                RockTowerKind.Dolomite => Dolomite,
                RockTowerKind.Karst => Karst,
                _ => craggy ? CraggyPaletteOf(biome) : PaletteOf(biome),
            };
            for (var y = firstY; y <= lastY; y++)
            {
                var index = Chunk.Idx(x, y & Chunk.SizeMask, z);
                if (blocks[index] != Stone
                    || caves is not null && caves.Cells[index] != (byte)CaveBiome.Plain) continue;
                blocks[index] = BandOf(palette, offset, y);
            }
        }
    }
}
