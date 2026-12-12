using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Funky;

/// <summary>
/// Occasional old-alpha terrain: inside a rare regional mask (<see cref="Weight"/>) the surface becomes a 3D density,
/// <c>d = height + 0.5 - y + Reach * weight * noise(x, y, z)</c>, solid where <c>d &gt; 0</c>, so solid can stand
/// above the heightmap (overhangs, arches, spires, a floating lump) and air can open below it (alcoves, the space
/// under an arch). The noise is two 3D fields blended by a clamped selector, the old terrain's trick for flat shelves
/// against sheer walls, sampled on a coarse <see cref="FunkyTerrainConfig.LatticeXZ"/> x <see cref="FunkyTerrainConfig.LatticeY"/>
/// lattice aligned to world coordinates and interpolated, which gives the straight facets of the reference.
/// <see cref="TerrainGenerator.Compute"/> folds the result into the column (<see cref="ColumnData.Funky"/>) and raises
/// each funky column's height to its real top, so every reader of the heightmap (trees, scenery, snow, mobs, the map,
/// skylight) sees the true surface; <see cref="FillColumn"/> lays grass, soil and rock by each cell's own cover.
/// A pure function of position and the seed; the weight is exactly 0 off the mask, where the column stays bit-identical.
/// </summary>
internal static class FunkyTerrain
{
    private static FastNoiseLite _maskNoise = null!;
    private static FastNoiseLite _shapeNoise = null!;
    private static FastNoiseLite _roughNoise = null!;
    private static FastNoiseLite _selectorNoise = null!;
    private static FastNoiseLite _spireNoise = null!;

    static FunkyTerrain() => Reseed();

