namespace VoxelEngine.Config;

/// <summary>Tuning of the power networks (<c>Simulation/Power/</c>, plans/TODO.md P-19): hand cranks, water wheels and the
/// shafts that join them to the machines.</summary>
public static class PowerConfig
{
    /// <summary>Turns a second a network makes at speed 1 (what its blocks are drawn spinning at).</summary>
    public const float RevolutionsPerSecond = 0.75f;

    /// <summary>Seconds one turn of a hand crank keeps its network going: it starts at the crank's output and runs down
    /// to still over this long, and a turn while it still spins starts it over.</summary>
    public const float CrankSpinSeconds = 6f;

    /// <summary>Seconds between two rescans of the loaded chunks for power blocks and two rebuilds of the networks.</summary>
    public const float SweepSeconds = 0.5f;

    /// <summary>The longest network the solver follows, in cells; a run past it is cut there.</summary>
    public const int MaxNetworkCells = 512;

    /// <summary>The draw a quern under an upright spinning block puts on that block's network (machines carry theirs in
    /// their <c>power.draw</c>).</summary>
    public const float QuernDraw = 2f;
}
