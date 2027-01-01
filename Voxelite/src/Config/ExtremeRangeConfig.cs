namespace VoxelEngine.Config;

/// <summary>
/// The extreme ranges' knobs (<c>WorldGen/Ranges/ExtremeRanges</c>, Dynamic worlds only): rare, elongated chains of
/// sheer, jagged summits that rise out of the surrounding land within a short distance. A low-frequency region
/// noise decides where a range may stand, a warped ridged spine noise draws its line, a ridged crest field cuts its
/// summits and saddles, and a jittered terrace breaks the faces into many-block steps. Changing a frequency, a
/// threshold or a seed offset re-lays every range of an existing seed.
/// </summary>
public static class ExtremeRangeConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch.</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("ExtremeRange");

    // --- Seed offsets (audited unused; 225 is SulfurDeposits', 226-229 are left to the BIOMEGEN free list) ---
    public const int RegionSeedOffset = 271;
    public const int SpineSeedOffset = 272;
    public const int SpineWarpSeedOffset = 273;
    public const int CrestSeedOffset = 274;
    public const int CragSeedOffset = 275;
    public const int SummitSeedOffset = 276;

    // --- Where: the region a range may stand in ---

    /// <summary>Frequency of the region noise: one region is a few thousand blocks across.</summary>
    public const float RegionFrequency = 1f / 5200f;

    /// <summary>Region noise level a range begins to rise at; high, so most of the world has none.</summary>
    public const float RegionStart = 0.5f;

    /// <summary>Region noise level from which the range stands at full height (its ends taper across the ramp).</summary>
    public const float RegionEnd = 0.62f;

    // --- The line: a warped ridged spine ---

    /// <summary>Frequency of the spine noise; its zero lines are the range lines.</summary>
    public const float SpineFrequency = 1f / 3200f;

    /// <summary>Frequency and amplitude (blocks) of the warp that makes a range line wander instead of arc.</summary>
    public const float SpineWarpFrequency = 1f / 1800f;
    public const float SpineWarpAmplitude = 420f;

    /// <summary>Ridge value (1 - |spine|) where a range's foot begins; lower is a wider range.</summary>
    public const float SpineStart = 0.62f;

    /// <summary>Ridge span over which the flank wall climbs from the foot to the shoulder. Small, so the range
    /// rises out of the land within a few dozen blocks instead of easing in across a long apron.</summary>
    public const float WallWidth = 0.04f;

    /// <summary>The share of the crest height the range stands at just inside its wall; the rest of the climb
    /// is a dome toward the crest line (ridge 1), so the middle of a range is its highest ground.</summary>
    public const float ShoulderShare = 0.55f;

    // --- The summits: a ridged crest field ---

    /// <summary>Frequency of the broad crest field: one summit and its saddles every few hundred blocks.</summary>
    public const float CrestFrequency = 1f / 240f;

    /// <summary>Frequency of the fine crag field that splits a summit into several sharp horns.</summary>
    public const float CragFrequency = 1f / 130f;

    /// <summary>Share of the crest height the crag field carries (the rest is the broad crest).</summary>
    public const float CragShare = 0.25f;

    /// <summary>Exponent on each ridged field: higher is sharper horns over wider saddles.</summary>
    public const float CrestSharpness = 2.2f;

    /// <summary>The share of the full rise a deep saddle keeps, so a range stays one chain between its peaks.</summary>
    public const float SaddleFloor = 0.6f;

    // --- How high: absolute summits under the terrain ceiling ---

    /// <summary>The highest a summit reaches in a humid, temperate or cold range: above the snow line, below the
    /// Dynamic terrain ceiling (<see cref="WorldGenerationConfig.DynamicReliefCeilingHeight"/>).</summary>
    public const float WetSummit = 180f;

    /// <summary>The highest a summit reaches in a fully arid range: low enough that its banded red rock keeps at
    /// most a dusting of snow on its very top.</summary>
    public const float AridSummit = 142f;

    /// <summary>Frequency of the noise that lowers whole stretches of a range, so ranges differ in height.</summary>
    public const float SummitFrequency = 1f / 1400f;

    /// <summary>Blocks the summit noise can take off a stretch of range at its lowest.</summary>
    public const float SummitVariation = 34f;

    // --- Faces: terraced steps ---

    /// <summary>Height of one face step (blocks): a ledge and a sheer riser.</summary>
    public const float StepHeight = 9f;

    /// <summary>Share of each step that is ledge before the riser climbs; the riser is the rest.</summary>
    public const float StepRiserStart = 0.45f;

    /// <summary>Blocks the crest field shifts the step levels by, so a ledge is never a clean contour line.</summary>
    public const float StepJitter = 4f;

    /// <summary>Profile over which the steps fade in from the foot, so the foot meets the land without a seam.</summary>
    public const float StepFadeProfile = 0.12f;

    // --- Materials ---

    /// <summary>Profile above which a column is bare rock (no soil, no trees); the strata band its faces and the
    /// snow rules cap it by altitude.</summary>
    public const float BareProfile = 0.05f;

    /// <summary>Profile band of the foot's scree: loose gravel patches on the gentler ground at the base.</summary>
    public const float ScreeProfileStart = 0.05f;
    public const float ScreeProfileEnd = 0.2f;
}
