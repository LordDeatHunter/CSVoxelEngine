using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Water.Grand;

namespace VoxelEngine.WorldGen.Karst;

/// <summary>
/// Karst islets (Dynamic only), after Ha Long Bay: clusters of sheer rock islets with green tops standing apart from
/// the shore in the shallow and medium-deep sea and in lakes wide enough to hold them, the grand lakes aside. Sea clusters roll one candidate
/// per <see cref="KarstConfig.ClusterCellBlocks"/> cell and scatter several islets of very different sizes (a few
/// blocks to over thirty across); lakes, small next to the sea, roll their own fine grid
/// (<see cref="KarstConfig.LakeCellBlocks"/>) of one to three small islets. An islet is kept only where its center and
/// its rim, past the farthest lobe, all lie in the same water: land height
/// <see cref="KarstConfig.MinSeaDepth"/>..<see cref="KarstConfig.MaxSeaDepth"/> under the sea in the ocean, or the same
/// lake surface at a lake weight of at least <see cref="KarstConfig.LakeMinWeight"/>, beside grass land. The verdict
/// reads the climate, the land height and the surface-water sample, none of which include the islets, and the mega arch
/// and spire verdicts (an islet keeps clear of both), which measure only the probe columns that never fold the islets in
/// (<see cref="KarstIsletColumns"/> runs in the full column pass alone), so it cannot recurse. A pure function of the
/// cell and the seed, cached.
/// </summary>
internal static class KarstIslets
{
    private const int ClusterSalt = 0x4B415253; // "KARS"

    private const int LakeSalt = 0x4B4C414B;    // "KLAK"

    private static readonly GenerationalCache<(int X, int Z, bool Lake), KarstCluster> Cache =
        new(KarstConfig.CacheCapacity, KarstConfig.CacheGenerations);

    private static readonly Func<(int X, int Z, bool Lake), KarstCluster> BuildFor =
        static cell => cell.Lake ? BuildLake(cell.X, cell.Z) : BuildSea(cell.X, cell.Z);

    /// <summary>The farthest an islet column can lie from its sea cluster's center.</summary>
    internal static readonly float ClusterReach = KarstConfig.ClusterMaxRadius + KarstIslet.MaxReachOf(KarstConfig.MaxRadius);

    /// <summary>The farthest an islet column can lie from its lake cluster's center.</summary>
    internal static readonly float LakeClusterReach =
        KarstConfig.LakeClusterMaxRadius + KarstIslet.MaxReachOf(KarstConfig.LakeMaxRadius);

    internal static bool Enabled => KarstConfig.IsletsEnabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached verdict of sea cluster cell (gx, gz).</summary>
    internal static KarstCluster ClusterAt(int gx, int gz) =>
        Enabled ? Cache.GetOrAdd((gx, gz, false), BuildFor) : KarstCluster.None;

    /// <summary>The cached verdict of lake cluster cell (gx, gz).</summary>
    internal static KarstCluster LakeClusterAt(int gx, int gz) =>
        Enabled ? Cache.GetOrAdd((gx, gz, true), BuildFor) : KarstCluster.None;

    /// <summary>
    /// Adds every islet that can reach the block box [minX, maxX] x [minZ, maxZ] to <paramref name="islets"/>; false
    /// when none does (always in a Legacy world).
    /// </summary>
    internal static bool Gather(int minX, int minZ, int maxX, int maxZ, List<KarstIslet> islets)
    {
        if (!Enabled) return false;
        var sea = GatherGrid(minX, minZ, maxX, maxZ, false, islets);
        return GatherGrid(minX, minZ, maxX, maxZ, true, islets) | sea;
    }

