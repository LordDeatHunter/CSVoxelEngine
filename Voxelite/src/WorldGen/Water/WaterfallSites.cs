using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// Where a Dynamic world's waterfalls are, and how they shape the columns they cross. A
/// <see cref="BigWaterConfig.WaterfallCellBlocks"/> cell's candidate point is a waterfall only when it stands in water (a
/// lake, a river or the sea) with a cliff close by: walking a cardinal direction from it, the first dry column at least
/// <see cref="BigWaterConfig.WaterfallMinDrop"/> over the water lies within <see cref="BigWaterConfig.WaterfallMaxSlot"/>
/// dry columns of the shore, and the walk climbs on up the face while it stays steep. There the springs open under the
/// cliff top (as many lanes as the roll gives and the cliff can wall in), and a slot is cut from the cliff foot out into
/// the water, so the fall pours straight down the face into open water (<see cref="WaterfallStamp"/> writes the water
/// cells). Two sites whose boxes would meet keep only
/// the one with the lower cell hash, so no column ever belongs to two waterfalls.
/// <para>
/// The verdict measures the real columns (<see cref="WaterfallProbe"/>: the final heights and water, computed without
/// any waterfall's shaping), never <see cref="ColumnCache"/>, because <see cref="ShapeColumn"/> runs inside
/// <see cref="TerrainGenerator.Compute(int, int)"/>; cheap tests on the column functions come first, so most candidates
/// never pay for a probe. It is a pure function of the cell and the seed, cached per cell like the other site verdicts.
/// The shape it gives the columns is what keeps the fall contained: the slot is cut under the water and its walls are raised to the water's level, and the springs open a block
/// under the lowest top of the cliff around them (the spring row and the row behind it, a column past the springs on
/// each side), so each spring cell is walled in on three sides and roofed, and its one outlet is its own lane's fall.
/// </para>
/// </summary>
internal static class WaterfallSites
{
    private const int Salt = 0x46414C4C;

    /// <summary>How far a site's box reaches from its candidate point: the walk, plus the lane width and the walls.</summary>
    private const int Reach = BigWaterConfig.WaterfallMaxReach + BigWaterConfig.WaterfallMaxWidth
        + BigWaterConfig.WaterfallSlotPad + 2;

    private static readonly (int X, int Z)[] Directions = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    // The raw verdict of a cell (its own tests only) and the final one (raw, and not yielding to a neighbor)
    private static readonly GenerationalCache<(int X, int Z), WaterfallSite> RawCache =
        new(BigWaterConfig.WaterfallSiteCacheCapacity, BigWaterConfig.WaterfallSiteCacheGenerations);

    private static readonly GenerationalCache<(int X, int Z), WaterfallSite> Cache =
        new(BigWaterConfig.WaterfallSiteCacheCapacity, BigWaterConfig.WaterfallSiteCacheGenerations);

    private static readonly Func<(int X, int Z), WaterfallSite> BuildFor = Build;

    private static readonly Func<(int X, int Z), WaterfallSite> ResolveFor = Resolve;

    /// <summary>The cached waterfall of cell (<paramref name="gx"/>, <paramref name="gz"/>), <c>default</c> where it
    /// has none.</summary>
    internal static WaterfallSite SiteAt(int gx, int gz) =>
        WorldSeed.Profile == WorldGenProfile.Dynamic ? Cache.GetOrAdd((gx, gz), ResolveFor) : default;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCaches()
    {
        RawCache.Clear();
        Cache.Clear();
    }

    /// <summary>The waterfall whose box holds the column (x, z), if any. At most one does (<see cref="Resolve"/>).</summary>
    internal static bool TryGetAt(int x, int z, out WaterfallSite site)
    {
        site = default;
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        const int cell = BigWaterConfig.WaterfallCellBlocks;
        for (var gx = FloorDiv(x - Reach, cell); gx <= FloorDiv(x + Reach, cell); gx++)
        for (var gz = FloorDiv(z - Reach, cell); gz <= FloorDiv(z + Reach, cell); gz++)
        {
            if (!MayReach(gx, gz, x, z, x, z)) continue;
            var candidate = SiteAt(gx, gz);
            if (!candidate.Accepted) continue;
            var (minX, minZ, maxX, maxZ) = candidate.Box;
            if (x < minX || x > maxX || z < minZ || z > maxZ) continue;
            site = candidate;
            return true;
        }
        return false;
    }

