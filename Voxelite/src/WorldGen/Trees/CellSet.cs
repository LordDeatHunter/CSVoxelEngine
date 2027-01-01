using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// A set of world block cells kept as bits in 16³ bricks: what a tree batch's crowns occupy is up to a hundred thousand
/// cells close together, asked cell by cell while the next tree grows, and the last brick answers most of them without a
/// lookup. Membership only. One owner, not thread-safe.
/// </summary>
internal sealed class CellSet
{
    private const int Shift = 4;
    private const int Mask = (1 << Shift) - 1;
    // 16 x 16 rows of 16 bits
    private const int BrickRows = 1 << (2 * Shift);
    // No packed key is negative
    private const long NoBrick = -1;

    // Brick -> where its rows start
    private readonly Dictionary<long, int> _bricks = [];
    private ushort[] _rows = [];
    private int _used;

    private long _lastKey = NoBrick;
    private int _lastStart;

    /// <summary>How many cells the set holds.</summary>
    internal int Count { get; private set; }

    internal void Clear()
    {
        Array.Clear(_rows, 0, _used);
        _bricks.Clear();
        _used = 0;
        _lastKey = NoBrick;
        Count = 0;
    }

    internal bool Contains(int x, int y, int z)
    {
        if (Count == 0) return false;
        var key = CellKey.Pack(x >> Shift, y >> Shift, z >> Shift);
        if (key != _lastKey)
        {
            _lastStart = _bricks.TryGetValue(key, out var start) ? start : -1;
            _lastKey = key;
        }
        return _lastStart >= 0 && (_rows[RowOf(x, y)] >> (z & Mask) & 1) != 0;
    }

    internal void Add(int x, int y, int z)
    {
        var key = CellKey.Pack(x >> Shift, y >> Shift, z >> Shift);
        if (key != _lastKey || _lastStart < 0)
        {
            _lastStart = _bricks.TryGetValue(key, out var start) ? start : NewBrick(key);
            _lastKey = key;
        }
        ref var row = ref _rows[RowOf(x, y)];
        var bit = (ushort)(1 << (z & Mask));
        if ((row & bit) != 0) return;
        row |= bit;
        Count++;
    }

    private int RowOf(int x, int y) => _lastStart + (((x & Mask) << Shift) | (y & Mask));

    private int NewBrick(long key)
    {
        var start = _used;
        _used += BrickRows;
        if (_used > _rows.Length) Array.Resize(ref _rows, Math.Max(_used, 2 * _rows.Length));
        _bricks.Add(key, start);
        return start;
    }
}
