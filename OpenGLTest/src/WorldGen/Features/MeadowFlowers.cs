using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// The Dynamic world's meadow flowers, <see cref="FlowerGenerator"/>'s Dynamic path: flowers grow in
/// clumps that a low-frequency clump field (seed offset 262) draws on open forest and steppe grass, thick
/// in a clump's middle and fraying at its rim, with open grass between. A second, coarser field (seed
/// offset 263) picks one kind per region (<see cref="GroundCoverConfig.MeadowFlowerKinds"/>), so a clump is
/// one color. The <c>sunflower</c> kind is a two-tall plant whose head stands in the cell above its stem.
/// A pure function of (x, z) and the seed, so chunks agree without shared state.
/// </summary>
internal static class MeadowFlowers
{
    private const int DensitySalt = 0x5F10C1;

    private static FastNoiseLite _clumpField = null!;
    private static FastNoiseLite _kindField = null!;

    private static readonly ushort[] Kinds;
    private static readonly float[] KindScales;
    private static readonly ushort Sunflower;
    private static readonly ushort SunflowerTop;
    private static readonly ushort Grass;

    static MeadowFlowers()
    {
        Reseed();
        var names = GroundCoverConfig.MeadowFlowerKinds;
        Kinds = new ushort[names.Length];
        KindScales = new float[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            Kinds[i] = ContentRegistry.RequireBlock(names[i].Block).Id;
            KindScales[i] = names[i].DensityScale;
        }
        Sunflower = ContentRegistry.RequireBlock("sunflower").Id;
        SunflowerTop = ContentRegistry.RequireBlock("sunflower_top").Id;
        Grass = ContentRegistry.RequireBlock("grass").Id;
    }

    /// <summary>Builds the two fields from the current seed; called again by <see cref="WorldSeed.Apply"/>.</summary>
    internal static void Reseed()
    {
        _clumpField = TerrainGenerator.MakeNoise(262, GroundCoverConfig.FlowerClumpFrequency);
        _kindField = TerrainGenerator.MakeNoise(263, GroundCoverConfig.FlowerKindFrequency);
    }

    /// <summary>The kind index a raw kind-field value <paramref name="field"/> picks out of
    /// <paramref name="count"/> kinds: equal bands of the spread field, clamped at both ends.</summary>
    internal static int KindIndex(float field, int count) =>
        Math.Clamp((int)(MathUtils.Clamp01(field * GroundCoverConfig.FlowerKindSpread + 0.5f) * count), 0, count - 1);

    /// <summary>The flower block the kind field picks at (x, z), whether or not a flower grows there.</summary>
    internal static ushort KindAt(int x, int z) => Kinds[KindIndex(_kindField.GetNoise(x, z), Kinds.Length)];

    /// <summary>The share of columns a clump at (x, z) grows a flower in, whatever the ground there.</summary>
    internal static float ClumpShareAt(int x, int z) => ClumpShare(_clumpField.GetNoise(x, z));

    /// <summary>
    /// The share of columns a clump grows a flower in at a clump-field value of <paramref name="field"/>:
    /// none at or below <see cref="GroundCoverConfig.FlowerClumpThreshold"/>, the edge share just above it,
    /// rising to the core share <see cref="GroundCoverConfig.FlowerClumpRamp"/> further in.
    /// </summary>
    internal static float ClumpShare(float field)
    {
        if (field <= GroundCoverConfig.FlowerClumpThreshold) return 0f;
        var t = MathUtils.Clamp01((field - GroundCoverConfig.FlowerClumpThreshold) / GroundCoverConfig.FlowerClumpRamp);
        return MathUtils.Lerp(GroundCoverConfig.FlowerClumpEdgeDensity, GroundCoverConfig.FlowerClumpCoreDensity, t);
    }

    /// <summary>
    /// The flower the surface column (x, z) of stored biome <paramref name="biome"/> grows, or air,
    /// before the soil, air and water checks of the stamp. A sunflower is returned as its stem.
    /// </summary>
    internal static ushort FlowerAt(int x, int z, Biome biome)
    {
        // Open forest and steppe only (an oasis grows its own flowers, OasisFlora)
        if (biome is not (Biome.Forest or Biome.Steppe)) return BlockType.Air;
        var share = ClumpShareAt(x, z);
        if (share <= 0f || FeatureExclusion.Intersects(x, z, x, z)) return BlockType.Air;
        share *= MathUtils.SmoothStep(GroundCoverConfig.FlowerOpennessMin, GroundCoverConfig.FlowerOpennessFull,
            TerrainGenerator.ForestOpenness(x, z));
        var k = KindIndex(_kindField.GetNoise(x, z), Kinds.Length);
        share *= KindScales[k];
        var kind = Kinds[k];
        var roll = SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ DensitySalt), 0);
        return roll < share ? kind : BlockType.Air;
    }

    /// <summary>
    /// Stamps the flowers one cell above the heightmap, into air over grass inside this chunk; a
    /// sunflower also needs the air cell above in the same chunk for its head, or it is left out whole.
    /// </summary>
    internal static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var ci = (x << Chunk.SizeShift) | z;
            var height = column.Heights[ci];
            var ly = height + 1 - worldY0;
            // ly == 0 puts the ground in the chunk below, out of reach of a pure per-chunk stamp
            if (ly < 1 || ly >= Chunk.Size || TerrainGenerator.IsBeachHeight(height)) continue;
            var i = Chunk.Idx(x, ly, z);
            if (blocks[i] != BlockType.Air || blocks[Chunk.Idx(x, ly - 1, z)] != Grass) continue;
            if (!SurfaceClearance.Allows(height, 1)) continue;
            var wx = worldX0 + x;
            var wz = worldZ0 + z;
            var flower = FlowerAt(wx, wz, column.Biomes[ci]);
            if (flower == BlockType.Air || TerrainGenerator.IsWaterColumn(wx, wz, height)) continue;
            if (flower == Sunflower)
            {
                if (ly + 1 >= Chunk.Size || !SurfaceClearance.Allows(height, 2)
                    || blocks[Chunk.Idx(x, ly + 1, z)] != BlockType.Air) continue;
                blocks[Chunk.Idx(x, ly + 1, z)] = SunflowerTop;
            }
            blocks[i] = flower;
        }
    }

    /// <summary>Every world y <see cref="Stamp"/> can write: the cell over each column's ground and,
    /// for a sunflower's head, the one above it.</summary>
    internal static StampBand WriteBand(ColumnData column) => new(column.MinHeight + 1, column.MaxHeight + 2);
}
