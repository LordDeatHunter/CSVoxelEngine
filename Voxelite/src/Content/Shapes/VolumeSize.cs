using System;
using System.Numerics;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// How many cells a multiblock's volume has along each axis, as authored with its front on north (<see cref="X"/> across
/// the front, <see cref="Y"/> up, <see cref="Z"/> into it) or, after <see cref="Turned"/>, as it stands in the world.
/// </summary>
public readonly record struct VolumeSize(int X, int Y, int Z)
{
    /// <summary>A cube of <paramref name="edge"/> cells.</summary>
    public static VolumeSize Cube(int edge) => new(edge, edge, edge);

    /// <summary>How many cells the volume holds.</summary>
    public int Count => X * Y * Z;

    /// <summary>The longest of its three edges, which what fits it into one cell scales by.</summary>
    public int Largest => Math.Max(X, Math.Max(Y, Z));

    /// <summary>The far corner in cells, the near one being zero.</summary>
    public Vector3 Extent => new(X, Y, Z);

    /// <summary>The volume of a structure turned to <paramref name="facing"/>: a quarter turn (west, east) swaps the two
    /// horizontal edges.</summary>
    public VolumeSize Turned(int facing) => facing >= 2 ? new VolumeSize(Z, Y, X) : this;

    /// <summary>Whether the offset lies inside the volume.</summary>
    public bool Contains(int x, int y, int z) => x >= 0 && y >= 0 && z >= 0 && x < X && y < Y && z < Z;

    /// <summary>The index of the cell at an offset inside the volume: X fastest, then Y, then Z.</summary>
    public int IndexOf(int x, int y, int z) => x + X * (y + Y * z);

    public override string ToString() => $"{X}x{Y}x{Z}";
}
