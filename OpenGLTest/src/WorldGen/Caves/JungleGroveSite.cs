using System.Numerics;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// One jungle grove: the cell that rolled it, the center cell and radii of its cavern (a warped oval cut flat at
/// <see cref="FloorY"/>, the first open row), its pond and the hash its dressing is drawn from. Every field is a pure
/// function of the cell and the world seed.
/// </summary>
public sealed record JungleGroveSite(
    int CellX,
    int CellZ,
    int CenterX,
    int CenterY,
    int CenterZ,
    float RadiusX,
    float RadiusZ,
    float RadiusUp,
    int FloorY,
    int PondX,
    int PondZ,
    int PondRadius,
    ulong Hash)
{
    internal const int WarpSalt = 0x6A0E;

    /// <summary>The cavern's center, at the middle of its center cell.</summary>
    public Vector3 Center => new(CenterX + 0.5f, CenterY + 0.5f, CenterZ + 0.5f);

    /// <summary>How far world cell (x, y, z) lies through the cavern's shell: under 1 inside it.</summary>
    public float ShellDistance(int x, int y, int z) =>
        WarpedOval.Distance(Center, RadiusX, RadiusUp, RadiusZ, x, y, z, JungleGroveConfig.WarpSpacing,
            JungleGroveConfig.WarpAmplitude, WarpSalt);

    /// <summary>Whether world cell (x, y, z) is the cavern's open space: at or above its floor row and inside the shell.</summary>
    public bool Holds(int x, int y, int z) => y >= FloorY && ShellDistance(x, y, z) < 1f;

    /// <summary>Whether column (x, z) lies in the pond.</summary>
    public bool InPond(int x, int z)
    {
        int dx = x - PondX, dz = z - PondZ;
        return dx * dx + dz * dz <= PondRadius * PondRadius;
    }
}
