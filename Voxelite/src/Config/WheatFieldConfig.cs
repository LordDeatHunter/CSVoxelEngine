namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the wild wheat fields (<c>WorldGen/Features/WheatFields</c>, Dynamic worlds only): broad, near-solid golden
/// fields on flat open grassland, broken by patches of goldenrod and of tall grass, fraying out into the plain grass.
/// </summary>
public static class WheatFieldConfig
{
    /// <summary>Master switch (<c>VOXEL_WORLDGEN_OFF=wheatfields</c>).</summary>
    public static readonly bool Enabled = WorldgenSwitches.IsOn("WheatFields");

    // --- Sites: at most one per CellBlocks cell, rolled with Chance; up to SpotTries spots of the cell are tried, and most
    // fall to the flatness test ---
    public const int CellBlocks = 384;
    public const float Chance = 0.85f;
    public const int SpotTries = 5;
    // The nominal radius, skewed small; the outline wobbles inward from it by up to OutlineWobble of itself
    public const float MinRadius = 52f;
    public const float MaxRadius = 108f;
    public const float SizeSkew = 1.2f;
    public const float OutlineWobble = 0.45f;
    public const float OutlineFrequency = 1f / 46f;
    // No field reaches within this many blocks of the origin spawn
    public const int SpawnClearRadius = 96;

    // --- The land a site needs, judged at SamplePoints points spread evenly over its disc ---
    public const int SamplePoints = 21;
    // A point counts as open when its ground is dry, in a grassland biome and within MaxSampleRise of the center's
    public const int MaxSampleRise = 6;
    public const float MinOpenShare = 0.65f;
    // Forest land also needs to be one of the forest's open stretches (TerrainGenerator.ForestOpenness)
    public const float MinForestOpenness = 0.4f;

    // --- A column's share of plants ---
    // The last FrayBlocks inside the outline thin from CoreShare to nothing
    public const float FrayBlocks = 13f;
    public const float CoreShare = 0.96f;
    // The ground may step this much to the columns SlopeReach away; one block more halves the share, past that nothing
    // grows, so a field stops at the foot of a hill
    public const int SlopeReach = 3;
    public const int MaxStep = 1;

    // --- Patches: where a field of its own tops a threshold, another plant grows, mixed with wheat over PatchBlend ---
    public const float GoldenrodFrequency = 1f / 24f;
    public const float GoldenrodThreshold = 0.52f;
    public const float GrassFrequency = 1f / 19f;
    public const float GrassThreshold = 0.5f;
    public const float PatchBlend = 0.12f;

    // The share of a wood's trees that stands on inside a field, those of the lowest placement hash
    public const float TreeKeep = 0.04f;

    // Entries of the site cache (WorldGen/Features/WheatFields)
    public const int CacheCapacity = 1024;
    public const int CacheGenerations = 4;
}
