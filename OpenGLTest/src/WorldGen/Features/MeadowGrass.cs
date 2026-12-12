namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// The Dynamic world's extra tall grass on open grass: where <see cref="DynamicGroundCover"/>'s own
/// weighted roll grows nothing, a low-frequency meadow field (seed offset 261) decides how thick plain
/// tall grass grows, so thick meadows alternate with thinner patches instead of one uniform sprinkle.
/// It only ever adds plain grass, so the fern, tall-fern and bush counts stay what that roll made them.
/// A pure function of (x, z) and the seed.
/// </summary>
internal static class MeadowGrass
{
    private const int DensitySalt = 0x3EAD06;

    private static FastNoiseLite _field = null!;

    static MeadowGrass() => Reseed();

    /// <summary>Builds the meadow field from the current seed; called again by <see cref="WorldSeed.Apply"/>.</summary>
    internal static void Reseed() => _field = TerrainGenerator.MakeNoise(261, GroundCoverConfig.MeadowGrassFrequency);

    /// <summary>
    /// The share of columns that grow meadow grass at a field value of <paramref name="field"/> under a
    /// climate of <paramref name="wetness"/>: <see cref="GroundCoverConfig.MeadowGrassThin"/> at or below
    /// the thin end, <see cref="GroundCoverConfig.MeadowGrassThick"/> at or above the thick end, scaled
    /// down toward <see cref="GroundCoverConfig.MeadowGrassDryScale"/> as the climate dries.
    /// </summary>
    internal static float ShareAt(float field, float wetness) =>
        MathUtils.Lerp(GroundCoverConfig.MeadowGrassThin, GroundCoverConfig.MeadowGrassThick,
            MathUtils.SmoothStep(GroundCoverConfig.MeadowGrassThinAt, GroundCoverConfig.MeadowGrassThickAt, field))
        * MathUtils.Lerp(GroundCoverConfig.MeadowGrassDryScale, 1f, MathUtils.Clamp01(wetness));

    /// <summary>Whether the open-grass column (x, z) of <paramref name="biome"/> grows meadow grass,
    /// before the soil, air and water checks of the stamp.</summary>
    internal static bool Grows(int x, int z, Biome biome)
    {
        if (biome is not (Biome.Forest or Biome.Steppe or Biome.Savanna or Biome.Taiga)) return false;
        if (FeatureExclusion.Intersects(x, z, x, z)) return false;
        TerrainGenerator.Climate(x, z, out _, out var wetness);
        var roll = SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ DensitySalt), 0);
        return roll < ShareAt(_field.GetNoise(x, z), wetness);
    }
}
