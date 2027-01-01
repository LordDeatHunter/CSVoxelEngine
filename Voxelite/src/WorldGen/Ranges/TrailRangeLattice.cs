using System;
using System.Threading;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// The hashed cells of one class of trailed ranges (<see cref="TrailRangeTier"/>), at most one range to a cell, with their
/// cached verdicts (<see cref="TrailRangeVerdict"/>) and the lookup a height term makes at every column. Safe on any thread.
/// </summary>
internal sealed class TrailRangeLattice
{
    // Wide enough for every cell whose range can reach one column
    private const int WindowCells = 3;

    private readonly GenerationalCache<(int X, int Z), CraggyRangeSite?> _bodies =
        new(TrailRangeConfig.CacheCapacity, TrailRangeConfig.CacheGenerations);
    private readonly GenerationalCache<(int X, int Z), TrailRangeSite?> _sites =
        new(TrailRangeConfig.CacheCapacity, TrailRangeConfig.CacheGenerations);
    private readonly Func<(int X, int Z), CraggyRangeSite?> _buildBody;
    private readonly Func<(int X, int Z), TrailRangeSite?> _buildSite;
    private readonly ThreadLocal<CellWindow> _window = new(static () => new CellWindow());
    private readonly float _maxReach;
    private int _epoch;

    // A thread's last window of verdicts, stamped with the cache epoch (see RockTowers)
    private sealed class CellWindow
    {
        internal readonly TrailRangeSite?[] Sites = new TrailRangeSite?[WindowCells * WindowCells];
        internal int X;
        internal int Z;
        internal int Epoch = -1;
        internal bool Empty;
    }

    internal TrailRangeLattice(TrailRangeTier tier)
    {
        Tier = tier;
        _maxReach = tier.MaxReach;
        _buildBody = cell => TrailRangeVerdict.Body(tier, cell);
        _buildSite = cell => TrailRangeVerdict.Build(this, cell);
    }

    internal TrailRangeTier Tier { get; }

    internal CraggyRangeSite? BodyAt(int gx, int gz) => _bodies.GetOrAdd((gx, gz), _buildBody);

    /// <summary>The cached verdict of cell (gx, gz): its range, or null.</summary>
    internal TrailRangeSite? SiteAt(int gx, int gz) => _sites.GetOrAdd((gx, gz), _buildSite);

    /// <summary>Drops every cached verdict, while no worldgen thread runs.</summary>
    internal void ResetCache()
    {
        _bodies.Clear();
        _sites.Clear();
        Interlocked.Increment(ref _epoch);
    }

    /// <summary>The range whose body lies under (x, z) and where on it, or null. Two bodies of a class never meet, so
    /// there is at most one.</summary>
    internal TrailRangeSite? At(float x, float z, out CraggySpot spot)
    {
        spot = default;
        var window = WindowOver(x, z);
        if (window.Empty) return null;
        foreach (var site in window.Sites)
        {
            if (site is null || !InReach(site.Body, x, z, 0f)) continue;
            spot = CraggyRanges.Locate(site.Body, x, z);
            if (spot.Climb > 0f) return site;
        }
        return null;
    }

    private CellWindow WindowOver(float x, float z)
    {
        var window = _window.Value!;
        var epoch = Volatile.Read(ref _epoch);
        TerrainSites.CellRange(x, Tier.CellBlocks, _maxReach, out var minX, out var maxX);
        TerrainSites.CellRange(z, Tier.CellBlocks, _maxReach, out var minZ, out var maxZ);
        if (window.Epoch == epoch && minX >= window.X && minZ >= window.Z && maxX < window.X + WindowCells
            && maxZ < window.Z + WindowCells) return window;
        window.Empty = true;
        for (var i = 0; i < WindowCells; i++)
        for (var j = 0; j < WindowCells; j++)
        {
            var site = SiteAt(minX + i, minZ + j);
            window.Sites[i * WindowCells + j] = site;
            window.Empty &= site is null;
        }
        (window.X, window.Z, window.Epoch) = (minX, minZ, epoch);
        return window;
    }

    private static bool InReach(CraggyRangeSite body, float x, float z, float distance)
    {
        var dx = x - body.X;
        var dz = z - body.Z;
        var reach = body.Reach + distance;
        return dx * dx + dz * dz < reach * reach;
    }

    /// <summary>Whether a range's body, unshrunk by its gate, runs within <paramref name="distance"/> of (x, z)
    /// (<see cref="CraggyRanges.IsNear"/>).</summary>
    internal bool IsNear(float x, float z, float distance)
    {
        TerrainSites.CellRange(x, Tier.CellBlocks, _maxReach + distance, out var minX, out var maxX);
        TerrainSites.CellRange(z, Tier.CellBlocks, _maxReach + distance, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (SiteAt(gx, gz) is { } site && CraggyRanges.IsNear(site.Body, x, z, distance)) return true;
        }
        return false;
    }

    /// <summary>Whether a range of the class stands so near a craggy one that the two would run into each other.</summary>
    internal bool Crowds(CraggyRangeSite craggy)
    {
        var reach = craggy.Reach + _maxReach;
        TerrainSites.CellRange(craggy.X, Tier.CellBlocks, reach, out var minX, out var maxX);
        TerrainSites.CellRange(craggy.Z, Tier.CellBlocks, reach, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (SiteAt(gx, gz)?.Body is not { } body) continue;
            for (var k = 0; k < CraggyRangeSite.Knots; k++)
            {
                var (x, z) = body.CrestPoint(body.KnotAlong(k));
                if (CraggyRanges.IsNear(craggy, x, z, TrailRangeConfig.CraggyGapShare * body.Width)) return true;
            }
        }
        return false;
    }

    /// <summary>Whether a trail's own floor and edges come within <paramref name="distance"/> of (x, z), at most
    /// <see cref="TrailRangeConfig.HollowGap"/>.</summary>
    internal bool HasTrailNear(float x, float z, float distance)
    {
        var window = WindowOver(x, z);
        if (window.Empty) return false;
        foreach (var site in window.Sites)
            if (site is not null && InReach(site.Body, x, z, distance)
                && site.TryTrail(x, z, distance + TrailRangeConfig.MaxHalfWidth, out _)) return true;
        return false;
    }
}
