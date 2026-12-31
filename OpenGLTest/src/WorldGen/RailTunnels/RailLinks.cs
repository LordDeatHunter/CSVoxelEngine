using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Outposts;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Structures.Dungeons;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// The lines between neighboring stations, GL-free and a pure function of the pair and the seed. A link is named by its
/// lesser cell and a direction (<see cref="KeyOf"/>: +X or +Z), so both ends build the same <see cref="RailPath"/>
/// from the same port to the same port. <see cref="Feasible"/> judges whether its line can be dug: gentle enough, under
/// enough ground all the way, and clear of volcanoes, dungeons, spider dens, the underground jungle and outpost halls; <see cref="Of"/>
/// builds a dug line's spans and samples (<see cref="RailLink"/>), cached per link.
/// </summary>
public static class RailLinks
{
    private const int PathSalt = 0x7A15;

    private static readonly GenerationalCache<(int X, int Z, int Dir), bool> FeasibleCache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    // A built line holds its samples, so fewer are kept than plain answers
    private static readonly GenerationalCache<(int X, int Z, int Dir), RailLink?> LinkCache = new(512, 4);

    private static readonly Func<(int X, int Z, int Dir), bool> BuildFeasible = static key => Judge(key);
    private static readonly Func<(int X, int Z, int Dir), RailLink?> BuildLink = static key => Build(key);

    /// <summary>Drops every cached answer; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void ResetCache()
    {
        FeasibleCache.Clear();
        LinkCache.Clear();
    }

    /// <summary>The name of the link between neighboring cells a and b: the lesser cell and 0 for +X, 1 for +Z.</summary>
    public static (int X, int Z, int Dir) KeyOf(int ax, int az, int bx, int bz)
    {
        if (ax == bx) return (ax, Math.Min(az, bz), 1);
        return (Math.Min(ax, bx), az, 0);
    }

    /// <summary>The port (+1 along, -1 against) of <paramref name="node"/> a line to <paramref name="other"/> leaves
    /// from: the end of its track facing the other station.</summary>
    public static int PortSign(RailNode node, RailNode other)
    {
        var toward = System.Numerics.Vector3.Dot(other.Center - node.Center, node.Along);
        return toward >= 0f ? 1 : -1;
    }

    /// <summary>Whether a line between the stations at <paramref name="a"/> and <paramref name="b"/> (neighbors) can be
    /// dug. The same from either end.</summary>
    public static bool Feasible(RailNode a, RailNode b) =>
        FeasibleCache.GetOrAdd(KeyOf(a.CellX, a.CellZ, b.CellX, b.CellZ), BuildFeasible);

    /// <summary>The dug line named <paramref name="key"/>, or null when the two cells are not linked.</summary>
    public static RailLink? Of((int X, int Z, int Dir) key) => LinkCache.GetOrAdd(key, BuildLink);

    /// <summary>The dug lines whose box meets the chunk column at (<paramref name="worldX0"/>, <paramref name="worldZ0"/>)
    /// and the world y band [<paramref name="minY"/>, <paramref name="maxY"/>].</summary>
    public static IEnumerable<RailLink> Near(int worldX0, int worldZ0, int minY, int maxY)
    {
        foreach (var (cx, cz) in RailNodes.CellsNear(worldX0, worldZ0))
        for (var dir = 0; dir < 2; dir++)
        {
            if (!RailNodes.TryGetStation(cx, cz, out _, out var links) || (links & (1 << dir)) == 0) continue;
            if (Of((cx, cz, dir)) is not { } link) continue;
            if (link.MaxY < minY || link.MinY > maxY) continue;
            if (RailNodes.ChunkMeets(worldX0, worldZ0, link.MinX, link.MinZ, link.MaxX, link.MaxZ)) yield return link;
        }
    }

