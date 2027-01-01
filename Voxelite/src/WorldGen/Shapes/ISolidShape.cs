namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A solid shape in world cells: a pure test of one cell, and the inclusive box outside of which no cell is solid.
/// Implemented by value types so <see cref="BandShapes.Bits{T}"/> calls it without boxing.
/// </summary>
internal interface ISolidShape
{
    /// <summary>The inclusive world box of the cells the shape can hold.</summary>
    (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds { get; }

    /// <summary>Whether the cell (x, y, z) is solid.</summary>
    bool Contains(int x, int y, int z);
}
