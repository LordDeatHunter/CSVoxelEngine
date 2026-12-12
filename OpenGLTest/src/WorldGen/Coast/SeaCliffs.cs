using System;

namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// Sea cliffs (Dynamic worlds only): inside a rare regional mask (<see cref="Region"/>) the coast stops shelving into a
/// beach and becomes a tall plateau ending in a sheer face over deep water. The face stands exactly on the line where
/// the ocean biome begins (<see cref="WorldGenerationConfig.OceanShoreWeight"/>), so every land-biome column of a cliff
/// coast is above the sea and every ocean column under it, and the biome, the water fill, the trees and the far LOD
/// agree on where the cliff is without asking this class. <see cref="Shape"/> is the height half, applied once in
/// <see cref="TerrainGenerator"/>'s land profile; <see cref="WithHeadlands"/> folds the headlands (the arch sites'
/// fingers of land) into the ocean weight the same way islands are folded; <see cref="SeaCliffCarver"/> cuts the
/// lean, the notch and the sites' hollows below the surface. Every term is exactly the identity where the region
/// weight is 0, in a Legacy world and in the spawn clearing, so other coasts keep their bits.
/// </summary>
internal static class SeaCliffs
{
    private static FastNoiseLite _regionNoise = null!;
    private static FastNoiseLite _topNoise = null!;
    private static FastNoiseLite _depthNoise = null!;

    static SeaCliffs() => Reseed();

    /// <summary>Rebuilds the noises from the current seed (<see cref="WorldSeed.Apply"/>), and the carver's.</summary>
    internal static void Reseed()
    {
        _regionNoise = TerrainNoise.MakeNoise(310, SeaCliffConfig.RegionFrequency, octaves: 2);
        _topNoise = TerrainNoise.MakeNoise(311, SeaCliffConfig.TopFrequency);
        _depthNoise = TerrainNoise.MakeNoise(312, SeaCliffConfig.TopFrequency);
        SeaCliffCarver.Reseed();
        SeaCliffSites.ResetCache();
    }

    /// <summary>The ocean weight at which the ocean biome and the cliff face begin.</summary>
    internal const float Shore = WorldGenerationConfig.OceanShoreWeight;

    /// <summary>
    /// 0..1 strength of the cliff coast at (x, z) for a column of ocean weight <paramref name="oceanWeight"/>: a regional
    /// noise past a threshold, faded out in the spawn clearing, toward the Charred province (by the province field,
    /// never the biome switch) and on islands out in the deep sea (by the weight before the island fold). Exactly 0 in a Legacy world and wherever the ocean weight is 0 or past
    /// <see cref="SeaCliffConfig.DeepFadeEnd"/>, where nothing of the cliff reaches.
    /// </summary>
    internal static float Region(float x, float z, float oceanWeight)
    {
        if (SeaCliffConfig.Enabled <= 0f || WorldSeed.Profile != WorldGenProfile.Dynamic) return 0f;
        if (oceanWeight <= 0f || oceanWeight >= SeaCliffConfig.DeepFadeEnd) return 0f;
        var clear = TerrainRelief.DynamicSpawnClear(x, z);
        if (clear <= 0f) return 0f;
        var weight = MathUtils.SmoothStep(SeaCliffConfig.RegionThreshold,
            SeaCliffConfig.RegionThreshold + SeaCliffConfig.RegionRamp, _regionNoise.GetNoise(x, z)) * clear;
        if (weight <= 0f) return 0f;
        // A continent's coast only: an island out in the deep sea keeps its own relief budget
        weight *= 1f - MathUtils.SmoothStep(SeaCliffConfig.DeepFadeStart, SeaCliffConfig.DeepFadeEnd,
            BiomeClassifier.PreIslandOceanWeight(x, z));
        if (weight <= 0f) return 0f;
        return weight * (1f - MathUtils.SmoothStep(0f, WorldGenerationConfig.VolcanicClassifyThreshold,
            BiomeClassifier.VolcanicProvince(x, z, oceanWeight)));
    }

    /// <summary>The cliff top above sea level at full strength at (x, z).</summary>
    internal static float TopAbove(float x, float z) =>
        MathUtils.LerpUnclamped(SeaCliffConfig.MinTop, SeaCliffConfig.MaxTop, 0.5f + 0.5f * _topNoise.GetNoise(x, z));

