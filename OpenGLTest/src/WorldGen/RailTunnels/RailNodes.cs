using System;
using System.Collections.Generic;
using System.Threading;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Outposts;
using VoxelEngine.WorldGen.Pyramids;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Structures.Dungeons;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// The stations of the old underground railways and which neighbors each links, GL-free and a pure function of (cell,
/// seed) over the outposts' cells (2^<see cref="OutpostConfig.CellShift"/> blocks). A cell's station spot
/// (<see cref="Spot"/>) is its outpost's station past one of its galleries when the outpost rolled one
/// (<see cref="OutpostLead.Station"/>), else a jittered spot at the lines' level (<see cref="RailLevel"/>) that rolls
/// <see cref="RailTunnelConfig.StationChance"/>; a spot under too little ground or near another structure is none. Two
/// neighboring cells link when both stand, the line between them can be dug (<see cref="RailLinks.Feasible"/>) and the
/// pair rolls <see cref="RailTunnelConfig.LinkChance"/>; an outpost's station always gets one line, to the first
/// neighbor in a hashed order it can reach (<see cref="ForcedOf"/>, which raises that neighbor's station too), and an
/// outpost whose station reaches none holds a waystone instead (<see cref="LeadOf"/>). A station with no line is not
/// built. Every answer is cached per cell, and each is decided from both sides alike, so the two ends of a link agree.
/// </summary>
public static class RailNodes
{
    private const int Salt = 0x7A12;
    private const ulong LinkSalt = 0x7A137A13UL;

