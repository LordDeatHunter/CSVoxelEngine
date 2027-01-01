namespace VoxelEngine.Config;

/// <summary>
/// The funky terrain's knobs (<c>WorldGen/Funky/FunkyTerrain</c>): rare regions where the surface stops being a
/// clean heightmap and becomes 3D-density shaped, old-alpha style (shelves, arches, stem overhangs, the odd
/// big floating chunk). A regional mask decides where; inside it a 3D noise, sampled on a coarse lattice and
/// interpolated, pushes solid above the heightmap and hollows it below.
/// </summary>
public static class FunkyTerrainConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch (Dynamic worlds only either way).</summary>
    public static readonly float Enabled = WorldgenSwitches.Share("FunkyTerrain");

    // --- Where: the regional mask ---

    /// <summary>Frequency of the regional mask noise: one patch is a few hundred blocks across.</summary>
    public const float MaskFrequency = 1f / 520f;

    /// <summary>Mask noise level a patch starts at on low land (plains): high, so plains rarely get one.</summary>
    public const float MaskThresholdLowland = 0.52f;

    /// <summary>Mask noise level a patch starts at on high land (hills, mountains): lower, so they get more and larger patches.</summary>
    public const float MaskThresholdHighland = 0.28f;

    /// <summary>Width of the mask noise ramp from no funk to full funk past the threshold.</summary>
    public const float MaskRamp = 0.14f;

    /// <summary>Height above sea level where the land counts as lowland (the lowland threshold applies at and below it).</summary>
    public const float LowlandHeight = 10f;

    /// <summary>Height above sea level where the land counts as highland (the highland threshold applies at and above it).</summary>
    public const float HighlandHeight = 60f;

    /// <summary>Blocks the band's lowest cell keeps above sea level, so a hollow never opens below the sea beside it.</summary>
    public const float SeaMargin = 4f;

    // --- How much: the density ---

    /// <summary>Blocks the noise can lift the density at full weight on high land: it raises solid at most
    /// Reach / UpperSteepness over the lifted center and hollows at most Reach / LowerSteepness under it, which
    /// together (plus three cells) must fit the 128-bit column mask.</summary>
    public const float Reach = 40f;

    /// <summary>The reach at full weight on low land (at and below <see cref="LowlandHeight"/>).</summary>
    public const float LowlandReach = 22f;

    /// <summary>Share of the reach the density's zero level is lifted above the heightmap at least: funk builds up
    /// more than it digs (low land is lifted further, so its band stays clear of the sea).</summary>
    public const float Lift = 0.25f;

    /// <summary>How fast the density falls per block above its center: over 1 the noise lifts solid less far than
    /// the reach, so raised masses stay shelves and crowns near the surface rather than towers.</summary>
    public const float UpperSteepness = 1.6f;

    /// <summary>How fast the density rises per block below its center: over 1 the ground under the surface is
    /// biased solid, so the noise opens alcoves and walk-under gaps near the top instead of riddling the hill.</summary>
    public const float LowerSteepness = 1.4f;

    /// <summary>Smallest floating mass (cells joined to nothing grounded in its chunk column) that is kept; smaller
    /// ones are dropped (<c>FunkyCleanup</c>), so only big floating chunks survive.</summary>
    public const int MinFloatingCells = 90;

    /// <summary>Deepest an alcove reaches, in air steps from open sky: farther hollows are filled (<c>FunkyCleanup</c>),
    /// so every hollow keeps a skylight of at least 15 minus this and none renders pitch black.</summary>
    public const int MaxAlcoveDepth = 5;

    /// <summary>Deepest soil under a funky column's exposed tops: thin caps over stone, so carved walls read as rock
    /// under grass instead of dirt stacks.</summary>
    public const int MaxSoilDepth = 3;

    /// <summary>Bottom cells of an overhang laid as rock whatever their cover: the soil cap of a shelf sits on stone
    /// and its underside shows stone.</summary>
    public const int UndersideRock = 1;

    /// <summary>Share of overhang underside cells that hang a stone drip (<c>FunkyDrips</c>).</summary>
    public const float DripChance = 0.1f;

    /// <summary>Longest drip, in cells.</summary>
    public const int DripMaxLength = 3;

    /// <summary>Air cells a drip always leaves under it, so it never closes a walk-under gap.</summary>
    public const int DripHeadroom = 3;

    /// <summary>Lattice spacing of the shape noise across X and Z (the noise is interpolated in between, which gives
    /// the flat facets and straight walls the old terrain had).</summary>
    public const int LatticeXZ = 4;

    /// <summary>Lattice spacing of the shape noise in Y.</summary>
    public const int LatticeY = 8;

    /// <summary>Frequency of the 3D shape noise: low, so every feature is tens of blocks across.</summary>
    public const float ShapeFrequency = 1f / 44f;

    /// <summary>Octaves of the 3D shape noise.</summary>
    public const int ShapeOctaves = 2;

    /// <summary>Scale of Y in the shape noise: over 1 squashes features vertically into shelves and slabs.</summary>
    public const float ShapeVerticalScale = 2.2f;

    /// <summary>Gain on the shape noise before it is clamped to -1..1: fractal noise rarely leaves -0.5..0.5, so this
    /// spreads it over the reach (the clamp flattens only the rare extremes).</summary>
    public const float ShapeGain = 1.6f;
}
