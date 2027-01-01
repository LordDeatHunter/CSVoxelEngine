namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the shrine fox (<see cref="Entities.Wildlife.Sky.ShrineFox"/>), the trail it leads along
/// (<see cref="Entities.Wildlife.Sky.FoxTrail"/>), the cache at its end and where it appears
/// (<see cref="Simulation.SkyFauna.FoxPlace"/>).
/// </summary>
public static class ShrineFoxConfig
{
    // --- Body ---
    public const float Height = 1.2f;
    public const float HalfExtent = 0.32f;
    public const float ShoveSpeed = 1.4f;
    public const float WalkSpeed = 2.2f;
    public const float TrotSpeed = 4.8f;
    public const float RunSpeed = 7.6f;
    public const float JumpSpeed = 8.4f;

    // --- Watching ---
    // It sits facing whoever is within WatchRangeBlocks. Someone within ApproachBlocks (SneakApproachFactor of it for
    // one who sneaks) sends it off along its trail.
    public const float WatchRangeBlocks = 36f;
    public const float ApproachBlocks = 9f;
    public const float SneakApproachFactor = 0.6f;

    // --- Leading ---
    // A stage is StageMin..MaxSteps cells of the trail; then it looks back and sits until its follower is within
    // FollowBlocks. Nobody within for GiveUpSeconds, or its follower farther than LostBlocks, and it only watches again.
    // Blocked for StuckSeconds it looks for another trail, MaxDetours times a stage before it gives up and slips away.
    public const int StageMinSteps = 7;
    public const int StageMaxSteps = 11;
    public const float FollowBlocks = 7.5f;
    public const float LostBlocks = 44f;
    public const float GiveUpSeconds = 30f;
    public const float StuckSeconds = 1.2f;
    public const int MaxDetours = 4;
    public const float ArriveBlocks = 0.45f;

    // Of the next TrailLookAhead steps it goes on from the nearest one within SameLevelBlocks of its feet's height
    public const int TrailLookAhead = 4;
    public const float SameLevelBlocks = 0.6f;

    // The share of its trot it keeps where the trail bends, climbs or drops within CornerLookSteps
    public const float CornerPace = 0.5f;
    public const int CornerLookSteps = 2;

    // --- The cache ---
    // Beside the hidden spot it waits for its follower within DigWatchBlocks before it digs, sits by what it dug up for
    // GuardSeconds, trots off for LeaveSeconds and vanishes.
    public const float DigWatchBlocks = 10f;
    public const float GuardSeconds = 6f;
    public const float LeaveSeconds = 2.6f;

    // Hurt, it runs for BoltSeconds and is gone
    public const float BoltSeconds = 2.2f;

    // --- The trail ---
    // Found once, by walking out from the fox over ground it can step on: up one block, down TrailDropBlocks, at most
    // TrailMaxCells cells, never within TrailEdgeCells of a long drop. It ends TrailMin..MaxSteps away, or, on ground too
    // small for that, at least TrailShortSteps. Of the spots there the one with the most cover (solid cells beside it, up
    // to TrailCoverCells) wins, out of TrailCandidates drawn. It passes whoever sent the fox off at TrailClearBlocks, less
    // when they already stand nearer, but no nearer than TrailMinClearBlocks unless there is no other way.
    public const int TrailDropBlocks = 2;
    public const int TrailMaxCells = 3600;
    public const int TrailEdgeCells = 2;
    public const float TrailClearBlocks = 6f;
    public const float TrailMinClearBlocks = 1.8f;
    public const int TrailMinSteps = 24;
    public const int TrailMaxSteps = 44;
    public const int TrailShortSteps = 10;
    public const int TrailCandidates = 24;
    public const int TrailCoverCells = 3;

    // --- Appearing ---
    // Its own clock over the sky's spawn turns: the first after FirstMin..MaxSeconds spent among the islands, then every
    // NextMin..MaxSeconds, never while one is within CrowdRadiusBlocks. It takes the
    // first of SpotsPerTurn spots a trail starts from.
    public const float FirstMinSeconds = 120f;
    public const float FirstMaxSeconds = 300f;
    public const float NextMinSeconds = 420f;
    public const float NextMaxSeconds = 840f;
    public const float RetrySeconds = 15f;
    public const float CrowdRadiusBlocks = 120f;
    public const float SpawnMinRadiusBlocks = 20f;
    public const float SpawnMaxRadiusBlocks = 40f;
    public const int SpawnTries = 16;
    public const int SpotsPerTurn = 3;
    public const int SpawnSearchHalfHeight = 14;
    public const int SpawnScanDepth = 26;
}
