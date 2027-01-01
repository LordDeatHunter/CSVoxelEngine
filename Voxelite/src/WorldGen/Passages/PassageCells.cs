using System;

namespace VoxelEngine.WorldGen.Passages;

/// <summary>What the passages make of one chunk column's columns (<see cref="PassageColumns"/>), kept for the cover pass
/// (<see cref="PassageDressing"/>): the default cell off every passage.</summary>
internal sealed class PassageCells(int count)
{
    private readonly PassageCell[] _cells = new PassageCell[count];

    /// <summary>The lowest and the highest row the passages' cover can lie on.</summary>
    internal int Lowest { get; private set; } = int.MaxValue;
    internal int Highest { get; private set; } = int.MinValue;

    internal PassageCell this[int index] => _cells[index];

    internal void Set(int index, in PassageCell cell, int height)
    {
        _cells[index] = cell;
        Lowest = Math.Min(Lowest, cell.Floor);
        Highest = Math.Max(Highest, cell.Part == PassagePart.Open ? cell.Floor : height);
    }
}
