namespace VoxelEngine.Config;

/// <summary>Tuning of the barrels (<c>Simulation.Barrels</c>); what one holds is its block's data and what it does its
/// recipes'.</summary>
public static class BarrelConfig
{
    /// <summary>Milliliters in one source block of a world fluid, which is a bucketful: water goes in and comes out only
    /// by whole ones, so a barrel never makes or loses any.</summary>
    public const int SourceMl = 1000;
}
