namespace VoxelEngine.WorldGen.Ranges;

/// <summary>What stops a craggy range at a column, each 0..1 weight as <c>TerrainGenerator.LandHeightCore</c> read it.</summary>
internal readonly record struct CraggyClimate(float Ocean, float Desert, float Wetland, Biome Biome);

/// <summary>
/// What the craggy ranges do to one column (<see cref="CraggyRanges.Sample"/>): the absolute height the range lifts the
/// land toward, the share of that lift the column takes, and what the column is. The default is the identity.
/// </summary>
internal readonly record struct CraggyColumn(float Target, float Fade, CraggySurface Surface, bool OnLedge, bool Hollow,
    float Gate)
{
    /// <summary>Whether a range stands over the column at all.</summary>
    internal bool Exists => Fade > 0f;

    /// <summary><paramref name="land"/> lifted toward the range's surface: never lowered, and <paramref name="land"/>
    /// itself, bit for bit, where the fade is 0 or the land already stands higher.</summary>
    internal float Apply(float land) =>
        Fade > 0f && Target > land ? land + (Target - land) * Fade : land;
}

/// <summary>What a craggy range's column wears.</summary>
internal enum CraggySurface : byte
{
    /// <summary>The biome's own ground by its own rules (off the body, on its foot).</summary>
    Land,

    /// <summary>Soil and the biome's ground, kept past the rock line: a ledge, the shoulder, the gentle slopes.</summary>
    Green,

    /// <summary>Bare rock: a wall, a rib, a stony stretch of ledge.</summary>
    Bare,
}
