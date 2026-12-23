namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the rock monoliths (<c>WorldGen/Monoliths/</c>, Dynamic worlds only), after the Wuyi mountains: rare
/// groups of one to three massive freestanding rock towers, fins and domes 14-40 blocks across and 35-90 high over the
/// land round them, with sheer ribbed faces, a rounded shoulder and a wooded crown, rising out of forest, steppe,
/// savanna, jungle and taiga. The big cousins of the anomalies' skinny pillars.
/// </summary>
public static class MonolithConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("Monolith");

    // --- Sites (MonolithSites): one candidate per CellBlocks cell, rolled with Chance ---
    public const int CellBlocks = 384;
    public const float Chance = 0.7f;
    // A candidate's center is kept CellMargin off its cell's edges, so two groups never crowd each other
    public const int CellMargin = 96;
    // A group's spot is tried at the center and then at up to SpotTries - 1 more spots of the cell
    public const int SpotTries = 3;
    // No group within this many blocks of the origin spawn
    public const int SpawnClearRadius = 448;
    // A group's box keeps this many blocks clear of every spire cluster's and mega arch's box, and out of the funky
    // terrain's patches (sampled every FunkySampleBlocks); the worldgen anomalies keep the same gap from a group
    public const int LandmarkGap = 48;
    public const int FunkySampleBlocks = 12;
    // The footprint is checked for water, ravines and the biome every SampleStep blocks
    public const int SampleStep = 3;
    // The land under a monolith's footprint may spread this much; its lowest point stands this high over the sea
    public const float MaxGroundSpread = 14f;
    public const int MinGroundAboveSea = 4;
    // The crown stays this far under the terrain ceiling; a monolith is cut down to fit, or dropped under
    // MinHeightShare of its rolled height
    public const int CeilingClearance = 6;
    public const float MinHeightShare = 0.7f;
    // And at most this far over the mountain rock line, so the altitude's snow never settles on a crown
    public const int MaxCrownOverRockLine = 14;
    // A band holds 128 cells over its column's ground; a crown keeps this many under it
    public const int BandRoom = 118;

    // --- Group: one main monolith and up to two lesser ones beside it ---
    public const float SecondChance = 0.7f;
    public const float ThirdChance = 0.25f;
    // A lesser one's size against the main one's, and the open ground between their outlines (negative: they merge
    // at the foot into one massif)
    public const float SatelliteMinScale = 0.6f;
    public const float SatelliteMaxScale = 0.85f;
    public const float SatelliteMinGap = -3f;
    public const float SatelliteMaxGap = 10f;

    // --- Forms (Monolith): the half-width across the short axis, the height over the highest ground round the foot ---
    // Tower: a sheer stack 1.5 to 3 times as tall as wide, a tight rounded shoulder
    public const float TowerMinRadius = 8f;
    public const float TowerMaxRadius = 14f;
    public const float TowerMinStretch = 1.05f;
    public const float TowerMaxStretch = 1.5f;
    public const float TowerMinAspect = 1.8f;
    public const float TowerMaxAspect = 3.2f;
    public const float TowerShoulderShare = 0.45f;
    // Fin: a slab much longer than wide, standing on edge
    public const float FinMinRadius = 7f;
    public const float FinMaxRadius = 11f;
    public const float FinMinStretch = 1.8f;
    public const float FinMaxStretch = 2.5f;
    public const float FinMinAspect = 2f;
    public const float FinMaxAspect = 3.5f;
    public const float FinShoulderShare = 0.6f;
    // Dome: squat, about as tall as wide, its shoulder rounding a third of its height
    public const float DomeMinRadius = 12f;
    public const float DomeMaxRadius = 20f;
    public const float DomeMinStretch = 1.1f;
    public const float DomeMaxStretch = 1.6f;
    public const float DomeMinAspect = 1f;
    public const float DomeMaxAspect = 1.5f;
    public const float DomeShoulderShare = 0.35f;
    // The roll's share of each form for a group's main monolith (the rest are domes)
    public const float TowerShare = 0.45f;
    public const float FinShare = 0.25f;
    // Every monolith's height over its foot's highest ground, whatever its aspect rolls
    public const int MinHeight = 40;
    public const int MaxHeight = 90;

    // --- Sculpting ---
    // The low lobes of the outline (a share of the radius), so no section is an ellipse
    public const float Lobing = 0.16f;
    // The widest the body bulges at mid height (a share of the radius) and the most its crown leans off its foot
    public const float MaxBulge = 0.1f;
    public const float MaxLean = 5f;
    // Vertical ribs (blocks in and out) and the clefts cut down the faces
    public const float RibDepth = 0.9f;
    public const int MinClefts = 2;
    public const int MaxClefts = 5;
    public const float CleftMinDepth = 2f;
    public const float CleftMaxDepth = 5f;
    public const float CleftHalfWidth = 1.6f;
    // Ledges: each steps the face above it back on one side, so green collects on the step
    public const int MaxLedges = 3;
    public const float LedgeMinSetback = 1.5f;
    public const float LedgeMaxSetback = 3f;
    // Bedding: every BedBlocks of height the face shifts in or out by up to BedJitter
    public const int BedBlocks = 3;
    public const float BedJitter = 0.15f;
    // Talus: a rubble skirt round the foot SkirtWidth out at the ground, fading over SkirtHeight
    public const float SkirtMinWidth = 2.5f;
    public const float SkirtMaxWidth = 5f;
    public const float SkirtHeight = 7f;
    // Boulders scattered round the foot, out to BoulderReach blocks past the outline
    public const int MinBoulders = 4;
    public const int MaxBoulders = 9;
    public const float BoulderMinRadius = 1.2f;
    public const float BoulderMaxRadius = 2.6f;
    public const float BoulderReach = 9f;

    // --- Cache ---
    public const int CacheCapacity = 256;
    public const int CacheGenerations = 4;
}
