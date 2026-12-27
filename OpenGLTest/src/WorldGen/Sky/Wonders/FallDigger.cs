using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// Digs a pond near an island's rim and a short stream from it to the edge (<see cref="SkyIslandFeature.Falls"/>). The pond's
/// water stands at the lowest ground round it, so it spills nowhere but into the stream; the stream's bed follows the
/// ground down and never climbs. The place with the longest free drop under it is taken, going by the plans of the islands
/// below, since no body may read another while it is built. Pure.
/// </summary>
internal static class FallDigger
{
    private const float Ring = 1.6f;

    /// <summary><paramref name="land"/> with a pond that spills over its rim, or null when it has no place for one.</summary>
    internal static SkyIslandBody? TryDig(SkyIslandPlan plan, SkyIslandBody land)
    {
        var island = SkyIsland.Of(plan);
        if (RuinPlacement.SkyRuinRolls(island, RuinPlacement.SkyHash(island))) return null;
        var hash = SplitMix64.Mix(plan.Hash + 120);
        SkyIslandBody? best = null;
        var longest = SkyWonderConfig.FallMinLength;
        var found = 0;
        for (var attempt = 0; attempt < SkyWonderConfig.FallTries && found < 3; attempt++)
        {
            if (TrySite(plan, land, SplitMix64.Mix(hash + (ulong)attempt)) is not { } site) continue;
            var lip = site.Spill!.Lanes[site.Spill.Lanes.Length / 2];
            var drop = Math.Min(SkyWonderConfig.FallMaxLength, FreeDrop(plan, lip.X, lip.Row, lip.Z));
            found++;
            if (drop <= longest) continue;
            (best, longest) = (site, drop);
        }

        return best;
    }

    // How far the water can fall from a lip before land lies near under it
    private static int FreeDrop(SkyIslandPlan plan, int x, int y, int z)
    {
        const int beside = 8;
        var low = y - SkyWonderConfig.FallMaxLength - SkyWonderConfig.FallClearance;
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands(x - beside, z - beside, x + beside, z + beside, islands, low, y);
        var free = Math.Min(SkyWonderConfig.FallMaxLength, y - WorldGenerationConfig.SkyIslandBottomY - 4);
        foreach (var other in islands)
        {
            if (other.Plan is { } below)
            {
                if (below.Equals(plan)) continue;
                foreach (var disc in below.Discs)
                {
                    float dx = below.X + disc.X - x, dz = below.Z + disc.Z - z;
                    var reach = disc.Radius + beside;
                    if (dx * dx + dz * dz > reach * reach || below.Y + disc.Low > y) continue;
                    free = Math.Min(free, y - (int)(below.Y + disc.High) - SkyWonderConfig.FallClearance);
                }

                continue;
            }

            if (SkyIslandGenerator.TryGetColumn(other, x, z, out var bottom, out var top) && bottom < y)
                free = Math.Min(free, y - top - SkyWonderConfig.FallClearance);
        }

        return free;
    }

    private static SkyIslandBody? TrySite(SkyIslandPlan plan, SkyIslandBody land, ulong hash)
    {
        // Out along an axis, from a line off the island's middle to the rim
        var way = (int)(SplitMix64.Unit(hash, 0) * 4f) switch { 0 => (X: 1, Z: 0), 1 => (X: -1, Z: 0), 2 => (X: 0, Z: 1), _ => (X: 0, Z: -1) };
        var across = (X: way.Z, Z: way.X);
        var aside = (int)((SplitMix64.Unit(hash, 1) - 0.5f) * 1.3f * plan.Size);
        int fromX = plan.X + across.X * aside, fromZ = plan.Z + across.Z * aside;
        var half = plan.Size >= SkyWonderConfig.FallWideReach && SplitMix64.Unit(hash, 2) < 0.65f ? 2 : 1;
        var rims = new int[2 * half + 1];
        int nearest = int.MaxValue, farthest = 0;
        for (var lane = -half; lane <= half; lane++)
        {
            var rim = RimOf(land, plan.Radius, fromX + across.X * lane, fromZ + across.Z * lane, way);
            // The fall hangs a few blocks out, where a chunk still looks for this island
            if (rim < 0 || rim > plan.Radius - 5) return null;
            rims[lane + half] = rim;
            (nearest, farthest) = (Math.Min(nearest, rim), Math.Max(farthest, rim));
        }

        if (farthest - nearest > 4) return null;
        var size = SplitMix64.Unit(hash, 3);
        var radius = MathF.Min(MathUtils.Lerp(SkyWonderConfig.FallPondMinRadius, SkyWonderConfig.FallPondMaxRadius, size * size),
            plan.Size * SkyWonderConfig.FallPondMaxShare);
        var run = MathUtils.Lerp(SkyWonderConfig.FallStreamMin, SkyWonderConfig.FallStreamMax, SplitMix64.Unit(hash, 4));
        var middle = nearest - (int)(radius + run);
        int x = fromX + way.X * middle, z = fromZ + way.Z * middle;
        var tops = new Dictionary<(int, int), SkySpan>();
        if (!DigPond(land, x, z, radius, tops, out var level)) return null;
        if (DigStream(land, tops, fromX, fromZ, way, across, half, middle, rims, level) is not { } spill) return null;
        var lip = spill.Lanes[half];
        return land.With(SkyIslandFeature.Falls, lip.X, lip.Z, tops, spill);
    }

