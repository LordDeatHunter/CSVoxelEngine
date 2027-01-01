namespace VoxelEngine.WorldGen.Coast;

/// <summary>What the sea cliff carver does to one cell (<see cref="SeaCliffSiteShapes.Cell"/>).</summary>
internal enum SeaCliffCell : byte
{
    /// <summary>Leaves the cell as the fill and the carvers left it.</summary>
    Keep,

    /// <summary>Hollows the cell: sea water at or under sea level, air above.</summary>
    Hollow,

    /// <summary>Lays rock into open water or air over the floor (rubble, a shelf, a boulder).</summary>
    Rock,
}
