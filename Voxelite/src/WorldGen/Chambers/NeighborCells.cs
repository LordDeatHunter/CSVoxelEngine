namespace VoxelEngine.WorldGen.Chambers;

/// <summary>The 26 neighbors of a chamber cell, in a fixed order (x, then y, then z), enumerated without an allocation: a
/// chunk's fill walks them for every cell round it.</summary>
internal struct NeighborCells((int X, int Y, int Z) cell)
{
    // The cell itself is the middle of the 27
    private const int Self = 13;

    private int _index = -1;

    public readonly (int X, int Y, int Z) Current =>
        (cell.X + _index / 9 - 1, cell.Y + _index / 3 % 3 - 1, cell.Z + _index % 3 - 1);

    public readonly NeighborCells GetEnumerator() => this;

    public bool MoveNext()
    {
        if (++_index == Self) _index++;
        return _index < 27;
    }
}
