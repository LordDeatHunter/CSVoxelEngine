using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.UnderJungle;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// The chamber sites: one candidate per <see cref="ChamberConfig.CellBlocks"/> x <see cref="ChamberConfig.CellHeight"/>
/// cell of a jittered 3D grid (salt <see cref="CandidateSalt"/>), and the links between them. Two neighboring candidates
/// may join when they lie within <see cref="ChamberConfig.LinkMaxReach"/> cells across and
/// <see cref="ChamberConfig.LinkMaxRise"/> blocks up of each other and the rock over the passage's middle is deep enough;
/// such a pair joins when its own roll (salt <see cref="PairSalt"/>) says so, or when either is the other's nearest, so
/// every chamber joins at least one other and the rule is the same seen from both ends. A candidate with nothing to join
/// is dropped: no chamber is a sealed bubble. A site is a pure function of its cell and the seed, cached
/// (<see cref="GenerationalCache{TKey,TValue}"/>), so any chunk rebuilds the same chambers.
/// </summary>
internal static class ChamberSites
{
    internal const int CandidateSalt = 0x6C01;
    internal const int PairSalt = 0x6C02;

    private const int Cell = ChamberConfig.CellBlocks;
    private const int Height = ChamberConfig.CellHeight;

    /// <summary>How many cells round a chunk's own can hold a site reaching into it: a passage runs to a neighbor up to
    /// <see cref="ChamberConfig.LinkMaxReach"/> cells off, so its owner may lie two cells away.</summary>
    private const int GatherCells = 2;

    private static readonly GenerationalCache<(int X, int Y, int Z), ChamberCandidate> Candidates =
        new(ChamberConfig.CacheCapacity, ChamberConfig.CacheGenerations);
    private static readonly Func<(int X, int Y, int Z), ChamberCandidate> BuildCandidateFor = static key => BuildCandidate(key);

    private static readonly GenerationalCache<(int X, int Y, int Z), ChamberSite?> Sites =
        new(ChamberConfig.CacheCapacity, ChamberConfig.CacheGenerations);
    private static readonly Func<(int X, int Y, int Z), ChamberSite?> BuildSiteFor = static key => BuildSite(key);

    // MostReach of a cell, null where it rolls no chamber: a chunk asks it of every cell round it
    private static readonly GenerationalCache<(int X, int Y, int Z), ChamberBox?> MostReaches =
        new(ChamberConfig.CacheCapacity, ChamberConfig.CacheGenerations);
    private static readonly Func<(int X, int Y, int Z), ChamberBox?> BuildMostReachFor = static key => MostReach(key);

    /// <summary>The lowest site cell row any chamber can sit in: its floor stays over the barrier.</summary>
    private static readonly int LowestCellY =
        MathUtils.FloorToInt((WorldGenerationConfig.BarrierTopY + ChamberConfig.BarrierMargin) / (float)Height);

    /// <summary>Drops every cached candidate and site; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void ResetCache()
    {
        Candidates.Clear();
        Sites.Clear();
        MostReaches.Clear();
    }

    /// <summary>The chamber cell (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) holds, or false.</summary>
    internal static bool TryGetSite(int x, int y, int z, out ChamberSite site)
    {
        site = Sites.GetOrAdd((x, y, z), BuildSiteFor)!;
        return site is not null;
    }

    /// <summary>The site cell holding world cell (x, y, z).</summary>
    internal static (int X, int Y, int Z) CellOf(int x, int y, int z) =>
        (MathUtils.FloorToInt(x / (float)Cell), MathUtils.FloorToInt(y / (float)Height), MathUtils.FloorToInt(z / (float)Cell));

    /// <summary>
    /// Adds every site whose <see cref="ChamberSite.Reach"/> meets <paramref name="box"/> to <paramref name="into"/>, in
    /// cell order (x, then y, then z): the chunk stamp and the point query gather the same list for the same chunk, so
    /// they blend the same shapes in the same order. A cell whose rolls alone keep it clear of the box
    /// (<see cref="MayReach"/>) is passed over before any terrain is read: judging a site reads the ground over it and
    /// over its neighbors, whole columns each, and a query far from the player (a railway's) would generate thousands.
    /// </summary>
    internal static void Gather(in ChamberBox box, List<ChamberSite> into)
    {
        var (x0, y0, z0) = CellOf(box.MinX, box.MinY, box.MinZ);
        var (x1, y1, z1) = CellOf(box.MaxX, box.MaxY, box.MaxZ);
        var yLow = Math.Max(y0 - GatherCells, LowestCellY);
        for (var cx = x0 - GatherCells; cx <= x1 + GatherCells; cx++)
        for (var cy = yLow; cy <= y1 + GatherCells; cy++)
        for (var cz = z0 - GatherCells; cz <= z1 + GatherCells; cz++)
            if (MayReach((cx, cy, cz), box) && TryGetSite(cx, cy, cz, out var site) && site.Reach.Intersects(box))
                into.Add(site);
    }

