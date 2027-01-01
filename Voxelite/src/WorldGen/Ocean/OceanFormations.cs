using System;
using System.Buffers;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;

namespace VoxelEngine.WorldGen.Ocean;

/// <summary>
/// The Dynamic deep ocean's 3D rock: overhanging shelves and arches standing on the sea floor, in
/// regional patches. Unlike <see cref="OceanRelief"/> it is not part of the heightmap: it adds rock
/// into the source water above each column's floor, so the dressed floor stays underneath and an
/// undercut or a span is real. Two fields decide a cell, both sampled on a world-aligned lattice
/// of <see cref="Stride"/> blocks and blended trilinearly (so chunks agree at their seams): a
/// y-squashed shelf noise, mixed with a per-column anchor, whose threshold rises with the height above the floor, and a pair of
/// noises whose common zero line is a winding tube of rock, an arch. A low-frequency mask leaves
/// most of the ocean without any, and the strength fades in with depth, so the shelf and the shore
/// keep an open floor. A pure function of world position, the column's floor and the seed; it only
/// replaces source water (state 0) of its own chunk.
/// </summary>
internal static class OceanFormations
{
    private const int Stride = WorldFeatureConfig.OceanFormationStride;
    private const int Mask = Stride - 1;
    private const int Grid = Chunk.Size / Stride + 1;   // lattice points per axis, both chunk faces included
    private const int GridSq = Grid * Grid;
    private const int GridCount = Grid * GridSq;
    private const float InvStride = 1f / Stride;
    private const int ChShelf = 0;
    private const int ChArchA = 1;
    private const int ChArchB = 2;
    private const int Channels = 3;

    private static FastNoiseLite Shelf;
    private static FastNoiseLite ArchA;
    private static FastNoiseLite ArchB;
    private static FastNoiseLite Region;
    private static FastNoiseLite Mode;
    private static FastNoiseLite Anchor;

    static OceanFormations() => Reseed();

    /// <summary>Builds the fields from the current seed: once statically, and again by <see cref="WorldSeed.Apply"/>.</summary>
    internal static void Reseed()
    {
        Shelf = TerrainNoise.MakeNoise(211, WorldFeatureConfig.OceanShelfFrequency, octaves: 2);
        ArchA = TerrainNoise.MakeNoise(212, WorldFeatureConfig.OceanArchFrequency);
        ArchB = TerrainNoise.MakeNoise(213, WorldFeatureConfig.OceanArchFrequency);
        Region = TerrainNoise.MakeNoise(214, WorldFeatureConfig.OceanFormationRegionFrequency);
        Mode = TerrainNoise.MakeNoise(215, WorldFeatureConfig.OceanFormationModeFrequency);
        Anchor = TerrainNoise.MakeNoise(216, WorldFeatureConfig.OceanShelfAnchorFrequency, octaves: 2);
    }

    // Dynamic's final ocean floor is no lower than the basin, trench and abyss sum, and a formation
    // stands above its floor and below the top sea cells, so this band holds every possible write.
    internal static StampBand WriteBand() => new(
        (int)(WorldGenerationConfig.DynamicOceanFloorHeight - WorldGenerationConfig.DynamicTrenchDepth
              - WorldGenerationConfig.DynamicAbyssDepth) + 1,
        WorldGenerationConfig.SeaLevel - WorldFeatureConfig.OceanFormationTopClearance);

