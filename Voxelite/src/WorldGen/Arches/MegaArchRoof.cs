namespace VoxelEngine.WorldGen.Arches;

/// <summary>
/// A mega arch's roof slab proportions, rolled per site from its size and top style (<see cref="MegaArchLayout"/>):
/// its half-width across the axis, its thickness over a crown, the dome over the middle, the bump noise's scale, how
/// far the top drops (<see cref="RimDrop"/>) and the underside lifts (<see cref="RimLift"/>) toward the rounded rim,
/// and how far the top drops toward the sides in proportion to the distance off the center line (<see cref="Taper"/>,
/// sides that lean inward).
/// </summary>
internal readonly record struct MegaArchRoof(MegaArchTop Style, float HalfWidth, float Thickness, float Dome,
    float Bump, float RimDrop, float RimLift, float Taper);
