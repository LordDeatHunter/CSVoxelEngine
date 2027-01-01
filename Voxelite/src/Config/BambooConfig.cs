namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the bamboo groves (<c>WorldGen/Features/BambooGroves</c>), the mini-biome inside the jungle and the warm
/// wet forest beside it. Dynamic worlds only. Distances are blocks.
/// </summary>
public static class BambooConfig
{
    /// <summary>Whether bamboo groves generate (<c>VOXEL_WORLDGEN_OFF=BambooGroves</c> switches them off). They count on
    /// the trees' reach over the ground, so a world without trees has none.</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("BambooGroves") && WorldGenerationConfig.TreesEnabled;

    // --- Where: at most one a cell, on the first of SiteAttempts spots that is gentle, dry, unbuilt jungle ground. The
    // margin keeps two groves' farthest outlines more than a chunk apart ---
    public const int CellBlocks = 384;
    public const int CellMargin = 66;
    public const float Chance = 0.75f;
    public const int SiteAttempts = 5;
    public const int CacheCapacity = 1024;
    public const int CacheGenerations = 4;
    public const float MinRadius = 28f;
    public const float MaxRadius = 44f;
    // The outline moves in and out by this share of the radius, so no grove is round
    public const float Lobing = 0.28f;
    // The jungle weight a grove's center needs: the jungle, and the forest where the air is nearly a jungle's
    public const float MinJungleWeight = 0.15f;
    // The most the ground may rise from its lowest to its highest across a grove
    public const float MaxRelief = 24f;
    // How many of the eight points sampled round a grove may be water, beach or another biome
    public const int MaxRefusedRimPoints = 2;
    public const int SpawnClearance = 96;

    // --- Edge: culms thin out over the outer EdgeFade blocks, and the litter breaks up over LitterFray ---
    public const float EdgeFade = 9f;
    public const float LitterFray = 6f;
    // How far inside the outline the other trees stop and the ground counts as bamboo forest
    public const float TreeLine = 2f;

    // --- Culms: the share of columns that hold one, from the sparse patches to the dense ones ---
    public const float SparseShare = 0.36f;
    public const float DenseShare = 0.66f;
    public const float PatchBlocks = 11f;
    public const int MinHeight = 9;
    public const int MaxHeight = 15;
    // The shortest culm of the edge, where they stand lower
    public const int EdgeHeight = 5;

    // --- The ways through: two crossing families of winding lines PathSpacing apart, clear PathHalfWidth to each side,
    // and a glade in the middle. A panda fills a little over a block, and bodies other than a player's bump a culm's
    // whole cell ---
    public const float PathSpacing = 14f;
    public const float PathHalfWidth = 1.5f;
    public const float PathSway = 3f;
    public const float PathSwayBlocks = 19f;
    public const float GladeRadius = 4.5f;
}
