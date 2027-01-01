namespace VoxelEngine.Config;

/// <summary>Tuning of the barrels (<c>Simulation.Barrels</c>); what one holds is its block's data and what it does its
/// recipes'.</summary>
public static class BarrelConfig
{
    /// <summary>Milliliters in one source block of a world fluid, which is a bucketful: water goes in and comes out only
    /// by whole ones, so a barrel never makes or loses any.</summary>
    public const int SourceMl = 1000;

    /// <summary>How the blast of a barrel that is only partly full of powder shrinks: its radius and its damage are those of a
    /// full one times the share of powder in it to these powers. Two powder, what a stick of dynamite holds, make a blast
    /// about a stick's; one makes a smaller one.</summary>
    public const float BlastRadiusPower = 0.5f;
    public const float BlastDamagePower = 0.75f;
}
