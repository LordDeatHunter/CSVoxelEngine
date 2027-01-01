using System;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen;

/// <summary>Rare, flat-capped desert relief. The site factory uses climate and raw placement
/// fields only so water and structure queries can safely read the finished land height.</summary>
internal static class TerrainMesas
{
    private const int Salt = 0x4D455341; // MESA
    private static readonly GenerationalCache<(int X, int Z), Site> Sites =
        new(WorldGenerationConfig.MesaCacheCapacity, WorldGenerationConfig.MesaCacheGenerations);
    private static readonly Func<(int X, int Z), Site> BuildFor = static key => BuildSite(key.X, key.Z);

    internal readonly record struct Site(float X, float Z, float Radius, float TurnX, float TurnZ,
        float Aspect, float Summit);

    internal static void ResetCache() => Sites.Clear();

    internal static Site SiteAt(int gx, int gz) => WorldSeed.Profile == WorldGenProfile.Dynamic
        ? Sites.GetOrAdd((gx, gz), BuildFor) : default;

    private static Site BuildSite(int gx, int gz)
    {
        const int cell = WorldGenerationConfig.MesaCellBlocks;
        const float chance = WorldGenerationConfig.MesaChance;
        if (!TerrainSites.TryRoll(gx, gz, cell, Salt, chance, 1f,
                out var hash, out var x, out var z, out var size))
            return default;

        var radius = MathUtils.Lerp(WorldGenerationConfig.MesaMinRadius,
            WorldGenerationConfig.MesaMaxRadius, size);
        if (MathF.Sqrt(x * x + z * z) < WorldGenerationConfig.DynamicReliefSpawnClearEnd + radius)
            return default;
        if (BiomeClassifier.BiomeWeights(x, z, out var sea, out var desert) != Biome.Desert
            || sea != 0f || desert < 1f)
            return default;

        if (TerrainSites.YieldsToNeighbor(gx, gz, hash, x, z, 2f * WorldGenerationConfig.MesaMaxRadius,
                cell, Salt, chance, 1f))
            return default;

        // Reserve the entire sand-sea core and any possible oasis disc. The oasis's final
        // admission reads land height, so use its raw placement roll here to avoid recursion.
        var extent = (int)MathF.Ceiling(radius) + 1;
        if (TerrainErg.IntersectsDisc((int)x, (int)z, extent)
            || (WorldFeatureConfig.OasesEnabled && OasisGenerator.IntersectsCandidateDisc((int)x, (int)z, extent)))
            return default;

        var lift = TerrainRelief.HighlandLift(TerrainRelief.HighlandWeight(x, z));
        var swell = TerrainNoise.ForestSwellNoise.GetNoise(x, z) * WorldGenerationConfig.ForestSwellAmplitude;
        var rise = MathUtils.Lerp(WorldGenerationConfig.MesaMinRise, WorldGenerationConfig.MesaMaxRise, size);
        var summit = MathF.Min(WorldGenerationConfig.DynamicReliefCeilingHeight,
            MathF.Floor(WorldGenerationConfig.ForestBaseHeight + lift + swell + rise));
        var angle = SplitMix64.Unit(hash, 4) * MathF.Tau;
        var aspect = MathUtils.Lerp(WorldGenerationConfig.MesaMinAspect, 1f, SplitMix64.Unit(hash, 5));
        return new Site(x, z, radius, MathF.Cos(angle), MathF.Sin(angle), aspect, summit);
    }

    private static float Distance(float x, float z, out Site site)
    {
        site = default;
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return 1f;

        const int cell = WorldGenerationConfig.MesaCellBlocks;
        const float reach = WorldGenerationConfig.MesaMaxRadius;
        TerrainSites.CellRange(x, cell, reach, out var minX, out var maxX);
        TerrainSites.CellRange(z, cell, reach, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var candidate = SiteAt(gx, gz);
            if (candidate.Radius <= 0f) continue;
            var dx = x - candidate.X;
            var dz = z - candidate.Z;
            if (dx * dx + dz * dz >= candidate.Radius * candidate.Radius) continue;

            var along = dx * candidate.TurnX + dz * candidate.TurnZ;
            var across = (dz * candidate.TurnX - dx * candidate.TurnZ) / candidate.Aspect;
            var radius = TerrainSites.InwardWobble(candidate.Radius, WorldGenerationConfig.MesaOutlineWobble,
                TerrainNoise.DuneNoise, x, z);
            var distance = MathF.Sqrt(along * along + across * across) / radius;
            if (distance >= 1f) continue;
            site = candidate;
            return distance;
        }
        return 1f;
    }

    internal static bool InRockFootprint(float x, float z) =>
        Distance(x, z, out _) < WorldGenerationConfig.MesaWallOuter;

    /// <summary>A broad sandy toe and a short, steep riser up to the cap. The apron fades
    /// exactly into the incoming dunes, and the climate fade closes small incursions at the rim.</summary>
    internal static float WithMesa(float x, float z, float dune, float desertWeight, out bool bareRock)
    {
        bareRock = false;
        if (desertWeight <= WorldGenerationConfig.MesaDesertStart) return dune;
        var distance = Distance(x, z, out var site);
        if (distance >= 1f || site.Summit <= dune) return dune;

        var cliff = 1f - MathUtils.SmoothStep(WorldGenerationConfig.MesaCapEdge,
            WorldGenerationConfig.MesaWallOuter, distance);
        var apron = 1f - MathUtils.SmoothStep(WorldGenerationConfig.MesaCapEdge, 1f, distance);
        var profile = MathUtils.Lerp(cliff, apron, WorldGenerationConfig.MesaApronShare);
        var climate = MathUtils.SmoothStep(WorldGenerationConfig.MesaDesertStart, 1f, desertWeight);
        var weight = profile * climate;
        bareRock = cliff > 0f && (site.Summit - dune) * weight >= 1f;
        return weight >= 1f ? site.Summit : MathUtils.Lerp(dune, site.Summit, weight);
    }
}
