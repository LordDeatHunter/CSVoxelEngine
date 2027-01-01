namespace VoxelEngine.Config;

/// <summary>
/// How a mob that moves by itself keeps out of what hurts it (<c>src/Entities/Hazards/</c>: <c>HarmProbe</c>,
/// <c>HazardSteering</c>, <c>HazardSearch</c>). Every step pays for one look ahead; only a closed way pays for a search,
/// bounded in reach and cells, and all mobs together share <see cref="SearchesPerTick"/> of them.
/// </summary>
public static class HazardConfig
{
    // --- The look ahead: MobLedgeProbeBlocks past the body, BrakeSeconds of its speed farther (at most
    // HoldExtraBlocks), so a runner still stops in time; once stopped it looks HoldExtraBlocks farther, so it stands
    // still at the edge instead of creeping up to it ---
    public const float BrakeSeconds = 0.08f;
    public const float HoldExtraBlocks = 0.5f;

    // Seconds between two checks of whether the body stands in harm, and of the way it follows
    public const float HarmCheckSeconds = 0.15f;

    // How far under the edge a drop a mob takes (its target is down there) is looked at for lava at its bottom
    public const int DropScanBlocks = 24;

    // --- The search: columns up to SearchRadiusBlocks around the body, at most SearchMaxCells of them expanded; a
    // step through water costs WaterStepCost more, one through harm (a body on its way out of it) HarmStepCost more ---
    public const int SearchesPerTick = 2;
    public const int SearchRadiusBlocks = 12;
    public const int SearchMaxCells = 260;
    public const float WaterStepCost = 1f;
    public const float HarmStepCost = 2f;

    // A search that found no way is not repeated for RetrySeconds, twice as long after each further failure up to
    // RetryDoublings times
    public const float RetrySeconds = 1f;
    public const int RetryDoublings = 2;

    // --- Following a way round: a cell counts as reached within WaypointReachBlocks (a hopper's, which lands where it
    // lands, HopReachBlocks); a way is dropped after PathMaxSeconds, after PathStallSeconds without reaching a cell, or
    // once the mob wants to go the other way (the cosine to the way's end under StaleCosine). A mob faster than
    // DetourSpeed (blocks/s) eases off on it ---
    public const float DetourSpeed = 3.5f;
    public const float WaypointReachBlocks = 0.45f;
    public const float HopReachBlocks = 0.8f;
    public const float PathMaxSeconds = 8f;
    public const float PathStallSeconds = 1.5f;
    public const float StaleCosine = -0.3f;

    // A mob running from somebody with harm before it turns aside, and keeps to that side for this long
    public const float SlideSeconds = 0.8f;
}
