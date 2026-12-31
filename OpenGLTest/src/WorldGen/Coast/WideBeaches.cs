using System;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// The wide beaches of a Dynamic world: stretches of warm or temperate sea coast where the shore opens into a broad,
/// nearly level beach (<see cref="Biome.Beach"/>) that runs inland over low dunes and slopes gently under the shallows.
/// A low-frequency noise says how strongly a place is one (<see cref="Strength"/>), 0 on every other coast, in the cold,
/// in the volcanic province, under highlands, on a sea cliff coast, round the spawn and in a Legacy world; the strength widens the beach
/// (<see cref="Weight"/>, 0.5 on its line toward the land) and lays its profile over the land and the sea floor
/// (<see cref="Shape"/>, the exact identity at 0). The part out in the water stays <see cref="Biome.Ocean"/> with a sand
/// shore. A pure, thread-safe function of (x, z) and the seed.
/// </summary>
internal static class WideBeaches
{
    private static FastNoiseLite StretchNoise = null!;
    private static FastNoiseLite EdgeNoise = null!;
    private static FastNoiseLite DuneNoise = null!;
    private static FastNoiseLite GroveNoise = null!;

    // The coast line on the ocean weight's straight ramp
    private static readonly float ShoreRamp = RampOf(WorldGenerationConfig.OceanShoreWeight);

    // The ocean weight at which a beach's floor has wholly become the sea's own
    private static readonly float SeaEnd =
        MathUtils.SmoothStep(0f, 1f, ShoreRamp + BeachConfig.SeaBlendEnd);

    static WideBeaches() => Reseed();

    /// <summary>Builds the noises from the current seed: once statically, and again by <see cref="WorldSeed.Apply"/>.</summary>
    internal static void Reseed()
    {
        StretchNoise = TerrainNoise.MakeNoise(BeachConfig.StretchSeedOffset, BeachConfig.StretchFrequency);
        EdgeNoise = TerrainNoise.MakeNoise(BeachConfig.EdgeSeedOffset, BeachConfig.EdgeFrequency, octaves: 2);
        DuneNoise = TerrainNoise.MakeNoise(BeachConfig.DuneSeedOffset, BeachConfig.DuneFrequency, octaves: 2);
        GroveNoise = TerrainNoise.MakeNoise(BeachConfig.GroveSeedOffset, BeachConfig.GroveFrequency);
    }

    /// <summary>How thick the palms stand at (x, z) on a beach, 0..1: loose groves with open sand between them.</summary>
    internal static float GroveShare(int x, int z) =>
        MathUtils.SmoothStep(BeachConfig.GroveStart, BeachConfig.GroveFull, GroveNoise.GetNoise(x, z));

    /// <summary>How much the tide has left at (x, z), 0..1: stretches of litter with clean sand between.</summary>
    internal static float LitterShare(int x, int z) =>
        MathUtils.SmoothStep(BeachConfig.LitterStart, BeachConfig.LitterFull, GroveNoise.GetNoise(x + 1571f, z - 2239f));

    /// <summary>How thick the beach grass stands at (x, z), 0..1.</summary>
    internal static float TuftShare(int x, int z) =>
        MathUtils.SmoothStep(BeachConfig.TuftStart, BeachConfig.TuftFull, GroveNoise.GetNoise(x - 3307f, z + 911f));

