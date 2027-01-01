namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>The way on from where the player stands: a tower floor's door, a garden floor's gate, a treasury's seal.</summary>
public enum DungeonDoor : byte
{
    /// <summary>Nothing bars the way, or nothing leads on.</summary>
    None,
    Locked,
    Open,
}
