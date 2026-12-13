using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// The falls where a raised river (<see cref="HighRivers"/>) steps down: one candidate per
/// <see cref="HighWaterConfig.FallCellBlocks"/> cell, the step column nearest the river's center line (its upper level
/// over a 4-neighbor's lower one by at least <see cref="HighWaterConfig.FallMinDrop"/>), expressed as an ordinary
/// <see cref="WaterfallSite"/> so the waterfalls' own rules carry it: the spring row is the step's sill (<see cref="WaterSeal"/>)
/// and the row behind it, raised a block over the upper water (<see cref="WaterfallSites.ShapeSite"/>), the spring opens at
/// the upper level, and the lip and the falling sheet pour into the lower pool through the waterfalls' slot
/// (<see cref="WaterfallSites.TrySlot"/>, <see cref="WaterfallStamp"/>), so the cells are exactly what the fluid
/// simulation settles into. The verdict measures the real columns (<see cref="WaterfallProbe"/>, computed without any
/// fall), stays out of every other fall, spire cluster, mega arch, structure and volcano, and two sites whose boxes would
/// meet keep only the lower cell hash, so it is a pure function of the cell and the seed, cached per cell.
/// </summary>
internal static class RiverFalls
{
    private const int Salt = 0x52564646; // "RVFF"

    /// <summary>How far a site's box reaches from its cell's columns: the widest lanes, the longest slot and its walls.</summary>
    private const int Reach = HighWaterConfig.FallMaxWidth + BigWaterConfig.WaterfallMaxSlot
        + BigWaterConfig.WaterfallSlotOvershoot + BigWaterConfig.WaterfallSlotPad + 3;

    private static readonly (int X, int Z)[] Directions = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    private static readonly GenerationalCache<(int X, int Z), WaterfallSite> RawCache =
        new(HighWaterConfig.FallCacheCapacity, HighWaterConfig.FallCacheGenerations);

    private static readonly GenerationalCache<(int X, int Z), WaterfallSite> Cache =
        new(HighWaterConfig.FallCacheCapacity, HighWaterConfig.FallCacheGenerations);

    private static readonly Func<(int X, int Z), WaterfallSite> BuildFor = Build;

    private static readonly Func<(int X, int Z), WaterfallSite> ResolveFor = Resolve;

    /// <summary>The cached fall of cell (<paramref name="gx"/>, <paramref name="gz"/>), <c>default</c> where it has none.</summary>
    internal static WaterfallSite SiteAt(int gx, int gz) =>
        HighRivers.Active ? Cache.GetOrAdd((gx, gz), ResolveFor) : default;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCaches()
    {
        RawCache.Clear();
        Cache.Clear();
    }

    /// <summary>The river fall whose box holds the column (x, z), if any. At most one does (<see cref="Resolve"/>).</summary>
    internal static bool TryGetAt(int x, int z, out WaterfallSite site)
    {
        foreach (var fall in SitesMeeting(x, z, x, z))
        {
            site = fall;
            return true;
        }
        site = default;
        return false;
    }