    // The two stations of a link and the course between their facing ports, from its lesser cell
    private static (RailNode A, RailNode B, RailPath Path)? PathOf((int X, int Z, int Dir) key)
    {
        var (bx, bz) = key.Dir == 0 ? (key.X + 1, key.Z) : (key.X, key.Z + 1);
        if (RailNodes.Spot(key.X, key.Z) is not { } a || RailNodes.Spot(bx, bz) is not { } b) return null;
        var signA = PortSign(a, b);
        var signB = PortSign(b, a);
        var hash = SplitMix64.Hash(key.X * 2 + key.Dir, key.Z, WorldGenerationConfig.Seed ^ PathSalt);
        return (a, b, new RailPath(a.Port(signA), a.Along * signA, b.Port(signB), b.Along * signB, hash));
    }

    private static bool Judge((int X, int Z, int Dir) key)
    {
        if (PathOf(key) is not { } found) return false;
        var path = found.Path;
        if (path.Length < 2f * RailTunnelConfig.EaseBlocks + RailTunnelConfig.SpanBlocks) return false;
        if (path.Grade > RailTunnelConfig.MaxGrade) return false;
        var steps = (int)MathF.Ceiling(path.Length / RailTunnelConfig.CheckStepBlocks);
        for (var i = 0; i <= steps; i++)
        {
            var point = path.PointAt(path.Length * i / steps);
            var x = (int)MathF.Floor(point.X);
            var z = (int)MathF.Floor(point.Z);
            var bed = (int)MathF.Floor(point.Y);
            if (!GroundPoints.Covers(x, z, bed + RailTunnelConfig.TunnelHeight + RailTunnelConfig.LinkCover)) return false;
            if (VolcanoSites.IntersectsOwnedBox(x - 4, bed - 2, z - 4, x + 4, bed + RailTunnelConfig.TunnelHeight + 1, z + 4))
                return false;
            // The points stand CheckStepBlocks apart, so each one answers for half a step to either side
            const int by = (int)RailTunnelConfig.CheckStepBlocks / 2 + 4;
            if (DungeonPlacement.Meets(x - by, bed - 2, z - by, x + by, bed + RailTunnelConfig.TunnelHeight + 1, z + by))
                return false;
            // A line never runs under a desert pyramid, nor through the way down from a jungle shrine
            if (PyramidPlacement.Meets(x - by, z - by, x + by, z + by)
                || JungleShrinePlacement.Meets(x - by, bed - 2, z - by, x + by, bed + RailTunnelConfig.TunnelHeight + 1, z + by)) return false;
            if (OutpostSites.NearDen(x, bed, z) || OutpostSites.NearUnderJungle(x, bed, z, 6) || CrossesHall(x, bed, z)) return false;
        }
        return true;
    }

    // No hall keeps a line farther than this from its center
    private static readonly int MostHallClearance = (int)MathF.Ceiling(
        OutpostConfig.MaxRadius * MathF.Max(1f, OutpostConfig.MaxAspect) * (1f + OutpostConfig.WarpAmplitude) + 6f);

    // Whether a point of a line lies in or by an outpost's hall (a line runs past one, never through)
    private static bool CrossesHall(int x, int bed, int z)
    {
        var cellX = RailNodes.CellOf(x);
        var cellZ = RailNodes.CellOf(z);
        for (var cx = cellX - 1; cx <= cellX + 1; cx++)
        for (var cz = cellZ - 1; cz <= cellZ + 1; cz++)
        {
            if (!OutpostSites.IsPlacedNear(cx, cz, x, z, MostHallClearance)
                || !OutpostSites.TryGetSite(cx, cz, out var site)) continue;
            var keep = MathF.Max(site.RadiusX, site.RadiusZ) * (1f + OutpostConfig.WarpAmplitude) + 6f;
            var dx = site.CenterX - x;
            var dz = site.CenterZ - z;
            if (dx * dx + dz * dz < keep * keep && bed > site.FloorY - RailTunnelConfig.TunnelHeight - 4
                                                && bed < site.CenterY + site.RadiusUp + 4)
                return true;
        }
        return false;
    }

    private static RailLink? Build((int X, int Z, int Dir) key)
    {
        var (bx, bz) = key.Dir == 0 ? (key.X + 1, key.Z) : (key.X, key.Z + 1);
        if (!RailNodes.Linked(key.X, key.Z, bx, bz) || PathOf(key) is not { } found) return null;
        return new RailLink(key, found.A, found.B, found.Path);
    }
}
