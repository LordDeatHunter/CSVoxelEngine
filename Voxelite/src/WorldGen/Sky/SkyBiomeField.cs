namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The sky biome noise (<c>L-13</c>, seed offset 174): a coherent two-octave 2D noise, regions about a zone
/// across, which <see cref="At"/> cuts at <see cref="SkyIslandConfig.SkyFrostMinValue"/> into meadow and frost
/// highland and <see cref="FrostWeight"/> eases across that cut into the sky grass's 0..1 tint. Content-free, so
/// the column compute (<see cref="TerrainGenerator.Compute"/>) stores the weight per chunk column without loading
/// the palettes of <see cref="SkyBiomes"/>. A second noise of its own (243) holds the balancing stones over both, in Dynamic
/// worlds (<see cref="StonesWeight"/>). A pure function of (x, z) and the seed.
/// </summary>
public static class SkyBiomeField
{
    // How far under its cut the stones' noise can be at the rim of an island whose middle lies in the biome
    private const float StonesRimSlack = 0.45f;

    private static FastNoiseLite Noise = Build();
    private static FastNoiseLite Stones = BuildStones();

    /// <summary>Builds the noises from the current seed (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        Noise = Build();
        Stones = BuildStones();
    }

    private static FastNoiseLite BuildStones() => TerrainGenerator.MakeNoise(243, SkyGroundConfig.StonesFrequency);

    private static FastNoiseLite Build() =>
        TerrainGenerator.MakeNoise(174, SkyIslandConfig.SkyBiomeFrequency, octaves: 2);

    /// <summary>Meadow or frost highland at column (x, z): the climate of the sky, whatever stands on it.</summary>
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

    /// <summary>How far column (x, z) lies in the balancing stones, 0..1: 0.5 on the line where the biome starts, easing over
    /// <see cref="SkyGroundConfig.StonesBlendHalfWidth"/> to either side.</summary>
    public static float StonesWeight(float x, float z) =>
        MathUtils.SmoothStep(SkyGroundConfig.StonesMinValue - SkyGroundConfig.StonesBlendHalfWidth,
            SkyGroundConfig.StonesMinValue + SkyGroundConfig.StonesBlendHalfWidth, Stones.GetNoise(x, z));

    /// <summary>Whether an island reaching over column (x, z) may wear the balancing stones: the cheap first question of a
    /// stone's site.</summary>
    internal static bool StonesNear(float x, float z) => Stones.GetNoise(x, z) > SkyGroundConfig.StonesMinValue - StonesRimSlack;
}
