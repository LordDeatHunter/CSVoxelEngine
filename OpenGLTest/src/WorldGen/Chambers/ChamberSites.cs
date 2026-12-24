using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Structures;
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

    /// <summary>The lowest site cell row any chamber can sit in: its floor stays over the barrier.</summary>
    private static readonly int LowestCellY =
        MathUtils.FloorToInt((WorldGenerationConfig.BarrierTopY + ChamberConfig.BarrierMargin) / (float)Height);

    /// <summary>Drops every cached candidate and site; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void ResetCache()
    {
        Candidates.Clear();
        Sites.Clear();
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
    /// they blend the same shapes in the same order.
    /// </summary>
    internal static void Gather(in ChamberBox box, List<ChamberSite> into)
    {
        var (x0, y0, z0) = CellOf(box.MinX, box.MinY, box.MinZ);
        var (x1, y1, z1) = CellOf(box.MaxX, box.MaxY, box.MaxZ);
        var yLow = Math.Max(y0 - GatherCells, LowestCellY);
        for (var cx = x0 - GatherCells; cx <= x1 + GatherCells; cx++)
        for (var cy = yLow; cy <= y1 + GatherCells; cy++)
        for (var cz = z0 - GatherCells; cz <= z1 + GatherCells; cz++)
            if (TryGetSite(cx, cy, cz, out var site) && site.Reach.Intersects(box))
                into.Add(site);
    }

    /// <summary>The candidate of a cell (cached).</summary>
    internal static ChamberCandidate CandidateAt((int X, int Y, int Z) cell) => Candidates.GetOrAdd(cell, BuildCandidateFor);

    /// <summary>The 3D hash of a cell under a salt.</summary>
    internal static ulong CellHash(int x, int y, int z, int salt) =>
        SplitMix64.Hash(x ^ (y * 0x9E37), z, WorldGenerationConfig.Seed ^ salt);

    /// <summary>The chance a chamber whose floor lies at <paramref name="floorY"/> is rolled.</summary>
    internal static float ChanceAt(float floorY) => MathUtils.Lerp(ChamberConfig.ChanceShallow, ChamberConfig.ChanceDeep,
        MathUtils.InverseLerp(ChamberConfig.ChanceShallowY, ChamberConfig.ChanceDeepY, floorY));

    private static ChamberCandidate BuildCandidate((int X, int Y, int Z) cell)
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

        // The whole site, satellites, warp and scree included, keeps its cover under the lowest ground round it
        var reach = radius * 1.9f + ChamberConfig.WarpAcross;
        var top = floorY + height + ChamberConfig.WarpUp + ChamberConfig.DetailAmplitude;
        if (!Covered(x, z, reach, top)) return ChamberCandidate.None;
        if (VolcanoSites.IntersectsOwnedBox((int)(x - reach), (int)(floorY - 30f), (int)(z - reach),
                (int)(x + reach), (int)top + 2, (int)(z + reach)))
            return ChamberCandidate.None;
        // The jungle's tubes own the rock under it down to their depth
        if (TerrainGenerator.BiomeAt(x, z) == Biome.Jungle
            && top > RuinPlacement.HeightAt((int)x, (int)z) - WorldGenerationConfig.JungleTubeMaxDepth - 8)
            return ChamberCandidate.None;
        return new ChamberCandidate(true, x, floorY, z, radius, height, h);
    }

    // The lowest ground over the center and eight points round it, at reach, keeps MinCover over the top
    private static bool Covered(float x, float z, float reach, float top)
    {
        var lowest = RuinPlacement.HeightAt((int)x, (int)z);
        for (var i = 0; i < 8; i++)
        {
            var (sin, cos) = MathF.SinCos(i * MathF.PI / 4f);
            lowest = Math.Min(lowest, RuinPlacement.HeightAt((int)(x + cos * reach), (int)(z + sin * reach)));
            if (top > lowest - ChamberConfig.MinCover) return false;
        }
        return top <= lowest - ChamberConfig.MinCover;
    }

    /// <summary>Whether two candidates' cells are close enough to join, with rock enough over the passage's middle.</summary>
    private static bool MayJoin(in ChamberCandidate a, in ChamberCandidate b)
    {
        if (!a.Fits || !b.Fits) return false;
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        var limit = ChamberConfig.LinkMaxReach * Cell;
        if (dx * dx + dz * dz > limit * limit || MathF.Abs(a.FloorY - b.FloorY) > ChamberConfig.LinkMaxRise) return false;
        var roof = MathF.Max(a.FloorY, b.FloorY) + 2f * ChamberConfig.ArchMaxHeight;
        var mx = (int)((a.X + b.X) * 0.5f);
        var mz = (int)((a.Z + b.Z) * 0.5f);
        return roof <= RuinPlacement.HeightAt(mx, mz) - ChamberConfig.MinCover;
    }

    /// <summary>The neighbor of <paramref name="cell"/> nearest in 3D among those it may join, or false.</summary>
    private static bool TryNearest((int X, int Y, int Z) cell, out (int X, int Y, int Z) nearest)
    {
        var self = CandidateAt(cell);
        nearest = default;
        if (!self.Fits) return false;
        var best = float.MaxValue;
        foreach (var n in Neighbors(cell))
        {
            var other = CandidateAt(n);
            if (!MayJoin(self, other)) continue;
            var dx = self.X - other.X;
            var dy = self.FloorY - other.FloorY;
            var dz = self.Z - other.Z;
            var d = dx * dx + dy * dy + dz * dz;
            if (d >= best) continue;
            best = d;
            nearest = n;
        }
        return best < float.MaxValue;
    }

    /// <summary>Whether two neighboring cells' chambers are joined: the same answer from either end.</summary>
    internal static bool Joined((int X, int Y, int Z) a, (int X, int Y, int Z) b)
    {
        if (!MayJoin(CandidateAt(a), CandidateAt(b))) return false;
        var (lo, hi) = Ordered(a, b);
        var roll = SplitMix64.Unit(SplitMix64.Mix(CellHash(lo.X, lo.Y, lo.Z, PairSalt) ^ CellHash(hi.X, hi.Y, hi.Z, PairSalt + 1)), 0);
        if (roll < ChamberConfig.LinkChance) return true;
        return (TryNearest(a, out var na) && na == b) || (TryNearest(b, out var nb) && nb == a);
    }

    /// <summary>The 26 neighbors of a cell, in a fixed order.</summary>
    internal static IEnumerable<(int X, int Y, int Z)> Neighbors((int X, int Y, int Z) cell)
    {
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
            if (dx != 0 || dy != 0 || dz != 0)
                yield return (cell.X + dx, cell.Y + dy, cell.Z + dz);
    }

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
            ChamberPassages.Build(self, CandidateAt(n), CellHash(cell.X, cell.Y, cell.Z, PairSalt) ^ CellHash(n.X, n.Y, n.Z, PairSalt + 1),
                passages);
        }
        return links == 0 ? null : ChamberLayout.Build(cell, self, passages.ToArray(), links);
    }
}
