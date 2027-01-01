using System;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// Earth pillars (Dynamic only): tall, narrow, tapering dirt spires with stone strata, grass on every ledge
/// and a stepped point, standing in groups in snowless forest and taiga valleys. Sites are two-level hashes: a rare
/// field per <see cref="UplandsConfig.EarthPillarFieldCellBlocks"/> cell (a disc), and inside a field one
/// candidate per <see cref="UplandsConfig.EarthPillarCellBlocks"/> cell, judged once on the land height
/// (<see cref="TerrainGenerator.LandHeight"/>, which never reads a pillar) and cached as a
/// <see cref="PillarSite"/>. A pillar is part of the heightmap: <see cref="TerrainGenerator.Compute"/> raises
/// each column to <see cref="TopAt"/>, so the fill, the far LOD, the tree slope gate and the surface scatter
/// all see it; <see cref="EarthPillarStamp"/> then lays its stone strata and the rare alcove. Every value is a
/// pure function of position and seed.
/// </summary>
internal static class EarthPillars
{
    private const int FieldSalt = 0x45504649;   // "EPFI"
    private const int PillarSalt = 0x45505049;  // "EPPI"

    private static readonly GenerationalCache<(int X, int Z), PillarSite> Cache =
        new(UplandsConfig.EarthPillarCacheCapacity, UplandsConfig.EarthPillarCacheGenerations);

    private static readonly Func<(int X, int Z), PillarSite> BuildSiteFor = BuildSite;

    /// <summary>How far (blocks) a pillar column can lie from its site's center: the widest stretched base
    /// plus the lean and a block of rounding.</summary>
    internal static readonly int Reach = (int)MathF.Ceiling(
        UplandsConfig.EarthPillarMaxRadius * UplandsConfig.EarthPillarMaxStretch * (1f + UplandsConfig.EarthPillarLedgeWobble)
        + UplandsConfig.EarthPillarMaxLean) + 1;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>
    /// The pillar top for column (x, z), or <see cref="int.MinValue"/> when no pillar covers it: the highest
    /// of the covering sites' tops (<see cref="PillarSite.TopAt"/>). The caller raises the column to it when it
    /// is above the column's own height. Dynamic worlds only.
    /// </summary>
    internal static int TopAt(int x, int z) => TopAt(x, z, out _);

