namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the natural pits of quicksand and deep mud (WorldGen/Mires/MirePits): one at most in a chunk column, wholly
/// inside it. Dynamic worlds only.
/// </summary>
public static class MirePitConfig
{
    /// <summary>Worldgen switch (<c>VOXEL_WORLDGEN_OFF</c>), like every other feature's.</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("MirePits");

    // --- How often a chunk column of the kind's ground rolls one; most rolls in the dunes then find the ground too steep ---
    public const float QuicksandChance = 0.07f;
    public const float SwampChance = 0.9f;
    public const float JungleChance = 0.9f;
    public const float ForestChance = 0.012f;
    /// <summary>The share of the chunk columns whose river country shore (<c>RiverGround.Mud</c>) may take one, out of
    /// <see cref="JungleChance"/>'s.</summary>
    public const float RiverShoreChance = 0.4f;
    /// <summary>The spots of its chunk column a rolled pit tries.</summary>
    public const int Tries = 8;

    // --- The outline (LobedOutline) and the bowl under it, in blocks ---
    public const float QuicksandMinRadius = 1.7f;
    public const float QuicksandMaxRadius = 4f;
    public const int QuicksandMinDepth = 2;
    public const int QuicksandMaxDepth = 4;
    public const float MudMinRadius = 1.4f;
    public const float MudMaxRadius = 3.4f;
    public const int MudMinDepth = 1;
    public const int MudMaxDepth = 3;
    public const float Lobing = 0.35f;
    public const float RimJitter = 0.7f;
    /// <summary>The fewest columns a pit may keep once the uneven ground is cut off it, and the share of its rim that must lie
    /// level with it, so there is always a way out.</summary>
    public const int MinColumns = 6;
    public const float LevelRimShare = 0.6f;
    /// <summary>Solid cells kept under a pit's bottom: a cave that opens one of them is filled there.</summary>
    public const int BedBlocks = 2;

    /// <summary>No pit within this many blocks of the world's spawn column, and the gap kept to every other feature.</summary>
    public const int SpawnClearance = 96;
    public const int FeatureClearance = 3;

    // --- What lies at the bottom of a few, among those at least a block short of the deepest ---
    public const float QuicksandFindChance = 0.15f;
    public const float MudFindChance = 0.08f;

    /// <summary>How many chunk columns round the player's own <c>/locate quicksand</c> and <c>/locate deep_mud</c>
    /// search.</summary>
    public const int LocateRings = 64;
}
