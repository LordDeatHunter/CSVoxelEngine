using System;
using System.Collections.Generic;
using VoxelEngine.Lod.Cells;

namespace VoxelEngine.Lod.Distant;

/// <summary>
/// The whole-chunk cells of <see cref="Columns"/>^2 chunk columns, which is one region of the outermost far-LOD ring
/// (<see cref="LodRegion.DistantLevel"/>): per column the row its band starts at and its cells that hold anything, bottom
/// up, a few dozen bytes a column. Immutable once built; an edit makes a new tile (<see cref="With"/>). GL-free.
/// </summary>
internal sealed class DistantTile
{
    /// <summary>Chunk columns on a side; the saved column groups cover the same squares.</summary>
    internal const int Columns = LodConfig.GroupColumns;

    /// <summary>One cell of a column: the chunk row, its block and how high a fluid reaches in it.</summary>
    internal readonly record struct Cell(short Cy, ushort Id, byte FluidTop);

    internal int X { get; }
    internal int Z { get; }

    /// <summary>The lowest and highest rows holding anything; <see cref="CyHigh"/> is the lower one when nothing does.</summary>
    internal int CyLow { get; }

    /// <inheritdoc cref="CyLow"/>
    internal int CyHigh { get; }

    private readonly short[] _floors;
    private readonly int[] _ends;
    private readonly Cell[] _cells;

    private DistantTile(int x, int z, short[] floors, int[] ends, Cell[] cells)
    {
        X = x;
        Z = z;
        _floors = floors;
        _ends = ends;
        _cells = cells;
        (CyLow, CyHigh) = (int.MaxValue, int.MinValue);
        foreach (var cell in cells)
        {
            CyLow = Math.Min(CyLow, cell.Cy);
            CyHigh = Math.Max(CyHigh, cell.Cy);
        }
    }

    /// <summary>The row column <paramref name="index"/>'s band starts at: what lies under it is ground nobody sees.</summary>
    internal int Floor(int index) => _floors[index];

    /// <summary>The filled cells of column <paramref name="index"/> (ci * <see cref="Columns"/> + cj), bottom up.</summary>
    internal ReadOnlySpan<Cell> CellsOf(int index)
    {
        var start = index == 0 ? 0 : _ends[index - 1];
        return _cells.AsSpan(start, _ends[index] - start);
    }

    /// <summary>This tile with the columns of <paramref name="records"/> (by index) read again, or this very tile when
    /// none of their cells differ.</summary>
    internal DistantTile With(IReadOnlyDictionary<int, LodColumnRecord> records)
    {
        var builder = new Builder(X, Z);
        for (var i = 0; i < _floors.Length; i++)
            if (records.TryGetValue(i, out var record)) builder.Add(record);
            else builder.Add(_floors[i], CellsOf(i));
        var tile = builder.Build();
        return tile._floors.AsSpan().SequenceEqual(_floors) && tile._ends.AsSpan().SequenceEqual(_ends)
                                                            && tile._cells.AsSpan().SequenceEqual(_cells) ? this : tile;
    }

    /// <summary>Collects a tile's columns in index order.</summary>
    internal sealed class Builder(int x, int z)
    {
        private readonly short[] _floors = new short[Columns * Columns];
        private readonly int[] _ends = new int[Columns * Columns];
        private readonly List<Cell> _cells = new(Columns * Columns * 6);
        private int _count;

        /// <summary>Adds the next column from its record, each of its chunks halved once more to one cell.</summary>
        internal void Add(LodColumnRecord record)
        {
            for (var cy = record.CyMin; cy <= record.CyMax; cy++)
            {
                if (record.Get(cy) is not { } chunk) continue;
                var id = chunk.Whole(out var top);
                if (id != 0) _cells.Add(new Cell((short)cy, id, top));
            }

            End(record.CyMin);
        }

        /// <summary>Adds the next column as it is.</summary>
        internal void Add(int floor, ReadOnlySpan<Cell> cells)
        {
            foreach (var cell in cells) _cells.Add(cell);
            End(floor);
        }

        private void End(int floor)
        {
            _floors[_count] = (short)floor;
            _ends[_count++] = _cells.Count;
        }

        internal DistantTile Build() =>
            _count == _floors.Length ? new DistantTile(x, z, _floors, _ends, _cells.ToArray())
                : throw new InvalidOperationException($"a tile of {_count} columns");
    }
}
