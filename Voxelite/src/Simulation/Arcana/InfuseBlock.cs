namespace VoxelEngine.Simulation.Arcana;

/// <summary>Why an orb table cannot start infusing an orb (<see cref="ArcanaWorks.BlockOf"/>), the first that holds. The
/// server judges a press by it and the table's screen says it, from the same mirrored state.</summary>
public enum InfuseBlock : byte
{
    /// <summary>Nothing is in the way.</summary>
    None,

    /// <summary>No aspect is picked.</summary>
    NoAspect,

    /// <summary>The filled orbs waiting for the pipe leave no room for another.</summary>
    OutputFull,

    /// <summary>The orb on the table holds another aspect's gas.</summary>
    OtherGas,

    /// <summary>There is no orb to fill.</summary>
    NoOrb,

    /// <summary>No alembic its gas pipes draw from holds that gas.</summary>
    NoGas,
}