    private static bool GatherGrid(int minX, int minZ, int maxX, int maxZ, bool lake, List<KarstIslet> islets)
    {
        var cell = lake ? KarstConfig.LakeCellBlocks : KarstConfig.ClusterCellBlocks;
        var reach = lake ? LakeClusterReach : ClusterReach;
        var gx0 = (int)MathF.Floor((minX - reach - 1f) / cell);
        var gx1 = (int)MathF.Floor((maxX + reach + 1f) / cell);
        var gz0 = (int)MathF.Floor((minZ - reach - 1f) / cell);
        var gz1 = (int)MathF.Floor((maxZ + reach + 1f) / cell);
        var found = false;
        for (var gx = gx0; gx <= gx1; gx++)
        for (var gz = gz0; gz <= gz1; gz++)
            foreach (var islet in (lake ? LakeClusterAt(gx, gz) : ClusterAt(gx, gz)).Islets)
            {
                if (islet.CenterX + islet.Reach < minX || islet.CenterX - islet.Reach > maxX
                    || islet.CenterZ + islet.Reach < minZ || islet.CenterZ - islet.Reach > maxZ)
                    continue;
                islets.Add(islet);
                found = true;
            }
        return found;
    }

    /// <summary>
    /// The islet whose outline holds column (<paramref name="x"/>, <paramref name="z"/>), or null.
    /// </summary>
    internal static KarstIslet? IsletAt(int x, int z)
    {
        if (!Enabled) return null;
        return IsletAt(x, z, false) ?? IsletAt(x, z, true);
    }