    /// <summary>Whether any chamber's own box (<see cref="ChamberSite.Box"/>) or one of its passages, padded, meets
    /// <paramref name="box"/>. What a structure asks of each depth it tries, so it stops at the first that does and judges
    /// no more of a site than the answer needs (<see cref="Touches"/>).</summary>
    internal static bool AnyTouches(in ChamberBox box)
    {
        var (x0, y0, z0) = CellOf(box.MinX, box.MinY, box.MinZ);
        var (x1, y1, z1) = CellOf(box.MaxX, box.MaxY, box.MaxZ);
        for (var cx = x0 - GatherCells; cx <= x1 + GatherCells; cx++)
        for (var cy = Math.Max(y0 - GatherCells, LowestCellY); cy <= y1 + GatherCells; cy++)
        for (var cz = z0 - GatherCells; cz <= z1 + GatherCells; cz++)
            if (Touches((cx, cy, cz), box)) return true;
        return false;
    }

    // Whether the rooms or a passage of the site of a cell meet the box. A whole site takes the ground over all its
    // neighbors, for its links and themes; most answers need only its own, one neighbor's it joins, or one passage's ends
    private static bool Touches((int X, int Y, int Z) cell, in ChamberBox box)
    {
        var self = Roll(cell);
        if (!self.Fits) return false;
        var mayMeetRooms = ChamberLayout.MostBox(self).Intersects(box);
        if (mayMeetRooms && ChamberLayout.LeastBox(self).Intersects(box) && Stands(cell)) return true;
        List<ChamberPassage>? passages = null;
        foreach (var n in Neighbors(cell))
        {
            // A passage belongs to its lesser cell
            if (Ordered(cell, n).Lo != cell) continue;
            var other = Roll(n);
            if (!InReach(self, other) || !ChamberPassages.MostBox(self, other).Intersects(box) || !Joined(cell, n)) continue;
            passages ??= [];
            passages.Clear();
            ChamberPassages.Build(self, other, PairHash(cell, n), passages);
            if (AnyTouches(passages, box)) return true;
        }
        // What the themes add to the rooms only the whole site knows
        return mayMeetRooms && TryGetSite(cell.X, cell.Y, cell.Z, out var site) && site.Box.Intersects(box);
    }

    // Whether a cell holds a site at all: its candidate fits and may join a neighbor, the nearest of which it always joins
    private static bool Stands((int X, int Y, int Z) cell)
    {
        var self = CandidateAt(cell);
        if (!self.Fits) return false;
        foreach (var n in Neighbors(cell))
            if (InReach(self, Roll(n)) && MayJoin(self, CandidateAt(n))) return true;
        return false;
    }

    private static bool AnyTouches(IReadOnlyList<ChamberPassage> passages, in ChamberBox box)
    {
        foreach (var passage in passages)
            if (passage.Bounds.Grow(ChamberLayout.Pad).Intersects(box))
                return true;
        return false;
    }

    /// <summary>Whether the site of <paramref name="cell"/> could reach <paramref name="box"/> by the hashes alone, its own
    /// and its neighbors': never false for a site whose <see cref="ChamberSite.Reach"/> meets the box. Reads no terrain.</summary>
    internal static bool MayReach((int X, int Y, int Z) cell, in ChamberBox box) =>
        MostReaches.GetOrAdd(cell, BuildMostReachFor) is { } most && most.Intersects(box);

    // Joined into one box as a site's own reach is, so a query in a corner between two passages is not lost
    private static ChamberBox? MostReach((int X, int Y, int Z) cell)
    {
        var self = Roll(cell);
        if (!self.Fits) return null;
        var most = ChamberLayout.MostBox(self);
        foreach (var n in Neighbors(cell))
        {
            // A passage belongs to its lesser cell
            if (Ordered(cell, n).Lo != cell) continue;
            var other = Roll(n);
            if (InReach(self, other)) most = most.Union(ChamberPassages.MostBox(self, other));
        }
        return most;
    }

    /// <summary>The candidate of a cell (cached).</summary>
    internal static ChamberCandidate CandidateAt((int X, int Y, int Z) cell) => Candidates.GetOrAdd(cell, BuildCandidateFor);

    /// <summary>The 3D hash of a cell under a salt.</summary>
    internal static ulong CellHash(int x, int y, int z, int salt) =>
        SplitMix64.Hash(x ^ (y * 0x9E37), z, WorldGenerationConfig.Seed ^ salt);

    /// <summary>What the passage between two joined cells is shaped from, the lesser cell first.</summary>
    internal static ulong PairHash((int X, int Y, int Z) lo, (int X, int Y, int Z) hi) =>
        CellHash(lo.X, lo.Y, lo.Z, PairSalt) ^ CellHash(hi.X, hi.Y, hi.Z, PairSalt + 1);

