namespace VoxelEngine.Simulation.Power;

/// <summary>What stands against a side of a machine that it can trade items with.</summary>
public enum SideLink : byte
{
    None,
    Chest,

    /// <summary>An item pipe whose arm toward the machine is on.</summary>
    Pipe,
}
