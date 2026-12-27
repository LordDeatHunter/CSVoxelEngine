namespace VoxelEngine.Config;

/// <summary>
/// Milking a tamed animal (<see cref="VoxelEngine.Simulation.Milking.MilkingManager"/>): reach, when it counts as dry, and
/// how it looks. How much a kind holds, how fast it fills again and how fast it runs belong to its entity file
/// (<c>milk</c>).
/// </summary>
public static class MilkingConfig
{
    /// <summary>How near the animal's body has to be to the milker's eye, in blocks.</summary>
    public const float ReachBlocks = 3.2f;

    /// <summary>How much further off either may drift before the milking ends, in blocks.</summary>
    public const float ReachSlackBlocks = 0.8f;

    /// <summary>An animal with less than this left is dry: no milking starts on it and it says so until it has filled back
    /// up past this, while one already running takes it to empty.</summary>
    public const float DryBelowMl = 40f;

    /// <summary>Seconds between two pulls: a jet from alternating teats and its sound.</summary>
    public const float SquirtSeconds = 0.36f;

    /// <summary>The beads of one jet, how fast they start to fall (blocks a second) and how big they are (blocks).</summary>
    public const int SquirtDrops = 9;
    public const float SquirtSpeed = 0.9f;
    public const float SquirtDropSize = 0.04f;

    /// <summary>How far the jets of the two sides stand apart, in blocks.</summary>
    public const float SquirtSpread = 0.07f;
}
