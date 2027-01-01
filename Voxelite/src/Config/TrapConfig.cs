namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the traps the desert pyramids and the jungle shrines share (<c>Simulation/Traps</c>): the dart rows and the
/// spike tiles.
/// </summary>
public static class TrapConfig
{
    /// <summary>A dart's speed and the hit it deals (raw: the full bronze a pyramid is made for takes 22 off it).</summary>
    public const float DartSpeed = 18f;
    public const int DartDamage = 34;
    /// <summary>Seconds between a pressure tile's press and the darts leaving the wall (the click and puff), and how long
    /// before the same row fires again.</summary>
    public const float DartTellSeconds = 0.35f;
    public const float DartRearmSeconds = 2.2f;
    /// <summary>A spike tile's tell (rattle and dust) before the spikes stand, how long they stand, and the rest after.</summary>
    public const float SpikeTellSeconds = 0.7f;
    public const float SpikeUpSeconds = 1.4f;
    public const float SpikeRestSeconds = 1.2f;
    public const int SpikeDamage = 16;
    /// <summary>Seconds between two hits of standing spikes (or a pit's) on the same mob.</summary>
    public const float SpikeHitSeconds = 0.6f;
}