    /// <summary>The chance a chamber whose floor lies at <paramref name="floorY"/> is rolled.</summary>
    internal static float ChanceAt(float floorY) => MathUtils.Lerp(ChamberConfig.ChanceShallow, ChamberConfig.ChanceDeep,
        MathUtils.InverseLerp(ChamberConfig.ChanceShallowY, ChamberConfig.ChanceDeepY, floorY));

    /// <summary>What the cell's hash rolls, before the ground over it is asked: a pure hash, so it is cheap enough not to
    /// cache. The cell's candidate is this or none.</summary>
    internal static ChamberCandidate Roll((int X, int Y, int Z) cell)
    {
        if (cell.Y < LowestCellY) return ChamberCandidate.None;
        var h = CellHash(cell.X, cell.Y, cell.Z, CandidateSalt);
        var x = (cell.X + 0.5f + (SplitMix64.Unit(h, 0) - 0.5f) * ChamberConfig.Jitter) * Cell;
        var z = (cell.Z + 0.5f + (SplitMix64.Unit(h, 1) - 0.5f) * ChamberConfig.Jitter) * Cell;
        var floorY = MathF.Floor(cell.Y * Height + 6f + SplitMix64.Unit(h, 2) * (Height - 12f));
        if (SplitMix64.Unit(h, 3) >= ChanceAt(floorY)) return ChamberCandidate.None;
        if (floorY - ChamberConfig.MaxScree - 2f <= WorldGenerationConfig.BarrierTopY + ChamberConfig.BarrierMargin)
            return ChamberCandidate.None;

        var hallChance = floorY > ChamberConfig.GreatHallMaxY ? 0f : MathUtils.Lerp(ChamberConfig.GreatHallChanceShallow,
            ChamberConfig.GreatHallChanceDeep, MathUtils.InverseLerp(ChamberConfig.GreatHallMaxY, ChamberConfig.ChanceDeepY, floorY));
        var radius = SplitMix64.Unit(h, 4) < hallChance
            ? MathUtils.Lerp(ChamberConfig.GreatHallMinRadius, ChamberConfig.GreatHallMaxRadius, SplitMix64.Unit(h, 5))
            : MathUtils.Lerp(ChamberConfig.MinRadius, ChamberConfig.MaxRadius, MathF.Pow(SplitMix64.Unit(h, 5), ChamberConfig.RadiusSkew));
        var height = MathF.Min(ChamberConfig.MaxHeight,
            radius * MathUtils.Lerp(ChamberConfig.MinHeightShare, ChamberConfig.MaxHeightShare, SplitMix64.Unit(h, 6)));
        return new ChamberCandidate(true, x, floorY, z, radius, height, h);
    }

    private static ChamberCandidate BuildCandidate((int X, int Y, int Z) cell)
    {
        var rolled = Roll(cell);
        if (!rolled.Fits) return ChamberCandidate.None;
        var (x, floorY, z, radius) = (rolled.X, rolled.FloorY, rolled.Z, rolled.Radius);

        // The whole site, satellites, warp and scree included, keeps its cover under the lowest ground round it
        var reach = radius * 1.9f + ChamberConfig.WarpAcross;
        var top = floorY + rolled.Height + ChamberConfig.WarpUp + ChamberConfig.DetailAmplitude;
        if (!Covered(x, z, reach, top)) return ChamberCandidate.None;
        if (VolcanoSites.IntersectsOwnedBox((int)(x - reach), (int)(floorY - 30f), (int)(z - reach),
                (int)(x + reach), (int)top + 2, (int)(z + reach)))
            return ChamberCandidate.None;
        // Nor where the underground jungle lies
        if (UnderJungleLand.MayTouch((int)(x - reach), (int)(floorY - 30f), (int)(z - reach), (int)(x + reach), (int)top + 2, (int)(z + reach)))
            return ChamberCandidate.None;
        // The jungle's tubes own the rock under it down to their depth
        if (TerrainGenerator.BiomeAt(x, z) == Biome.Jungle
            && !GroundPoints.Covers((int)x, (int)z, (int)MathF.Ceiling(top) + WorldGenerationConfig.JungleTubeMaxDepth + 8))
            return ChamberCandidate.None;
        return rolled;
    }


