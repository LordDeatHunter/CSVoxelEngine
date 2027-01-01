namespace VoxelEngine.Config;

/// <summary>Tuning of how the moving parts of the power blocks move (<c>Content/Models/PartPose</c>, the cycle curves
/// a model's <c>parts</c> name) and of how a machine's shown work cycle keeps up with the real one
/// (<c>Simulation/Power/MachineMotion</c>). Every share is of one cycle, 0..1.</summary>
public static class MachineMotionConfig
{
    // --- The trip hammer's cycle: it lands as the cycle ends, so the cycle starts with the head on the work ---
    /// <summary>The share the head takes to bounce off the work and settle.</summary>
    public const float HammerReboundShare = 0.1f;
    /// <summary>How high that bounce is, as a share of the full lift.</summary>
    public const float HammerReboundHeight = 0.07f;
    /// <summary>When the cam catches the helve and the lift begins.</summary>
    public const float HammerLiftStart = 0.16f;
    /// <summary>When the head is all the way up.</summary>
    public const float HammerLiftEnd = 0.8f;
    /// <summary>When the cam lets go and the head falls.</summary>
    public const float HammerFallStart = 0.86f;

    // --- A stamp's cycle: the cam lifts it evenly, lets go, and it rests on the bed until the cam comes round ---
    /// <summary>When the cam lets go: the lift takes the cycle up to here.</summary>
    public const float StampLiftEnd = 0.75f;
    /// <summary>When the stamp has fallen back onto the bed.</summary>
    public const float StampFallEnd = 0.87f;

    // --- A bellows' cycle: the squeeze starts with the stroke, then the bag fills again ---
    /// <summary>When the bag is squeezed flat.</summary>
    public const float PuffSqueezeEnd = 0.22f;
    /// <summary>When it starts to fill again.</summary>
    public const float PuffHoldEnd = 0.3f;
    /// <summary>When it is full again.</summary>
    public const float PuffFillEnd = 0.9f;

    // --- A press' cycle: the ram comes down with the stroke, dwells and goes back up ---
    /// <summary>When the ram is down.</summary>
    public const float PressDownEnd = 0.14f;
    /// <summary>When it starts back up.</summary>
    public const float PressDwellEnd = 0.36f;
    /// <summary>When it is back up.</summary>
    public const float PressUpEnd = 0.72f;

    // --- Keeping the shown cycle on the real one (a client's runs a snapshot behind and may start anywhere) ---
    /// <summary>The fastest the shown cycle runs to catch up with the real one, as a multiple of its pace.</summary>
    public const float MaxCatchUpRate = 2f;
    /// <summary>The slowest it runs to let the real one catch up; above 0, so a part never runs backward.</summary>
    public const float MinCatchUpRate = 0.25f;
}