    private static KarstIslet? IsletAt(int x, int z, bool lake)
    {
        var cell = lake ? KarstConfig.LakeCellBlocks : KarstConfig.ClusterCellBlocks;
        var reach = lake ? LakeClusterReach : ClusterReach;
        TerrainSites.CellRange(x, cell, reach, out var minX, out var maxX);
        TerrainSites.CellRange(z, cell, reach, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
            foreach (var islet in (lake ? LakeClusterAt(gx, gz) : ClusterAt(gx, gz)).Islets)
                if (islet.TryColumn(x, z, out _, out _))
                    return islet;
        return null;
    }

    /// <summary>
    /// The flora biome of an ocean column (<see cref="TerrainGenerator.FloraBiomeAt"/>): an islet's land biome on its
    /// top, else <see cref="Biome.Ocean"/>, so trees, bushes and grass grow on a sea islet as on its coast.
    /// </summary>
    internal static Biome FloraBiome(float x, float z) => IsletAt((int)MathF.Floor(x), (int)MathF.Floor(z))?.Land ?? Biome.Ocean;

    private static KarstCluster BuildSea(int gx, int gz)
    {
        if (!TerrainSites.TryRoll(gx, gz, KarstConfig.ClusterCellBlocks, ClusterSalt, KarstConfig.ClusterChance, 1f,
                out var hash, out var x, out var z, out var size))
            return KarstCluster.None;
        var clear = KarstConfig.SpawnClearRadius + ClusterReach;
        if (x * x + z * z < clear * clear) return KarstCluster.None;
        if (!InSea(x, z)) return KarstCluster.None;
        var land = CoastShores.LandBiomeAt(x, z);
        if (!BiomeTraits.GrassFilled(land)) return KarstCluster.None;

        var clusterRadius = MathUtils.Lerp(KarstConfig.ClusterMinRadius, KarstConfig.ClusterMaxRadius, size);
        return Scatter(hash, x, z, clusterRadius, KarstConfig.ClusterMinIslets, KarstConfig.ClusterMaxIslets,
            KarstConfig.MaxRadius, WorldGenerationConfig.SeaLevel, land, true);
    }

    private static KarstCluster BuildLake(int gx, int gz)
    {
        if (!TerrainSites.TryRoll(gx, gz, KarstConfig.LakeCellBlocks, LakeSalt, KarstConfig.LakeChance, 1f,
                out var hash, out var x, out var z, out var size))
            return KarstCluster.None;
        var clear = KarstConfig.SpawnClearRadius + LakeClusterReach;
        if (x * x + z * z < clear * clear) return KarstCluster.None;
        if (!TryLake(x, z, out var level, out var land) || !BiomeTraits.GrassFilled(land)) return KarstCluster.None;

        var clusterRadius = MathUtils.Lerp(KarstConfig.LakeClusterMinRadius, KarstConfig.LakeClusterMaxRadius, size);
        return Scatter(hash, x, z, clusterRadius, KarstConfig.LakeClusterMinIslets, KarstConfig.LakeClusterMaxIslets,
            KarstConfig.LakeMaxRadius, level, land, false);
    }

    // Scatters a cluster's islets over its disc, keeping each one that stands wholly in the water and clear of the rest
    private static KarstCluster Scatter(ulong hash, float x, float z, float clusterRadius, int minCount, int maxCount,
        float maxRadius, int level, Biome land, bool sea)
    {
        var count = minCount + (int)(SplitMix64.Unit(hash, 4) * (maxCount - minCount + 1));
        var islets = new List<KarstIslet>(count);
        var margin = sea ? KarstConfig.WaterMargin : KarstConfig.LakeWaterMargin;
        for (var i = 0; i < count * KarstConfig.PlacementTries && islets.Count < count; i++)
        {
            var h = SplitMix64.Mix(hash ^ ((ulong)(i + 1) * 0xD1B54A32D192ED03UL));
            var angle = SplitMix64.Unit(h, 0) * MathF.Tau;
            var distance = MathF.Sqrt(SplitMix64.Unit(h, 1)) * clusterRadius * (i == 0 ? 0.3f : 1f);
            var cx = MathF.Floor(x + MathF.Cos(angle) * distance) + 0.5f;
            var cz = MathF.Floor(z + MathF.Sin(angle) * distance) + 0.5f;
            var radius = MathUtils.Lerp(KarstConfig.MinRadius, maxRadius,
                MathF.Pow(SplitMix64.Unit(h, 2), KarstConfig.RadiusSkew));
            var reach = KarstIslet.MaxReachOf(radius);
            if (Crowds(islets, cx, cz, reach)) continue;
            if (!StandsInWater(cx, cz, reach + margin, sea, level)) continue;
            if (MeetsLandmark(cx, cz, reach + KarstConfig.IsletGap)) continue;
            islets.Add(Shape(h, cx, cz, radius, level, land, sea));
        }
        return islets.Count == 0 ? KarstCluster.None : new KarstCluster(islets.ToArray());
    }

    // An islet's heights, tier and notch from its hash
    private static KarstIslet Shape(ulong h, float cx, float cz, float radius, int level, Biome land, bool sea)
    {
        // A narrow islet rolls toward the tall end: the small ones are towers
        var t = SplitMix64.Unit(h, 3);
        if (radius < KarstConfig.TowerRadius) t = MathUtils.Lerp(t, 1f, 0.6f * (1f - radius / KarstConfig.TowerRadius));
        var rise = KarstConfig.MinRise + (int)(t * (KarstConfig.MaxRise - KarstConfig.MinRise + 1));
        rise = Math.Min(rise, KarstConfig.MaxRise);
        if (!sea) rise = Math.Max(3, (int)(rise * KarstConfig.LakeRiseShare));

        var dome = MathF.Min(KarstConfig.MaxDome, radius * KarstConfig.DomeShare * SplitMix64.Unit(h, 4));
        var tiltAngle = SplitMix64.Unit(h, 5) * MathF.Tau;
        var tilt = 0.5f * KarstConfig.MaxTilt * SplitMix64.Unit(h, 6);
        var tierShare = 0f;
        var tierRise = 0;
        if (radius >= KarstConfig.TierMinRadius && SplitMix64.Unit(h, 7) < KarstConfig.TierChance)
        {
            tierShare = MathUtils.Lerp(KarstConfig.TierMinShare, KarstConfig.TierMaxShare, SplitMix64.Unit(h, 8));
            tierRise = KarstConfig.TierMinRise
                       + (int)(SplitMix64.Unit(h, 9) * (KarstConfig.TierMaxRise - KarstConfig.TierMinRise + 1));
        }
        var notchHeight = KarstConfig.NotchMinHeight
                          + (int)(SplitMix64.Unit(h, 10) * (KarstConfig.NotchMaxHeight - KarstConfig.NotchMinHeight + 1));
        if (rise < notchHeight + KarstConfig.NotchMinRoof) notchHeight = 0;
        var notchDepth = MathUtils.Lerp(KarstConfig.NotchMinDepth, KarstConfig.NotchMaxDepth, SplitMix64.Unit(h, 11));
        // A narrow islet keeps a solid core under its notch
        notchDepth = MathF.Min(notchDepth, radius * 0.4f);

        return new KarstIslet(cx, cz, radius, level, land, rise, dome, MathF.Cos(tiltAngle) * tilt,
            MathF.Sin(tiltAngle) * tilt, tierShare, tierRise, notchDepth, notchHeight,
            new LobedOutline(h, 12, KarstConfig.Lobing), new LobedOutline(h, 18, KarstConfig.Lobing));
    }

    // Whether a mega arch or a funky spire stands within reach of (cx, cz): an islet's rock or notch would wall in the
    // water under an arch's roof. Both verdicts measure the probe columns, which never fold the islets in
    private static bool MeetsLandmark(float cx, float cz, float reach)
    {
        int minX = (int)MathF.Floor(cx - reach), maxX = (int)MathF.Ceiling(cx + reach);
        int minZ = (int)MathF.Floor(cz - reach), maxZ = (int)MathF.Ceiling(cz + reach);
        return MegaArchSites.Meets(minX, minZ, maxX, maxZ) || SpireSites.Meets(minX, minZ, maxX, maxZ);
    }

    // Whether an islet reaching reach round (cx, cz) would crowd one already kept
    private static bool Crowds(List<KarstIslet> islets, float cx, float cz, float reach)
    {
        foreach (var other in islets)
        {
            var dx = other.CenterX - cx;
            var dz = other.CenterZ - cz;
            var spacing = other.Reach + reach + KarstConfig.IsletGap;
            if (dx * dx + dz * dz < spacing * spacing) return true;
        }
        return false;
    }

    // Whether the center and the rim at rimRadius all lie in the cluster's water
    private static bool StandsInWater(float cx, float cz, float rimRadius, bool sea, int level)
    {
        if (!InWater(cx, cz, sea, level)) return false;
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(cx, cz, rimRadius, k, out var rx, out var rz);
            if (!InWater(rx, rz, sea, level)) return false;
        }
        return true;
    }

