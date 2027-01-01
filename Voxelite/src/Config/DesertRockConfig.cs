namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the desert rock formations (<c>WorldGen/DesertRocks/</c>, Dynamic worlds only): buttes on layered bases,
/// slender and massive freestanding arches, banded wave rock and cave rocks (a walk-through tunnel or a deep grotto),
/// scattered over the open desert. One candidate per <see cref="CellBlocks"/> cell; the hash picks the kind.
/// </summary>
public static class DesertRockConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("DesertRock");

    // --- Sites: one candidate per CellBlocks cell, rolled with Chance, kept CellMargin off the cell's edges ---
    public const int CellBlocks = 160;
    public const float Chance = 0.8f;
    public const int CellMargin = 34;
    // The kind's form is tried at the cell's center and at up to this many spots of it in all
    public const int SpotTries = 6;
    // A center (and every form's own spot) needs at least this much desert weight
    public const float MinDesertWeight = 0.9f;
    // No formation reaches within this many blocks of the origin
    public const int SpawnClearRadius = 288;
    // Every formation tops out at least this far under the terrain ceiling
    public const int CeilingClearance = 6;
    // A site's box stays this many blocks clear of every worldgen anomaly's box, and this far round an oasis
    public const int AnomalyGap = 20;
    public const int OasisGap = 28;
    // The ground under one form may spread at most this much (its foot reaches down to the lowest of it)
    public const float MaxGroundSpread = 9f;
    public const int CacheCapacity = 512;
    public const int CacheGenerations = 4;

    // --- Kind weights ---
    public const float ButteWeight = 3f;
    public const float SlenderArchWeight = 2f;
    public const float GreatArchWeight = 1.6f;
    public const float WaveRockWeight = 2f;
    public const float CaveRockWeight = 2f;

    // --- Buttes: a wide, low base of stepped strata under a sheer, round-shouldered tower; now and then a smaller
    // butte or a hoodoo spire beside it and an alcove eroded into the base ---
    public const float ButteMinBaseRadius = 9f;
    public const float ButteMaxBaseRadius = 17f;
    public const float ButteMinBaseHeight = 5f;
    public const float ButteMaxBaseHeight = 11f;
    public const float ButteMinTowerShare = 0.45f;
    public const float ButteMaxTowerShare = 0.68f;
    public const float ButteMinTowerHeight = 16f;
    public const float ButteMaxTowerHeight = 40f;
    public const float ButteSatelliteSpread = 30f;
    public const float ButteAlcoveChance = 0.35f;

    // --- Arches: an elliptical rib from foot to foot, thick at the feet, thinner over the crown, lumpy by strata ---
    public const float SlenderMinHalfSpan = 6f;
    public const float SlenderMaxHalfSpan = 11f;
    public const float SlenderMinRise = 13f;
    public const float SlenderMaxRise = 24f;
    public const float GreatMinHalfSpan = 7f;
    public const float GreatMaxHalfSpan = 11f;
    public const float GreatMinRise = 18f;
    public const float GreatMaxRise = 30f;
    // Above the ground under the middle of the span, the opening stays clear this high at least
    public const int ArchMinOpening = 7;

    // --- Wave rock: a field of smooth, rounded swells cut by a winding trough, banded thin ---
    public const float WaveMinHalfLength = 16f;
    public const float WaveMaxHalfLength = 28f;
    public const float WaveMinHeight = 6f;
    public const float WaveMaxHeight = 15f;

    // --- Cave rocks: a domed, layered rock with a walk-through tunnel and alcoves, or a deep grotto ---
    public const float CaveMinRadius = 10f;
    public const float CaveMaxRadius = 16f;
    public const float CaveMinHeight = 12f;
    public const float CaveMaxHeight = 22f;
    // The air every hollow keeps clear over its floor, and the rock it leaves over its roof
    public const int HollowMinHeadroom = 3;
    public const int HollowMinRoof = 3;
    // The cleanup fills air more than this many steps from the open sky (a sealed pocket between two forms), so every
    // hollow, whose deepest cell lies well within it, stays open
    public const int OpenAirDepth = 40;

    // --- Strata: the paint of the formations' rock ---
    // Layered rock: bands of LayerBlocks warped by LayerWarpBlocks over LayerWarpSpacing; the warm or pale palette by a
    // region field over RegionSpacing
    public const int LayerBlocks = 2;
    public const float LayerWarpBlocks = 3f;
    public const float LayerWarpSpacing = 48f;
    public const float RegionSpacing = 640f;
    // Wave rock: thin bands swept by a strong two-octave warp
    public const float WaveWarpBlocks = 16f;
    public const float WaveWarpSpacing = 34f;
    public const float WaveDetailBlocks = 1.5f;
    public const float WaveDetailSpacing = 11f;
    // Sand drifts onto the exposed foot of a formation this many cells over its column's ground
    public const int SandDrift = 1;
}
