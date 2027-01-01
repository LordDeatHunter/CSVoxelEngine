namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>How the boss of the place the player stands in fares; none while there is none to be seen.</summary>
public enum DungeonBoss : byte
{
    None,
    Sleeping,
    /// <summary>On its way: a tower's ritual runs.</summary>
    Stirring,
    Awake,
    Slain,
}
