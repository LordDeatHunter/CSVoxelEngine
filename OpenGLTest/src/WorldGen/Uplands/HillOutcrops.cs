using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.DryTowers;
using VoxelEngine.WorldGen.LeaningRocks;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// Hill outcrops (Dynamic only): tilted, half-buried ribs of stone and a few low rounded stones poking out of the
/// grassy slopes of the forest, the taiga and the steppe in loose clusters. Sites are two-level hashes like the earth
/// pillars': a field per <see cref="UplandsConfig.HillOutcropFieldCellBlocks"/> cell (a disc, the cluster), and inside
/// a field one candidate per <see cref="UplandsConfig.HillOutcropCellBlocks"/> cell, kept with a chance that grows with
/// the slope round it (rare on flat ground), off water, the spawn clearing and every excluded and structure footprint.
/// An accepted site's rock is voxelized whole (<see cref="OutcropShape"/>) and cached as an <see cref="OutcropSite"/>,
/// so every chunk it reaches stamps the same cells (<see cref="HillOutcropStamp"/>). Tree trunks, boulders and fallen
/// logs keep clear of one (<see cref="IsNear"/>). Every value is a pure function of position and seed: a verdict reads
/// the column heights, the biome, the water and the structure footprints, never a tree or a boulder.
/// </summary>
internal static class HillOutcrops
{
    private const int FieldSalt = 0x484F4649; // "HOFI"
    private const int SiteSalt = 0x484F5349;  // "HOSI"

    private static readonly GenerationalCache<(int X, int Z), OutcropSite> Cache =
        new(UplandsConfig.HillOutcropCacheCapacity, UplandsConfig.HillOutcropCacheGenerations);

    private static readonly Func<(int X, int Z), OutcropSite> BuildSiteFor = BuildSite;

    /// <summary>How far (blocks) an outcrop's cell can lie from its site's center on either axis.</summary>
    internal static int Reach => OutcropShape.MaxReach;

    private static bool Enabled => UplandsConfig.HillOutcropsEnabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The cached verdict of outcrop cell (gx, gz).</summary>
    internal static OutcropSite SiteAt(int gx, int gz) => Enabled ? Cache.GetOrAdd((gx, gz), BuildSiteFor) : OutcropSite.None;

    /// <summary>
    /// Whether column (x, z) lies within <see cref="UplandsConfig.HillOutcropClearance"/> of an outcrop's widest reach:
    /// the gate that keeps a tree trunk (<see cref="TreeGenerator.TryGetSite"/>), a boulder and a fallen log off the rock.
    /// Cheap off the fields (their hashes only); false in a Legacy world.
    /// </summary>
    internal static bool IsNear(int x, int z)
    {
        if (!Enabled || !NearField(x, z, UplandsConfig.HillOutcropClearance)) return false;
        const int cell = UplandsConfig.HillOutcropCellBlocks;
        var reach = Reach + UplandsConfig.HillOutcropClearance;
        TerrainSites.CellRange(x, cell, reach, out var minX, out var maxX);
        TerrainSites.CellRange(z, cell, reach, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var site = SiteAt(gx, gz);
            if (!site.Exists) continue;
            var clear = site.Radius + UplandsConfig.HillOutcropClearance;
            float dx = x - site.CenterX, dz = z - site.CenterZ;
            if (dx * dx + dz * dz <= clear * clear) return true;
        }
        return false;
    }

