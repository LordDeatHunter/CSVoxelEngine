namespace VoxelEngine.Simulation.Pyramids;

/// <summary>How a <see cref="PharaohFight"/> stands after a frame.</summary>
internal enum PharaohFightState
{
    Running,

    /// <summary>Nobody living is left in the chamber.</summary>
    Lost,
}
