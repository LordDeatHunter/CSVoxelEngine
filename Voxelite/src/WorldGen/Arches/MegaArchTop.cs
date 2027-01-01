namespace VoxelEngine.WorldGen.Arches;

/// <summary>A mega arch's top profile, rolled per site (<see cref="MegaArchLayout"/>).</summary>
internal enum MegaArchTop : byte
{
    /// <summary>A gentle dome under two bump noises, rounded at the rim.</summary>
    Rugged,

    /// <summary>A nearly level deck with a low, stepped top and a crisp edge.</summary>
    Flat,

    /// <summary>A high dome over the middle that falls steeply toward the rim.</summary>
    Domed,

    /// <summary>A wide, thin-lipped deck cantilevered past slimmer legs: its underside lifts toward the rim.</summary>
    Overhang,

    /// <summary>Sides that lean inward toward a narrower top, like a ridge.</summary>
    Tapered,
}
