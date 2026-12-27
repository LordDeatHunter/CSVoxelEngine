using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>
/// Puts one site together on its land: stands a template on the highest ground under it with a stone foot down the
/// falling side, and lays the paths, every one a chain of columns whose heights differ by one at most, with a stair at
/// each climb. Whatever it refuses leaves the site as it was. One owner, not thread-safe.
/// </summary>
internal sealed class SkyHomeBuilder(SkyHomeLand land)
{
    private readonly List<PlacedStructure> _buildings = [];
    private readonly Dictionary<(int X, int Z), SkyHomePath> _paths = new();

    /// <summary>The land it builds on.</summary>
    internal SkyHomeLand Land => land;

    /// <summary>The buildings standing so far.</summary>
    internal IReadOnlyList<PlacedStructure> Buildings => _buildings;

    /// <summary>The direction out of a building's way in after <paramref name="turns"/> clockwise quarter turns.</summary>
    internal static (int X, int Z) OutOf(int turns) => (turns & 3) switch { 0 => (0, 1), 1 => (-1, 0), 2 => (0, -1), _ => (1, 0) };

    /// <summary>The path column outside the building's way in, or outside the opposite side for one that is walked through.</summary>
    internal static (int X, int Z) EntranceOf(in PlacedStructure b, bool back = false)
    {
        var (x, z) = b.Template.Home!.Entrance(back ? b.Turns + 2 : b.Turns) ?? throw new InvalidOperationException($"'{b.Template.Name}' has no entrance.");
        return (b.MinX + x, b.MinZ + z);
    }

    /// <summary>
    /// Stands <paramref name="template"/> centered on (<paramref name="x"/>, <paramref name="z"/>): false where a footed
    /// column has no dry land or the land falls more than <see cref="SkyHomeConfig.MaxFoot"/> under it, where the land beside
    /// it is higher than its floor, under another island, or on something already there.
    /// </summary>
    internal bool TryStand(StructureTemplate template, int turns, int x, int z, int gap = 1)
    {
        int x0 = StructureStamper.OriginOf(x, template), z0 = StructureStamper.OriginOf(z, template);
        int low = int.MaxValue, high = int.MinValue;
        for (var lx = 0; lx < template.Size; lx++)
        for (var lz = 0; lz < template.Size; lz++)
        {
            if (!SkyHomeSite.IsFooted(template, turns, lx, lz)) continue;
            if (!land.TryTop(x0 + lx, z0 + lz, out var top)) return false;
            (low, high) = (Math.Min(low, top), Math.Max(high, top));
            if (high - low > SkyHomeConfig.MaxFoot) return false;
        }

        for (var lx = 0; lx < template.Size; lx++)
        for (var lz = 0; lz < template.Size; lz++)
            if (land.TryTop(x0 + lx, z0 + lz, out var top) && top > high + 1) return false;

        return TryAdd(new PlacedStructure(template, turns & 3, x, high + 1 - template.GroundLayer, z), high - 1, gap);
    }

    /// <summary>Adds a building whose ground is settled, unless it stands in another's way, out of the sky's band or under
    /// another island. <paramref name="fromY"/> is the lowest row that must be free of others' land.</summary>
    internal bool TryAdd(in PlacedStructure b, int fromY, int gap)
    {
        var roof = b.OriginY + b.Template.Height + SkyHomeConfig.Overhead;
        if (roof > WorldGenerationConfig.SkyIslandTopY || b.OriginY <= WorldGenerationConfig.SkyIslandBottomY) return false;
        foreach (var other in _buildings)
            if (b.MinX - gap <= other.MaxX && b.MaxX + gap >= other.MinX && b.MinZ - gap <= other.MaxZ && b.MaxZ + gap >= other.MinZ)
                return false;
        for (var px = b.MinX; px <= b.MaxX; px++)
        for (var pz = b.MinZ; pz <= b.MaxZ; pz++)
            if (_paths.ContainsKey((px, pz))) return false;
        if (!land.IsClearOfOthers(b.MinX - 1, fromY, b.MinZ - 1, b.MaxX + 1, roof, b.MaxZ + 1)) return false;
        _buildings.Add(b);
        return true;
    }

    /// <summary>Takes the last building down again.</summary>
    internal void RemoveLast() => _buildings.RemoveAt(_buildings.Count - 1);

