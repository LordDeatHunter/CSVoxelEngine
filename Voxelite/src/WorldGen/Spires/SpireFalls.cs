using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Spires;

/// <summary>
/// The waterfall a spire cluster by a river or lake pours off its horn (<see cref="SpireCluster.HasFall"/>), expressed
/// as an ordinary <see cref="WaterfallSite"/> so the waterfalls' own rules carry it: <see cref="WaterfallStamp"/> writes
/// its spring (a source a block under the top of the horn's tip, sealed in stone on every side but its lip), its lip
/// and the sheet falling from the lip to the water, and the slot rule (<see cref="WaterfallSites.TrySlot"/>,
/// <see cref="ShapeColumn"/>) joins the foot of the sheet to the river or lake, so the cells are exactly the state the
/// fluid simulation settles into and nothing moves when it wakes them. The spring row is the horn's tip column, the
/// farthest column along the horn's lean holding any of its cells; the lip is the next column out, which the verdict
/// requires to be clear of every form of the cluster from the water up past the spring, so the sheet falls in the open
/// past the overhang. The verdict measures the real water (<see cref="WaterfallProbe"/>, computed without the spires
/// or any fall), so it is a pure function of the cell and the seed, cached per cell.
/// </summary>
internal static class SpireFalls
{
    private const int Salt = 0x5350464C; // "SPFL"

    /// <summary>How far past its cluster's box a fall's box can reach: the longest slot, its overshoot and walls.</summary>
    internal const int SlotReach = BigWaterConfig.WaterfallMaxSlot + BigWaterConfig.WaterfallSlotOvershoot
                                   + BigWaterConfig.WaterfallSlotPad + 3;

    private static readonly GenerationalCache<(int X, int Z), WaterfallSite> Cache =
        new(SpireConfig.CacheCapacity, SpireConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), WaterfallSite> BuildFor = Build;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The fall of the cluster in cell (<paramref name="gx"/>, <paramref name="gz"/>), <c>default</c> where it
    /// has none.</summary>
    internal static WaterfallSite FallAt(int gx, int gz) => SpireSites.Active ? Cache.GetOrAdd((gx, gz), BuildFor) : default;

    /// <summary>The spire fall whose box holds the column (x, z), if any.</summary>
    internal static bool TryGetAt(int x, int z, out WaterfallSite site)
    {
        foreach (var fall in FallsMeeting(x, z, x, z))
        {
            site = fall;
            return true;
        }
        site = default;
        return false;
    }

