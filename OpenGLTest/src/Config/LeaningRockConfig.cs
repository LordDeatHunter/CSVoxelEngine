namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the giant leaning rocks (<c>WorldGen/LeaningRocks/</c>, Dynamic worlds only): huge single wedges of bare
/// gray rock standing alone on flat grassland like a shark's fin, a long even ramp up the back to a sharp tip and a steep
/// front that overhangs its own foot, often with a smaller one near it leaning the same way.
/// </summary>
public static class LeaningRockConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("LeaningRocks");

    // --- Sites (LeaningRockSites): one candidate per CellBlocks cell, rolled with Chance ---
    public const int CellBlocks = 384;
    public const float Chance = 0.9f;
    // A candidate's center is kept CellMargin off its cell's edges, so two sites never crowd each other
    public const int CellMargin = 48;
    // A site is tried at the center and then at up to SpotTries - 1 more spots of the cell
    public const int SpotTries = 200;
    // The farthest a cell of a site may lie from its center; a companion that would reach past it is dropped
    public const int Reach = 128;
    public const int SpawnClearRadius = 256;
    // A forest spot must be this open (TerrainGenerator.ForestOpenness): grassland, not woodland
    public const float MinOpenness = 0.4f;
    // Every other landmark's box stays this far off a site's box; the funky terrain is sampled every FunkySampleBlocks
    public const int LandmarkGap = 8;
    public const int FunkySampleBlocks = 12;
    // The land under a rock (sampled every SampleStep blocks) spreads at most MaxGroundSpread, and the plain round it,
    // PlainRing blocks past its half length, stays within MaxPlainSpread of the ground at its middle
    public const int SampleStep = 5;
    public const float MaxGroundSpread = 12f;
    public const float PlainRing = 28f;
    public const float MaxPlainSpread = 17f;
    public const int MinGroundAboveSea = 4;
    // The tip stays this far under the terrain ceiling and at most this far over the rock line, so no snow settles on it
    public const int CeilingClearance = 6;
    public const int MaxTipOverRockLine = 14;

    // --- Form (LeaningRock) ---
    public const float MinHeight = 44f;
    public const float MaxHeight = 64f;
    // The back ramp's rise per block, and the most it may reach once the ramp swells: under 1, so the back climbs in
    // single-block steps
    public const float MinSlope = 0.68f;
    public const float MaxSlope = 0.82f;
    public const float MaxStep = 0.96f;
    // How far the ramp bows up over a straight line at its middle (a share of the height), as far as MaxStep allows
    public const float MaxBow = 0.09f;
    // Half the width of the level crest that runs up the back
    public const float MinCrest = 2f;
    public const float MaxCrest = 3.4f;
    // Each side's own reach from the crest at the full height, a share of the height (small: a sheer side)
    public const float MinSide = 0.3f;
    public const float MaxSide = 0.48f;
    // The power of a side's fall: over 1 the side is steeper toward its foot
    public const float MinSidePower = 1.15f;
    public const float MaxSidePower = 1.6f;
    // How far the tip hangs out over the front's foot (a share of the height) and how the front curves on its way there
    public const float MinOverhang = 0.2f;
    public const float MaxOverhang = 0.36f;
    public const float MinFrontPower = 1.15f;
    public const float MaxFrontPower = 1.7f;
    // How far the front draws back at the sides (a share of the side's reach), so it meets in a prow
    public const float MinProw = 0.35f;
    public const float MaxProw = 0.9f;
    // How far the crest line bends sideways by the tip (a share of the length)
    public const float MaxBend = 0.08f;

    // --- Faces ---
    // Bulges: how far, over how many blocks the sides and the front swell in and out
    public const float SideBulge = 2.6f;
    public const float SideBulgeSpacing = 12f;
    public const float FrontBulge = 1.4f;
    public const float FrontBulgeSpacing = 7f;
    // Every column of a side stands up to this much higher or lower than the smooth face
    public const float ColumnJitter = 1.2f;
    // Flutes: the side stands up to this far in or out in upright strips FluteBlocks wide
    public const float FluteDepth = 0.8f;
    public const int FluteBlocks = 2;
    // Flat plates: where the plate field runs over PlateShare the side is squared off in PlateBlocks wide steps
    public const float PlateSpacing = 11f;
    public const float PlateShare = 0.56f;
    public const int PlateBlocks = 4;
    // An overhanging column thinner than this is dropped, so nothing hangs by a corner
    public const int MinRun = 3;
    // Cobble patches: the field's threshold at the foot and CobbleFade blocks up, and its spacing
    public const float CobbleFoot = 0.75f;
    public const float CobbleHigh = 0.86f;
    public const float CobbleFade = 40f;
    public const float CobbleSpacing = 5f;

    // --- Companion: a smaller rock beside the main one, leaning the same way ---
    public const float CompanionChance = 0.75f;
    // Places tried round the large rock before it stands alone
    public const int CompanionTries = 10;
    public const float CompanionMinScale = 0.4f;
    public const float CompanionMaxScale = 0.62f;
    public const float CompanionMaxTurn = 0.28f;
    public const float CompanionMinGap = 6f;
    public const float CompanionMaxGap = 26f;

    // Small boulders, fallen logs, outcrops and forest ents keep this far off a rock (a tree keeps its own crown's reach)
    public const float ScatterClearance = 5f;

    // --- Cache ---
    public const int CacheCapacity = 256;
    public const int CacheGenerations = 4;
}
