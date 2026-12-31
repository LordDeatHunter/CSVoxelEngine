namespace VoxelEngine.WorldGen.Chambers;

/// <summary>The 26 neighbors of a chamber cell in a fixed order (x, then y, then z), walked by a foreach without an
/// allocation: every query of the chamber sites goes through them.</summary>
internal struct ChamberNeighbors((int X, int Y, int Z) cell)
{
    private const int Count = 27;

    private int _at = -1;

    public readonly ChamberNeighbors GetEnumerator() => this;

    public bool MoveNext()
    {
        // The middle one is the cell itself
        if (++_at == Count / 2) _at++;
        return _at < Count;
    }

    public readonly (int X, int Y, int Z) Current => (cell.X + _at / 9 - 1, cell.Y + _at / 3 % 3 - 1, cell.Z + _at % 3 - 1);
}