    /// <summary>The depth of the water at the foot at full strength at (x, z).</summary>
    private static float FootDepth(float x, float z) =>
        MathUtils.LerpUnclamped(SeaCliffConfig.MinDepth, SeaCliffConfig.MaxDepth, 0.5f + 0.5f * _depthNoise.GetNoise(x, z));

    /// <summary>
    /// The land height at (x, z) reshaped by the cliff coast. <paramref name="oceanWeight"/> is the final (headland-folded)
    /// weight, which decides land or sea; <paramref name="coastWeight"/> is the weight before the headlands, which
    /// measures how far inland a column lies. Land climbs from untouched ground (coast weight 0) to the cliff top
    /// (<see cref="SeaCliffConfig.PlateauFullWeight"/> and on, headlands included), the sea sinks to the deep foot and
    /// fades back into the ordinary floor; both are lerped by the region strength, so a cliff coast dwindles
    /// continuously at its ends. The sites cut their clearings and skylights last
    /// (<see cref="SeaCliffSites.CutHeight"/>). The exact identity wherever <see cref="Region"/> is 0.
    /// </summary>
    internal static float Shape(float x, float z, float height, float oceanWeight, float coastWeight)
    {
        var region = Region(x, z, Math.Max(oceanWeight, coastWeight));
        if (region <= 0f) return height;

        if (oceanWeight < Shore)
        {
            var profile = MathUtils.SmoothStep(0f, SeaCliffConfig.PlateauFullWeight, coastWeight);
            var top = WorldGenerationConfig.SeaLevel + TopAbove(x, z) * profile;
            var raised = MathUtils.LerpUnclamped(height, MathF.Max(height, top), region);
            return SeaCliffSites.CutHeight(x, z, raised);
        }

        var fade = 1f - MathUtils.SmoothStep(SeaCliffConfig.DeepFadeStart, SeaCliffConfig.DeepFadeEnd, oceanWeight);
        if (fade <= 0f) return height;
        var deep = WorldGenerationConfig.SeaLevel - FootDepth(x, z);
        return MathUtils.LerpUnclamped(height, MathF.Min(height, deep), region * fade);
    }

    /// <summary>
    /// <paramref name="oceanWeight"/> (the island-folded weight) with the headlands of the arch sites folded in: each
    /// headland's signed distance, scaled by <see cref="SeaCliffConfig.HeadlandFoldSlope"/>, caps the weight from above,
    /// so the line where the weight crosses <see cref="Shore"/> runs exactly along the finger's outline and the finger
    /// becomes land of its climate biome. Land (a weight under the shore) is returned untouched, as is any point no
    /// headland reaches, so the fold is the identity off the fingers.
    /// </summary>
    internal static float WithHeadlands(float x, float z, float oceanWeight)
    {
        if (oceanWeight < Shore || SeaCliffConfig.Enabled <= 0f || WorldSeed.Profile != WorldGenProfile.Dynamic)
            return oceanWeight;
        return SeaCliffSites.FoldHeadlands(x, z, oceanWeight);
    }

    /// <summary>
    /// The blocks from (x, z) to the cliff face, positive on the land side, from the final ocean weight
    /// <paramref name="oceanWeight"/> at the column and its central differences: the first-order distance to the
    /// weight's <see cref="Shore"/> crossing. <see cref="float.NaN"/> where the weight is flat (no face nearby).
    /// </summary>
    internal static float FaceDistance(float x, float z, float oceanWeight)
    {
        var gx = (BiomeClassifier.FoldedOceanWeight(x + 1f, z, out _, out _, out _)
                  - BiomeClassifier.FoldedOceanWeight(x - 1f, z, out _, out _, out _)) * 0.5f;
        var gz = (BiomeClassifier.FoldedOceanWeight(x, z + 1f, out _, out _, out _)
                  - BiomeClassifier.FoldedOceanWeight(x, z - 1f, out _, out _, out _)) * 0.5f;
        var g = MathF.Sqrt(gx * gx + gz * gz);
        return g < 1e-6f ? float.NaN : (Shore - oceanWeight) / g;
    }
}