    /// <summary>Whether any spire fall's box meets the inclusive world box (a tree keeps out of it).</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        foreach (var _ in FallsMeeting(minX, minZ, maxX, maxZ)) return true;
        return false;
    }

    /// <summary>The world-y band the spire falls reaching the chunk column at (<paramref name="worldX0"/>,
    /// <paramref name="worldZ0"/>) write: from the basin's plugged cells (<see cref="WaterfallStamp"/>, the box and
    /// one column round it, down to the slot's floor) up to the highest spring.</summary>
    internal static StampBand WriteBand(int worldX0, int worldZ0)
    {
        var min = int.MaxValue;
        var max = int.MinValue;
        var last = Chunks.Chunk.Size - 1;
        foreach (var site in FallsMeeting(worldX0 - 1, worldZ0 - 1, worldX0 + last + 1, worldZ0 + last + 1))
        {
            min = Math.Min(min, site.Level - BigWaterConfig.WaterfallSlotDepth);
            max = Math.Max(max, site.SpringY + 1);
        }
        return new StampBand(min, max);
    }

    /// <summary>
    /// The fall's shape on the column (x, z), for <see cref="TerrainGenerator.Compute"/>: the slot's columns are cut under
    /// the water and flood to its level and a slot wall standing lower is raised to it, as a cliff fall's are; the spring
    /// row and the row behind it are the horn's, which the spires fold in afterwards, so they are left alone. Returns
    /// whether the column belongs to a spire fall.
    /// </summary>
    internal static bool ShapeColumn(int x, int z, ref int bed, ref int height, ref int waterLevel)
    {
        if (!TryGetAt(x, z, out var site)) return false;
        var along = site.Along(x, z);
        if (along <= 0) return true;
        if (site.InSlot(site.Across(x, z)))
        {
            var floor = site.Level - BigWaterConfig.WaterfallSlotDepth;
            height = Math.Min(height, floor);
            bed = Math.Min(bed, floor);
            waterLevel = site.Level;
        }
        else if (waterLevel != site.Level)
        {
            if (height < site.Level) height = site.Level;
            if (bed < site.Level) bed = site.Level;
        }
        return true;
    }

    internal static IEnumerable<WaterfallSite> FallsMeeting(int minX, int minZ, int maxX, int maxZ)
    {
        foreach (var cell in SpireSites.CellsNear(minX - SlotReach, minZ - SlotReach, maxX + SlotReach, maxZ + SlotReach))
        {
            var cluster = SpireSites.ClusterAt(cell.X, cell.Z);
            if (!cluster.HasFall
                || !cluster.Meets(minX - SlotReach, minZ - SlotReach, maxX + SlotReach, maxZ + SlotReach))
                continue;
            var site = FallAt(cell.X, cell.Z);
            if (!site.Accepted) continue;
            var (a, b, c, d) = site.Box;
            if (c >= minX && a <= maxX && d >= minZ && b <= maxZ) yield return site;
        }
    }

    /// <summary>The uncached verdict of a cluster's fall (see the class summary).</summary>
    internal static WaterfallSite Build((int X, int Z) cell)
    {
        var cluster = SpireSites.ClusterAt(cell.X, cell.Z);
        if (!cluster.HasFall) return default;
        var horn = cluster.Forms[0];
        int dirX = cluster.FallDirX, dirZ = cluster.FallDirZ;

        // The tip: the farthest column along the lean's line holding any of the horn's upper half (the overhang)
        var lineX = (int)MathF.Floor(horn.BaseX);
        var lineZ = (int)MathF.Floor(horn.BaseZ);
        var tipK = -1;
        var tipTop = 0;
        var maxK = (int)MathF.Ceiling(horn.MaxRadius + MathF.Abs(horn.LeanX) + MathF.Abs(horn.LeanZ)) + 1;
        for (var k = maxK; k >= 0 && tipK < 0; k--)
        for (var y = horn.Top; y > horn.BaseY + horn.Height / 2; y--)
        {
            if (!horn.Contains(lineX + k * dirX, y, lineZ + k * dirZ)) continue;
            tipK = k;
            tipTop = y;
            break;
        }
        if (tipK < 0) return default;

        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        const int widths = SpireConfig.FallMaxWidth - SpireConfig.FallMinWidth + 1;
        var width = SpireConfig.FallMinWidth + Math.Min(widths - 1, (int)(SplitMix64.Unit(hash, 0) * widths));
        var frame = new WaterfallSite(true, lineX + tipK * dirX, lineZ + tipK * dirZ, dirX, dirZ, -dirZ, dirX, width, 0,
            0, tipTop - 1);

        // The water the sheet pours into: the first wet column out from the lip, in the real columns
        var probe = new WaterfallProbe();
        var level = WaterBodies.NoWater;
        for (var along = 1; along <= BigWaterConfig.WaterfallMaxSlot + 1 && level == WaterBodies.NoWater; along++)
        {
            var (x, z) = frame.At(along, 0);
            level = probe.LevelAt(x, z);
        }
        if (level == WaterBodies.NoWater) return default;
        var drop = frame.SpringY - level;
        if (drop < SpireConfig.FallMinDrop || drop > SpireConfig.FallMaxDrop) return default;
        var (lipX, lipZ) = frame.At(1, 0);
        if (TerrainGenerator.ColdWeight(lipX, lipZ) > BigWaterConfig.WaterfallMaxCold) return default;

        // The sheet falls in the open: no form of the cluster in any lane's lip column from the water past the spring
        for (var lane = 0; lane < width; lane++)
        {
            var (x, z) = frame.At(1, lane);
            foreach (var form in cluster.Forms)
            {
                if (!form.MayCover(x, z)) continue;
                for (var y = level + 1; y <= frame.SpringY + 1; y++)
                    if (form.Contains(x, y, z)) return default;
            }
        }

        if (!WaterfallSites.TrySlot(probe, frame with { Level = level }, width, level, 1, out var slot)) return default;
        var site = frame with { Slot = slot, Level = level };
        var (minX, minZ, maxX, maxZ) = site.Box;
        return FeatureExclusion.Intersects(minX, minZ, maxX, maxZ) ? default : site;
    }
}
