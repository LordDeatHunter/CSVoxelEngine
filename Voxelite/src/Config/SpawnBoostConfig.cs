namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the spawn boosts (<c>Simulation.SpawnBoosts</c>): where a player stands decides which kinds spawn around
/// them more often and in greater numbers. Each row has its own turn interval (per player, beside the ordinary spawn
/// turns), its headroom (how many of its kinds may live within its radius of that player before the boost stops) and
/// the size of the group one turn places. Distances are blocks, times seconds.
/// </summary>
public static class SpawnBoostConfig
{
    // --- Judging a player's place (SpawnPlaces.Judge), at most every JudgeIntervalSeconds per player ---
    public const float JudgeIntervalSeconds = 1f;
    // Shore: surface water (sea, lake or river) within ShoreRadiusBlocks of the player's column
    public const float ShoreRadiusBlocks = 24f;
    // Sandy shore: a shore with at least SandyShoreMinSamples beach columns (sand or gravel in the shoreline band,
    // MobSpawner.IsBeach) among the 16 sampled on rings of SandyShoreRadiusBlocks and half of it
    public const float SandyShoreRadiusBlocks = 20f;
    public const int SandyShoreMinSamples = 3;

    // --- Fish, near any shore or in or over the ocean ---
    public const float FishIntervalSeconds = 2.5f;
    public const int FishHeadroom = 22;
    public const float FishRadiusBlocks = 40f;
    // A boosted fish spawns closer than an ordinary one, so a shore's shallow water is in reach
    public const float FishSpawnMinRadiusBlocks = 8f;
    public const float FishSpawnMaxRadiusBlocks = 34f;
    public const int FishSpawnTries = 24;

    // --- Crabs, on a sandy shore: a crab beach ---
    public const float CrabIntervalSeconds = 1.5f;
    public const int CrabHeadroom = 18;
    public const float CrabRadiusBlocks = 40f;
    public const int CrabGroupMin = 1;
    public const int CrabGroupMax = 3;
    public const float CrabSpawnMinRadiusBlocks = 10f;
    public const float CrabSpawnMaxRadiusBlocks = 38f;
    // Ring columns tried per turn: most of a beach's ring is water or dune, so more than an ordinary turn takes
    public const int CrabSpawnTries = 24;

    // --- Spiders, inside a spider den: infested, but a cleared den takes a while to fill again ---
    public const float SpiderIntervalSeconds = 5f;
    public const int SpiderHeadroom = 8;
    public const float SpiderRadiusBlocks = 28f;
    public const int SpiderGroupMin = 1;
    public const int SpiderGroupMax = 2;
    public const float SpiderSpawnMinRadiusBlocks = 6f;
    public const float SpiderSpawnMaxRadiusBlocks = 24f;
    public const int SpiderSpawnTries = 16;
    public const int SpiderSpawnSearchHalfHeight = 10;
    public const int SpiderSpawnScanDepth = 20;

    // --- Pandas, in a bamboo forest or within PandaApproachBlocks of one: a few to a forest, in ones and twos ---
    public const int PandaApproachBlocks = 24;
    public const float PandaIntervalSeconds = 10f;
    public const int PandaHeadroom = 3;
    public const float PandaRadiusBlocks = 80f;
    public const float PandaSpawnMinRadiusBlocks = 10f;
    public const float PandaSpawnMaxRadiusBlocks = 48f;
    public const int PandaSpawnTries = 24;
}
