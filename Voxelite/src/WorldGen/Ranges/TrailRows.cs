using System;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>The trail floors of one chunk column: per column the row the floor lies at and what it wears, or the wall behind it.</summary>
internal sealed class TrailRows(int count)
{
    private readonly int[] _rows = new int[count];
    private readonly TrailFloor[] _floors = new TrailFloor[count];

    internal int Lowest { get; private set; } = int.MaxValue;
    internal int Highest { get; private set; } = int.MinValue;

    internal void Set(int index, int row, TrailFloor floor)
    {
        _rows[index] = row;
        _floors[index] = floor;
        Lowest = Math.Min(Lowest, row);
        Highest = Math.Max(Highest, row);
    }

    internal TrailFloor FloorAt(int index, out int row)
    {
        row = _rows[index];
        return _floors[index];
    }
}
