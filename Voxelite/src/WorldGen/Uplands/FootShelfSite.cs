using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// One foot shelf (<see cref="FootShelves"/>), or the empty default: its middle, its nominal radius and lobed outline, the
/// height of its flat top, and the heading and half angle of its boulder wall.
/// </summary>
internal readonly record struct FootShelfSite(bool Exists, float X, float Z, float Radius, float Reach, float Top,
    float WallAngle, float WallHalfAngle, LobedOutline Outline);

/// <summary>The shelf's surface at one column: the height it brings the land up to where it stands over it, and whether
/// the column is the wall's bare rock.</summary>
internal readonly record struct FootShelfColumn(bool Exists, float Height, bool Rock)
{
    /// <summary>Whether the shelf stands over land of <paramref name="height"/> here.</summary>
    internal bool Raises(float height) => Exists && Height > height;
}
