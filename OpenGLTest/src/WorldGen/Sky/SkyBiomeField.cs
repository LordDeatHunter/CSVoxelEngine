namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The sky biome noise (<c>L-13</c>, seed offset 174): a coherent two-octave 2D noise, regions about a zone
/// across, which <see cref="At"/> cuts at <see cref="SkyIslandConfig.SkyFrostMinValue"/> into meadow and frost
/// highland and <see cref="FrostWeight"/> eases across that cut into the sky grass's 0..1 tint. Content-free, so
/// the column compute (<see cref="TerrainGenerator.Compute"/>) stores the weight per chunk column without loading
/// the palettes of <see cref="SkyBiomes"/>. A pure function of (x, z) and the seed.
/// </summary>
public static class SkyBiomeField
{
    private static FastNoiseLite Noise = Build();

    /// <summary>Builds the noise from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed() => Noise = Build();

    private static FastNoiseLite Build() =>
        TerrainGenerator.MakeNoise(174, SkyIslandConfig.SkyBiomeFrequency, octaves: 2);

    /// <summary>The sky biome at column (x, z).</summary>
    public static SkyBiome At(float x, float z) =>
        Noise.GetNoise(x, z) > SkyIslandConfig.SkyFrostMinValue ? SkyBiome.FrostHighland : SkyBiome.Meadow;

    /// <summary>
    /// How frosty the sky is at column (x, z), 0..1: exactly 0 deeper than <see cref="SkyIslandConfig.SkyFrostBlendHalfWidth"/>
    /// into the meadow side of the cut, exactly 1 as deep into the frost side, a smoothstep between, so it is 0.5 on the
    /// line where <see cref="At"/> changes biome and continuous everywhere.
    /// </summary>
    public static float FrostWeight(float x, float z) =>
        MathUtils.SmoothStep(SkyIslandConfig.SkyFrostMinValue - SkyIslandConfig.SkyFrostBlendHalfWidth,
            SkyIslandConfig.SkyFrostMinValue + SkyIslandConfig.SkyFrostBlendHalfWidth, Noise.GetNoise(x, z));
}
