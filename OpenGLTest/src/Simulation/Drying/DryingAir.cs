namespace VoxelEngine.Simulation.Drying;

/// <summary>What the air at a drying rack does for what hangs on it.</summary>
public enum DryingAir : byte
{
    /// <summary>In the open under a dry sky: it dries.</summary>
    Dry,

    /// <summary>A roof over it: nothing dries.</summary>
    Roofed,

    /// <summary>Rain or snow falls on it: nothing dries until it stops.</summary>
    Wet,
}
