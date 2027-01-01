namespace VoxelEngine.Config;

/// <summary>
/// Tuning of a tamed companion (<see cref="VoxelEngine.Entities.Taming.TameSpec.Companion"/>, the pet mouse): how it roams
/// round its owner, which drops it fetches, and when it turns up beside an owner it lost.
/// </summary>
public static class CompanionConfig
{
    // --- Roaming ---
    /// <summary>Past this far from its owner (horizontally) it runs back to them instead of strolling, in blocks. Over the
    /// widest stroll (<see cref="MobConfig.MobWanderMaxRadiusBlocks"/>), which is picked round the owner.</summary>
    public const float RoamBlocks = 10f;

    // --- Fetching ---
    /// <summary>How far from its owner a drop may lie for it to fetch, in blocks.</summary>
    public const float FetchRangeBlocks = 14f;

    /// <summary>How far above or below its owner's feet a drop may lie, in blocks.</summary>
    public const float FetchHeightBlocks = 5f;

    /// <summary>A drop this near its owner is theirs to walk up to: a little over the reach a player collects from.</summary>
    public const float OwnerReachBlocks = 4f;

    /// <summary>A drop this near another player is that player's.</summary>
    public const float OthersReachBlocks = 8f;

    /// <summary>A drop younger than this is left alone, so whoever made it has the first go at it, in seconds.</summary>
    public const float FreshSeconds = 2f;

    /// <summary>How near its body a drop has to be to be taken up, in blocks: past
    /// <see cref="MobConfig.MobWanderArriveBlocks"/>, where a walk to it ends.</summary>
    public const float TakeReachBlocks = 1.3f;

    /// <summary>How near its owner's feet it lays a drop down, in blocks: inside the reach a player collects from.</summary>
    public const float DeliverBlocks = 1.8f;

    /// <summary>How long it tries to get to one drop, how long it leaves one it could not reach alone, and how long it rests
    /// after a delivery, in seconds.</summary>
    public const float FetchPatienceSeconds = 10f;

    /// <inheritdoc cref="FetchPatienceSeconds" />
    public const float GiveUpSeconds = 20f;

    /// <inheritdoc cref="FetchPatienceSeconds" />
    public const float FetchRestSeconds = 0.5f;

    // --- Catching up ---
    /// <summary>Further than this from its owner it turns up beside them at once, in blocks.</summary>
    public const float CatchUpBlocks = 24f;

    /// <summary>Out of its roaming range for this long without getting back into it (a wall, a river, a cliff), it does so
    /// too, in seconds.</summary>
    public const float StrandedSeconds = 8f;

    /// <summary>Seconds between two looks for a free spot beside the owner, and for companions set aside with the ground
    /// they stood on.</summary>
    public const float CatchUpRetrySeconds = 2f;

    /// <summary>How far from its owner's feet it turns up, in blocks.</summary>
    public const float CatchUpSpotBlocks = 1.5f;

    // --- Bait ---
    /// <summary>How far off a wild animal that eats off the ground comes for its food lying there, in blocks.</summary>
    public const float BaitRangeBlocks = 12f;

    /// <summary>How near its body the food has to be for it to eat, in blocks: past where a stroll counts as arrived
    /// (<see cref="MobConfig.MobWanderArriveBlocks"/>), or it would stop short of its food.</summary>
    public const float BaitReachBlocks = 1.3f;
}