    // How far out along a lane the land ends for good, or -1 when the lane misses it
    private static int RimOf(SkyIslandBody land, int radius, int x, int z, (int X, int Z) way)
    {
        for (var i = radius; i > 0; i--)
            if (land.TryTop(x + way.X * i, z + way.Z * i, out _)) return i;
        return -1;
    }

    // A pond like the other islands' ponds, deeper: its surface at the lowest ground of itself and the ring round it
    private static bool DigPond(SkyIslandBody land, int x, int z, float radius, Dictionary<(int, int), SkySpan> tops, out int level)
    {
        var reach = (int)MathF.Ceiling(radius + Ring);
        level = int.MaxValue;
        var highest = int.MinValue;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            if (dx * dx + dz * dz >= (radius + Ring) * (radius + Ring)) continue;
            if (!land.TryTop(x + dx, z + dz, out var span)) return false;
            level = Math.Min(level, span.Top);
            highest = Math.Max(highest, span.Top);
            if (highest - level > SkyWonderConfig.FallPondMaxSlope) return false;
        }

        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            if (dx * dx + dz * dz >= (radius + Ring) * (radius + Ring)) continue;
            land.TryTop(x + dx, z + dz, out var span);
            if (span.Bottom > level - SkyWonderConfig.FallPondDepth - 3) return false;
            var bend = 0.5f + 0.5f * SkyIslands.OutlineNoise.GetNoise((x + dx) * 2f, (z + dz) * 2f);
            var share = MathF.Sqrt(dx * dx + dz * dz) / (radius * (1f - 0.22f * bend));
            if (share >= 1f) continue;
            var depth = 1 + (int)((SkyWonderConfig.FallPondDepth - 0.01f) * (1f - share * share));
            tops[(x + dx, z + dz)] = new SkySpan(span.Bottom, (short)(level - depth), (short)level);
        }

        return true;
    }

    // The bed from the pond's middle line to the rim: each row across lies one cell under its water, which stands at the
    // lowest ground of the row and its banks and never higher than the row before
    private static SkySpill? DigStream(SkyIslandBody land, Dictionary<(int, int), SkySpan> tops, int fromX, int fromZ, (int X, int Z) way,
        (int X, int Z) across, int half, int middle, int[] rims, int level)
    {
        var stream = new List<(int, int, int, int)>();
        var lanes = new (int, int, int)[rims.Length];
        var row = level;
        var farthest = 0;
        foreach (var rim in rims) farthest = Math.Max(farthest, rim);
        for (var i = middle; i <= farthest; i++)
        {
            var before = row;
            var ground = int.MaxValue;
            for (var lane = -half - 1; lane <= half + 1; lane++)
            {
                var past = Math.Abs(lane) <= half ? rims[lane + half] < i : false;
                if (past) continue;
                if (land.TryTop(fromX + way.X * i + across.X * lane, fromZ + way.Z * i + across.Z * lane, out var span)) ground = Math.Min(ground, span.Top);
            }

            if (ground == int.MaxValue) return null;
            row = Math.Min(row, ground);
            if (level - row > SkyWonderConfig.FallStreamMaxDescent) return null;
            for (var lane = -half; lane <= half; lane++)
            {
                if (rims[lane + half] < i) continue;
                int x = fromX + way.X * i + across.X * lane, z = fromZ + way.Z * i + across.Z * lane;
                if (!land.TryTop(x, z, out var span)) return null;
                // Cut down through a swell of the ground, never through a hill
                if (span.Top > row + SkyWonderConfig.FallStreamMaxCut || span.Bottom > row - 2) return null;
                if (rims[lane + half] == i) lanes[lane + half] = (x + way.X, z + way.Z, row);
                if (tops.ContainsKey((x, z))) continue;
                tops[(x, z)] = new SkySpan(span.Bottom, (short)(row - 1), (short)row);
                stream.Add((x, z, row, before));
            }
        }

        return stream.Count == 0 ? null : new SkySpill { Out = way, Stream = stream.ToArray(), Lanes = lanes };
    }
}
