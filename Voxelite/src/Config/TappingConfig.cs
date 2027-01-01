namespace VoxelEngine.Config;

/// <summary>
/// Tapping a rubber tree with a sap extractor (<see cref="VoxelEngine.Simulation.Tapping.TapManager"/>): how fast latex
/// runs and how it looks. How much a hole holds and how fast it fills again belong to the wood (<c>wood.tapHole</c>).
/// </summary>
public static class TappingConfig
{
    /// <summary>Milliliters of latex a held tap drains a second: a slow, steady trickle, so a 100 ml bar takes four
    /// seconds of holding.</summary>
    public const float DrainMlPerSecond = 25f;

    /// <summary>A hole holding less than this is dry: no tap starts on it and it says so until it has filled back up
    /// past this, while a tap already running drains it to empty.</summary>
    public const float DryBelowMl = 20f;

    /// <summary>Seconds between two latex drops falling from a running tap.</summary>
    public const float DripSeconds = 0.3f;

    /// <summary>Seconds between two soft drip sounds of a running tap.</summary>
    public const float DripSoundSeconds = 1.2f;

    /// <summary>Volume of that drip sound, a share of the full group's.</summary>
    public const float DripSoundVolume = 0.35f;

    /// <summary>How far out of the bark (blocks) the extractor's spout sits, where the hand holds it and the drops
    /// start.</summary>
    public const float SpoutOut = 0.12f;

    /// <summary>How far under the hole's middle (blocks) the spout sits.</summary>
    public const float SpoutDrop = 0.06f;
}
