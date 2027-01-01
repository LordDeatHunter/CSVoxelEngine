using System;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>What stops a craggy range at a column, each 0..1 weight as <c>TerrainGenerator.LandHeightCore</c> read it.</summary>
internal readonly record struct CraggyClimate(float Ocean, float Desert, float Wetland, Biome Biome)
{
    /// <summary>The climate at (x, z), for a caller that has not read it yet.</summary>
    internal static CraggyClimate At(float x, float z)
    {
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        return new CraggyClimate(MathF.Max(ocean, BiomeClassifier.PreIslandOceanWeight(x, z)), desert,
            BiomeClassifier.WetlandWeight(x, z, ocean), biome);
    }
}

/// <summary>
/// What the craggy ranges do to one column (<see cref="CraggyRanges.Sample"/>): the absolute height the range lifts the
/// land toward, the share of that lift the column takes, and what the column is. The default is the identity.
/// <c>Hold</c> is how firmly the column keeps to that height where the land stands higher (only a trail cuts into the land).
/// </summary>
internal readonly record struct CraggyColumn(float Target, float Fade, CraggySurface Surface, bool OnLedge, bool Hollow,
    float Gate, float Hold = 0f)
{
    /// <summary>The highest the rock may stand here: 0 for the ordinary terrain ceiling, a trailed range's own otherwise.</summary>
    internal float OwnCeiling { get; init; }

    /// <summary>The row a trail (<see cref="RangeTrail"/>) has its floor at, or 0 off every trail; what the floor wears; and
    /// the top row of the space cut out over it under a roof, or 0 under the open sky.</summary>
    internal int TrailRow { get; init; }
    internal TrailFloor TrailFloor { get; init; }
    internal int RoofedTo { get; init; }

    /// <summary>Whether the column wears the alpine rock and turf (<c>WorldGen/Alps</c>), whatever its height.</summary>
    internal bool Alpine { get; init; }

    /// <summary>The terrain ceiling over the column.</summary>
    internal float Ceiling => MathF.Max(OwnCeiling, WorldGenerationConfig.DynamicReliefCeilingHeight);

    /// <summary>Whether a range stands over the column at all.</summary>
    internal bool Exists => Fade > 0f;

    /// <summary><paramref name="land"/> lifted toward the range's surface: never lowered but by a trail, and
    /// <paramref name="land"/> itself, bit for bit, where the fade is 0 or the land already stands higher.</summary>
    internal float Apply(float land) =>
        Fade > 0f && Target > land ? land + (Target - land) * MathF.Max(Fade, Hold)
        : Hold > 0f ? land + (Target - land) * Hold : land;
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

    /// <summary>The high meadows' turf, at any height (<see cref="Alps.AlpineTurf"/>).</summary>
    Turf,

    /// <summary>A bare pale streak worn into the turf.</summary>
    Pale,

    /// <summary>Loose stones: talus and the runs that feed it.</summary>
    Loose,
}

/// <summary>What a trail's own floor wears (<see cref="TrailPaving"/>).</summary>
internal enum TrailFloor : byte
{
    None,

    /// <summary>The trail itself: patches of cobble, gravel, stone and grass.</summary>
    Tread,

    /// <summary>Its edges, where the patches thin out into the rock.</summary>
    Fringe,

    /// <summary>The broken rim of rock on its drop side.</summary>
    Rim,

    /// <summary>No floor: the wall behind a carved stretch, which stays bare rock.</summary>
    Wall,
}