    /// <summary><see cref="TopAt(int, int)"/>, also naming the site that owns the column.</summary>
    internal static int TopAt(int x, int z, out PillarSite owner)
    {
        owner = default;
        if (UplandsConfig.EarthPillarsEnabled <= 0f || WorldSeed.Profile != WorldGenProfile.Dynamic)
            return int.MinValue;
        if (!NearField(x, z)) return int.MinValue;

        const int cell = UplandsConfig.EarthPillarCellBlocks;
        var best = int.MinValue;
        var minX = (int)MathF.Floor((x - Reach) / (float)cell);
        var maxX = (int)MathF.Floor((x + Reach) / (float)cell);
        var minZ = (int)MathF.Floor((z - Reach) / (float)cell);
        var maxZ = (int)MathF.Floor((z + Reach) / (float)cell);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var site = SiteAt(gx, gz);
            if (!site.Exists) continue;
            var top = site.TopAt(x, z);
            if (top <= best) continue;
            best = top;
            owner = site;
        }
        return best;
    }

    /// <summary>
    /// <see cref="TerrainGenerator.Compute"/>'s hook: raises column (x, z) to the pillar covering it, its soil
    /// deepened by the raise so the whole spire is dirt (with grass on top) down to the ground it stands on,
    /// and its bed with it; true when it raised the column. The exact identity on every column no pillar covers.
    /// </summary>
    internal static bool Raise(int x, int z, ref int height, ref int bed, ref int soil)
    {
        var top = TopAt(x, z);
        if (top <= height) return false;
        soil = Math.Max(soil, 1) + top - height;
        height = top;
        bed = Math.Max(bed, top);
        return true;
    }

    /// <summary>
    /// The tree gate's hook (<see cref="TreeGenerator.TryGetSite"/>): whether a tree candidate at (x, z) gives way to
    /// the pillars. A pillar field is an open meadow, so only the share
    /// <see cref="UplandsConfig.EarthPillarFieldTreeKeep"/> of its candidates (by their 0..1
    /// <paramref name="relativeHash"/> under the species density) survive, and no trunk stands within
    /// <see cref="UplandsConfig.EarthPillarTreeClearance"/> blocks of a pillar's widest reach, so no crown hides a
    /// spire or roots on its ledges.
    /// </summary>
    internal static bool ClearsTree(int x, int z, float relativeHash)
    {
        if (UplandsConfig.EarthPillarsEnabled <= 0f || WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        if (!NearField(x, z)) return false;
        if (relativeHash >= UplandsConfig.EarthPillarFieldTreeKeep && InField(x, z)) return true;

        const int cell = UplandsConfig.EarthPillarCellBlocks;
        var reach = Reach + UplandsConfig.EarthPillarTreeClearance;
        var minX = (int)MathF.Floor((x - reach) / (float)cell);
        var maxX = (int)MathF.Floor((x + reach) / (float)cell);
        var minZ = (int)MathF.Floor((z - reach) / (float)cell);
        var maxZ = (int)MathF.Floor((z + reach) / (float)cell);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var site = SiteAt(gx, gz);
            if (!site.Exists) continue;
            var clear = site.Radius * UplandsConfig.EarthPillarMaxStretch + UplandsConfig.EarthPillarMaxLean
                        + UplandsConfig.EarthPillarTreeClearance;
            var dx = x - site.CenterX;
            var dz = z - site.CenterZ;
            if (dx * dx + dz * dz <= clear * clear) return true;
        }
        return false;
    }

    /// <summary>Whether any pillar can stand within reach of the chunk column (cheap: field hashes only).</summary>
    internal static bool MayReachChunk(int chunkX, int chunkZ)
    {
        if (UplandsConfig.EarthPillarsEnabled <= 0f || WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        var size = Chunks.Chunk.Size;
        var centerX = chunkX * size + size / 2;
        var centerZ = chunkZ * size + size / 2;
        return NearField(centerX, centerZ, size / 2 * 1.5f);
    }

    /// <summary>Whether any pillar can reach within <paramref name="distance"/> of (x, z).</summary>
    internal static bool IsNear(int x, int z, float distance)
    {
        if (UplandsConfig.EarthPillarsEnabled <= 0f || WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        if (!NearField(x, z, distance)) return false;
        TerrainSites.CellRange(x, UplandsConfig.EarthPillarCellBlocks, Reach + distance, out var minX, out var maxX);
        TerrainSites.CellRange(z, UplandsConfig.EarthPillarCellBlocks, Reach + distance, out var minZ, out var maxZ);
        var clear = Reach + distance;
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var site = SiteAt(gx, gz);
            if (!site.Exists) continue;
            float dx = x - site.CenterX, dz = z - site.CenterZ;
            if (dx * dx + dz * dz <= clear * clear) return true;
        }
        return false;
    }

    /// <summary>The cached verdict of pillar cell (gx, gz).</summary>
    internal static PillarSite SiteAt(int gx, int gz) => Cache.GetOrAdd((gx, gz), BuildSiteFor);

    // Whether (x, z) lies within a field's disc widened by a pillar's reach and the extra margin
    private static bool NearField(int x, int z, float margin = 0f)
    {
        const int fieldCell = UplandsConfig.EarthPillarFieldCellBlocks;
        var reach = UplandsConfig.EarthPillarFieldMaxRadius + Reach + margin;
        TerrainSites.CellRange(x, fieldCell, reach, out var minX, out var maxX);
        TerrainSites.CellRange(z, fieldCell, reach, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (!TryField(gx, gz, out var fx, out var fz, out var radius)) continue;
            var dx = x - fx;
            var dz = z - fz;
            var r = radius + Reach + margin;
            if (dx * dx + dz * dz <= r * r) return true;
        }
        return false;
    }

    // A field's roll: a disc centered inside its cell
    private static bool TryField(int gx, int gz, out float x, out float z, out float radius)
    {
        radius = 0f;
        if (!TerrainSites.TryRoll(gx, gz, UplandsConfig.EarthPillarFieldCellBlocks, FieldSalt,
                UplandsConfig.EarthPillarFieldChance, 1f, out _, out x, out z, out var size))
            return false;
        radius = MathUtils.Lerp(UplandsConfig.EarthPillarFieldMinRadius, UplandsConfig.EarthPillarFieldMaxRadius, size);
        return true;
    }

    // Whether a point lies inside any field's disc (the pillar center test)
    private static bool InField(float x, float z)
    {
        const int fieldCell = UplandsConfig.EarthPillarFieldCellBlocks;
        TerrainSites.CellRange(x, fieldCell, UplandsConfig.EarthPillarFieldMaxRadius, out var minX, out var maxX);
        TerrainSites.CellRange(z, fieldCell, UplandsConfig.EarthPillarFieldMaxRadius, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (!TryField(gx, gz, out var fx, out var fz, out var radius)) continue;
            var dx = x - fx;
            var dz = z - fz;
            if (dx * dx + dz * dz <= radius * radius) return true;
        }
        return false;
    }

    /// <summary>
    /// The verdict of pillar cell (gx, gz): a candidate whose center lies in a field, out of the spawn clearing
    /// (<see cref="UplandsConfig.EarthPillarSpawnClearRadius"/>, a small one: a pillar is scenery, not relief)
    /// and every excluded footprint, off every lake and river footprint, on temperate (forest or taiga, snowless) ground that is flat enough round the footprint and
    /// low enough that the top stays under the rock line. Reads only <see cref="TerrainGenerator.LandHeight"/>,
    /// the biome and the water weights, never a pillar, so it cannot recurse.
    /// </summary>
    private static PillarSite BuildSite((int X, int Z) cell)
    {
        const int cellBlocks = UplandsConfig.EarthPillarCellBlocks;
        const int margin = UplandsConfig.EarthPillarCellMargin;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ PillarSalt);
        if (SplitMix64.Unit(hash, 0) >= UplandsConfig.EarthPillarChance) return default;

        var span = cellBlocks - 2 * margin;
        var x = cell.X * cellBlocks + margin + (int)(SplitMix64.Unit(hash, 1) * span);
        var z = cell.Z * cellBlocks + margin + (int)(SplitMix64.Unit(hash, 2) * span);
        if (!InField(x, z)) return default;
        if ((long)x * x + (long)z * z < UplandsConfig.EarthPillarSpawnClearRadius * UplandsConfig.EarthPillarSpawnClearRadius)
            return default;
        if (FeatureExclusion.IntersectsDisc(x, z, Reach)) return default;
        if (TerrainGenerator.BiomeAt(x, z) is not (Biome.Forest or Biome.Taiga)) return default;
        if (TerrainGenerator.ColdWeight(x, z) >= WorldGenerationConfig.SnowColdThreshold) return default;

        var radius = MathUtils.Lerp(UplandsConfig.EarthPillarMinRadius, UplandsConfig.EarthPillarMaxRadius,
            SplitMix64.Unit(hash, 3));
        var rim = radius * UplandsConfig.EarthPillarMaxStretch + 2f;
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(x, z, rim, k, out var rx, out var rz);
            if (TerrainGenerator.SurfaceWaterWeight(rx, rz) >= WorldGenerationConfig.WaterBodyThreshold) return default;
        }
        if (TerrainGenerator.SurfaceWaterWeight(x, z) >= WorldGenerationConfig.WaterBodyThreshold) return default;
        TerrainSites.RimRange(x, z, rim, TerrainGenerator.LandHeightAt, out var min, out var max);
        if (max - min > UplandsConfig.EarthPillarMaxGroundSpread) return default;
        if (min < WorldGenerationConfig.SeaLevel + UplandsConfig.EarthPillarMinGroundAboveSea) return default;

        var baseY = (int)TerrainGenerator.LandHeightAt(x, z);
        var height = UplandsConfig.EarthPillarMinHeight + (int)(SplitMix64.Unit(hash, 4)
            * (UplandsConfig.EarthPillarMaxHeight - UplandsConfig.EarthPillarMinHeight + 1));
        if (baseY + height >= WorldGenerationConfig.DynamicMountainRockHeight - UplandsConfig.EarthPillarRockLineClearance)
            return default;

        return new PillarSite(true, hash, x, z, baseY, height, radius);
    }
}
