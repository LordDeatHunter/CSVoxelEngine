namespace VoxelEngine.Config;

/// <summary>
/// Tuning for where and how many dinosaurs turn up (<c>Simulation.Dinosaurs.DinosaurSpawns</c>): a few of each about a player
/// in the underground jungle, never a crowd.
/// </summary>
public static class DinosaurSpawnConfig
{
    // --- The turn: this share of the underground wildlife turns taken in the underground jungle looks for a place for them, on
    // SpawnTries floors SpawnMin..MaxRadiusBlocks off and at most SearchHalfHeight cells up or down ---
    public const float SpawnChance = 0.5f;
    public const float SpawnMinRadiusBlocks = 28f;
    public const float SpawnMaxRadiusBlocks = 60f;
    public const int SpawnTries = 10;
    public const int SearchHalfHeight = 12;
    public const int ScanDepth = 20;

    // --- The place: OpenHalfWidthBlocks of level floor to every side with OpenHeightBlocks of air, and dry for
    // DryRadiusBlocks round it. Of the land itself: whole floor for GroundRadiusBlocks, HeadroomBlocks high ---
    public const float OpenHalfWidthBlocks = 2.4f;
    public const float OpenHeightBlocks = 3.5f;
    public const int DryRadiusBlocks = 3;
    public const int GroundRadiusBlocks = 2;
    public const int HeadroomBlocks = 6;
    // How far from a jungle shrine's lower building the middle of one appears
    public const int ShrineClearBlocks = 8;

    // --- How many: a group of each, its members within GroupSpreadBlocks, and no more of a kind than one group of it within
    // CrowdRadiusBlocks, nor more than MaxNearby of them all ---
    public const int RaptorPackMin = 3;
    public const int RaptorPackMax = 5;
    public const int PterodactylMin = 1;
    public const int PterodactylMax = 2;
    public const int TriceratopsMin = 2;
    public const int TriceratopsMax = 3;
    public const int GroupSpreadBlocks = 5;
    public const float CrowdRadiusBlocks = 110f;
    public const int MaxNearby = 9;

    // --- How often each kind is the one, against the others ---
    public const float RaptorWeight = 1f;
    public const float PterodactylWeight = 1f;
    public const float TriceratopsWeight = 0.7f;
}