    // Whether any of the cell's candidate points stands within Reach of the world box: a hash alone, so a lookup only
    // judges the cells whose waterfall could be there at all. A verdict measures hundreds of columns
    private static bool MayReach(int gx, int gz, int minX, int minZ, int maxX, int maxZ)
    {
        var hash = Rank(gx, gz);
        for (var candidate = 0; candidate < BigWaterConfig.WaterfallCandidatesPerCell; candidate++)
        {
            var (px, pz) = CandidateAt(gx, gz, hash, candidate);
            if (px >= minX - Reach && px <= maxX + Reach && pz >= minZ - Reach && pz <= maxZ + Reach) return true;
        }
        return false;
    }

    // The world point of a cell's candidate, the cell's hash given
    private static (int X, int Z) CandidateAt(int gx, int gz, ulong hash, int candidate) =>
        (gx * BigWaterConfig.WaterfallCellBlocks + (int)(SplitMix64.Unit(hash, 1 + 2 * candidate) * BigWaterConfig.WaterfallCellBlocks),
            gz * BigWaterConfig.WaterfallCellBlocks + (int)(SplitMix64.Unit(hash, 2 + 2 * candidate) * BigWaterConfig.WaterfallCellBlocks));

    /// <summary>A cell's final verdict: its raw site, unless a neighbor's raw site with a lower hash has a box within a
    /// block of it. A box reaches at most <see cref="Reach"/> from its candidate, less than half a cell, so only the eight
    /// neighbors can meet it, and reading their raw verdicts (never their final ones) keeps the rule from chaining.</summary>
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

    private static ulong Rank(int gx, int gz) => SplitMix64.Hash(gx, gz, WorldGenerationConfig.Seed ^ Salt);

