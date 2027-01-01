namespace VoxelEngine.Simulation.Garden;

/// <summary>Where a <see cref="GardenFight"/> stands after an update.</summary>
internal enum GardenFightState
{
    Running,
    /// <summary>Its last wave is beaten.</summary>
    Won,
    /// <summary>Nobody is left to fight it, or it could not be fought: it starts over some other time.</summary>
    CalledOff,
}