    /// <summary>Whether any river fall's box meets the inclusive world box (a tree keeps out of it).</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        foreach (var _ in SitesMeeting(minX, minZ, maxX, maxZ)) return true;
        return false;
    }

    /// <summary>Every accepted river fall whose box meets the world box.</summary>
    internal static IEnumerable<WaterfallSite> SitesMeeting(int minX, int minZ, int maxX, int maxZ)
    {
        if (!HighRivers.Active) yield break;
        const int cell = HighWaterConfig.FallCellBlocks;
        for (var gx = FloorDiv(minX - Reach, cell); gx <= FloorDiv(maxX + Reach, cell); gx++)
        for (var gz = FloorDiv(minZ - Reach, cell); gz <= FloorDiv(maxZ + Reach, cell); gz++)
        {
            var site = SiteAt(gx, gz);
            if (!site.Accepted) continue;
            var box = site.Box;
            if (box.MaxX >= minX && box.MinX <= maxX && box.MaxZ >= minZ && box.MinZ <= maxZ) yield return site;
        }
    }

    /// <summary>The world-y band the river falls reaching the chunk column at (<paramref name="worldX0"/>,
    /// <paramref name="worldZ0"/>) write: from the basin's plugged cells down to the slot's floor up to the highest
    /// spring's roof.</summary>
    internal static StampBand WriteBand(int worldX0, int worldZ0)
    {
        var min = int.MaxValue;
        var max = int.MinValue;
        var last = Chunk.Size - 1;
        foreach (var site in SitesMeeting(worldX0 - 1, worldZ0 - 1, worldX0 + last + 1, worldZ0 + last + 1))
        {
            min = Math.Min(min, site.Level - BigWaterConfig.WaterfallSlotDepth);
            max = Math.Max(max, site.SpringY + 1);
        }
        return new StampBand(min, max);
    }

    /// <summary>The fall's shape on the column (x, z), for <see cref="TerrainGenerator.Compute"/>: a cliff fall's
    /// (<see cref="WaterfallSites.ShapeSite"/>). Returns whether the column belongs to a river fall.</summary>
    internal static bool ShapeColumn(int x, int z, ref int bed, ref int height, ref int waterLevel) =>
        TryGetAt(x, z, out var site) && WaterfallSites.ShapeSite(site, x, z, ref bed, ref height, ref waterLevel);

    private static int FloorDiv(int v, int d) => (int)MathF.Floor(v / (float)d);

    private static ulong Rank(int gx, int gz) => SplitMix64.Hash(gx, gz, WorldGenerationConfig.Seed ^ Salt);

    /// <summary>A cell's final verdict: its raw site, unless a neighbor's raw site with a lower hash has a box within a
    /// block of it (raw verdicts only, so the rule never chains).</summary>
    private static WaterfallSite Resolve((int X, int Z) cell)
    {
        var site = RawCache.GetOrAdd(cell, BuildFor);
        if (!site.Accepted) return default;
        var box = site.Box;
        var rank = Rank(cell.X, cell.Z);
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (dx == 0 && dz == 0) continue;
            var other = RawCache.GetOrAdd((cell.X + dx, cell.Z + dz), BuildFor);
            if (!other.Accepted) continue;
            var o = other.Box;
            if (o.MaxX + 1 < box.MinX || o.MinX - 1 > box.MaxX || o.MaxZ + 1 < box.MinZ || o.MinZ - 1 > box.MaxZ) continue;
            var otherRank = Rank(cell.X + dx, cell.Z + dz);
            if (otherRank < rank || (otherRank == rank && (dx < 0 || (dx == 0 && dz < 0)))) return default;
        }
        return site;
    }

    /// <summary>A step a fall may open at: the upper column, the direction down to the lower one, both levels and how
    /// near the center line the upper column lies.</summary>
    private readonly record struct Step(int X, int Z, int DirX, int DirZ, int Upper, int Lower, float Reach);

    /// <summary>The uncached verdict of a cell (see the class summary): its steps nearest a center line first.</summary>
    internal static WaterfallSite Build((int X, int Z) cell)
    {
        if (!HighRivers.Active) return default;
        const int size = HighWaterConfig.FallCellBlocks;
        var x0 = cell.X * size;
        var z0 = cell.Z * size;
        const int clear = HighWaterConfig.RiverSpawnClear;
        if (Math.Abs(x0 + size / 2) < clear + size && Math.Abs(z0 + size / 2) < clear + size) return default;

        var steps = new List<Step>();
        for (var x = x0; x < x0 + size; x++)
        for (var z = z0; z < z0 + size; z++)
        {
            if (WaterBodies.RiverWeight(x, z, out var reach) <= WorldGenerationConfig.WaterBodyThreshold) continue;
            if (reach >= HighWaterConfig.FallCenterShare) continue;
            var upper = HighRivers.LevelAt(x, z);
            if (upper <= WorldGenerationConfig.SeaLevel) continue;
            foreach (var (dx, dz) in Directions)
            {
                var lower = HighRivers.LevelAt(x + dx, z + dz);
                var drop = upper - lower;
                if (drop < HighWaterConfig.FallMinDrop || drop > BigWaterConfig.WaterfallMaxDrop) continue;
                if (WaterBodies.RiverWeight(x + dx, z + dz) <= WorldGenerationConfig.WaterBodyThreshold) continue;
                steps.Add(new Step(x, z, dx, dz, upper, lower, reach));
            }
        }
        if (steps.Count == 0) return default;
        steps.Sort(static (a, b) => a.Reach.CompareTo(b.Reach));

        var hash = SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ Salt);
        const int widths = HighWaterConfig.FallMaxWidth - HighWaterConfig.FallMinWidth + 1;
        var width = HighWaterConfig.FallMinWidth + Math.Min(widths - 1, (int)(SplitMix64.Unit(hash, 0) * widths));
        var probe = new WaterfallProbe();
        // A few of the most central steps: a step whose lanes the river cannot carry gives way to the next
        for (var k = 0; k < Math.Min(steps.Count, 4); k++)
        {
            var step = steps[k];
            if (!Admits(step)) continue;
            for (var w = width; w >= HighWaterConfig.FallMinWidth; w--)
                if (TryStep(probe, step, w, out var site)) return site;
        }
        return default;
    }

    // The land a fall may pour in (the slot keeps it off a pool that freezes): springs-holding land, away from the lava
    // rivers
    private static bool Admits(in Step step)
    {
        if (!WaterfallSites.HoldsSprings(TerrainGenerator.BiomeAt(step.X, step.Z))) return false;
        return !WaterfallSites.NearLavaRivers(step.X, step.Z);
    }

    /// <summary>The fall of <paramref name="width"/> lanes centered on the step, if it passes every test.</summary>
    private static bool TryStep(WaterfallProbe probe, in Step step, int width, out WaterfallSite site)
    {
        site = default;
        int acrossX = -step.DirZ, acrossZ = step.DirX;
        var first = (width - 1) / 2;
        var frame = new WaterfallSite(true, step.X - first * acrossX, step.Z - first * acrossZ, step.DirX, step.DirZ,
            acrossX, acrossZ, width, 0, step.Lower, step.Upper);

        // The real columns: the spring row and the row behind it hold no water over the upper level (the shape raises both
        // a block over it and dries them, which walls the upper pool in and only ever stands over the lower one)
        for (var along = -1; along <= 0; along++)
        for (var across = -1; across <= width; across++)
        {
            var (x, z) = frame.At(along, across);
            var level = probe.LevelAt(x, z);
            if (level != WaterBodies.NoWater && level > step.Upper) return false;
            if (along == 0 && across >= 0 && across < width
                && !WaterfallSites.HoldsSprings(TerrainGenerator.BiomeAt(x, z)))
                return false;
        }

        if (!WaterfallSites.TrySlot(probe, frame, width, step.Lower, 1, out var slot)) return false;
        site = frame with { Slot = slot };
        if (!SlotNeighborsHold(probe, site)) return false;

        var (minX, minZ, maxX, maxZ) = site.Box;
        if (FeatureExclusion.Intersects(minX, minZ, maxX, maxZ)) return false;
        if (SpireSites.Meets(minX - SpireFalls.SlotReach, minZ - SpireFalls.SlotReach, maxX + SpireFalls.SlotReach,
                maxZ + SpireFalls.SlotReach))
            return false;
        if (MegaArchSites.Meets(minX, minZ, maxX, maxZ)) return false;
        if (WaterfallSites.Meets(minX - 1, minZ - 1, maxX + 1, maxZ + 1)) return false;
        var cx = (minX + maxX) * 0.5f;
        var cz = (minZ + maxZ) * 0.5f;
        return !VolcanoSites.IntersectsConeDisc(cx, cz, Math.Max(maxX - minX, maxZ - minZ));
    }

    // The slot floods its columns to the lower level, so no column beside it past the spring rows may hold water at any
    // other level (an upper pool, or a further step down), or the cut would join the two
    private static bool SlotNeighborsHold(WaterfallProbe probe, in WaterfallSite site)
    {
        const int pad = BigWaterConfig.WaterfallSlotPad;
        for (var along = 1; along <= site.Slot; along++)
        for (var across = -pad; across < site.Width + pad; across++)
        {
            var (x, z) = site.At(along, across);
            foreach (var (dx, dz) in Directions)
            {
                var nx = x + dx;
                var nz = z + dz;
                if (site.Along(nx, nz) <= 0) continue;
                var level = probe.LevelAt(nx, nz);
                if (level != WaterBodies.NoWater && level != site.Level) return false;
            }
        }
        return true;
    }
}
