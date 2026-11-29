using System;
using System.Numerics;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// One jungle grove: the cell that rolled it, the center cell and radii of its cavern (a warped oval cut flat at
/// <see cref="FloorY"/>, the first open row), its pond, the hash its dressing is drawn from and its way in, a ramp
/// winding down round a vertical axis at (<see cref="RampX"/>, <see cref="RampZ"/>) from the ground's top
/// (<see cref="RampTop"/>, <see cref="int.MinValue"/> for a grove with none) to its floor. Every field is a pure function
/// of the cell and the world seed.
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
    ulong Hash,
    int RampX = 0,
    int RampZ = 0,
    int RampTop = int.MinValue)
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

    /// <summary>Whether world cell (x, y, z) lies in the grove's share of the caves, which reports
    /// <c>CaveBiome.JungleEcho</c>: the cavern and the overgrown rock round its shell, from two rows under its floor up.</summary>
    public bool InEcho(int x, int y, int z) =>
        y >= FloorY - 2 && ShellDistance(x, Math.Max(y, FloorY), z) < 1f + JungleGroveConfig.WallShare;

    /// <summary>Whether the grove has a way in (<see cref="InRamp"/>).</summary>
    public bool HasRamp => RampTop != int.MinValue;

    /// <summary>
    /// Whether world cell (x, y, z) is the open tube of the ramp: <see cref="JungleGroveConfig.RampClearance"/> cells
    /// over its floor, which winds round the axis <see cref="JungleGroveConfig.RampRadius"/> out, sinking
    /// <see cref="JungleGroveConfig.RampPitch"/> a turn from <see cref="RampTop"/> down to the grove's floor, and
    /// <see cref="JungleGroveConfig.RampHalfWidth"/> either side of that circle.
    /// </summary>
    public bool InRamp(int x, int y, int z)
    {
        if (!HasRamp || y < FloorY || y >= RampTop + JungleGroveConfig.RampClearance) return false;
        var dx = x - RampX;
        var dz = z - RampZ;
        var ring = MathF.Sqrt(dx * dx + dz * dz) - JungleGroveConfig.RampRadius;
        if (MathF.Abs(ring) >= JungleGroveConfig.RampHalfWidth) return false;
        // How far round the axis the column lies (0..1), and the floor of the turn passing nearest this row
        var turn = (MathF.Atan2(dx, dz) + MathF.PI) / MathF.Tau;
        var lap = MathF.Round((RampTop - y) / (float)JungleGroveConfig.RampPitch - turn);
        var floor = (int)MathF.Floor(RampTop - (lap + turn) * JungleGroveConfig.RampPitch);
        return y >= floor && y < floor + JungleGroveConfig.RampClearance;
    }

    /// <summary>Whether column (x, z) lies in the pond.</summary>
    public bool InPond(int x, int z)
    {
        int dx = x - PondX, dz = z - PondZ;
        return dx * dx + dz * dz <= PondRadius * PondRadius;
    }
}