    // The ground over the center and eight points round it, at reach, keeps MinCover over the top
    private static bool Covered(float x, float z, float reach, float top)
    {
        var ground = (int)MathF.Ceiling(top) + ChamberConfig.MinCover;
        Span<(int X, int Z)> points = stackalloc (int, int)[9];
        points[0] = ((int)x, (int)z);
        for (var i = 0; i < 8; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.PI / 4f);
            points[i + 1] = ((int)(x + cos * reach), (int)(z + sin * reach));
        }
        // A point whose bare land lies too low first: it settles nearly every candidate that fails, before the cuts and
        // passages round the others are judged
        foreach (var (px, pz) in points)
            if (!GroundPoints.IsLandAtLeast(px, pz, ground) && !GroundPoints.Covers(px, pz, ground)) return false;
        foreach (var (px, pz) in points)
            if (!GroundPoints.Covers(px, pz, ground)) return false;
        return true;
    }

    /// <summary>Whether two candidates, or two cells' rolls, stand close enough to join.</summary>
    private static bool InReach(in ChamberCandidate a, in ChamberCandidate b)
    {
        if (!a.Fits || !b.Fits) return false;
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        var limit = ChamberConfig.LinkMaxReach * Cell;
        return dx * dx + dz * dz <= limit * limit && MathF.Abs(a.FloorY - b.FloorY) <= ChamberConfig.LinkMaxRise;
    }

    /// <summary>Whether two candidates' cells are close enough to join, with rock enough over the passage's middle.</summary>
    private static bool MayJoin(in ChamberCandidate a, in ChamberCandidate b)
    {
        if (!InReach(a, b)) return false;
        var roof = MathF.Max(a.FloorY, b.FloorY) + 2f * ChamberConfig.ArchMaxHeight;
        var mx = (int)((a.X + b.X) * 0.5f);
        var mz = (int)((a.Z + b.Z) * 0.5f);
        return GroundPoints.Covers(mx, mz, (int)MathF.Ceiling(roof) + ChamberConfig.MinCover);
    }

    /// <summary>The neighbor of <paramref name="cell"/> nearest in 3D among those it may join, or false.</summary>
    private static bool TryNearest((int X, int Y, int Z) cell, out (int X, int Y, int Z) nearest)
    {
        var self = CandidateAt(cell);
        nearest = default;
        if (!self.Fits) return false;
        // The neighbors in reach by the rolls, then the nearest first, so the ground is read over no farther one
        Span<(float Distance, (int X, int Y, int Z) Cell)> near = stackalloc (float, (int, int, int))[26];
        var count = 0;
        foreach (var n in Neighbors(cell))
        {
            var other = Roll(n);
            if (!InReach(self, other)) continue;
            var dx = self.X - other.X;
            var dy = self.FloorY - other.FloorY;
            var dz = self.Z - other.Z;
            near[count++] = (dx * dx + dy * dy + dz * dz, n);
        }
        while (true)
        {
            var best = -1;
            for (var i = 0; i < count; i++)
                if (near[i].Distance < (best < 0 ? float.MaxValue : near[best].Distance)) best = i;
            if (best < 0) return false;
            if (MayJoin(self, CandidateAt(near[best].Cell)))
            {
                nearest = near[best].Cell;
                return true;
            }
            near[best].Distance = float.MaxValue;
        }
    }

    /// <summary>Whether two neighboring cells' chambers are joined: the same answer from either end.</summary>
    internal static bool Joined((int X, int Y, int Z) a, (int X, int Y, int Z) b)
    {
        if (!InReach(Roll(a), Roll(b)) || !MayJoin(CandidateAt(a), CandidateAt(b))) return false;
        var (lo, hi) = Ordered(a, b);
        if (SplitMix64.Unit(SplitMix64.Mix(PairHash(lo, hi)), 0) < ChamberConfig.LinkChance) return true;
        return (TryNearest(a, out var na) && na == b) || (TryNearest(b, out var nb) && nb == a);
    }

    /// <summary>The 26 neighbors of a cell, in a fixed order.</summary>
    internal static NeighborCells Neighbors((int X, int Y, int Z) cell) => new(cell);

    /// <summary>The two cells, the lower key first (y, then z, then x).</summary>
    internal static ((int X, int Y, int Z) Lo, (int X, int Y, int Z) Hi) Ordered((int X, int Y, int Z) a, (int X, int Y, int Z) b)
    {
        var aFirst = a.Y != b.Y ? a.Y < b.Y : a.Z != b.Z ? a.Z < b.Z : a.X < b.X;
        return aFirst ? (a, b) : (b, a);
    }

    private static ChamberSite? BuildSite((int X, int Y, int Z) cell)
    {
        var self = CandidateAt(cell);
        if (!self.Fits) return null;
        var links = 0;
        var passages = new List<ChamberPassage>();
        foreach (var n in Neighbors(cell))
        {
            if (!Joined(cell, n)) continue;
            links++;
            if (Ordered(cell, n).Lo != cell) continue;
            ChamberPassages.Build(self, CandidateAt(n), PairHash(cell, n), passages);
        }
        return links == 0 ? null : ChamberLayout.Build(cell, self, passages.ToArray(), links);
    }
}
