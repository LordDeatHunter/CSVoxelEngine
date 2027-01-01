using System;

namespace VoxelEngine.WorldGen.Desert;

/// <summary>
/// The Dynamic desert's life field, a pure function of (x, z) and the seed: a low-frequency noise
/// (<see cref="TerrainNoise.DesertLifeNoise"/>) eased to 0..1 and multiplied by the erg's retention,
/// so a sand sea is always dead. Below <see cref="DesertConfig.DeadBelow"/> nothing grows (bare dunes,
/// bones and skeletons); the plain desert keeps its sparse cactus clumps; the lively stretches
/// (<see cref="LivelyShare"/>) fill with wildflowers, grasses, shrubs, agaves, barrel cacti and
/// saguaro groves on red sand. Every share is a smoothstep of the one life value, so the zones blend
/// into each other. Legacy worlds read none of it: <see cref="Life"/> is 1 there and every gate
/// returns its Legacy answer.
/// </summary>
public static class DesertZones
{
    /// <summary>The life noise eased to 0..1, before the erg; 1 on a Legacy world.</summary>
    internal static float LifeField(float x, float z) =>
        WorldSeed.Profile != WorldGenProfile.Dynamic
            ? 1f
            : MathUtils.SmoothStep(DesertConfig.LifeNoiseStart, DesertConfig.LifeNoiseFull,
                TerrainNoise.DesertLifeNoise.GetNoise(x, z));

    /// <summary>How alive the desert is at (x, z), 0 (a dead sand sea) to 1 (a flowered stretch).</summary>
    public static float Life(float x, float z)
    {
        var field = LifeField(x, z);
        if (field <= 0f) return 0f;
        BiomeClassifier.BiomeWeights(x, z, out _, out var desertWeight);
        return field * ErgSurvival(x, z, desertWeight);
    }

    // The share of life a sand sea leaves: it falls from 1 at the erg's edge to exactly 0 at
    // DesertConfig.ErgDeadWeight, well inside the strength of a hard core, so a sand sea is dead throughout
    private static float ErgSurvival(float x, float z, float desertWeight) =>
        1f - MathUtils.SmoothStep(0f, DesertConfig.ErgDeadWeight, TerrainErg.Weight(x, z, desertWeight));

    /// <summary>Whether (x, z) is dead desert, where no plant grows.</summary>
    public static bool IsDead(float life) => life < DesertConfig.DeadBelow;

    /// <summary>The plain desert's plants' share of their density: exactly 0 on dead sand, 1 from
    /// <see cref="DesertConfig.ClumpLifeFull"/> up.</summary>
    public static float FloraShare(float life) =>
        IsDead(life) ? 0f : MathUtils.SmoothStep(DesertConfig.DeadBelow, DesertConfig.ClumpLifeFull, life);

    /// <summary>The lively stretch's share, 0 outside it: its ground cover, red ground and saguaro groves.</summary>
    public static float LivelyShare(float life) =>
        MathUtils.SmoothStep(DesertConfig.LivelyStart, DesertConfig.LivelyFull, life);

    /// <summary>
    /// The share of its density a tree species with <c>desertLife</c> keeps: 0 on dead sand,
    /// <see cref="DesertConfig.PlainTreeShare"/> in the plain desert, 1 in a lively stretch.
    /// </summary>
    public static float TreeShare(float life) =>
        FloraShare(life) * (DesertConfig.PlainTreeShare + (1f - DesertConfig.PlainTreeShare) * LivelyShare(life));

    /// <summary>
    /// Whether a desert column's surface is red sand: its life plus a small-scale noise dither (the
    /// biome dither noise, read on its own scale) passes <see cref="DesertConfig.RedGroundLife"/>, so the red
    /// ground frays into ragged tongues at its edge. Dynamic only; reads the erg only where the cheap noise could pass.
    /// </summary>
    public static bool RedGroundAt(int x, int z)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        var dither = 0.5f * TerrainNoise.BiomeDitherNoise.GetNoise(x * 0.6f + 913f, z * 0.6f - 377f)
                     * DesertConfig.RedGroundDither;
        var field = LifeField(x, z);
        if (field + dither <= DesertConfig.RedGroundLife) return false;
        return Life(x, z) + dither > DesertConfig.RedGroundLife;
    }

    /// <summary>
    /// A dune's cross-section at <paramref name="phase"/> (0..1 along the wind): a windward rise over
    /// <paramref name="stossShare"/> of the wavelength that steepens toward a sharp brink (eased by
    /// <see cref="DesertConfig.DuneEase"/>), then a straight steep slip face. 0 in the trough, 1 on the crest.
    /// </summary>
    internal static float DuneProfile(float phase, float stossShare)
    {
        if (phase >= stossShare) return (1f - phase) / (1f - stossShare);
        var s = phase / stossShare;
        // s^2 steepens toward the brink; the straight share keeps the toe from going flat
        return MathUtils.Lerp(s, s * s, DesertConfig.DuneEase);
    }

    /// <summary>
    /// The height a transverse ridge adds at (x, z): sharp-crested ridges across the sand sea's wind
    /// over the dead plain desert, fading in with the desert weight, out across a sand sea (which has
    /// its own big dunes) and out into the lively stretches. Exactly 0 where any of those weights is 0
    /// and on Legacy worlds.
    /// </summary>
    internal static float RidgeDelta(float x, float z, float desertWeight, float erg)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || desertWeight <= DesertConfig.RidgeDesertStart || erg >= 1f)
            return 0f;
        var weight = MathUtils.SmoothStep(DesertConfig.RidgeDesertStart, DesertConfig.RidgeDesertFull, desertWeight)
                     * (1f - erg)
                     * (1f - MathUtils.SmoothStep(DesertConfig.RidgeLifeStart, DesertConfig.RidgeLifeEnd, LifeField(x, z)));
        if (weight <= 0f) return 0f;
        var wind = x * 0.8f + z * 0.6f;
        var warp = TerrainNoise.ErgRidgeNoise.GetNoise(x * 1.7f, z * 1.7f) * DesertConfig.RidgeWarp;
        var phase = (wind + warp) / DesertConfig.RidgeWavelength;
        phase -= MathF.Floor(phase);
        return weight * TerrainRelief.DynamicSpawnClear(x, z) * DesertConfig.RidgeAmplitude
               * (DuneProfile(phase, DesertConfig.RidgeStossShare) - 0.5f);
    }
}
