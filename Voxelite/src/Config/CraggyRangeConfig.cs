namespace VoxelEngine.Config;

/// <summary>
/// The craggy ranges' knobs (<c>WorldGen/Ranges/CraggyRanges</c>, Dynamic worlds only): the common, large, irregular
/// mountains of every non-desert land biome. Each is a bent, elongated body with an uneven skyline, two broken walls and
/// a wooded shoulder between them, climbed by slanting ledge paths with hollows cut into the rock under them. Changing a
/// cell size, a seed offset or a shape number re-lays every craggy range of an existing seed.
/// </summary>
public static class CraggyRangeConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("CraggyRange");

    // --- Seed offsets and salts (audited unused) ---
    public const int WarpSeedOffset = 631;
    public const int FormSeedOffset = 632;
    public const int RibSeedOffset = 633;
    public const int LedgeSeedOffset = 634;
    /// <summary>The candidate hash salt ("CRAG").</summary>
    public const int Salt = 0x43524147;

    // --- Where ---

    /// <summary>Side of a candidate cell (blocks): at most one range per cell, its center anywhere inside.</summary>
    public const int CellBlocks = 640;
    /// <summary>Chance a cell tries for a range, and how many spots and headings it tries before giving up.</summary>
    public const float Chance = 0.82f;
    public const int SpotTries = 24;
    /// <summary>Blocks kept clear between a range's body and a rock tower's outline (measured from the crest).</summary>
    public const float TowerGap = 12f;

    /// <summary>River ridge values (<c>WaterBodies.RiverClearance</c>): under the first a range gives way to the river's
    /// channel and banks, past the second it stands whole.</summary>
    public const float RiverNearRidge = 0.13f;
    public const float RiverFarRidge = 0.3f;

    // --- The body ---

    /// <summary>Half the length of the crest line (blocks), without the round ends.</summary>
    public const float MinHalfLength = 120f;
    public const float MaxHalfLength = 270f;
    /// <summary>Mean half width from the crest line to the foot, and how far it swells and narrows along the range.</summary>
    public const float MinWidth = 100f;
    public const float MaxWidth = 142f;
    public const float WidthVariation = 0.24f;
    /// <summary>How far (blocks) the crest line bends off its straight axis.</summary>
    public const float MaxBend = 46f;
    /// <summary>Domain warp of the body's outline (blocks): a broad bulge and a finer raggedness.</summary>
    public const float WarpBlocks = 26f;
    public const float WarpFrequency = 1f / 150f;

    /// <summary>The main summit's rise over the base land, and the lowest saddle's share of it.</summary>
    public const float MinHeight = 104f;
    public const float MaxHeight = 158f;
    public const float SaddleShare = 0.56f;
    /// <summary>A range the terrain ceiling squashes below this rise is refused.</summary>
    public const float MinClampedHeight = 80f;
    public const float CeilingMargin = 8f;

    /// <summary>The rise (blocks) over which the foot eases from the land's own surface to the range's.</summary>
    public const float FootFadeRise = 12f;

    // --- The cross section: shares of the way up the flank (0 foot, 1 crest) and of the rise ---
    public const float ApronEnd = 0.24f;
    public const float ApronRise = 0.13f;
    public const float WallEnd = 0.44f;
    public const float WallRise = 0.55f;
    public const float ShoulderEnd = 0.68f;
    public const float ShoulderRise = 0.69f;
    public const float CrestWallEnd = 0.84f;
    public const float CrestWallRise = 0.96f;
    /// <summary>How far the form noise moves the walls up and down the flank, and how much of them it can melt into an
    /// even slope, so no two stretches of a flank are alike.</summary>
    public const float WallShift = 0.075f;
    public const float MaxEvenShare = 0.35f;
    public const float FormFrequency = 1f / 130f;

    // --- Ribs: buttresses and gullies down the steep faces ---

    /// <summary>How far (blocks) a rib stands out of the face, and the ribs' frequency along the face.</summary>
    public const float RibBlocks = 4.2f;
    public const float RibFrequency = 1f / 15f;

    // --- Ledge paths ---

    /// <summary>Ledges on one range, the climb of one (blocks per block along the crest) and its wander.</summary>
    public const int MinLedges = 4;
    public const int MaxLedges = 6;
    public const float MinLedgeGrade = 0.07f;
    public const float MaxLedgeGrade = 0.2f;
    public const float LedgeWander = 3f;
    public const float LedgeWanderFrequency = 1f / 95f;
    /// <summary>Lowest rise a ledge runs at, and its highest as a share of the main summit.</summary>
    public const float LedgeMinRise = 13f;
    public const float LedgeMaxShare = 0.9f;
    /// <summary>A ledge's width (blocks) across the slope.</summary>
    public const float LedgeMinWidth = 3.5f;
    public const float LedgeMaxWidth = 7f;
    /// <summary>The noise along the face that ends a ledge: lower levels leave longer paths.</summary>
    public const float LedgeRunFrequency = 1f / 120f;
    public const float LedgeRunStart = -0.42f;
    public const float LedgeRunEnd = -0.18f;

    // --- Hollows under the ledges ---

    /// <summary>Mean width of a hollow along the face (blocks), and the chance a stretch has one.</summary>
    public const float HollowPeriod = 34f;
    public const float HollowChance = 0.72f;
    /// <summary>How deep into the rock and how tall a hollow is, and the rock left over it as the ledge's lip.</summary>
    public const float HollowMinDepth = 8f;
    public const float HollowMaxDepth = 17f;
    public const float HollowMinHeight = 14f;
    public const float HollowMaxHeight = 34f;
    public const float HollowMinRoof = 3f;
    public const float HollowMaxRoof = 5f;
    /// <summary>How much lower the roof hangs at a hollow's sides than in its middle: an arch between two ribs.</summary>
    public const float HollowArchDrop = 9f;
    /// <summary>The least height a hollow squeezed by the ledge under it may keep.</summary>
    public const float HollowLeastHeight = 6f;
    /// <summary>Slope of the face a hollow needs: a gentle slope has no wall to cut into.</summary>
    public const float HollowMinSlope = 0.9f;

    // --- Surface ---

    /// <summary>Slope (blocks per block) past which the flank is bare rock, moved either way by the form noise.</summary>
    public const float BareSlope = 0.82f;
    public const float BareSlopeVariation = 0.22f;
    /// <summary>Height over which even the gentle ground is bare: well past the ordinary rock line, so the shoulders and
    /// ledges stay green.</summary>
    public const int GreenTopHeight = 142;
    /// <summary>Soil (blocks) on the shoulders and ledges, and how much higher than elsewhere trees grow on them.</summary>
    public const int GreenSoil = 2;
    public const int TreeLineLift = 46;

    /// <summary>The rock salt noise's threshold on a range, over the ordinary <c>RockSaltThreshold</c>: a whole mountain of
    /// bare rock at the ordinary one would be speckled with salt.</summary>
    public const float RockSaltThreshold = 0.8f;

    // --- Cache ---
    public const int CacheCapacity = 1024;
    public const int CacheGenerations = 4;
}