    /// <summary>Whether any outcrop can reach the block box [minX, maxX] x [minZ, maxZ] (cheap: field hashes only).</summary>
    internal static bool MayReach(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Enabled) return false;
        var halfX = (maxX - minX) * 0.5f;
        var halfZ = (maxZ - minZ) * 0.5f;
        return NearField(minX + halfX, minZ + halfZ, MathF.Sqrt(halfX * halfX + halfZ * halfZ));
    }

    // Whether (x, z) lies within a field's disc widened by an outcrop's reach and the extra margin
    private static bool NearField(float x, float z, float margin)
    {
        const int fieldCell = UplandsConfig.HillOutcropFieldCellBlocks;
        var reach = UplandsConfig.HillOutcropFieldMaxRadius + Reach + margin;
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
        if (!TerrainSites.TryRoll(gx, gz, UplandsConfig.HillOutcropFieldCellBlocks, FieldSalt,
                UplandsConfig.HillOutcropFieldChance, 1f, out _, out x, out z, out var size))
            return false;
        radius = MathUtils.Lerp(UplandsConfig.HillOutcropFieldMinRadius, UplandsConfig.HillOutcropFieldMaxRadius, size);
        return true;
    }

    // Whether a point lies inside any field's disc (the outcrop center test)
    private static bool InField(float x, float z)
    {
        const int fieldCell = UplandsConfig.HillOutcropFieldCellBlocks;
        TerrainSites.CellRange(x, fieldCell, UplandsConfig.HillOutcropFieldMaxRadius, out var minX, out var maxX);
        TerrainSites.CellRange(z, fieldCell, UplandsConfig.HillOutcropFieldMaxRadius, out var minZ, out var maxZ);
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
    /// The verdict of outcrop cell (gx, gz): a candidate whose center lies in a field, out of the spawn clearing and
    /// every excluded, structure and waterfall footprint, in the forest, taiga or steppe, on dry ground whose rim
    /// spreads no more than <see cref="UplandsConfig.HillOutcropMaxGroundSpread"/>, kept with the slope-scaled chance,
    /// then voxelized (<see cref="OutcropShape.Build"/>, which rejects a rock that would stand in water).
    /// </summary>
    private static OutcropSite BuildSite((int X, int Z) cell)
    {
        const int cellBlocks = UplandsConfig.HillOutcropCellBlocks;
        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ SiteSalt);
        var roll = SplitMix64.Unit(hash, 0);
        if (roll >= UplandsConfig.HillOutcropChance) return OutcropSite.None;

        var x = cell.X * cellBlocks + (int)(SplitMix64.Unit(hash, 1) * cellBlocks);
        var z = cell.Z * cellBlocks + (int)(SplitMix64.Unit(hash, 2) * cellBlocks);
        if (!InField(x, z)) return OutcropSite.None;
        var clear = UplandsConfig.HillOutcropSpawnClearRadius + Reach;
        if ((long)x * x + (long)z * z < (long)clear * clear) return OutcropSite.None;
        if (TerrainGenerator.BiomeAt(x, z) is not (Biome.Forest or Biome.Taiga or Biome.Steppe)) return OutcropSite.None;
        if (FeatureExclusion.IntersectsDisc(x, z, Reach)
            || Passages.MountainPassages.Meets(x - Reach, z - Reach, x + Reach, z + Reach)) return OutcropSite.None;
        // A rock shaped for a slope would hang off a lifted block's steep wall
        if (LiftedLand.CrossesRim(x, z, Reach)) return OutcropSite.None;
        // Nor on a craggy range, whose ledges it would block
        if (RangeSites.IsRangeNear(x, z, Reach)) return OutcropSite.None;
        if (LeaningRockSites.IsNear(x, z, LeaningRockConfig.ScatterClearance)
            || DryTowerSites.IsNear(x, z, DryTowerConfig.ScatterClearance)) return OutcropSite.None;

        var groundY = HeightAt(x, z);
        if (TerrainGenerator.IsWaterColumn(x, z, groundY)) return OutcropSite.None;
        if (!SurfaceClearance.Allows(groundY, OutcropShape.MaxRise)) return OutcropSite.None;
        // The rim's ground: its spread (the slope) and the uphill direction, the rim offsets weighted by how far each
        // point lies over the center
        int min = groundY, max = groundY;
        var uphill = Vector2.Zero;
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(x, z, UplandsConfig.HillOutcropSlopeRim, k, out var rx, out var rz);
            var h = HeightAt((int)MathF.Round(rx), (int)MathF.Round(rz));
            min = Math.Min(min, h);
            max = Math.Max(max, h);
            uphill += new Vector2(rx - x, rz - z) * (h - groundY);
        }
        var spread = max - min;
        if (spread < UplandsConfig.HillOutcropSlopeStart) uphill = Vector2.Zero;
        if (spread > UplandsConfig.HillOutcropMaxGroundSpread) return OutcropSite.None;
        var keep = MathUtils.Lerp(UplandsConfig.HillOutcropFlatKeep, 1f,
            MathUtils.SmoothStep(UplandsConfig.HillOutcropSlopeStart, UplandsConfig.HillOutcropSlopeFull, spread));
        if (roll >= UplandsConfig.HillOutcropChance * keep) return OutcropSite.None;

        if (SurfaceStructureFootprints.Meets(x - Reach, z - Reach, x + Reach, z + Reach)
            || WaterfallSites.Meets(x - Reach, z - Reach, x + Reach, z + Reach))
            return OutcropSite.None;
        return OutcropShape.Build(hash, x, z, groundY, uphill);
    }

    private static int HeightAt(int x, int z) =>
        ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift)
            .Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
}