    private static bool InWater(float x, float z, bool sea, int level) =>
        sea ? InSea(x, z) : TryLake(x, z, out var surface, out _) && surface == level;

    // The shallow-to-medium sea past the beach shelf: an ocean column whose land lies MinSeaDepth..MaxSeaDepth under the
    // sea (a sea-cliff plateau or an island inside the ocean biome is land and fails)
    private static bool InSea(float x, float z)
    {
        if (BiomeClassifier.BiomeWeights(x, z, out _, out _) != Biome.Ocean) return false;
        var depth = WorldGenerationConfig.SeaLevel - TerrainGenerator.LandHeightAt(x, z);
        return depth >= KarstConfig.MinSeaDepth && depth <= KarstConfig.MaxSeaDepth;
    }

    // The lake at (x, z): its surface and the land biome round it, false off every lake, on lava and in a grand lake
    private static bool TryLake(float x, float z, out int surface, out Biome land)
    {
        surface = 0;
        land = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        if (desert > 0f || !WaterBodies.CanHoldSurfaceWater(land)) return false;
        WaterBodies.SampleSurfaceWater(x, z, ocean, out var lake, out surface, out _, out _, out _, out _, out _,
            out var lava);
        if (lake < KarstConfig.LakeMinWeight || lava) return false;
        // The fine grid would crowd a grand lake, which has islands of its own
        GrandLakes.Sample(x, z, out var inGrand, out _);
        return !inGrand;
    }
}