    /// <summary>Paves the yard round the middle piece standing at (<paramref name="x"/>, <paramref name="z"/>): a wavering disc
    /// at its height. False when too much of it would hang over nothing or cut deep.</summary>
    internal bool TryPaveYard(int x, int y, int z, int radius, ulong hash)
    {
        var cells = new List<(int X, int Z, float Far, int Ground)>();
        float phase = SplitMix64.Unit(hash, 6) * MathF.Tau, waves = 2 + (int)(SplitMix64.Unit(hash, 7) * 3f);
        for (var dx = -radius - 2; dx <= radius + 2; dx++)
        for (var dz = -radius - 2; dz <= radius + 2; dz++)
        {
            var edge = radius * (1f + 0.13f * MathF.Sin(waves * MathF.Atan2(dz, dx) + phase));
            var far = MathF.Sqrt(dx * dx + dz * dz) / edge;
            if (far > 1f) continue;
            if (!land.TryTop(x + dx, z + dz, out var top) || Math.Abs(top - y) > SkyHomeConfig.YardMaxStep) return false;
            cells.Add((x + dx, z + dz, far, top));
        }

        foreach (var (cx, cz, far, ground) in cells)
            _paths[(cx, cz)] = new SkyHomePath(y, SkyHomePaving.Yard(cx, cz, far, ground == y), StructureCell.None);
        return true;
    }

    /// <summary>Lays a path straight out of an entrance until it lies level on the open land. <paramref name="end"/> is its last
    /// column.</summary>
    internal bool TryWalkOut((int X, int Z) from, (int X, int Z) direction, int startY, int least, out (int X, int Y, int Z) end)
    {
        end = default;
        var route = new List<(int X, int Z)>();
        for (var i = 0; i < SkyHomeConfig.LoneWalkMax; i++) route.Add((from.X + direction.X * i, from.Z + direction.Z * i));
        if (!TryGrade(route, startY, null, least, out var heights)) return false;
        route.RemoveRange(heights.Length, route.Count - heights.Length);
        if (!IsOpen(route)) return false;
        Lay(route, heights);
        // A last column that is a stair is stood on one higher
        var step = _paths[route[^1]].Step == StructureCell.None ? 0 : 1;
        end = (route[^1].X, heights[^1] + step, route[^1].Z);
        return true;
    }

    /// <summary>Lays a path out of an entrance to whatever paving it meets first: ahead to the line
    /// <paramref name="turnAt"/> columns on, then sideways toward <paramref name="toward"/>.</summary>
    internal bool TryWalkToPaving((int X, int Z) from, (int X, int Z) direction, int startY, int turnAt, (int X, int Z) toward)
    {
        var route = new List<(int X, int Z)> { from };
        var (x, z) = from;
        while (route.Count < SkyHomeConfig.HamletWalkMax)
        {
            if (route.Count - 1 == turnAt)
                direction = direction.X == 0 ? (Math.Sign(toward.X - x), 0) : (0, Math.Sign(toward.Z - z));
            if (direction == (0, 0)) return false;
            (x, z) = (x + direction.X, z + direction.Z);
            route.Add((x, z));
            if (_paths.TryGetValue((x, z), out var met)) return met.Step == StructureCell.None && TryLayTo(route, startY, met.Y);
        }

        return false;
    }

    /// <summary>Lays a path between two facing entrances, stepping sideways between them at <paramref name="turnAt"/>.</summary>
    internal bool TryWalkBetween((int X, int Z) from, (int X, int Z) direction, int startY, (int X, int Z) to, int endY, int turnAt)
    {
        var ahead = (to.X - from.X) * direction.X + (to.Z - from.Z) * direction.Z;
        if (ahead < 4 || ahead > SkyHomeConfig.HamletWalkMax) return false;
        turnAt = Math.Clamp(turnAt, 2, ahead - 2);
        var side = direction.X == 0 ? (X: Math.Sign(to.X - from.X), Z: 0) : (X: 0, Z: Math.Sign(to.Z - from.Z));
        var route = new List<(int X, int Z)> { from };
        var (x, z) = from;
        for (var i = 1; i <= ahead; i++)
        {
            (x, z) = (x + direction.X, z + direction.Z);
            route.Add((x, z));
            while (i == turnAt && (direction.X == 0 ? x != to.X : z != to.Z))
            {
                (x, z) = (x + side.X, z + side.Z);
                route.Add((x, z));
            }
        }

        return TryLayTo(route, startY, endY);
    }

    /// <summary>Stands a lantern post beside the paving nearest (<paramref name="x"/>, <paramref name="z"/>), on land level with it.</summary>
    internal bool TryLantern(int x, int z)
    {
        if (_paths.ContainsKey((x, z)) || !land.TryTop(x, z, out var top)) return false;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            if (_paths.TryGetValue((x + dx, z + dz), out var path) && Math.Abs(path.Y - top) <= 1)
                return TryStand(SkyHomeTemplates.Lantern, 0, x, z, 0);
        return false;
    }

    /// <summary>The paved columns, in no order.</summary>
    internal IReadOnlyCollection<(int X, int Z)> Paved => _paths.Keys;

    /// <summary>The finished site, arrived at (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>).</summary>
    internal SkyHomeSite Finish(SkyHomeSiteKind kind, int x, int y, int z) => new(kind, x, y, z, _buildings.ToArray(), _paths, land);

    private bool TryLayTo(List<(int X, int Z)> route, int startY, int endY)
    {
        if (!TryGrade(route, startY, endY, route.Count, out var heights) || !IsOpen(route)) return false;
        Lay(route, heights);
        return true;
    }

