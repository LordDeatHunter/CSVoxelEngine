namespace VoxelEngine.Simulation.Arcana;

/// <summary>What one stir of an alembic did (<see cref="GasColumn.Stir"/>).</summary>
/// <param name="Fused">Units of fused gas the stir made (each from one unit of each parent).</param>
/// <param name="Destroyed">Units of gas opposites destroyed, both sides counted.</param>
public readonly record struct StirOutcome(int Fused, int Destroyed)
{
    /// <summary>Whether anything reacted.</summary>
    public bool Reacted => Fused > 0 || Destroyed > 0;
}