    /// <summary>Whether any waterfall's box meets the inclusive world box: what keeps a tree from rooting over a
    /// spring or leaning into a fall (<see cref="Trees.TreeFooting"/>).</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        foreach (var _ in SitesMeeting(minX, minZ, maxX, maxZ)) return true;
        return false;
    }

    /// <summary>Every accepted site whose box meets the world box. A site belongs to the cell of its candidate point,
    /// which stands up to <see cref="Reach"/> from any column of its box, so the scan widens the box by that much.</summary>
    internal static IEnumerable<WaterfallSite> SitesMeeting(int minX, int minZ, int maxX, int maxZ)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) yield break;
        const int cell = BigWaterConfig.WaterfallCellBlocks;
        for (var gx = FloorDiv(minX - Reach, cell); gx <= FloorDiv(maxX + Reach, cell); gx++)
        for (var gz = FloorDiv(minZ - Reach, cell); gz <= FloorDiv(maxZ + Reach, cell); gz++)
        {
            if (!MayReach(gx, gz, minX, minZ, maxX, maxZ)) continue;
            var site = SiteAt(gx, gz);
            if (!site.Accepted) continue;
            var box = site.Box;
            if (box.MaxX >= minX && box.MinX <= maxX && box.MaxZ >= minZ && box.MinZ <= maxZ) yield return site;
        }
    }

    /// <summary>
    /// The waterfall's shape on the column (x, z), applied by <see cref="TerrainGenerator.Compute"/> to the column's final
    /// height, bed and water level: a slot column is cut <see cref="BigWaterConfig.WaterfallSlotDepth"/> under the water
    /// and floods to its level, a slot wall that stands lower is raised to the level, and a column of the spring's row or
    /// the row behind it stands at least a block over the spring. Returns whether the column belongs to a waterfall (a
    /// Legacy world and every other column are untouched).
    /// </summary>
    internal static bool ShapeColumn(int x, int z, ref int bed, ref int height, ref int waterLevel) =>
        TryGetAt(x, z, out var site) && ShapeSite(site, x, z, ref bed, ref height, ref waterLevel);

    /// <summary>The shape of <paramref name="site"/> on the column (x, z) of its box (see <see cref="ShapeColumn"/>).
    /// Always true.</summary>
    private static bool ShapeSite(in WaterfallSite site, int x, int z, ref int bed, ref int height, ref int waterLevel)
    {
        var along = site.Along(x, z);
        var across = site.Across(x, z);
        if (along <= 0)
        {
            // The spring's row and the row behind it, a column past the springs on each side: the cliff they open in, which
            // the verdict measured at or over the springs' roof (raised only should a later pass have cut it)
            if (across < -1 || across > site.Width) return true;
            Raise(ref bed, ref height, site.SpringY + 1);
            waterLevel = WaterBodies.NoWater;
        }
        else if (site.InSlot(across))
        {
            var floor = site.Level - BigWaterConfig.WaterfallSlotDepth;
            height = Math.Min(height, floor);
            bed = Math.Min(bed, floor);
            waterLevel = site.Level;
        }
        else if (waterLevel != site.Level)
        {
            // A slot wall
            Raise(ref bed, ref height, site.Level);
        }
        return true;
    }

    private static void Raise(ref int bed, ref int height, int to)
    {
        if (height < to) height = to;
        if (bed < to) bed = to;
    }

    /// <summary>The world-y band the waterfalls reaching the chunk column at (<paramref name="worldX0"/>,
    /// <paramref name="worldZ0"/>) write: from the basin's plugged cells (<see cref="WaterfallStamp"/>, the box and
    /// one column round it, down to the slot's floor) up to the highest spring.</summary>
    internal static StampBand WriteBand(int worldX0, int worldZ0)
    {
        var min = int.MaxValue;
        var max = int.MinValue;
        var last = Chunk.Size - 1;
        foreach (var site in SitesMeeting(worldX0 - 1, worldZ0 - 1, worldX0 + last + 1, worldZ0 + last + 1))
        {
            min = Math.Min(min, site.Level - BigWaterConfig.WaterfallSlotDepth);
            max = Math.Max(max, site.SpringY);
        }
        return new StampBand(min, max);
    }

    private static int FloorDiv(int v, int d) => (int)MathF.Floor(v / (float)d);

    /// <summary>The uncached verdict of a cell (see the class summary).</summary>
    internal static WaterfallSite Build((int X, int Z) cell)
    {
        var hash = Rank(cell.X, cell.Z);
        if (SplitMix64.Unit(hash, 0) >= BigWaterConfig.WaterfallChance) return default;

        for (var candidate = 0; candidate < BigWaterConfig.WaterfallCandidatesPerCell; candidate++)
        {
            var (px, pz) = CandidateAt(cell.X, cell.Z, hash, candidate);
            var site = BuildAt(px, pz, hash);
            if (site.Accepted) return site;
        }
        return default;
    }

    // The waterfall a candidate point (px, pz) leads to, or default
    private static WaterfallSite BuildAt(int px, int pz, ulong hash)
    {
        if (Math.Abs(px) < BigWaterConfig.WaterfallSpawnClear + Reach
            && Math.Abs(pz) < BigWaterConfig.WaterfallSpawnClear + Reach)
            return default;

        // Cheap rejections on the column functions first: water at the candidate, a climate that keeps it liquid, land
        // that holds springs, and some ground within reach high enough for a fall at all
        var level = WaterBodies.WaterLevelAt(px, pz, out var lava);
        if (level == WaterBodies.NoWater || lava) return default;
        if (TerrainGenerator.ColdWeight(px, pz) > BigWaterConfig.WaterfallMaxCold) return default;
        if (TerrainGenerator.BiomeAt(px, pz) is Biome.Desert or Biome.Charred) return default;
        if (NearLavaRivers(px, pz)) return default;
        if (!HighGroundWithinReach(px, pz, level)) return default;

        // Then the real columns, measured without any waterfall's shaping
        var probe = new WaterfallProbe();
        if (!probe.IsWet(px, pz, level)) return default;

        const int widths = BigWaterConfig.WaterfallMaxWidth - BigWaterConfig.WaterfallMinWidth + 1;
        var width = BigWaterConfig.WaterfallMinWidth + Math.Min(widths - 1, (int)(SplitMix64.Unit(hash, 20) * widths));
        var first = (int)(SplitMix64.Unit(hash, 21) * Directions.Length);
        for (var i = 0; i < Directions.Length; i++)
        {
            var (wx, wz) = Directions[(first + i) % Directions.Length];
            // The rolled width first, narrower ones where the cliff is too narrow for it
            for (var w = width; w >= 1; w--)
                if (TryDirection(probe, px, pz, wx, wz, w, level, out var site)) return site;
        }
        return default;
    }

    // Whether the land profile rises high enough for a fall anywhere along the four walks: most sea candidates have
    // nothing within reach, and this spares them the column probes
    private static bool HighGroundWithinReach(int px, int pz, int level)
    {
        foreach (var (wx, wz) in Directions)
            for (var k = 1; k <= BigWaterConfig.WaterfallMaxReach; k++)
                if (TerrainGenerator.LandHeight(px + k * wx, pz + k * wz, out _, out _, out _, out _)
                    >= level + BigWaterConfig.WaterfallMinDrop)
                    return true;
        return false;
    }

    /// <summary>The waterfall found walking from the candidate (<paramref name="px"/>, <paramref name="pz"/>) toward
    /// (<paramref name="wx"/>, <paramref name="wz"/>), if the cliff there passes every test.</summary>
    private static bool TryDirection(WaterfallProbe probe, int px, int pz, int wx, int wz, int width, int level,
        out WaterfallSite site)
    {
        site = default;
        // The cliff: the first dry column high enough, within the slot's reach of the last water column
        var lastWater = 0;
        var cliff = 0;
        for (var k = 1; k <= BigWaterConfig.WaterfallMaxReach; k++)
        {
            var x = px + k * wx;
            var z = pz + k * wz;
            if (probe.IsWet(x, z, level))
            {
                lastWater = k;
                continue;
            }
            if (!probe.IsDry(x, z)) return false;
            if (k - lastWater - 1 > BigWaterConfig.WaterfallMaxSlot) return false;
            if (probe.Height(x, z) - 1 >= level + BigWaterConfig.WaterfallMinDrop)
            {
                cliff = k;
                break;
            }
        }
        if (cliff == 0) return false;

        // Climb on up the face while it stays steep (two blocks a column or more), so a fall off a tall cliff takes the
        // whole cliff rather than stopping at the first column high enough
        var best = probe.Height(px + cliff * wx, pz + cliff * wz);
        var top = cliff;
        var last = Math.Min(BigWaterConfig.WaterfallMaxReach, Math.Min(cliff + BigWaterConfig.WaterfallClimb,
            lastWater + 1 + BigWaterConfig.WaterfallMaxSlot));
        for (var k = cliff + 1; k <= last; k++)
        {
            var x = px + k * wx;
            var z = pz + k * wz;
            if (!probe.IsDry(x, z)) break;
            var h = probe.Height(x, z);
            if (h < best + 2 * (k - top)) continue;
            best = h;
            top = k;
        }

        // The cliff's top first; where its springs cannot be walled in (a pinnacle), the foot of the climb
        return TryCliff(probe, px, pz, wx, wz, top, width, level, out site)
               || (top != cliff && TryCliff(probe, px, pz, wx, wz, cliff, width, level, out site));
    }

    /// <summary>The waterfall whose springs open in the cliff column <paramref name="cliff"/> steps from the candidate
    /// toward (<paramref name="wx"/>, <paramref name="wz"/>), if it passes every test.</summary>
    private static bool TryCliff(WaterfallProbe probe, int px, int pz, int wx, int wz, int cliff, int width, int level,
        out WaterfallSite site)
    {
        site = default;
        // The site's frame: along points from the cliff to the water, across to the next lane
        int dirX = -wx, dirZ = -wz, acrossX = -dirZ, acrossZ = dirX;
        var frame = new WaterfallSite(true, px + cliff * wx, pz + cliff * wz, dirX, dirZ, acrossX, acrossZ, width, 0,
            level, 0);

        // Every lane's spring column is dry cliff in land that holds springs. The springs open a block under the lowest
        // top of the cliff around them (their own columns, a column past them on each side and the row behind), so the
        // cliff walls and roofs them in wherever they stand, a ridge crest included
        var springY = int.MaxValue;
        for (var lane = 0; lane < width; lane++)
        {
            var (x, z) = frame.At(0, lane);
            if (!HoldsSprings(TerrainGenerator.BiomeAt(x, z))) return false;
        }
        for (var along = -1; along <= 0; along++)
        for (var across = -1; across <= width; across++)
        {
            var (x, z) = frame.At(along, across);
            if (!probe.IsDry(x, z)) return false;
            springY = Math.Min(springY, probe.Height(x, z) - 1);
        }
        var drop = springY - level;
        if (drop < BigWaterConfig.WaterfallMinDrop || drop > BigWaterConfig.WaterfallMaxDrop) return false;

        // The spring row and the row behind it are dry cliff, checked with the slot
        if (!TrySlot(probe, frame, width, level, -1, out var slot)) return false;

        site = frame with { Slot = slot, SpringY = springY };
        var (minX, minZ, maxX, maxZ) = site.Box;
        if (FeatureExclusion.Intersects(minX, minZ, maxX, maxZ)) return false;
        // A spire cluster owns its ground, its forms and its own fall (SpireFalls)
        if (SpireSites.Meets(minX - SpireFalls.SlotReach, minZ - SpireFalls.SlotReach, maxX + SpireFalls.SlotReach,
                maxZ + SpireFalls.SlotReach))
            return false;
        // A mega arch owns its footprint too
        if (MegaArchSites.Meets(minX, minZ, maxX, maxZ)) return false;
        var cx = (minX + maxX) * 0.5f;
        var cz = (minZ + maxZ) * 0.5f;
        return !VolcanoSites.IntersectsConeDisc(cx, cz, Math.Max(maxX - minX, maxZ - minZ));
    }

    /// <summary>
    /// The slot of a fall in <paramref name="frame"/>: every lane reaches the same water (standing at
    /// <paramref name="level"/>) within <see cref="BigWaterConfig.WaterfallMaxSlot"/> dry columns from along 1, the slot
    /// overshoots <see cref="BigWaterConfig.WaterfallSlotOvershoot"/> columns into it, and from along
    /// <paramref name="firstAlong"/> to the slot's end the slot and its walls hold no water but the fall's own while the
    /// overshoot really is open water, which the snow pass never freezes (a fall onto ice would spread over it): no slot
    /// lane's cold at the water's level (<see cref="SnowGenerator.ColdWeightAt"/>, an upper bound over any bed under it)
    /// reaches <see cref="WorldGenerationConfig.PackIceColdStart"/>. Shared by the cliff falls and the spire falls
    /// (<see cref="SpireFalls"/>).
    /// </summary>
    internal static bool TrySlot(WaterfallProbe probe, WaterfallSite frame, int width, int level, int firstAlong,
        out int slot)
    {
        slot = 0;
        for (var lane = 0; lane < width; lane++)
        {
            var reached = 0;
            for (var along = 1; along <= BigWaterConfig.WaterfallMaxSlot + 1; along++)
            {
                var (x, z) = frame.At(along, lane);
                if (probe.IsWet(x, z, level))
                {
                    reached = along;
                    break;
                }
                if (!probe.IsDry(x, z)) return false;
            }
            if (reached == 0) return false;
            slot = Math.Max(slot, reached);
        }
        slot += BigWaterConfig.WaterfallSlotOvershoot;

        const int pad = BigWaterConfig.WaterfallSlotPad;
        for (var along = firstAlong; along <= slot; along++)
        for (var across = -pad - 1; across <= width + pad; across++)
        {
            var (x, z) = frame.At(along, across);
            var ownWater = along >= 1 && probe.IsWet(x, z, level);
            if (!ownWater && !probe.IsDry(x, z)) return false;
            if (along == slot && across >= 0 && across < width && !ownWater) return false;
            if (along >= 1 && across >= 0 && across < width
                && SnowGenerator.ColdWeightAt(x, z, level) > WorldGenerationConfig.PackIceColdStart)
                return false;
        }
        return true;
    }

    /// <summary>Whether a spring may open in land of this biome: not the desert, the Charred province or the sea.</summary>
    internal static bool HoldsSprings(Biome biome) => biome is not (Biome.Desert or Biome.Charred or Biome.Ocean);

    /// <summary>Whether a candidate at (x, z) lies close enough to the Charred line, where the rivers run with lava
    /// (<see cref="WaterBodies.IsLavaRiver"/>), that its fall could pour water into or beside one.</summary>
    internal static bool NearLavaRivers(float x, float z)
    {
        var ocean = BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
        return BiomeClassifier.VolcanicProvince(x, z, ocean) >= BigWaterConfig.WaterfallMaxProvince;
    }
}
