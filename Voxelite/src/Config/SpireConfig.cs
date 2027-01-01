namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the funky spires (<c>WorldGen/Spires/</c>, Dynamic worlds only): rare clusters of tall sculpted rock
/// forms rising 30-70 blocks out of temperate and dry grassland and hill country (a leaning horn whose top sweeps out
/// over the ground, a flat-topped sheer column, a low crest overhanging one side), and the waterfall a cluster
/// standing by a river or lake usually pours off its horn's tip into the water.
/// </summary>
public static class SpireConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("Spire");

    // --- Clusters (SpireSites): one candidate per ClusterCellBlocks cell, rolled with ClusterChance ---
    public const int ClusterCellBlocks = 352;
    public const float ClusterChance = 0.9f;
    // A candidate's center is kept CellMargin off its cell's edges, so two clusters never crowd each other
    public const int ClusterCellMargin = 96;
    // A cluster's center square of FormMaxSpread stays out of the funky terrain's patches (sampled every this many blocks)
    public const int FunkySampleBlocks = 16;
    // No cluster within this many blocks of the origin spawn
    public const int SpawnClearRadius = 384;
    // Forms per cluster (the fall horn, if any, counts as one) and how far a form's base stands from the center
    public const int MinForms = 2;
    public const int MaxForms = 4;
    public const float FormMinSpread = 16f;
    public const float FormMaxSpread = 38f;
    // A form's footprint: the rim's land may spread this much, the lowest rim point stands this high over the sea,
    // and the top stays this far under the terrain ceiling (a form is cut down to fit, or dropped under MinHeightShare
    // of its rolled height)
    public const float MaxGroundSpread = 16f;
    public const int MinGroundAboveSea = 3;
    public const int CeilingClearance = 4;
    public const float MinHeightShare = 0.6f;

    // --- Shapes (SweptForm): an ellipse swept up a spine that leans out as t^Curve ---
    // Horn: a steep hill whose top sweeps up and out into a thin, leaning point
    public const int HornMinHeight = 42;
    public const int HornMaxHeight = 70;
    public const float HornMinRadius = 6.5f;
    public const float HornMaxRadius = 9f;
    public const float HornMinTip = 1.8f;
    public const float HornMaxTip = 2.8f;
    public const float HornMinLean = 15f;
    public const float HornMaxLean = 20f;
    public const float HornCurve = 2.1f;
    public const float HornTaper = 1.5f;
    public const float HornSkirt = 0.7f;
    // Along the lean the section stretches as it rises, from round at the foot to this at the top (a blade seen from
    // the side, a horn seen from the front)
    public const float HornMinStretch = 1.25f;
    public const float HornMaxStretch = 1.6f;
    // Column: a sheer, flat-topped stack, barely tapering
    public const int ColumnMinHeight = 30;
    public const int ColumnMaxHeight = 52;
    public const float ColumnMinRadius = 5f;
    public const float ColumnMaxRadius = 8f;
    public const float ColumnTopShare = 0.8f;
    public const float ColumnMaxLean = 3f;
    public const float ColumnSkirt = 0.35f;
    public const float ColumnMaxStretch = 1.35f;
    // Crest: a lower, broad blade overhanging the side it leans to
    public const int CrestMinHeight = 30;
    public const int CrestMaxHeight = 46;
    public const float CrestMinRadius = 5.5f;
    public const float CrestMaxRadius = 7.5f;
    public const float CrestTip = 3f;
    public const float CrestMinLean = 6f;
    public const float CrestMaxLean = 10f;
    public const float CrestCurve = 1.6f;
    public const float CrestSkirt = 0.7f;
    // Across the lean, so the crest is a wall that overhangs, not a horn
    public const float CrestMinStretch = 1.5f;
    public const float CrestMaxStretch = 2f;
    // The skirt (the hill a form rises from) fades as (1 - t)^SkirtPower
    public const float SkirtPower = 4f;
    // The sculpting: every LedgeBlocks of height a ledge rolls a radius jitter (a stepped face) and two- and three-lobed
    // bulges blended smoothly between ledges (so the section is never a plain ellipse)
    public const int LedgeBlocks = 4;
    public const float LedgeJitter = 0.08f;
    public const float LobeAmplitude = 0.16f;
    // No form in a wet column below this many cells over its water, so a river keeps flowing under an overhang
    public const int WaterHeadroom = 3;

    // --- The fall (SpireFalls): a cluster by a river or lake pours one off its horn's tip ---
    // How far from the cluster's center water is looked for (WaterSearchStep apart), and the chance a cluster by
    // water rolls a fall (then its first form is a horn leaning out over the water)
    public const float WaterSearchRadius = 72f;
    public const float WaterSearchStep = 6f;
    // How many of the nearest water-field hits are confirmed on the real columns (a river dries into a wash uphill)
    public const int WaterConfirmations = 6;
    public const float FallChance = 0.75f;
    // The horn's tip lands this many columns past the bank, over the water
    public const int TipOverWater = 1;
    // How many lanes wide the fall is, and how far it drops (the spring opens a block under the tip's top)
    public const int FallMinWidth = 1;
    public const int FallMaxWidth = 2;
    public const int FallMinDrop = 14;
    public const int FallMaxDrop = 100;

    // The verdict caches
    public const int CacheCapacity = 512;
    public const int CacheGenerations = 4;
}