    /// <summary>The four neighbors, in the order a link mask's bits name them.</summary>
    public static readonly (int X, int Z)[] Neighbors = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    private static readonly GenerationalCache<(int X, int Z), RailNode?> SpotCache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly GenerationalCache<(int X, int Z), int> ForcedCache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly GenerationalCache<(int X, int Z), int> LinkCache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), RailNode?> BuildSpot = static key => SpotOf(key.X, key.Z);
    private static readonly Func<(int X, int Z), int> BuildForced = static key => FindForced(key.X, key.Z);
    private static readonly Func<(int X, int Z), int> BuildLinks = static key => FindLinks(key.X, key.Z);

    /// <summary>Drops every cached answer; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void ResetCache()
    {
        SpotCache.Clear();
        ForcedCache.Clear();
        LinkCache.Clear();
    }

    /// <summary>Whether the railways are built in the current world: switched on, in a Dynamic world.</summary>
    public static bool Active => RailTunnelConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>The cell of a world column on the railway grid.</summary>
    public static int CellOf(int blocks) => blocks >> OutpostConfig.CellShift;

    /// <summary>Where cell (<paramref name="cellX"/>, <paramref name="cellZ"/>)'s station would stand, or null when it
    /// can hold none.</summary>
    public static RailNode? Spot(int cellX, int cellZ) => SpotCache.GetOrAdd((cellX, cellZ), BuildSpot);

    /// <summary>The station cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) builds and the mask of its links
    /// (bit i: to <see cref="Neighbors"/>[i]), or false when it builds none.</summary>
    public static bool TryGetStation(int cellX, int cellZ, out RailNode station, out int links)
    {
        station = null!;
        links = Active ? LinkCache.GetOrAdd((cellX, cellZ), BuildLinks) : 0;
        if (links == 0) return false;
        station = Spot(cellX, cellZ)!;
        return true;
    }

    /// <summary>How many lines leave a built station's link mask.</summary>
    public static int Degree(int links) => System.Numerics.BitOperations.PopCount((uint)links);

    /// <summary>What <paramref name="site"/> really leads to: its station when it rolled one and the station links a
    /// neighbor, a waystone when it rolled one or its station could reach none, else nothing.</summary>
    public static OutpostLead LeadOf(OutpostSite site) => site.Lead switch
    {
        OutpostLead.Station when Active && ForcedOf(site.CellX, site.CellZ) >= 0 => OutpostLead.Station,
        OutpostLead.Station or OutpostLead.Waystone => OutpostLead.Waystone,
        _ => OutpostLead.None,
    };

    /// <summary>The neighbor (an index into <see cref="Neighbors"/>) an outpost's station always links, or -1 when the
    /// cell holds no outpost station or its station can reach no neighbor.</summary>
    public static int ForcedOf(int cellX, int cellZ) => ForcedCache.GetOrAdd((cellX, cellZ), BuildForced);

    // ---- The spot ----

    private static RailNode? SpotOf(int cellX, int cellZ)
    {
        // An outpost that rolled a station has it past its gallery; any other cell may hold a lone one (out of reach of
        // an outpost there, above or below its hall)
        if (OutpostSites.TryGetSite(cellX, cellZ, out var site) && site.Lead == OutpostLead.Station)
            return OutpostSpot(site);
        return LoneSpot(cellX, cellZ);
    }

    // An outpost's station stands just past the end of one gallery, its track across the gallery and its platform toward
    // the hall, the bed one under the hall's floor so the gallery comes out on the platform
    private static RailNode? OutpostSpot(OutpostSite site)
    {
        if (site.Galleries.Length == 0) return null;
        var index = (int)(SplitMix64.Mix(site.Hash ^ LinkSalt) % (ulong)site.Galleries.Length);
        var gallery = site.Galleries[index];
        var reach = gallery.End + 1 + StationLayout.HalfDepth;
        var x = site.CenterX + gallery.DirX * reach;
        var z = site.CenterZ + gallery.DirZ * reach;
        var alongX = gallery.DirX == 0;
        var node = new RailNode(site.CellX, site.CellZ, x, site.FloorY - 1, z, alongX, alongX ? gallery.DirZ : gallery.DirX,
            site.Hash, site, index);
        return Clear(node, RailTunnelConfig.LinkCover) ? node : null;
    }

    // A lone station: jittered inside its cell at the lines' level, its track along the axis with more possible neighbors
    private static RailNode? LoneSpot(int cellX, int cellZ)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        const int margin = RailTunnelConfig.StationMargin;
        var inner = (ulong)((1 << OutpostConfig.CellShift) - 2 * margin);
        var x = (cellX << OutpostConfig.CellShift) + margin + (int)(SplitMix64.Mix(hash + 1) % inner);
        var z = (cellZ << OutpostConfig.CellShift) + margin + (int)(SplitMix64.Mix(hash + 2) % inner);
        var alongXCount = (Rolled(cellX + 1, cellZ) ? 1 : 0) + (Rolled(cellX - 1, cellZ) ? 1 : 0);
        var alongZCount = (Rolled(cellX, cellZ + 1) ? 1 : 0) + (Rolled(cellX, cellZ - 1) ? 1 : 0);
        var alongX = alongXCount != alongZCount ? alongXCount > alongZCount : (hash & 8) == 0;
        var node = new RailNode(cellX, cellZ, x, RailLevel.BedAt(x, z), z, alongX, (hash & 16) == 0 ? 1 : -1, hash);
        return Clear(node, RailTunnelConfig.StationCover) && FarFromOutposts(node) ? node : null;
    }

    // Whether the cell rolled a station of its own (an outpost rolling one, or a lone station's chance), before any
    // spot is judged: what a lone station turns its track toward
    private static bool Rolled(int cellX, int cellZ)
    {
        if (OutpostSites.TryGetSite(cellX, cellZ, out var site) && site.Lead == OutpostLead.Station) return true;
        return SplitMix64.Unit(SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt), 3) < RailTunnelConfig.StationChance;
    }

    // Under enough ground, over the barrier, off a volcano's ground, out of every dungeon, never under a desert pyramid and
    // away from a den or the underground jungle
    private static bool Clear(RailNode node, int cover)
    {
        var (minX, minZ, maxX, maxZ) = StationLayout.Footprint(node);
        for (var x = minX; x <= maxX; x += Math.Max(1, (maxX - minX) / 2))
        for (var z = minZ; z <= maxZ; z += Math.Max(1, (maxZ - minZ) / 2))
            if (!GroundPoints.IsAtLeast(x, z, node.BedY + StationLayout.Height + cover))
                return false;
        if (node.BedY - 2 < WorldGenerationConfig.BarrierTopY + OutpostConfig.BarrierMargin) return false;
        if (VolcanoSites.IntersectsOwnedBox(minX, node.BedY - 2, minZ, maxX, node.BedY + StationLayout.Height + 1, maxZ))
            return false;
        if (DungeonPlacement.Meets(minX, node.BedY - 2, minZ, maxX, node.BedY + StationLayout.Height + 1, maxZ)) return false;
        if (PyramidPlacement.Meets(minX, minZ, maxX, maxZ)
            || JungleShrinePlacement.Meets(minX, node.BedY - 2, minZ, maxX, node.BedY + StationLayout.Height + 1, maxZ)) return false;
        return !OutpostSites.NearDen(node.X, node.BedY, node.Z) && !OutpostSites.NearUnderJungle(node.X, node.BedY, node.Z, 24);
    }

    // A lone station keeps out of reach of every outpost round it (its hall, galleries and ropes)
    private static bool FarFromOutposts(RailNode node)
    {
        const int keep = OutpostConfig.Reach + StationLayout.HalfLength + 4;
        for (var cx = node.CellX - 1; cx <= node.CellX + 1; cx++)
        for (var cz = node.CellZ - 1; cz <= node.CellZ + 1; cz++)
        {
            if (!OutpostSites.TryGetSite(cx, cz, out var site)) continue;
            if (Math.Abs(site.CenterX - node.X) < keep && Math.Abs(site.CenterZ - node.Z) < keep
                                                    && Math.Abs(site.FloorY - node.BedY) < 2 * StationLayout.Height + 8)
                return false;
        }
        return true;
    }

    // ---- The links ----

    private static int FindForced(int cellX, int cellZ)
    {
        if (!OutpostSites.TryGetSite(cellX, cellZ, out var site) || site.Lead != OutpostLead.Station
                                                                 || Spot(cellX, cellZ) is not { } station)
            return -1;
        var first = (int)(SplitMix64.Mix(site.Hash ^ (LinkSalt + 1)) & 3);
        for (var i = 0; i < Neighbors.Length; i++)
        {
            var k = (first + i) & 3;
            var (dx, dz) = Neighbors[k];
            if (Spot(cellX + dx, cellZ + dz) is { } other && RailLinks.Feasible(station, other)) return k;
        }
        return -1;
    }

    // Whether the cell's station stands as a candidate: its spot exists and it rolled, or an outpost's station next to it
    // must reach it
    private static bool Candidate(int cellX, int cellZ)
    {
        if (Spot(cellX, cellZ) == null) return false;
        var outpostStation = OutpostSites.TryGetSite(cellX, cellZ, out var site) && site.Lead == OutpostLead.Station;
        if (Rolled(cellX, cellZ) && (!outpostStation || ForcedOf(cellX, cellZ) >= 0)) return true;
        for (var k = 0; k < Neighbors.Length; k++)
        {
            var (dx, dz) = Neighbors[k];
            var forced = ForcedOf(cellX + dx, cellZ + dz);
            if (forced >= 0 && Neighbors[forced] == (-dx, -dz)) return true;
        }
        return false;
    }

    /// <summary>Whether cells a and b (neighbors) are linked by a line: both stations stand, the line can be dug, and the
    /// pair rolls it or an outpost's station needs it. The same from either end.</summary>
    public static bool Linked(int ax, int az, int bx, int bz)
    {
        if (!Active || Math.Abs(ax - bx) + Math.Abs(az - bz) != 1) return false;
        if (!Candidate(ax, az) || !Candidate(bx, bz)) return false;
        var a = Spot(ax, az)!;
        var b = Spot(bx, bz)!;
        if (!RailLinks.Feasible(a, b)) return false;
        if (Forces(ax, az, bx - ax, bz - az) || Forces(bx, bz, ax - bx, az - bz)) return true;
        var (lx, lz, dir) = RailLinks.KeyOf(ax, az, bx, bz);
        return SplitMix64.Unit(SplitMix64.Hash(lx * 2 + dir, lz, WorldGenerationConfig.Seed ^ (int)LinkSalt), 0) < RailTunnelConfig.LinkChance;
    }

    private static bool Forces(int cellX, int cellZ, int dx, int dz)
    {
        var forced = ForcedOf(cellX, cellZ);
        return forced >= 0 && Neighbors[forced] == (dx, dz);
    }

    private static int FindLinks(int cellX, int cellZ)
    {
        var mask = 0;
        for (var k = 0; k < Neighbors.Length; k++)
            if (Linked(cellX, cellZ, cellX + Neighbors[k].X, cellZ + Neighbors[k].Z))
                mask |= 1 << k;
        return mask;
    }

    /// <summary>The built stations whose cells lie within <paramref name="rings"/> of the cell holding column
    /// (<paramref name="x"/>, <paramref name="z"/>).</summary>
    public static IEnumerable<RailNode> StationsNear(int x, int z, int rings)
    {
        var cellX = CellOf(x);
        var cellZ = CellOf(z);
        for (var cx = cellX - rings; cx <= cellX + rings; cx++)
        for (var cz = cellZ - rings; cz <= cellZ + rings; cz++)
            if (TryGetStation(cx, cz, out var station, out _))
                yield return station;
    }

    /// <summary>How many cells round a chunk's own a station or a line touching the chunk can come from: an outpost's
    /// station stands past its gallery, which can leave its cell.</summary>
    internal const int ChunkRings = 2;

    /// <summary>The cells whose stations or lines can reach the chunk column at (<paramref name="worldX0"/>,
    /// <paramref name="worldZ0"/>).</summary>
    internal static IEnumerable<(int X, int Z)> CellsNear(int worldX0, int worldZ0)
    {
        var cellX = CellOf(worldX0);
        var cellZ = CellOf(worldZ0);
        for (var cx = cellX - ChunkRings; cx <= cellX + ChunkRings; cx++)
        for (var cz = cellZ - ChunkRings; cz <= cellZ + ChunkRings; cz++)
            yield return (cx, cz);
    }

    // The cell this thread last judged the stations round (Warm)
    [ThreadStatic] private static (int X, int Z)? t_warmed;

    private static int s_warmTurn;

    /// <summary>
    /// Judges the stations of <see cref="CellsNear"/> into the cache when a generation thread first works in a cell. The
    /// first chunk of a world needs every one of them, seconds of terrain reads, and threads that walk the cells in one
    /// order all wait for the same station (<see cref="SharedCacheBuilds"/>); here each starts at another cell, so they
    /// share the work. Changes only when an answer is computed, never what it is.
    /// </summary>
    internal static void Warm(int worldX0, int worldZ0)
    {
        if (!SharedCacheBuilds.OnThisThread) return;
        var home = (X: CellOf(worldX0), Z: CellOf(worldZ0));
        if (t_warmed == home) return;
        t_warmed = home;
        const int side = 2 * ChunkRings + 1;
        // Seven cells on from the last thread's start: no divisor of the 25, so the starts spread over all of them
        var start = (int)((uint)Interlocked.Increment(ref s_warmTurn) * 7 % (side * side));
        for (var n = 0; n < side * side; n++)
        {
            var i = (start + n) % (side * side);
            TryGetStation(home.X - ChunkRings + i / side, home.Z - ChunkRings + i % side, out _, out _);
        }
    }

    /// <summary>Whether a chunk at (<paramref name="worldX0"/>, <paramref name="worldZ0"/>) lies inside the box.</summary>
    internal static bool ChunkMeets(int worldX0, int worldZ0, int minX, int minZ, int maxX, int maxZ) =>
        worldX0 <= maxX && worldX0 + Chunk.Size - 1 >= minX && worldZ0 <= maxZ && worldZ0 + Chunk.Size - 1 >= minZ;
}
