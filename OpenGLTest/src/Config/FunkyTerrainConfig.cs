namespace VoxelEngine.Config;

/// <summary>
/// The funky terrain's knobs (<c>WorldGen/Funky/FunkyTerrain</c>): rare regions where the surface stops being a
/// clean heightmap and becomes 3D-density shaped, old-alpha style (arches, overhangs, carved spires, the odd
/// floating lump). A regional mask decides where; inside it a 3D noise, sampled on a coarse lattice and
/// interpolated, pushes solid above the heightmap and hollows it below.
/// </summary>
public static class FunkyTerrainConfig
{
    /// <summary>Master switch, a multiplier so the compiler never flags the dead branch (Dynamic worlds only either way).</summary>
    public const float Enabled = 1f;

    // --- Where: the regional mask ---

    /// <summary>Frequency of the regional mask noise: one patch is a few hundred blocks across.</summary>
    public const float MaskFrequency = 1f / 520f;

    /// <summary>Mask noise level a patch starts at on low land (plains): high, so plains rarely get one.</summary>
    public const float MaskThresholdLowland = 0.50f;

    /// <summary>Mask noise level a patch starts at on high land (hills, mountains): lower, so they get more and larger patches.</summary>
    public const float MaskThresholdHighland = 0.22f;

    /// <summary>Width of the mask noise ramp from no funk to full funk past the threshold.</summary>
    public const float MaskRamp = 0.14f;

    /// <summary>Height above sea level where the land counts as lowland (the lowland threshold applies at and below it).</summary>
    public const float LowlandHeight = 10f;

    /// <summary>Height above sea level where the land counts as highland (the highland threshold applies at and above it).</summary>
    public const float HighlandHeight = 60f;

    /// <summary>Blocks the band's lowest cell keeps above sea level, so a hollow never opens below the sea beside it.</summary>
    public const float SeaMargin = 4f;

    // --- How much: the density ---

    /// <summary>Blocks the noise can move the surface at full weight on high land, up or down from the lifted center.
    /// The band is twice this plus three cells and must fit the 128-bit column mask, so this stays at or under 62.</summary>
    public const float Reach = 56f;

    /// <summary>The reach at full weight on low land (at and below <see cref="LowlandHeight"/>).</summary>
    public const float LowlandReach = 34f;

    /// <summary>Share of the reach the density's zero level is lifted above the heightmap at least: funk builds up
    /// more than it digs (low land is lifted further, so its band stays clear of the sea).</summary>
    public const float Lift = 0.35f;

    /// <summary>How much faster the density falls above its center than below it (1 = symmetric): over 1 the noise
    /// lifts solid less far than it hollows, so floating lumps stay few and low.</summary>
    public const float UpperSteepness = 2.2f;

    /// <summary>Deepest soil under a funky column's exposed tops: thin caps over stone, so carved walls and spires read
    /// as rock under grass instead of dirt stacks.</summary>
    public const int MaxSoilDepth = 3;

    /// <summary>Lattice spacing of the shape noise across X and Z (the noise is interpolated in between, which gives
    /// the flat facets and straight walls the old terrain had).</summary>
    public const int LatticeXZ = 4;

    /// <summary>Lattice spacing of the shape noise in Y.</summary>
    public const int LatticeY = 8;

    /// <summary>Frequency of the main 3D shape noise.</summary>
    public const float ShapeFrequency = 1f / 56f;

    /// <summary>Octaves of the main 3D shape noise.</summary>
    public const int ShapeOctaves = 2;

    /// <summary>Scale of Y in the shape noise: under 1 stretches features vertically (walls, spires).</summary>
    public const float ShapeVerticalScale = 1.6f;

    /// <summary>Gain on the blended shape noise before it is clamped to -1..1: fractal noise rarely leaves -0.5..0.5,
    /// so this spreads it over the reach (the clamp flattens only the rare extremes).</summary>
    public const float ShapeGain = 1.5f;

    /// <summary>Frequency of the selector noise that picks between the two shape noises, the old terrain's trick for shelves and cliffs.</summary>
    public const float SelectorFrequency = 1f / 70f;

    /// <summary>Gain of the selector noise before it is clamped to 0..1: higher makes sharper switches (cliffs).</summary>
    public const float SelectorGain = 4f;

    /// <summary>Frequency of the second, rougher 3D shape noise the selector blends in.</summary>
    public const float RoughFrequency = 1f / 30f;

    /// <summary>Scale of Y in the rough noise.</summary>
    public const float RoughVerticalScale = 0.5f;

    // --- Spires: sheer shafts on the crests of a 2D noise ---

    /// <summary>Frequency of the spire noise: its crests are a few blocks across.</summary>
    public const float SpireFrequency = 1f / 20f;

    /// <summary>Spire noise level a shaft starts at (single-octave noise rarely passes it, so shafts are few).</summary>
    public const float SpireStart = 0.62f;

    /// <summary>Spire noise level a shaft reaches its full lift at.</summary>
    public const float SpireEnd = 0.82f;

    /// <summary>Density a full spire adds at full weight; it stands a shaft SpireLift / UpperSteepness blocks over the
    /// surface around it. Reach + (Reach + SpireLift) / UpperSteepness + 3 must stay under 128.</summary>
    public const float SpireLift = 44f;
}
