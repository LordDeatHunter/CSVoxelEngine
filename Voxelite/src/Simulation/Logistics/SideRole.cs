namespace VoxelEngine.Simulation.Logistics;

/// <summary>What one side of a machine does with the container against it (plans/TODO.md P-20).</summary>
public enum SideRole : byte
{
    /// <summary>Nothing moves through this side.</summary>
    Disabled,

    /// <summary>The machine pulls its input from the container on this side.</summary>
    Input,

    /// <summary>The machine pushes what it makes into the container on this side.</summary>
    Output,

    /// <summary>Both: it pulls input from and pushes output into the container on this side.</summary>
    Both,
}
