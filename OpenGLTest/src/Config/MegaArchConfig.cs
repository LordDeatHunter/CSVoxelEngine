namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the mega arches (<c>WorldGen/Arches/</c>, Dynamic worlds only): a rock mass standing on 2-4 thick pillars
/// with walk- or swim-through arches between them, free-standing in shallow sea and lakes (the arches open at the
/// waterline) or on grassland and hill country (open ground under the arches). Sizes run from a little arch a few
/// blocks over the water to a rare landmass tens of blocks long and high; small ones are common, huge ones rare.
/// </summary>
public static class MegaArchConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public const float Enabled = 1f;

    // --- Sites (MegaArchSites): one candidate per CellBlocks cell, rolled with Chance ---
    public const int CellBlocks = 200;
    public const float Chance = 1f;
    // A candidate's center is kept CellMargin off its cell's edges, so two arches never crowd each other
    public const int CellMargin = 72;
    // An arch's box keeps this many blocks clear of every spire cluster's, and out of the funky terrain's patches
    // (sampled on a grid of FunkySampleBlocks), so the landmarks stay apart
    public const int SpireGap = 48;
    public const int FunkySampleBlocks = 12;
    // No arch within this many blocks of the origin spawn
    public const int SpawnClearRadius = 320;
    // The size roll is u^SizeSkew: many small arches, few huge ones (a share 1 - 0.67^(1/SizeSkew) is over two thirds)
    public const float SizeSkew = 2.4f;

    // --- Shape (MegaArch): from the smallest (size 0) to the largest (size 1) ---
    // Pillars: SweptForms standing along the arch's axis, a clear span apart at their feet
    public const float MinPillarRadius = 2.6f;
    public const float MaxPillarRadius = 6f;
    public const float MinSpan = 5f;
    public const float MaxSpan = 15f;
    // Each pillar's spacing and its offset across the axis are jittered by these shares
    public const float SpacingJitter = 0.15f;
    public const float CrossJitter = 0.18f;
    // A pillar keeps this share of its radius at its top, flares into a skirt at its foot and is stretched across the
    // axis (so it fills the wall's thickness)
    public const float PillarTopShare = 0.8f;
    public const float PillarSkirt = 0.45f;
    public const float PillarStretch = 1.05f;
    public const float PillarMaxLean = 1.5f;
    // The arches' crown stands this high over the water (or the highest ground under the roof); the underside dips
    // CrownRiseShare of that toward each pillar, where the pillar reaches PillarOverlap into the roof
    public const float MinCrown = 6f;
    public const float MaxCrown = 26f;
    public const float CrownRiseShare = 0.45f;
    public const int PillarOverlap = 3;
    // The underside stays down over this share of each pillar's radius along the axis, then springs into the arch
    public const float PillarSeatShare = 0.85f;
    // The roof slab: its thickness over a crown, the dome over the middle and its half-width across the axis (at
    // least WidthOverRadius pillar radii, at most MaxHalfWidth so skylight still reaches the middle of a passage)
    public const float MinThickness = 4f;
    public const float MaxThickness = 13f;
    public const float MinDome = 1f;
    public const float MaxDome = 8f;
    public const float MinHalfWidth = 3.5f;
    public const float MaxHalfWidth = 7f;
    public const float WidthOverRadius = 1.2f;
    // How far the roof reaches past an end pillar's center, in pillar radii
    public const float EndOverhang = 0.7f;
    // The rugged top: two octaves of hashed value noise floored to whole blocks (a stepped, blocky top)
    public const float TopBumpCell = 6f;
    public const float TopBump = 3f;
    public const float TopDetailCell = 2.5f;
    public const float TopDetail = 1.5f;
    // The underside's blocky jitter and the slab's rounded rim (its top drops, its underside lifts toward the edge)
    public const float UndersideJitter = 1f;
    public const float UndersideCell = 5f;
    public const float RimDrop = 4f;
    public const float RimLift = 3f;
    // The section's width wobbles along the axis by this share
    public const float WidthWobble = 0.18f;
    // A roof column thinner than this has no roof cell (no one-cell rims)
    public const int MinRoofCells = 2;
    // Medium and larger arches may end in a spire leg: its pillar runs on past the roof top into a point
    public const float SpikeMinSize = 0.3f;
    public const float SpikeChance = 0.45f;
    public const float SpikeMinRise = 5f;
    public const float SpikeMaxRise = 14f;
    public const float SpikeTip = 1.3f;
    public const float SpikeTaper = 1.4f;

    // --- Where (MegaArchSites) ---
    // On water: every pillar and arch point holds water of one level, the pillars' floors MinDepth..MaxDepth under it
    public const int MinDepth = 1;
    public const int MaxDepth = 16;
    // On land: the ground under the roof spreads at most this much (more for a big arch) and stands this high over the sea
    public const float LandMinSpread = 7f;
    public const float LandMaxSpread = 14f;
    public const int LandMinAboveSea = 2;
    // The footprint is checked on a grid this many blocks apart
    public const float SampleStep = 4f;
    // The top stays this far under the terrain ceiling
    public const int CeilingClearance = 4;

    // The verdict cache
    public const int CacheCapacity = 512;
    public const int CacheGenerations = 4;
}
