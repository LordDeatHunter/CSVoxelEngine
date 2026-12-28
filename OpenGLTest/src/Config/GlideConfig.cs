namespace VoxelEngine.Config;

/// <summary>Tuning of the glide every glider shares (<c>Player.Glide</c>); its speeds are the item's own
/// (<see cref="Items.GlideProfile"/>).</summary>
public static class GlideConfig
{
    /// <summary>How far down the look has to be for the steepest dive, in degrees.</summary>
    public const float DivePitchDegrees = 60f;

    /// <summary>How far up the look has to be for the slowest float, in degrees.</summary>
    public const float SlowPitchDegrees = 45f;

    /// <summary>The slowest float's shares of the level speed and sink.</summary>
    public const float SlowSpeedShare = 0.5f;
    public const float SlowSinkShare = 0.85f;

    /// <summary>How fast the forward speed eases up to a faster one, and down to a slower one: a dive's speed carries on
    /// for a while after the glide levels out.</summary>
    public const float SpeedGainRate = 1.1f;
    public const float SpeedLossRate = 0.45f;

    /// <summary>How fast the sink eases up into a dive, and how fast an opened glider catches a fall.</summary>
    public const float SinkGainRate = 2.5f;
    public const float SinkBrakeRate = 4f;

    /// <summary>How fast the glide turns after the look.</summary>
    public const float TurnRate = 2.2f;

    /// <summary>How far the look has to lead the glide's heading for the full bank, in degrees.</summary>
    public const float BankFullDegrees = 40f;

    /// <summary>The bank of the drawn glider at its fullest, in degrees.</summary>
    public const float BankDegrees = 22f;

    /// <summary>How fast a parachute's drift eases toward where the movement keys steer it, and back to straight down.</summary>
    public const float ParachuteSteerRate = 2.2f;

    /// <summary>The share of the full bank a parachute leans at, drifting sideways at its full pace.</summary>
    public const float ParachuteLeanShare = 0.5f;

    /// <summary>Seconds after a fold before it opens again.</summary>
    public const float ReopenSeconds = 0.4f;

    /// <summary>How far over the lowest point of its glide an accepted state may lie: float jitter, never a climb.</summary>
    public const float ServerRiseSlackBlocks = 0.05f;

    /// <summary>How far a body may drop past its glider's steepest sink before the server folds it: the way a fall from
    /// high up takes to be caught.</summary>
    public const float ServerCatchBlocks = 40f;

    /// <summary>What the server's sink allowance is over the glider's steepest sink.</summary>
    public const float ServerSinkSlack = 1.15f;

    /// <summary>The volume the glider opens and folds at.</summary>
    public const float RustleVolume = 0.8f;
}
