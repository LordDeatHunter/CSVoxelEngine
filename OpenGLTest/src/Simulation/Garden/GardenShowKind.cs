namespace VoxelEngine.Simulation.Garden;

/// <summary>What a <see cref="GardenShow"/> shows. Its numbers are on the wire.</summary>
public enum GardenShowKind : byte
{
    /// <summary>The gate of a doorway starts to open.</summary>
    GateOpening = 0,
    /// <summary>A gate somebody tried rattles and stays shut.</summary>
    GateRattle = 1,
    /// <summary>The key of a room was taken by a player.</summary>
    KeyTaken = 2,
    /// <summary>A room was finished.</summary>
    RoomFinished = 3,
    /// <summary>Thorn vines grow over a fight room's doorway.</summary>
    VinesRising = 4,
    /// <summary>The thorn vines over a doorway wither.</summary>
    VinesFalling = 5,
}