    /// <summary>Writes this chunk's share of the formations into its source water.</summary>
    internal static void Stamp(ushort[] blocks, byte[]? state, ColumnData column,
        int worldX0, int worldY0, int worldZ0)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || !WorldGenerationConfig.WaterEnabled) return;

        // The 2D half first: most chunks hold no admitted column and never sample the lattice
        Span<float> strengths = stackalloc float[Chunk.Size * Chunk.Size];
        Span<float> archShares = stackalloc float[Chunk.Size * Chunk.Size];
        Span<float> anchors = stackalloc float[Chunk.Size * Chunk.Size];
        var top = WorldGenerationConfig.SeaLevel - WorldFeatureConfig.OceanFormationTopClearance;
        var any = false;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var floorY = column.Heights[ci];
            strengths[ci] = 0f;
            if (floorY + 1 > worldY0 + Chunk.Size - 1 || Math.Min(floorY + WorldFeatureConfig.OceanFormationReach, top) < worldY0)
                continue;
            strengths[ci] = ColumnStrength(worldX0 + x, worldZ0 + z, column.Biomes[ci] == Biome.Ocean,
                column.WaterLevel[ci], floorY, out archShares[ci]);
            if (strengths[ci] <= 0f) continue;
            anchors[ci] = Anchor.GetNoise(worldX0 + x, worldZ0 + z);
            any = true;
        }
        if (!any) return;

        var samples = ArrayPool<float>.Shared.Rent(Channels * GridCount);
        try
        {
            SampleLattice(samples, worldX0, worldY0, worldZ0);
            var water = TerrainGenerator.SeaBlock;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var ci = (x << Chunk.SizeShift) | z;
                if (strengths[ci] <= 0f) continue;
                var floorY = column.Heights[ci];
                var rock = RockFor(floorY);
                var from = Math.Max(0, floorY + 1 - worldY0);
                var to = Math.Min(Chunk.Size - 1, top - worldY0);
                for (var y = from; y <= to; y++)
                {
                    var index = Chunk.Idx(x, y, z);
                    if (blocks[index] != water || state is not null && state[index] != 0) continue;
                    if (!IsRock(ShelfValue(Blend(samples, ChShelf, x, y, z), anchors[ci]), Blend(samples, ChArchA, x, y, z),
                            Blend(samples, ChArchB, x, y, z), worldY0 + y - floorY, strengths[ci], archShares[ci]))
                        continue;
                    blocks[index] = rock;
                }
            }
        }
        finally
        {
            ArrayPool<float>.Shared.Return(samples);
        }
    }

    /// <summary>
    /// Whether the generated cell (x, y, z) of a column with this floor is formation rock, before
    /// the stamp's source-water check: exactly what <see cref="Stamp"/> decides for it.
    /// </summary>
    internal static bool IsRockAt(int x, int y, int z, bool ocean, int waterLevel, int floorY)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || y <= floorY
            || y > WorldGenerationConfig.SeaLevel - WorldFeatureConfig.OceanFormationTopClearance)
            return false;
        var strength = ColumnStrength(x, z, ocean, waterLevel, floorY, out var archShare);
        if (strength <= 0f) return false;
        return IsRock(ShelfValue(PointBlend(Shelf, WorldFeatureConfig.OceanShelfYScale, x, y, z), Anchor.GetNoise(x, z)),
            PointBlend(ArchA, WorldFeatureConfig.OceanArchYScale, x, y, z),
            PointBlend(ArchB, WorldFeatureConfig.OceanArchYScale, x, y, z), y - floorY, strength, archShare);
    }

    /// <summary>
    /// How strongly a column takes formations, 0..1: zero outside the regional mask, for a non-ocean
    /// or non-sea column and at the minimum depth. <paramref name="archShare"/> is how much of the
    /// arch field the region carries.
    /// </summary>
    internal static float ColumnStrength(int x, int z, bool ocean, int waterLevel, int floorY, out float archShare)
    {
        archShare = 0f;
        if (!ocean || waterLevel != WorldGenerationConfig.SeaLevel) return 0f;
        var depth = WorldGenerationConfig.SeaLevel - floorY;
        if (depth <= WorldFeatureConfig.OceanFormationMinDepth) return 0f;
        var region = MathUtils.SmoothStep(WorldFeatureConfig.OceanFormationRegionStart,
            WorldFeatureConfig.OceanFormationRegionEnd, Region.GetNoise(x, z));
        if (region <= 0f) return 0f;

        archShare = MathUtils.SmoothStep(WorldFeatureConfig.OceanArchModeStart,
            WorldFeatureConfig.OceanArchModeEnd, Mode.GetNoise(x, z));
        return region * MathUtils.SmoothStep(WorldFeatureConfig.OceanFormationMinDepth,
            WorldFeatureConfig.OceanFormationFullDepth, depth);
    }

    /// <summary>
    /// The cell rule from the blended fields: <paramref name="above"/> blocks over the floor, in a
    /// column of this strength. The band a column reaches shrinks with its strength; inside it a
    /// shelf needs more noise the higher it stands (so rock hangs off rock below it instead of
    /// floating), and an arch is the tube around the two fields' common zero, thinning to the top.
    /// </summary>
    internal static bool IsRock(float shelf, float archA, float archB, int above, float strength, float archShare)
    {
        if (above < 1 || strength <= 0f) return false;
        var rise = above / (WorldFeatureConfig.OceanFormationReach * strength);
        if (rise >= 1f) return false;
        if (shelf > WorldFeatureConfig.OceanShelfThreshold + rise * WorldFeatureConfig.OceanShelfFalloff) return true;

        var radius = WorldFeatureConfig.OceanArchRadius * archShare * (1f - rise);
        return archA * archA + archB * archB < radius * radius;
    }

    // The shelf field of a cell: the 3D noise mixed with its column's 2D anchor. The anchor is the
    // same at every height, so rock high in a column mostly has the column's own rock under it, and
    // the 3D share undercuts and overhangs that mound instead of leaving plates adrift
    private static float ShelfValue(float noise, float anchor) =>
        MathUtils.Lerp(noise, anchor, WorldFeatureConfig.OceanShelfAnchorShare);

    // Abyssal rock is the charred stone the deep floor's habitats use; everything above it is plain stone
    private static ushort RockFor(int floorY) =>
        WorldGenerationConfig.SeaLevel - floorY >= WorldFeatureConfig.OceanFormationCharredDepth
            ? TerrainGenerator.CharredStoneBlock
            : TerrainGenerator.RockBlock;

    // Lattice points sit on world multiples of Stride, so adjacent chunks sample identical values
    // along their shared face
    private static void SampleLattice(float[] samples, int worldX0, int worldY0, int worldZ0)
    {
        for (var gx = 0; gx < Grid; gx++)
        for (var gy = 0; gy < Grid; gy++)
        for (var gz = 0; gz < Grid; gz++)
        {
            var wx = worldX0 + gx * Stride;
            var wy = worldY0 + gy * Stride;
            var wz = worldZ0 + gz * Stride;
            var g = gx * GridSq + gy * Grid + gz;
            samples[ChShelf * GridCount + g] = Shelf.GetNoise(wx, wy * WorldFeatureConfig.OceanShelfYScale, wz);
            samples[ChArchA * GridCount + g] = ArchA.GetNoise(wx, wy * WorldFeatureConfig.OceanArchYScale, wz);
            samples[ChArchB * GridCount + g] = ArchB.GetNoise(wx, wy * WorldFeatureConfig.OceanArchYScale, wz);
        }
    }

    // The trilinear blend of one channel at the center of local cell (x, y, z)
    private static float Blend(float[] samples, int channel, int x, int y, int z)
    {
        var g = channel * GridCount + (x / Stride) * GridSq + (y / Stride) * Grid + z / Stride;
        return OreNoiseLattice.Trilinear(
            samples[g], samples[g + 1], samples[g + Grid], samples[g + Grid + 1],
            samples[g + GridSq], samples[g + GridSq + 1], samples[g + GridSq + Grid], samples[g + GridSq + Grid + 1],
            Fraction(x), Fraction(y), Fraction(z));
    }

    // The same blend read straight from the noise at a world cell: the corners and fractions Blend uses
    private static float PointBlend(FastNoiseLite noise, float yScale, int x, int y, int z)
    {
        var bx = x & ~Mask;
        var by = y & ~Mask;
        var bz = z & ~Mask;
        float y0 = by * yScale;
        float y1 = (by + Stride) * yScale;
        return OreNoiseLattice.Trilinear(
            noise.GetNoise(bx, y0, bz), noise.GetNoise(bx, y0, bz + Stride),
            noise.GetNoise(bx, y1, bz), noise.GetNoise(bx, y1, bz + Stride),
            noise.GetNoise(bx + Stride, y0, bz), noise.GetNoise(bx + Stride, y0, bz + Stride),
            noise.GetNoise(bx + Stride, y1, bz), noise.GetNoise(bx + Stride, y1, bz + Stride),
            Fraction(x), Fraction(y), Fraction(z));
    }

    // Two's complement masking floors negatives too, so a world and a local coordinate give one fraction
    private static float Fraction(int coordinate) => ((coordinate & Mask) + 0.5f) * InvStride;
}
