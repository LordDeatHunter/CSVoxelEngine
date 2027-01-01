using System.Numerics;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Outposts;

/// <summary>
/// One abandoned outpost: the cell that rolled it, the center cell and radii of its carved hall (a warped oval cut
/// flat at <see cref="FloorY"/>), the hash its dressing is drawn from, its huts, its galleries and the worm cracks
/// leaving its wall between them into the caves round it, and where it rolled to lead (<see cref="Lead"/>). Every field is a pure function of the cell, the world seed and
/// the terrain around it.
/// </summary>
public sealed record OutpostSite(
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
    OutpostHut[] Huts,
    OutpostGallery[] Galleries,
    Worm[] Cracks,
    OutpostLead Lead = OutpostLead.None)
{
    internal const int WarpSalt = 0x0B57;

    /// <summary>The hall's center, at the middle of its center cell.</summary>
    public Vector3 Center => new(CenterX + 0.5f, CenterY + 0.5f, CenterZ + 0.5f);

    /// <summary>How far world cell (x, y, z) lies through the hall's shell: under 1 inside it.</summary>
    public float ShellDistance(int x, int y, int z) =>
        WarpedOval.Distance(Center, RadiusX, RadiusUp, RadiusZ, x, y, z, OutpostConfig.WarpSpacing,
            OutpostConfig.WarpAmplitude, WarpSalt);

    /// <summary>Whether world cell (x, y, z) lies inside the hall: at or above its flat floor and inside the shell.</summary>
    public bool Holds(int x, int y, int z) => y >= FloorY && ShellDistance(x, y, z) < 1f;
}
