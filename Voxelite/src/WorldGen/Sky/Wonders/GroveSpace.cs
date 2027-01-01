using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// The open air a hanging grove grows in and a platform is hung in: the cells no island holds, less what the grove has filled
/// so far and the headroom it keeps over its paths, inside the bounds of <paramref name="plan"/>, past which no chunk looks for
/// it. What is built in a small part of them names the <paramref name="land"/> about that part.
/// <see cref="Mirror"/> is the same air upside down, in which a tree of the surface grows as one of
/// the grove. One owner, not thread-safe.
/// </summary>
internal sealed class GroveSpace(SkyIslandPlan plan, int minY, int maxY, NearbyLand? land = null)
{
    private readonly NearbyLand _land = land ?? new NearbyLand(plan.X - plan.Radius, plan.Z - plan.Radius, plan.X + plan.Radius, plan.Z + plan.Radius, minY, maxY);
    private readonly Dictionary<long, (int Bottom, int Top)[]> _columns = [];
    private readonly Dictionary<long, TreeCell> _cells = [];
    private readonly HashSet<long> _kept = [];

    /// <summary>Everything the grove put down so far.</summary>
    internal IReadOnlyCollection<TreeCell> Cells => _cells.Values;

    /// <summary>The lowest row anything may hang to.</summary>
    internal int MinY => minY;

    private bool IsAir(int x, int y, int z)
    {
        if (y < minY || y > maxY || Math.Abs(x - plan.X) > plan.Radius || Math.Abs(z - plan.Z) > plan.Radius) return false;
        var key = ((long)x << 32) | (uint)z;
        if (!_columns.TryGetValue(key, out var spans))
        {
            Span<(int Bottom, int Top)> found = stackalloc (int Bottom, int Top)[SkyIslandGenerator.MaxSpans];
            spans = found[.._land.CollectSpans(x, z, found)].ToArray();
            _columns[key] = spans;
        }

        foreach (var (bottom, top) in spans)
            if (y >= bottom && y <= top) return false;
        return true;
    }

    /// <summary>Whether the cell is air nothing of the grove has filled.</summary>
    internal bool IsOpen(int x, int y, int z) => IsAir(x, y, z) && !_cells.ContainsKey(CellKey.Pack(x, y, z));

    internal bool TryGet(int x, int y, int z, out TreeCell cell) => _cells.TryGetValue(CellKey.Pack(x, y, z), out cell);

    /// <summary>Fills the cell where it is open; <paramref name="over"/> replaces what the grove put there before.</summary>
    internal bool Put(int x, int y, int z, ushort block, byte state, bool over = false)
    {
        if (!IsAir(x, y, z)) return false;
        var key = CellKey.Pack(x, y, z);
        if (over) _cells[key] = new TreeCell(x, y, z, block, state);
        else if (!_cells.TryAdd(key, new TreeCell(x, y, z, block, state))) return false;
        return true;
    }

    /// <summary>Keeps trees out of the cell.</summary>
    internal void Keep(int x, int y, int z) => _kept.Add(CellKey.Pack(x, y, z));

    /// <summary>The space mirrored in the level between rows <paramref name="row"/> and <paramref name="row"/> + 1.</summary>
    internal sealed class Mirror(GroveSpace space, int row) : ITreeSpace
    {
        internal int RowOf(int y) => 2 * row + 1 - y;

        public bool IsFree(int x, int y, int z) =>
            space.IsOpen(x, RowOf(y), z) && !space._kept.Contains(CellKey.Pack(x, RowOf(y), z));
    }
}
