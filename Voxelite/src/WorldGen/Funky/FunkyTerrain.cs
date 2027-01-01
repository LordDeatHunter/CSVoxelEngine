using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Funky;

/// <summary>
/// Occasional old-alpha terrain: inside a rare regional mask (<see cref="Weight"/>) the surface becomes a 3D density,
/// <c>d = slope * (center - y) + reach * noise(x, y, z)</c>, solid where <c>d &gt; 0</c>, so solid can stand above the
/// heightmap (shelves cantilevered off a hill, arches, stem overhangs, the odd big floating chunk) and air can open
/// below it (alcoves, the space under an arch). The noise is one low-frequency 3D field squashed in Y (shelves and
/// slabs) and sampled on a coarse <see cref="FunkyTerrainConfig.LatticeXZ"/> x <see cref="FunkyTerrainConfig.LatticeY"/>
/// lattice aligned to world coordinates and interpolated, which gives the straight facets of the reference; the slope
/// is steeper below the center than above it, so the hill stays solid and what the noise raises stays near the top.
/// <see cref="FunkyCleanup"/> then drops the small floating masses and fills the deep hollows, and
/// <see cref="FunkyDrips"/> hangs stone drips under the overhangs.
/// <see cref="TerrainGenerator.Compute"/> folds the result into the column (<see cref="ColumnData.Funky"/>) and raises
/// each funky column's height to its real top, so every reader of the heightmap (trees, scenery, snow, mobs, the map,
/// skylight) sees the true surface; <see cref="FillColumn"/> lays grass, soil and rock by each cell's own cover.
/// A pure function of position and the seed; the weight is exactly 0 off the mask, where the column stays bit-identical.
/// </summary>
internal static class FunkyTerrain
{
    private static FastNoiseLite _maskNoise = null!;
    private static FastNoiseLite _shapeNoise = null!;

    static FunkyTerrain() => Reseed();