    // Whether the route runs clear of every building but the ones it leaves and arrives at, along its whole width, off
    // every path but one it ends on, and under open sky
    private bool IsOpen(List<(int X, int Z)> route)
    {
        for (var i = 0; i < route.Count; i++)
        {
            var (x, z) = route[i];
            if (i < route.Count - 1 && _paths.ContainsKey((x, z))) return false;
            foreach (var b in _buildings)
                if (x >= b.MinX - 1 && x <= b.MaxX + 1 && z >= b.MinZ - 1 && z <= b.MaxZ + 1 && !Holds(b, route[0]) && !Holds(b, route[^1]))
                    return false;
            if (!land.TryTop(x, z, out var top) || !land.IsClearOfOthers(x, top - 1, z, x, top + SkyHomeConfig.Overhead, z)) return false;
        }

        return true;
    }

    // Whether the column is in the building's box or the first one outside it, where an entrance may lie
    private static bool Holds(in PlacedStructure b, (int X, int Z) column) =>
        column.X >= b.MinX - 1 && column.X <= b.MaxX + 1 && column.Z >= b.MinZ - 1 && column.Z <= b.MaxZ + 1;

    // The heights of a route: on the land where it can be, never more than one up or down from column to column, at its two
    // given ends. Without an end it stops where it lies on the land, at least `least` columns on
    private bool TryGrade(List<(int X, int Z)> route, int startY, int? endY, int least, out int[] heights)
    {
        heights = [];
        var last = route.Count - 1;
        if (endY is { } target && Math.Abs(target - startY) > last) return false;
        var y = new int[route.Count];
        y[0] = startY;
        for (var i = 0; i < route.Count; i++)
        {
            if (!land.TryTop(route[i].X, route[i].Z, out var ground)) return false;
            if (i > 0)
            {
                // The first column past an entrance never climbs: the building's own air is over it
                int lo = y[i - 1] - 1, hi = y[i - 1] + (i == 1 ? 0 : 1);
                if (endY is { } to) (lo, hi) = (Math.Max(lo, to - (last - i)), Math.Min(hi, to + (last - i)));
                if (lo > hi) return false;
                y[i] = Math.Clamp(ground, lo, hi);
            }

            if (y[i] - ground > SkyHomeConfig.MaxPathFill || ground - y[i] > SkyHomeConfig.MaxPathCut) return false;
            if (endY == null && i + 1 >= least && y[i] == ground)
            {
                heights = Smoothed(y.AsSpan(0, i + 1));
                return true;
            }
        }

        if (endY == null) return false;
        heights = Smoothed(y);
        return true;
    }

    // A dip one column wide would need two stairs in one cell: it is filled
    private static int[] Smoothed(ReadOnlySpan<int> heights)
    {
        var y = heights.ToArray();
        for (var changed = true; changed;)
        {
            changed = false;
            for (var i = 1; i < y.Length - 1; i++)
            {
                if (y[i - 1] <= y[i] || y[i + 1] <= y[i]) continue;
                y[i]++;
                changed = true;
            }
        }

        return y;
    }

    private void Lay(List<(int X, int Z)> route, int[] heights)
    {
        for (var i = 0; i < heights.Length; i++)
        {
            var (x, z) = route[i];
            // The way it goes through this column: a stair here climbs along it or back
            var (fromX, fromZ) = route[Math.Max(0, i - 1)];
            var (toX, toZ) = route[Math.Min(heights.Length - 1, i + 1)];
            var step = StructureCell.None;
            (int X, int Z) way = i > 0 ? (x - fromX, z - fromZ) : (toX - x, toZ - z);
            if (i > 0 && heights[i - 1] > heights[i])
            {
                step = SkyHomePaving.Step(FacingOf(-way.X, -way.Z));
            }
            else if (i + 1 < heights.Length && heights[i + 1] > heights[i])
            {
                way = (toX - x, toZ - z);
                step = SkyHomePaving.Step(FacingOf(way.X, way.Z));
            }

            Put(x, z, heights[i], step, middle: true);
            Put(x + way.Z, z + way.X, heights[i], step, middle: false);
            Put(x - way.Z, z - way.X, heights[i], step, middle: false);
        }
    }

    // One column of a path: the middle always, a side only where there is land near its height and nothing else
    private void Put(int x, int z, int y, int step, bool middle)
    {
        if (!land.TryTop(x, z, out var ground)) return;
        if (!middle && Math.Abs(ground - y) > SkyHomeConfig.MaxPathCut) return;
        if (_paths.TryGetValue((x, z), out var there))
        {
            if (middle && there.Y == y && step != StructureCell.None) _paths[(x, z)] = there with { Step = step };
            return;
        }

        _paths[(x, z)] = new SkyHomePath(y, SkyHomePaving.Path(x, z, middle, ground == y && step == StructureCell.None), step);
    }

    private static int FacingOf(int dx, int dz) => dz < 0 ? 0 : dz > 0 ? 1 : dx < 0 ? 2 : 3;
}
