using System;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Scorch;

/// <summary>
/// How wrecked the ground is at a column, 0..1: exactly 0 in a Legacy world, off Charred land and up to one ecotone
/// band inside the Charred line (<see cref="ScorchConfig.StrengthStartProvince"/>), rising to 1 at
/// <see cref="ScorchConfig.StrengthFullProvince"/> of the province field, and faded smoothly by the desert and surface
/// water weights (a lava river or lake keeps its own channel and banks) and over a volcano's cone. Every anomaly of the
/// scorchlands is scaled by it, so none ever crosses the province's border or cuts a wall where it fades.
/// </summary>
internal static class ScorchStrength
{
    /// <summary>Whether the scorchlands generate at all: a Dynamic world with the feature on.</summary>
    internal static bool Active => ScorchConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>
    /// The strength at a column whose undithered <paramref name="biome"/>, ocean, desert and surface water weights and
    /// covering volcano (<see cref="VolcanoSites.At"/>, default when none) the caller already has.
    /// </summary>
    internal static float Of(float x, float z, Biome biome, float oceanWeight, float desertWeight, float surfaceWater,
        in VolcanoSite volcano)
    {
        if (!Active || biome != Biome.Charred) return 0f;
        var s = MathUtils.SmoothStep(ScorchConfig.StrengthStartProvince, ScorchConfig.StrengthFullProvince,
            BiomeClassifier.VolcanicProvince(x, z, oceanWeight));
        if (s <= 0f) return 0f;
        s *= 1f - MathUtils.SmoothStep(0f, ScorchConfig.DesertFadeWeight, desertWeight);
        s *= 1f - MathUtils.SmoothStep(0f, ScorchConfig.WaterFadeWeight, surfaceWater);
        if (volcano.Exists && s > 0f)
        {
            var dx = x - volcano.X;
            var dz = z - volcano.Z;
            s *= MathUtils.SmoothStep(ScorchConfig.VolcanoFadeShare, 1f, MathF.Sqrt(dx * dx + dz * dz) / volcano.Radius);
        }
        return s;
    }

    /// <summary>The strength at a column from scratch, for a site verdict (several noise reads: cache the answer).</summary>
    internal static float At(float x, float z)
    {
        if (!Active) return 0f;
        var biome = TerrainGenerator.BiomeWeights(x, z, out var oceanWeight, out var desertWeight);
        if (biome != Biome.Charred) return 0f;
        return Of(x, z, biome, oceanWeight, desertWeight, TerrainGenerator.SurfaceWaterWeight(x, z), VolcanoSites.At(x, z));
    }
}