    /// <summary>Rebuilds the noises from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        _maskNoise = TerrainNoise.MakeNoise(250, FunkyTerrainConfig.MaskFrequency, octaves: 2);
        _shapeNoise = TerrainNoise.MakeNoise(251, FunkyTerrainConfig.ShapeFrequency, FunkyTerrainConfig.ShapeOctaves);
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
    /// Whether the funky terrain reshapes any of the inclusive world box, sampled every <paramref name="step"/> blocks
    /// (and on its far edges) on the plain land's height: a sculpted landmark (a spire cluster, a mega arch, a worldgen
    /// anomaly) keeps out of a patch, which would swallow its form or bury its foot, so the funky features stay apart.
    /// Reads the column functions only, never a computed column, so a site verdict can call it.
    /// </summary>
    internal static bool Reshapes(int minX, int minZ, int maxX, int maxZ, int step)
    {
        for (var x = minX; x <= maxX + step - 1; x += step)
        for (var z = minZ; z <= maxZ + step - 1; z += step)
        {
            float px = Math.Min(x, maxX), pz = Math.Min(z, maxZ);
            var biome = TerrainGenerator.BiomeWeights(px, pz, out var ocean, out var desert);
            var height = (int)TerrainGenerator.LandHeightAt(px, pz);
            // Water only takes from the weight, and its lake verdicts are dear: asked where the dry land is funky at all
            if (Weight(px, pz, height, biome, ocean, desert, 0f, TerrainGenerator.NoWater) > 0f
                && Weight(px, pz, height, biome, ocean, desert, TerrainGenerator.SurfaceWaterWeight(px, pz),
                    TerrainGenerator.NoWater) > 0f) return true;
        }
        return false;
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
        for (var i = 0; i < count; i++)
        {
            if (weights[i] <= 0f) continue;
            var band = Band(heights[i], weights[i]);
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
                var (lo, hi, reach, center) = Band(heights[i], weights[i]);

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
                    if (Density(center, y, reach, n) > 0f) bits |= UInt128.One << (y - lo);
                }
                bandBase[i] = lo;
                solid[i] = Tidy(bits);
            }
        }

        FunkyCleanup.Clean(heights, bandBase, solid, lowest, highest);
        for (var i = 0; i < count; i++)
        {
            if (solid[i] == UInt128.Zero) continue;
            solid[i] = FunkyDrips.Hang(solid[i], worldX0 + (i >> Chunk.SizeShift), bandBase[i],
                worldZ0 + (i & Chunk.SizeMask));
            heights[i] = FunkyColumns.TopOf(bandBase[i], solid[i]);
        }
        return new FunkyColumns(bandBase, solid, lowest);
    }

    /// <summary>
    /// The band of a column. The density's zero level (<c>Center</c>) is lifted above the height by at least
    /// <see cref="FunkyTerrainConfig.Lift"/> of the reach, and by more on low land, so the band's floor never sinks
    /// within <see cref="FunkyTerrainConfig.SeaMargin"/> of the sea: low land only builds up, high land is also
    /// hollowed. The reach itself grows from <see cref="FunkyTerrainConfig.LowlandReach"/> to
    /// <see cref="FunkyTerrainConfig.Reach"/> with the land's height. The band runs from one cell below the lowest
    /// the noise can hollow (Reach / LowerSteepness under the center) to the highest it can raise (Reach /
    /// UpperSteepness over it), inside the 128 bits.
    /// </summary>
    private static (int Lo, int Hi, float Reach, float Center) Band(int height, float weight)
    {
        var above = height - WorldGenerationConfig.SeaLevel;
        var highland = MathUtils.SmoothStep(FunkyTerrainConfig.LowlandHeight, FunkyTerrainConfig.HighlandHeight, above);
        var reach = MathUtils.LerpUnclamped(FunkyTerrainConfig.LowlandReach, FunkyTerrainConfig.Reach, highland) * weight;
        var depth = reach / FunkyTerrainConfig.LowerSteepness;
        var lift = Math.Clamp(depth - (above - FunkyTerrainConfig.SeaMargin), FunkyTerrainConfig.Lift * reach, depth);
        var center = height + 0.5f + lift;
        return ((int)MathF.Floor(center - depth) - 1,
            (int)MathF.Ceiling(center + reach / FunkyTerrainConfig.UpperSteepness), reach, center);
    }

    /// <summary>The foot of the band a column of height <paramref name="height"/> gets: solid, whatever its shape.</summary>
    internal static int LowestOf(int height, float weight) => Band(height, weight).Lo;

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
    /// The density of a cell: rises <see cref="FunkyTerrainConfig.LowerSteepness"/> per block below the center, so
    /// the ground under the surface stays solid and the noise only opens alcoves and the space under arches near the
    /// top, and falls <see cref="FunkyTerrainConfig.UpperSteepness"/> per block above it, so what the noise raises
    /// stays near the surface: shelves and arch crowns, not towers.
    /// </summary>
    private static float Density(float center, int y, float reach, float n)
    {
        var below = center - y;
        return below * (below < 0f ? FunkyTerrainConfig.UpperSteepness : FunkyTerrainConfig.LowerSteepness) + reach * n;
    }

    /// <summary>The shape noise at a lattice point, clamped to -1..1 so the band bounds hold exactly.</summary>
    private static float Shape(float x, float y, float z) =>
        Math.Clamp(_shapeNoise.GetNoise(x, y * FunkyTerrainConfig.ShapeVerticalScale, z) * FunkyTerrainConfig.ShapeGain,
            -1f, 1f);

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
    /// rock; soil is at most <see cref="FunkyTerrainConfig.MaxSoilDepth"/> deep, so carved walls show stone). The
    /// bottom <see cref="FunkyTerrainConfig.UndersideRock"/> cells of an overhang are rock whatever their cover, so an
    /// arch's crown and the floor under it both wear grass while a shelf's soil cap sits on a stone underside.
    /// A band standing in water (a mega arch in the sea or a lake) is stone from its floor up to
    /// <paramref name="wetTop"/> (its water level; <see cref="int.MinValue"/> in a dry column) and wears
    /// <paramref name="dryTop"/> over <paramref name="drySoil"/> above it, while the floor itself keeps the water
    /// column's own <paramref name="topBlock"/> and <paramref name="soilBlock"/>. <paramref name="capOnly"/> leaves every
    /// exposed cell but the column's own top bare rock (<see cref="BandCover.CapOnly"/>).
    /// </summary>
    internal static void FillColumn(ushort[] blocks, int x, int z, int lowerBoundY, int bandBase, UInt128 solid,
        ushort topBlock, ushort soilBlock, int soilDepth, int wetTop, ushort dryTop, ushort drySoil, bool capOnly = false)
    {
        var top = FunkyColumns.TopOf(bandBase, solid);
        soilDepth = Math.Min(soilDepth, FunkyTerrainConfig.MaxSoilDepth);
        for (var ly = 0; ly < Chunk.Size; ly++)
        {
            var y = lowerBoundY + ly;
            if (y > top) break;
            if (!FunkyColumns.IsSolid(bandBase, solid, y)) continue;
            if (y > bandBase && y <= wetTop)
            {
                blocks[Chunk.Idx(x, ly, z)] = TerrainGenerator.RockBlock;
                continue;
            }
            var (top0, soil0) = y > bandBase ? (dryTop, drySoil) : (topBlock, soilBlock);
            var cover = FunkyColumns.CoverAbove(bandBase, solid, y);
            // The bottom cells of an overhang show stone under its soil cap, like the old terrain's
            var underside = FunkyColumns.SolidBelow(bandBase, solid, y) < FunkyTerrainConfig.UndersideRock;
            blocks[Chunk.Idx(x, ly, z)] = soilDepth == 0 || (capOnly && y < top - soilDepth) ? TerrainGenerator.RockBlock
                : cover == 0 ? top0
                : cover <= soilDepth && !underside ? soil0
                : TerrainGenerator.RockBlock;
        }
    }
}
