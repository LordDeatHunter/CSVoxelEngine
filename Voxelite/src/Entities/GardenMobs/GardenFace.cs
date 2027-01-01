namespace VoxelEngine.Entities.GardenMobs;

/// <summary>The face of a room a spitter bloom grows from (<see cref="GardenFaces"/>): saved and sent by number, so a new
/// one goes at the end.</summary>
public enum GardenFace : byte
{
    Floor,
    Ceiling,

    /// <summary>A wall it grows out of toward +X.</summary>
    WallEast,

    /// <summary>A wall it grows out of toward -X.</summary>
    WallWest,

    /// <summary>A wall it grows out of toward +Z.</summary>
    WallSouth,

    /// <summary>A wall it grows out of toward -Z.</summary>
    WallNorth,
}