    /// <summary>The dry beach column nearest (<paramref name="x"/>, <paramref name="z"/>) on a coarse grid out to
    /// <see cref="BeachConfig.LocateBlocks"/>, or false when none lies there.</summary>
    internal static bool TryFindNearest(int x, int z, Func<int, int, bool>? skip, out int beachX, out int beachZ)
    {
        (beachX, beachZ) = (0, 0);
        if (!BeachConfig.Enabled || WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        const int step = BeachConfig.LocateStep;
        const int rings = BeachConfig.LocateBlocks / step;
        var best = long.MaxValue;
        for (var ring = 0; ring <= rings; ring++)
        {
            if (best < (long)ring * step * ring * step) break;
            for (var dx = -ring; dx <= ring; dx++)
            for (var dz = -ring; dz <= ring; dz += Math.Abs(dx) == ring || ring == 0 ? 1 : 2 * ring)
            {
                var distance = (long)(dx * dx + dz * dz) * step * step;
                var (cx, cz) = (x + dx * step, z + dz * step);
                if (distance >= best || TerrainGenerator.BiomeAt(cx, cz) != Biome.Beach || skip?.Invoke(cx, cz) == true) continue;
                best = distance;
                (beachX, beachZ) = (cx, cz);
            }
        }
        return best != long.MaxValue;
    }

    /// <summary>How strongly the coast at (x, z) is a wide beach, 0..1, from its folded ocean weight, its raw temperature
    /// and its volcanic province. Off the coast band no noise is read.</summary>
    internal static float Strength(float x, float z, float oceanWeight, float temperature, float province)
    {
        if (!BeachConfig.Enabled || oceanWeight <= 0f || oceanWeight >= SeaEnd
            || WorldSeed.Profile != WorldGenProfile.Dynamic) return 0f;
        var strength = MathUtils.SmoothStep(BeachConfig.StretchStart, BeachConfig.StretchFull, StretchNoise.GetNoise(x, z));
        if (strength <= 0f) return 0f;
        strength *= 1f - MathUtils.SmoothStep(0f, BeachConfig.ColdFadeEnd, BiomeClassifier.ColdOf(temperature));
        strength *= 1f - MathUtils.SmoothStep(0f, BeachConfig.ProvinceFadeEnd, province);
        if (strength <= 0f) return 0f;
        // The relief's highlands, cordilleras and tablelands keep their own coast (pure noise masks, never a height read)
        var highland = TerrainRelief.HighlandWeight(x, z);
        var cordillera = TerrainRelief.CordilleraSupport(x, z);
        var upland = MathF.Max(MathF.Max(highland, cordillera),
            TerrainShelves.TablelandMask(x, z, highland, cordillera, oceanWeight, out _));
        strength *= 1f - MathUtils.SmoothStep(BeachConfig.UplandStart, BeachConfig.UplandEnd, upland);
        if (strength <= 0f) return 0f;
        strength *= TerrainRelief.DynamicSpawnClear(x, z) * (1f - SeaCliffs.Region(x, z, oceanWeight));
        // Nothing at either end of the range, so a coast without a beach stays bit-identical
        return strength is <= 0f or >= 1f ? strength
            : MathUtils.Clamp01(strength * (1f + BeachConfig.EndRaggedness * (1f - strength) * EdgeNoise.GetNoise(x, z)));
    }

    /// <summary>The beach biome's weight for a <see cref="Strength"/>: 1 on the sand, 0.5 on the beach's line toward the
    /// land, 0 behind it. It says nothing of the sea side, where the ocean biome wins.</summary>
    internal static float Weight(float x, float z, float oceanWeight, float strength)
    {
        if (strength <= 0f) return 0f;
        var edge = EdgeAt(x, z, strength);
        return 1f - MathUtils.SmoothStep(edge - BeachConfig.EdgeFade, edge + BeachConfig.EdgeFade, InlandOf(oceanWeight));
    }

    /// <summary>
    /// Lays the beach's profile over <paramref name="height"/>: gently up from the coast line to low dunes, gently down
    /// under the shallows, easing into the land behind and the sea floor beyond. <paramref name="share"/> is how much of
    /// the result is the beach's. The exact identity at strength 0; land is never lowered under the sea level.
    /// </summary>
    internal static float Shape(float x, float z, float height, float oceanWeight, float strength, out float share)
    {
        share = 0f;
        if (strength <= 0f) return height;
        var inland = InlandOf(oceanWeight);
        var edge = EdgeAt(x, z, strength);
        // A stretch's ends ease out of the plain shore
        share = MathUtils.SmoothStep(0f, 0.25f, strength)
                * (1f - MathUtils.SmoothStep(BeachConfig.LowlandStart, BeachConfig.LowlandEnd, height));
        share *= inland >= 0f
            ? 1f - MathUtils.SmoothStep(edge * BeachConfig.BackStart, edge + BeachConfig.BackSlope, inland)
            : 1f - MathUtils.SmoothStep(BeachConfig.ShallowEnd, BeachConfig.SeaBlendEnd, -inland);
        return share <= 0f ? height : MathUtils.Lerp(height, ProfileAt(x, z, inland, edge), share);
    }

    private static float ProfileAt(float x, float z, float inland, float edge)
    {
        const float shore = WorldGenerationConfig.SeaLevel + BeachConfig.ShoreLevel;
        // The ocean biome's side stands under water: the last sand steps down to it at the line
        if (inland <= 0f)
            return shore + inland * BeachConfig.SeaSlope
                - BeachConfig.WaterlineDrop * MathUtils.SmoothStep(0f, BeachConfig.WaterlineWidth, -inland);
        var way = inland / MathF.Max(edge, 0.001f);
        var dunes = MathUtils.SmoothStep(BeachConfig.DuneStart, BeachConfig.DuneFull, way);
        var top = shore + BeachConfig.Rise * MathF.Min(way, 1.5f);
        return dunes <= 0f ? top
            : top + dunes * BeachConfig.DuneHeight * MathF.Max(0f, DuneNoise.GetNoise(x, z) + 0.15f);
    }

    // How many inland units the sand reaches at (x, z)
    private static float EdgeAt(float x, float z, float strength) =>
        strength * BeachConfig.Reach * (1f + BeachConfig.EdgeRaggedness * EdgeNoise.GetNoise(x, z));

    // The inland units of an ocean weight: 0 on the coast line, positive toward the land
    private static float InlandOf(float oceanWeight) => ShoreRamp - RampOf(oceanWeight);

    // The inverse of the smoothstep the ocean weight was made with: the straight ramp under it
    private static float RampOf(float weight) => 0.5f - MathF.Sin(MathF.Asin(1f - 2f * MathUtils.Clamp01(weight)) / 3f);
}
