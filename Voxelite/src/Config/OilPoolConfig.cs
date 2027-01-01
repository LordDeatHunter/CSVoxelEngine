namespace VoxelEngine.Config;

/// <summary>
/// Tuning for the desert's oil pools (WorldGen/Desert/OilPools): small, irregular pools of oil standing in dips between
/// the dunes, a tarry rim round them and now and then a bone or a dead shrub at the edge. Dynamic worlds only.
/// </summary>
public static class OilPoolConfig
{
    /// <summary>Worldgen switch (<c>VOXEL_WORLDGEN</c>), like every other feature's.</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("OilPools");

    // --- Where: at most one per 2^CellShift-block cell, rolled at Chance, on the desert only ---
    public const int CellShift = 7;
    public const float Chance = 0.22f;
    /// <summary>How many cells round the player's own <c>/locate oil</c> searches.</summary>
    public const int LocateRings = 16;
    /// <summary>The desert weight the center needs (TerrainGenerator.BiomeWeights): well inside a desert, never on its
    /// fringe where the steppe or a coast begins.</summary>
    public const float MinDesertWeight = 0.75f;
    /// <summary>No pool's footprint comes within this many blocks of the world's spawn column (the origin).</summary>
    public const int SpawnClearance = 96;
    /// <summary>The gap kept between a pool's footprint and an oasis's, a well's, a ruin's or a skeleton's reach.</summary>
    public const int FeatureClearance = 6;

    // --- The bowl (BowlPool): 4 to 10 blocks across, 1 to 3 deep, ragged, now and then two overlapping ---
    public const float MinRadius = 2f;
    public const float MaxRadius = 4f;
    public const float SizeSkew = 1.6f;
    public const float Lobing = 0.4f;
    public const float RimJitter = 0.7f;
    public const float DepthBase = 1f;
    public const float DepthPerRadius = 0.35f;
    public const float MaxDepth = 3f;
    public const float TwinChance = 0.4f;
    public const float TwinMinShare = 0.5f;
    public const float TwinShareSpan = 0.3f;
    public const float TwinMinOffset = 0.7f;
    public const float TwinOffsetSpan = 0.4f;
    /// <summary>The bank round the oil, rising a block per block, so a dune beside it is cut back rather than walling it.</summary>
    public const int BankWidth = 3;
    public const float BankPerRadius = 0.5f;
    public const float BankSlope = 1f;
    public const float ShrinkStep = 0.8f;

    // --- The dressing (OilPoolDressing) ---
    /// <summary>How far past the oil's edge the tar stains the sand, in blocks (ragged by RimStainJitter).</summary>
    public const float RimStainWidth = 1.6f;
    public const float RimStainJitter = 0.8f;
    /// <summary>The share of pools with a bone block or a dead shrub on their rim.</summary>
    public const float DressedShare = 0.35f;
    /// <summary>The share of the dressings that are a bone; the rest are dead shrubs.</summary>
    public const float BoneShare = 0.5f;
}
