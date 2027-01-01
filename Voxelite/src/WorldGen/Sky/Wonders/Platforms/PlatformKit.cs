using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Trees.Shape;
using static VoxelEngine.WorldGen.Sky.Wonders.Platforms.PlatformBlocks;

namespace VoxelEngine.WorldGen.Sky.Wonders.Platforms;

/// <summary>
/// The builder's hands of one platform: writes cells at (u, row, v), rows counted from its floor (0 the floor itself, 1 the
/// first over it), into the open air about its <see cref="HangingSite"/>, turns facings and timbers with it, and hangs strands
/// from the rock that is really there. What is laid first keeps its cell. One owner, not thread-safe.
/// </summary>
internal sealed class PlatformKit
{
    private readonly SkyIslandBody _land;
    private readonly GroveSpace _space;
    private readonly HashSet<(int U, int V)> _lanes = [];

    internal PlatformKit(SkyIslandPlan plan, HangingSite site, ushort strand)
    {
        (Site, _land, StrandBlock) = (site, plan.Body, strand);
        Frost = _land.Biome == SkyBiome.FrostHighland;
        var bounds = site.Bounds();
        var reach = Math.Max(Math.Max(-bounds.MinU, bounds.MaxU), Math.Max(-bounds.MinV, bounds.MaxV)) + 2;
        int low = Math.Max(HangingGrove.LowestRow(plan), site.Y - HangingSite.Under), high = _land.HighY + 8;
        _space = new GroveSpace(plan, low, high, new NearbyLand(site.X - reach, site.Z - reach, site.X + reach, site.Z + reach, low, high));
    }

    internal HangingSite Site { get; }

    /// <summary>What this platform hangs by: rope or chain.</summary>
    internal ushort StrandBlock { get; }

    internal bool Frost { get; }

    internal IReadOnlyCollection<TreeCell> Cells => _space.Cells;

    /// <summary>The states of a beam upright, along u and along v.</summary>
    internal const byte Upright = 0;
    internal byte AlongU => (byte)(Site.AlongX ? 2 : 1);
    internal byte AlongV => (byte)(Site.AlongX ? 1 : 2);

    /// <summary>0..1 for one choice of this platform.</summary>
    internal float Roll(int salt) => SplitMix64.Unit(Site.Hash, 20 + salt);

    /// <summary>0..1 for one choice at a cell of it.</summary>
    internal float RollAt(int u, int row, int v, int salt = 0)
    {
        var (x, z) = Site.Column(u, v);
        return SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ (0x48504C00 + 64 * row + salt)), 0);
    }

    internal bool Put(int u, int row, int v, ushort block, byte state = 0, bool over = false)
    {
        var (x, z) = Site.Column(u, v);
        return _space.Put(x, Site.Y + row, z, block, state, over);
    }

    internal bool PutFacing(int u, int row, int v, ushort block, int du, int dv) => Put(u, row, v, block, Site.Facing(du, dv));

    internal bool IsOpen(int u, int row, int v)
    {
        var (x, z) = Site.Column(u, v);
        return _space.IsOpen(x, Site.Y + row, z);
    }

    /// <summary>The block laid at the cell so far, or air.</summary>
    internal ushort At(int u, int row, int v)
    {
        var (x, z) = Site.Column(u, v);
        return _space.TryGet(x, Site.Y + row, z, out var cell) ? cell.Block : BlockType.Air;
    }

    /// <summary>The row of the land's top in a column, or null where there is none.</summary>
    internal int? GroundAt(int u, int v)
    {
        var (x, z) = Site.Column(u, v);
        return _land.TryTop(x, z, out var span) ? span.Top - Site.Y : null;
    }

    // The row of the lowest rock in a column, or null off the island
    private int? HullAt(int u, int v)
    {
        var (x, z) = Site.Column(u, v);
        var spans = _land.At(x, z);
        return spans.IsEmpty ? null : spans[0].Bottom - Site.Y;
    }

    // --- Lanes: the way over the floor nothing is stood in ---

    /// <summary>Keeps the columns from one cell to another free of props and rails, along u first and then along v.</summary>
    internal void KeepLane(int u0, int v0, int u1, int v1)
    {
        for (var u = Math.Min(u0, u1); u <= Math.Max(u0, u1); u++) _lanes.Add((u, v0));
        for (var v = Math.Min(v0, v1); v <= Math.Max(v0, v1); v++) _lanes.Add((u1, v));
    }

    internal bool IsLane(int u, int v) => _lanes.Contains((u, v));

    // --- Strands ---

    /// <summary>Hangs a strand from the rock over the column down to <paramref name="row"/>. False, and nothing hung, where no
    /// rock is over it or something is in the way.</summary>
    internal bool HangFromRock(int u, int v, int row) =>
        HullAt(u, v) is { } rock && rock - row <= HangingPlatformConfig.StrandLimit && Hang(u, v, rock - 1, row, StrandBlock);

    /// <summary>Hangs a strand from <paramref name="from"/> down to <paramref name="to"/>, whole or not at all.</summary>
    internal bool Hang(int u, int v, int from, int to, ushort block)
    {
        for (var row = from; row >= to; row--)
            if (!IsOpen(u, row, v)) return false;
        for (var row = from; row >= to; row--) Put(u, row, v, block);
        return from >= to;
    }

    /// <summary>What is left in the rock of a strand that snapped.</summary>
    internal void HangStub(int u, int v, int length)
    {
        if (HullAt(u, v) is { } rock) Hang(u, v, rock - 1, rock - length, StrandBlock);
    }

    /// <summary>A post on the floor with the strand that holds it.</summary>
    internal void HangCorner(int u, int v, ushort post, int row = 1)
    {
        Put(u, row, v, post);
        HangFromRock(u, v, row + 1);
    }

    /// <summary>The island's own vines under the hull stop at whatever of the platform they meet: below it nothing would hold
    /// them. The last thing done.</summary>
    internal void TrimVines()
    {
        var bounds = Site.Bounds();
        for (var u = bounds.MinU; u <= bounds.MaxU; u++)
        for (var v = bounds.MinV; v <= bounds.MaxV; v++)
        {
            if (HullAt(u, v) is not { } rock) continue;
            var met = false;
            for (var row = rock - 1; row >= rock - SkyIslandConfig.SkyVineMaxLength; row--)
            {
                if (met && IsOpen(u, row, v)) Put(u, row, v, BlockType.Air);
                else met |= At(u, row, v) != BlockType.Air;
            }
        }
    }
}
