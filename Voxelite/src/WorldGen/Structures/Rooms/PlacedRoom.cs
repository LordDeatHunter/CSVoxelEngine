using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Structures.Rooms;

/// <summary>One room of a <see cref="RoomLayout"/>: its template turned <see cref="Turn"/> clockwise quarter turns, its
/// footprint's west-north corner at layout column (<see cref="X"/>, <see cref="Z"/>), on <see cref="Floor"/> (0 the
/// ground floor).</summary>
public readonly record struct PlacedRoom(StructureTemplate Template, int Turn, int X, int Z, int Floor)
{
    /// <summary>Footprint edge length.</summary>
    public int Size => Template.Size;

    /// <summary>The footprint's east (x) and south (z) edge columns, inclusive.</summary>
    public int MaxX => X + Size - 1;

    /// <inheritdoc cref="MaxX"/>
    public int MaxZ => Z + Size - 1;

    /// <summary>Whether layout column (x, z) lies on the footprint, walls included.</summary>
    public bool Covers(int x, int z) => x >= X && x <= MaxX && z >= Z && z <= MaxZ;

    /// <summary>Whether layout column (x, z) lies inside the walls.</summary>
    public bool CoversInside(int x, int z) => x > X && x < MaxX && z > Z && z < MaxZ;

    /// <summary>Whether the two footprints share more than a wall line: rooms may stand wall to wall, never overlap.</summary>
    public bool Overlaps(PlacedRoom other) =>
        X < other.MaxX && other.X < MaxX && Z < other.MaxZ && other.Z < MaxZ;
}
