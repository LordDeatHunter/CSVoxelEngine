using System;
using System.Numerics;

namespace VoxelEngine.WorldGen.Dens;

/// <summary>
/// One spider den (<see cref="SpiderDenSites"/>): the cell it was rolled in, its center, the oval cavern's radii, the
/// flat floor's height, the hash its decoration and cracks are drawn from and the cracks themselves (one node a block,
/// carved like worm tunnels). Every field is a pure function of the cell and the world seed.
/// </summary>
public sealed record DenSite(
    int CellX,
    int CellZ,
    int CenterX,
    int CenterY,
    int CenterZ,
    float RadiusX,
    float RadiusZ,
    float RadiusUp,
    int FloorY,
    ulong Hash,
    Worm[] Cracks)
{
    /// <summary>The cavern's center, at the middle of its center cell.</summary>
    public Vector3 Center => new(CenterX + 0.5f, CenterY + 0.5f, CenterZ + 0.5f);

    /// <summary>The cell the den's heart chest stands in: on the floor under the center.</summary>
    public (int X, int Y, int Z) Heart => (CenterX, FloorY, CenterZ);

    /// <summary>Whether world cell (x, y, z) lies inside the cavern (cracks not included): above the flat floor and inside
    /// the warped oval shell (<see cref="SpiderDenSites.ShellDistance"/> under 1).</summary>
    public bool Holds(int x, int y, int z) => y >= FloorY && SpiderDenSites.ShellDistance(this, x, y, z) < 1f;

    /// <summary>How far past its radii <see cref="Encloses"/> counts a point in.</summary>
    public const float EnclosingSlack = 1.15f;

    /// <summary>Whether a point lies within the cavern's bounding oval, generously (a spawn and broodmother check, not
    /// the carved shape): inside <paramref name="slack"/> times its radii, above its floor less one block.</summary>
    public bool Encloses(Vector3 point, float slack = EnclosingSlack)
    {
        if (point.Y < FloorY - 1f) return false;
        var dx = (point.X - Center.X) / (RadiusX * slack);
        var dz = (point.Z - Center.Z) / (RadiusZ * slack);
        var dy = (point.Y - Center.Y) / (Math.Max(RadiusUp, 1f) * slack);
        return dx * dx + dy * dy + dz * dz < 1f;
    }
}
