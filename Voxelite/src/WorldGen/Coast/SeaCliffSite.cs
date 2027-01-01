namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// One sea cliff site (<see cref="SeaCliffSites"/>): a point (<see cref="X"/>, <see cref="Z"/>) on the cliff coast's
/// face line, the unit direction straight inland (<see cref="DirX"/>, <see cref="DirZ"/>), the kind and its rolled
/// sizes. Every field is a pure function of the site cell and the seed. <see cref="Length"/> is the arch headland's,
/// the cave's or the passage's length, <see cref="HalfWidth"/> the headland's or the carve-in's half width,
/// <see cref="Radius"/> the cave chamber's or the clearing's, <see cref="Span"/> the arch opening's half span or the
/// carve-in's depth, <see cref="Height"/> the opening's height above the water (capped so <see cref="SeaCliffConfig.RoofMin"/>
/// of rock stays over it), <see cref="Side"/> a ±1 roll (the cave's bend, the carve-in's ledge wall) and
/// <see cref="Skylight"/> whether a cave has its shaft. <see cref="Reach"/> bounds everything the site touches around
/// its point.
/// </summary>
internal readonly record struct SeaCliffSite(
    SeaCliffSiteKind Kind,
    float X,
    float Z,
    float DirX,
    float DirZ,
    float Length,
    float HalfWidth,
    float Radius,
    float Span,
    float Height,
    float Side,
    bool Skylight,
    float Reach)
{
    /// <summary>Whether the cell holds a site.</summary>
    internal bool Exists => Kind != SeaCliffSiteKind.None;

    /// <summary>Blocks inland of the site's point (negative out to sea) of (x, z).</summary>
    internal float Along(float x, float z) => (x - X) * DirX + (z - Z) * DirZ;

    /// <summary>Blocks along the coast from the site's point of (x, z), positive to the inland direction's left.</summary>
    internal float Across(float x, float z) => (z - Z) * DirX - (x - X) * DirZ;

    /// <summary>The clearing's center of a <see cref="SeaCliffSiteKind.Through"/> site.</summary>
    internal float ClearingX => X + DirX * (Length + Radius);
    internal float ClearingZ => Z + DirZ * (Length + Radius);
}
