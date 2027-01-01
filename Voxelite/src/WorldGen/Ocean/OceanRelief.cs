using System;

namespace VoxelEngine.WorldGen.Ocean;

/// <summary>
/// The Dynamic deep-ocean floor relief: rolling hills, warped ridge ranges and irregular seamounts
/// summed into one raise of the heightmap, so near chunks and the far LOD share it. Stateless and a
/// pure function of position and seed. The whole raise is scaled by <see cref="Admission"/>, which
/// is zero at the ocean-weight and depth edges, so the shelf, the shore and every non-ocean column
/// keep their incoming height exactly; it never lowers a column and stays submerged.
/// </summary>
internal static class OceanRelief
{
    private const int Salt = 0x50494E4E; // PINN; separate from sea stacks and other site streams

    /// <summary>The raised floor of one column, or <paramref name="incoming"/> itself outside the admission.</summary>
    internal static float TopAt(int x, int z, float incoming, Biome biome, int waterLevel,
        float oceanWeight)
    {
        var admission = Admission(WorldSeed.Profile == WorldGenProfile.Dynamic, biome == Biome.Ocean,
            waterLevel, oceanWeight, incoming);
        if (admission <= 0f) return incoming;

        var hills = 0.5f + 0.5f * TerrainNoise.OceanHillNoise.GetNoise(x, z);
        var raised = incoming + hills * WorldFeatureConfig.OceanHillHeight + RidgeLift(x, z, hills);
        return Blend(incoming, WithSeamounts(x, z, raised), admission);
    }

    /// <summary>
    /// How much of the relief a column takes, 0..1: zero for Legacy, non-ocean and non-sea columns, at
    /// ocean weight 0.5 and at the minimum depth, easing to one inside both bands.
    /// </summary>
    internal static float Admission(bool dynamic, bool ocean, int waterLevel, float oceanWeight, float incoming)
    {
        if (!dynamic || !ocean || waterLevel != WorldGenerationConfig.SeaLevel || oceanWeight <= 0.5f)
            return 0f;

        var depth = WorldGenerationConfig.SeaLevel - incoming;
        if (depth <= WorldFeatureConfig.OceanReliefMinDepth) return 0f;
        return MathUtils.SmoothStep(0.5f, WorldFeatureConfig.OceanReliefFullOceanWeight, oceanWeight)
               * MathUtils.SmoothStep(WorldFeatureConfig.OceanReliefMinDepth,
                   WorldFeatureConfig.OceanReliefFullDepth, depth);
    }

    /// <summary>
    /// The admitted share of the way from <paramref name="incoming"/> to <paramref name="raised"/>:
    /// never below the incoming floor and never above the submerged cap.
    /// </summary>
    internal static float Blend(float incoming, float raised, float admission)
    {
        var cap = WorldGenerationConfig.SeaLevel - WorldFeatureConfig.OceanReliefTopClearance;
        return Math.Max(incoming, Math.Min(incoming + (raised - incoming) * admission, cap));
    }

    /// <summary>
    /// The lift of the ridge ranges: a domain-warped ridged noise (highest along the |n| = 0 line)
    /// under a rare low-frequency mask, its crest height varied by the hill field so a range rises
    /// and dips along its length.
    /// </summary>
    private static float RidgeLift(float x, float z, float hills)
    {
        var mask = MathUtils.SmoothStep(WorldFeatureConfig.OceanRidgeMaskStart,
            WorldFeatureConfig.OceanRidgeMaskEnd, TerrainNoise.OceanRidgeMask.GetNoise(x, z));
        if (mask <= 0f) return 0f;

        var warpedX = x;
        var warpedZ = z;
        TerrainNoise.OceanRidgeWarp.DomainWarp(ref warpedX, ref warpedZ);
        var crest = 1f - MathF.Abs(TerrainNoise.OceanRidgeNoise.GetNoise(warpedX, warpedZ));
        return WorldFeatureConfig.OceanRidgeHeight * mask * MathF.Pow(crest, WorldFeatureConfig.OceanRidgeSharpness)
               * MathUtils.Lerp(WorldFeatureConfig.OceanRidgeCrestDip, 1f, hills);
    }

    /// <summary>The highest seamount over the column, or <paramref name="baseTop"/> where none reaches it.</summary>
    private static float WithSeamounts(int x, int z, float baseTop)
    {
        // One warp of the column, shared by every site, bends each outline off its ellipse
        float warpedX = x;
        float warpedZ = z;
        TerrainNoise.OceanSeamountWarp.DomainWarp(ref warpedX, ref warpedZ);

        var reach = OceanSeamount.MaxReach;
        var shift = WorldFeatureConfig.OceanSeamountCellShift;
        var maxX = (x + reach) >> shift;
        var maxZ = (z + reach) >> shift;
        var best = baseTop;
        var detail = float.NaN;
        for (var cx = (x - reach) >> shift; cx <= maxX; cx++)
        for (var cz = (z - reach) >> shift; cz <= maxZ; cz++)
        {
            if (!TryGetSite(cx, cz, out var site) || !site.MayReach(warpedX, warpedZ)) continue;
            if (float.IsNaN(detail)) detail = TerrainNoise.OceanDetailNoise.GetNoise(x, z);
            var raised = site.Raise(baseTop, site.ShapeAt(warpedX, warpedZ, detail));
            if (raised > best) best = raised;
        }
        return best;
    }

    /// <summary>The seamount a site cell holds, or false for the cells without one. A pure hash of (cell, seed).</summary>
    internal static bool TryGetSite(int cellX, int cellZ, out OceanSeamount site)
    {
        site = default;
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(h, 0) >= WorldFeatureConfig.OceanSeamountChance) return false;

        var shift = WorldFeatureConfig.OceanSeamountCellShift;
        var span = (ulong)(1 << shift);
        var topRange = WorldFeatureConfig.OceanSeamountMaxTop - WorldFeatureConfig.OceanSeamountMinTop + 1;
        var kindRoll = SplitMix64.Unit(h, 8);
        var kind = kindRoll < WorldFeatureConfig.OceanSeamountGuyotShare
            ? OceanSeamountKind.Guyot
            : kindRoll < WorldFeatureConfig.OceanSeamountGuyotShare + WorldFeatureConfig.OceanSeamountTerraceShare
                ? OceanSeamountKind.Terraced
                : OceanSeamountKind.Peak;
        site = new OceanSeamount(
            (cellX << shift) + (int)(SplitMix64.Mix(h + 1) % span),
            (cellZ << shift) + (int)(SplitMix64.Mix(h + 2) % span),
            WorldFeatureConfig.OceanSeamountMinTop + (int)(SplitMix64.Mix(h + 3) % (ulong)topRange),
            MathUtils.Lerp(WorldFeatureConfig.OceanSeamountMinRadius, WorldFeatureConfig.OceanSeamountMaxRadius,
                SplitMix64.Unit(h, 4)),
            SplitMix64.Unit(h, 5) * MathF.PI,
            MathUtils.Lerp(1f, WorldFeatureConfig.OceanSeamountMaxStretch, SplitMix64.Unit(h, 6)),
            MathUtils.Lerp(WorldFeatureConfig.OceanSeamountMinExponent, WorldFeatureConfig.OceanSeamountMaxExponent,
                SplitMix64.Unit(h, 7)),
            kind);
        return true;
    }
}