    /// <summary>Rebuilds the noises from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        _maskNoise = TerrainNoise.MakeNoise(250, FunkyTerrainConfig.MaskFrequency, octaves: 2);
        _shapeNoise = TerrainNoise.MakeNoise(251, FunkyTerrainConfig.ShapeFrequency, FunkyTerrainConfig.ShapeOctaves);
        _roughNoise = TerrainNoise.MakeNoise(252, FunkyTerrainConfig.RoughFrequency, octaves: 2);
        _selectorNoise = TerrainNoise.MakeNoise(253, FunkyTerrainConfig.SelectorFrequency);
        _spireNoise = TerrainNoise.MakeNoise(254, FunkyTerrainConfig.SpireFrequency);
    }

    /// <summary>
    /// 0..1 strength of the funk at a column of final <paramref name="height"/>. Zero in a Legacy world, in the spawn
    /// clearing, over any water (a column holding a level, the ocean, the shore, lake and river footprints), in the
    /// desert (its sand would hang in the air) and the Charred land; elsewhere a regional noise past a threshold that
    /// drops with the land's height, so hills and mountains get funk far more often than plains. Capped so the band
    /// stays above sea level and under the terrain ceiling.
    /// </summary>
    internal static float Weight(float x, float z, int height, Biome biome, float oceanWeight, float desertWeight,
        float surfaceWater, int waterLevel)
    {
        if (FunkyTerrainConfig.Enabled <= 0f || WorldSeed.Profile != WorldGenProfile.Dynamic) return 0f;
        if (waterLevel != TerrainGenerator.NoWater || biome is Biome.Ocean or Biome.Desert or Biome.Charred) return 0f;
        var above = height - WorldGenerationConfig.SeaLevel;
        if (above <= FunkyTerrainConfig.SeaMargin) return 0f;

        var gate = (1f - MathUtils.SmoothStep(0f, WorldGenerationConfig.OceanShoreWeight, oceanWeight))
                   * (1f - MathUtils.SmoothStep(0f, 0.5f, desertWeight))
                   * (1f - MathUtils.SmoothStep(0f, WorldGenerationConfig.WaterBodyThreshold, surfaceWater))
                   * TerrainRelief.DynamicSpawnClear(x, z);
        if (gate <= 0f) return 0f;

        var highland = MathUtils.SmoothStep(FunkyTerrainConfig.LowlandHeight, FunkyTerrainConfig.HighlandHeight, above);
        var threshold = MathUtils.LerpUnclamped(FunkyTerrainConfig.MaskThresholdLowland,
            FunkyTerrainConfig.MaskThresholdHighland, highland);
        var weight = MathUtils.SmoothStep(threshold, threshold + FunkyTerrainConfig.MaskRamp,
            _maskNoise.GetNoise(x, z)) * gate;
        if (weight <= 0f) return 0f;
        // Faded out before the Charred province line by the province field itself, not the biome switch, which
        // would cut a wall into a patch it crosses
        weight *= 1f - MathUtils.SmoothStep(0f, WorldGenerationConfig.VolcanicClassifyThreshold,
            BiomeClassifier.VolcanicProvince(x, z, oceanWeight));
        if (weight <= 0f) return 0f;

        // The band's top sits at most two reaches above the height (see Band): keep it under the ceiling
        var ceilingRoom = (WorldGenerationConfig.DynamicReliefCeilingHeight - height) / (2f * FunkyTerrainConfig.Reach);
        return MathF.Max(0f, MathF.Min(weight, ceilingRoom));
    }

    /// <summary>
    /// The funky cells of one chunk column from its final <paramref name="heights"/> and per-column
    /// <paramref name="weights"/>, or null when every weight is 0. Raises each funky column's height to its band's top.
    /// </summary>
    internal static FunkyColumns? Build(int chunkX, int chunkZ, int[] heights, float[] weights)
    {
        const int count = Chunk.Size * Chunk.Size;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var lowest = int.MaxValue;
        var highest = int.MinValue;
        var spires = new float[count];
        for (var i = 0; i < count; i++)
        {
            if (weights[i] <= 0f) continue;
            spires[i] = FunkyTerrainConfig.SpireLift * weights[i]
                        * Spire(worldX0 + (i >> Chunk.SizeShift), worldZ0 + (i & Chunk.SizeMask));
            var band = Band(heights[i], weights[i], spires[i]);
            lowest = Math.Min(lowest, band.Lo);
            highest = Math.Max(highest, band.Hi);
        }
        if (lowest == int.MaxValue) return null;

        const int sxz = FunkyTerrainConfig.LatticeXZ;
        const int sy = FunkyTerrainConfig.LatticeY;
        const int nxz = Chunk.Size / sxz + 1;
        var y0 = (int)MathF.Floor(lowest / (float)sy) * sy;
        // One layer past the highest cell's own, so its upper interpolation neighbor always exists
        var ny = (highest - y0) / sy + 2;

        var lattice = new float[nxz * nxz * ny];
        for (var lx = 0; lx < nxz; lx++)
        for (var lz = 0; lz < nxz; lz++)
        for (var ly = 0; ly < ny; ly++)
            lattice[(lx * nxz + lz) * ny + ly] = Shape(worldX0 + lx * sxz, y0 + ly * sy, worldZ0 + lz * sxz);

        var bandBase = new int[count];
        var solid = new UInt128[count];
        for (var x = 0; x < Chunk.Size; x++)
        {
            var lx = x / sxz;
            var fx = (x % sxz) / (float)sxz;
            for (var z = 0; z < Chunk.Size; z++)
            {
                var i = (x << Chunk.SizeShift) | z;
                if (weights[i] <= 0f) continue;
                var lz = z / sxz;
                var fz = (z % sxz) / (float)sxz;
                var (lo, hi, reach, center) = Band(heights[i], weights[i], spires[i]);

                var c00 = (lx * nxz + lz) * ny;
                var c01 = (lx * nxz + lz + 1) * ny;
                var c10 = ((lx + 1) * nxz + lz) * ny;
                var c11 = ((lx + 1) * nxz + lz + 1) * ny;
                var bits = UInt128.One;
                for (var y = lo + 1; y <= hi; y++)
                {
                    var ly = (y - y0) / sy;
                    var fy = ((y - y0) % sy) / (float)sy;
                    var n = Trilinear(lattice, c00 + ly, c01 + ly, c10 + ly, c11 + ly, fx, fy, fz);
                    if (Density(center, y, reach, n, spires[i]) > 0f) bits |= UInt128.One << (y - lo);
                }
                bits = Tidy(bits);
                bandBase[i] = lo;
                solid[i] = bits;
                heights[i] = FunkyColumns.TopOf(lo, bits);
            }
        }
        return new FunkyColumns(bandBase, solid, lowest);
    }

    /// <summary>
    /// The band of a column. The density's zero level (<c>Center</c>) is lifted above the height by at least
    /// <see cref="FunkyTerrainConfig.Lift"/> of the reach, and by more on low land, so the band's floor never sinks
    /// within <see cref="FunkyTerrainConfig.SeaMargin"/> of the sea: low land only builds up, high land is also
    /// hollowed. The reach itself grows from <see cref="FunkyTerrainConfig.LowlandReach"/> to
    /// <see cref="FunkyTerrainConfig.Reach"/> with the land's height. The band runs from one cell below the lowest
    /// the noise and the <paramref name="spire"/> lift can raise: at most Reach + (Reach + SpireLift) / UpperSteepness
    /// + 3 cells, inside the 128 bits.
    /// </summary>
    private static (int Lo, int Hi, float Reach, float Center) Band(int height, float weight, float spire)
    {
        var above = height - WorldGenerationConfig.SeaLevel;
        var highland = MathUtils.SmoothStep(FunkyTerrainConfig.LowlandHeight, FunkyTerrainConfig.HighlandHeight, above);
        var reach = MathUtils.LerpUnclamped(FunkyTerrainConfig.LowlandReach, FunkyTerrainConfig.Reach, highland) * weight;
        var lift = Math.Clamp(reach - (above - FunkyTerrainConfig.SeaMargin), FunkyTerrainConfig.Lift * reach, reach);
        var center = height + 0.5f + lift;
        return ((int)MathF.Floor(center - reach) - 1,
            (int)MathF.Ceiling(center + (reach + spire) / FunkyTerrainConfig.UpperSteepness), reach, center);
    }

    /// <summary>
    /// Drops the noise's speckle from a column: a run of one or two solid cells with air above and below (a floating
    /// fleck) becomes air and a lone air cell between two solid ones (a one-block pinhole) becomes solid. Bit 0 stays set.
    /// </summary>
    internal static UInt128 Tidy(UInt128 bits)
    {
        var lone = bits & ~(bits << 1) & ~(bits >> 1);
        // The lower cell of a two-cell run: solid, solid above, air below and air two above
        var pairLow = bits & (bits >> 1) & ~(bits << 1) & ~(bits >> 2);
        var pinhole = ~bits & (bits << 1) & (bits >> 1);
        return ((bits & ~lone & ~pairLow & ~(pairLow << 1)) | pinhole) | UInt128.One;
    }

    /// <summary>
    /// The density of a cell: falls one per block below the center and <see cref="FunkyTerrainConfig.UpperSteepness"/>
    /// per block above it, so the noise reaches less far up than down: fewer, lower floating lumps and no speckle of
    /// stray cells at the top of the band. <paramref name="spire"/> lifts the whole column (a spire's shaft).
    /// </summary>
    private static float Density(float center, int y, float reach, float n, float spire)
    {
        var below = center - y;
        return (below < 0f ? below * FunkyTerrainConfig.UpperSteepness : below) + reach * n + spire;
    }

    /// <summary>
    /// 0..1 spire support of a column: nonzero only on the narrow crests of a 2D noise, so it stands up sheer stone
    /// shafts a few blocks across wherever a crest falls inside a patch.
    /// </summary>
    private static float Spire(float x, float z) =>
        MathUtils.SmoothStep(FunkyTerrainConfig.SpireStart, FunkyTerrainConfig.SpireEnd, _spireNoise.GetNoise(x, z));

    /// <summary>The shape noise at a lattice point, clamped to -1..1 so the band bounds hold exactly.</summary>
    private static float Shape(float x, float y, float z)
    {
        var smooth = _shapeNoise.GetNoise(x, y * FunkyTerrainConfig.ShapeVerticalScale, z);
        var rough = _roughNoise.GetNoise(x, y * FunkyTerrainConfig.RoughVerticalScale, z);
        var select = Math.Clamp(_selectorNoise.GetNoise(x, y, z) * FunkyTerrainConfig.SelectorGain + 0.5f, 0f, 1f);
        return Math.Clamp(MathUtils.LerpUnclamped(smooth, rough, select) * FunkyTerrainConfig.ShapeGain, -1f, 1f);
    }

    private static float Trilinear(float[] l, int c00, int c01, int c10, int c11, float fx, float fy, float fz)
    {
        var a = MathUtils.LerpUnclamped(l[c00], l[c00 + 1], fy);
        var b = MathUtils.LerpUnclamped(l[c01], l[c01 + 1], fy);
        var c = MathUtils.LerpUnclamped(l[c10], l[c10 + 1], fy);
        var d = MathUtils.LerpUnclamped(l[c11], l[c11 + 1], fy);
        return MathUtils.LerpUnclamped(MathUtils.LerpUnclamped(a, b, fz), MathUtils.LerpUnclamped(c, d, fz), fx);
    }

    /// <summary>
    /// Writes one funky column of a chunk: every solid cell of the band takes the top block when nothing covers it,
    /// soil when at most <paramref name="soilDepth"/> cells cover it, rock below (a bare column, soil depth 0, is all
    /// rock; soil is at most <see cref="FunkyTerrainConfig.MaxSoilDepth"/> deep, so carved walls show stone), so an arch's crown and the floor under it both wear grass while its underside is soil and stone.
    /// </summary>
    internal static void FillColumn(ushort[] blocks, int x, int z, int lowerBoundY, int bandBase, UInt128 solid,
        ushort topBlock, ushort soilBlock, int soilDepth)
    {
        var top = FunkyColumns.TopOf(bandBase, solid);
        soilDepth = Math.Min(soilDepth, FunkyTerrainConfig.MaxSoilDepth);
        for (var ly = 0; ly < Chunk.Size; ly++)
        {
            var y = lowerBoundY + ly;
            if (y > top) break;
            if (!FunkyColumns.IsSolid(bandBase, solid, y)) continue;
            var cover = FunkyColumns.CoverAbove(bandBase, solid, y);
            blocks[Chunk.Idx(x, ly, z)] = soilDepth == 0 ? TerrainGenerator.RockBlock
                : cover == 0 ? topBlock
                : cover <= soilDepth ? soilBlock
                : TerrainGenerator.RockBlock;
        }
    }
}
