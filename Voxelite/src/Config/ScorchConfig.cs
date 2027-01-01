namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the shattered scorchlands (<c>WorldGen/Scorch/</c>, Dynamic worlds only): the Charred province's ground
/// wrecked by a dense mix of anomalies, each district of the province (<see cref="DistrictBlocks"/>) dominated by one
/// kind and every stretch crossed by the sparse fissures, craters and glass scars the whole province shares.
/// </summary>
public static class ScorchConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("Scorch");

    // --- Strength: the anomalies fade in from the Charred line (province VolcanicClassifyThreshold plus one ecotone
    // band, so no dithered border column is wrecked) to full strength at StrengthFullProvince ---
    public const float StrengthStartProvince = WorldGenerationConfig.VolcanicClassifyThreshold
                                               + WorldGenerationConfig.DynamicEcotoneBand;
    public const float StrengthFullProvince = 0.9f;
    // And fade out toward the desert and the shore by their weights, toward surface water (lava rivers and lakes keep
    // their channels) up to this weight, and over a volcano's cone from this share of its radius inward
    public const float DesertFadeWeight = 0.4f;
    public const float WaterFadeWeight = 0.08f;
    public const float VolcanoFadeShare = 0.8f;
    // The ground never rises past this many blocks under the terrain ceiling
    public const int CeilingClearance = 6;

    // --- Districts: a jittered Voronoi of the province, each cell one kind; the two nearest blend across DistrictFade ---
    public const int DistrictBlocks = 170;
    public const float DistrictJitter = 0.85f;
    public const float DistrictFade = 28f;

    // --- Fissures: a warped ridged-noise network of deep cracks with heaved lips (dense in the Fissured district,
    // sparse everywhere else at SparseFissure of its depth) ---
    public const float FissureFrequency = 1f / 120f;
    public const float FissureFineFrequency = 1f / 52f;
    public const float FissureWarpFrequency = 1f / 70f;
    public const float FissureWarpBlocks = 22f;
    public const float FissureWidth = 0.085f;
    public const float FissureFineWidth = 0.07f;
    public const float FissureMinDepth = 16f;
    public const float FissureMaxDepth = 30f;
    public const float FissureFineDepthShare = 0.55f;
    public const float FissureLipHeight = 3f;
    public const float SparseFissure = 0.4f;
    // A fissure's floor carries one cell of lava where its core is at least this deep and the lava noise passes
    public const float FissureLavaMinDepth = 10f;
    public const float FissureLavaFrequency = 1f / 260f;
    public const float FissureLavaThreshold = -0.05f;

    // --- Shattered plateaus: the ground broken into Voronoi blocks, each lifted (or sunk) and tilted, cracked apart ---
    public const int PlateauBlocks = 24;
    public const float PlateauJitter = 0.9f;
    public const float PlateauMinLift = -5f;
    public const float PlateauMaxLift = 22f;
    public const float PlateauMaxTilt = 0.6f;
    public const float PlateauCrackWidth = 2.6f;
    public const float PlateauCrackDepth = 12f;

    // --- Craters: blast bowls with raised rims, dense in the Cratered district, sparse everywhere ---
    public const int CraterDenseBlocks = 52;
    public const float CraterDenseChance = 0.85f;
    public const int CraterSparseBlocks = 120;
    public const float CraterSparseChance = 0.5f;
    public const float CraterMinRadius = 6f;
    public const float CraterMaxRadius = 20f;
    public const float CraterDepthShare = 0.55f;
    public const float CraterRimShare = 0.3f;
    // The rim falls back to the ground at this many radii; a crater rolling over GlassChance has a glassy floor
    public const float CraterOuterRadii = 1.9f;
    public const float CraterGlassChance = 0.45f;
    public const float CraterGlassShare = 0.6f;

    // --- Upthrust ridges: asymmetric ridged crests, a sheer scarp on one side and a long back slope ---
    public const float RidgeFrequency = 1f / 95f;
    public const float RidgeHeight = 30f;
    public const float RidgeScarpPower = 12f;
    public const float RidgeBackPower = 3.5f;
    // The crest breaks into teeth: every RidgeToothBlocks a share up to RidgeToothDepth of the lift is knocked off
    public const int RidgeToothBlocks = 3;
    public const float RidgeToothDepth = 0.3f;

    // --- Sinkholes: collapsed shafts with sheer walls, a lava pool on the floor and a ledge round it ---
    public const int SinkholeDenseBlocks = 44;
    public const float SinkholeDenseChance = 0.75f;
    public const int SinkholeSparseBlocks = 150;
    public const float SinkholeSparseChance = 0.3f;
    public const float SinkholeMinRadius = 4.5f;
    public const float SinkholeMaxRadius = 11f;
    public const float SinkholeMinDepth = 18f;
    public const float SinkholeMaxDepth = 34f;
    public const float SinkholeLavaShare = 0.72f;
    public const int SinkholeLavaDepth = 2;
    public const float SinkholeWallWobble = 0.18f;
    public const int SinkholeCacheCapacity = 4096;
    public const int SinkholeCacheGenerations = 4;

    // --- Ash dunes: long ash swells in a district's own wind direction ---
    public const float DuneWavelength = 40f;
    public const float DuneHeight = 13f;
    public const float DuneFrequency = 1f / 90f;
    public const float DuneWarp = 2.2f;
    public const int DuneAshDepth = 4;

    // --- Glass scars: thin obsidian streaks over the open ground, under a sparse mask ---
    public const float ScarFrequency = 1f / 150f;
    public const float ScarWidth = 0.022f;
    public const float ScarMaskFrequency = 1f / 400f;
    public const float ScarMaskThreshold = 0.1f;

    // --- Forms (ScorchForms): one candidate per FormCellBlocks cell, its kinds and counts by the district at its center ---
    public const int FormCellBlocks = 48;
    public const float FormSpread = 15f;
    public const int FormCacheCapacity = 4096;
    public const int FormCacheGenerations = 4;
    // A form stands only where the strength is at least this and no surface water lies
    public const float FormMinStrength = 0.6f;
    // Shards: leaning obsidian needles
    public const int ShardMinHeight = 14;
    public const int ShardMaxHeight = 40;
    public const float ShardMinRadius = 1.8f;
    public const float ShardMaxRadius = 3.6f;
    public const float ShardMaxLeanShare = 0.45f;
    public const float ShardStretch = 1.5f;
    // Slabs: basalt plates snapped off and tilted, the low end buried, the high end overhanging
    public const float SlabMinHalfLength = 7f;
    public const float SlabMaxHalfLength = 15f;
    public const float SlabMinHalfWidth = 3.5f;
    public const float SlabMaxHalfWidth = 7f;
    public const float SlabMinHalfThickness = 1.6f;
    public const float SlabMaxHalfThickness = 3f;
    public const float SlabMinPitch = 0.3f;
    public const float SlabMaxPitch = 0.85f;
    public const float SlabBuryShare = 0.4f;
    public const float SlabJag = 0.3f;
    // Floating rocks: torn-off chunks hanging over the ground
    public const float RockMinRadius = 5.5f;
    public const float RockMaxRadius = 10f;
    public const float RockMinHover = 9f;
    public const float RockMaxHover = 24f;
    public const float RockDomeShare = 0.5f;
    public const float RockMinKeelShare = 1.1f;
    public const float RockMaxKeelShare = 1.6f;
    // A lava column keeps no form cell up to this many cells over its lava
    public const int LavaHeadroom = 3;
    // The forms' cleanup keeps air up to this many steps from open sky (the funky terrain's MaxAlcoveDepth would fill
    // the space under a floating rock's middle into a stalk); skylight still reaches 15 minus this under the widest
    public const int OpenAirDepth = 16;
}
