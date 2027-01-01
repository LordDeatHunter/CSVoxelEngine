using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>A level frame of a shrine's part: an origin cell and the level direction <c>v</c> runs in; <c>u</c> runs to the
/// right of it and <c>h</c> up.</summary>
internal readonly record struct ShrineFrame(int X, int Y, int Z, int DX, int DZ)
{
    /// <summary>The world cell of (u, h, v).</summary>
    internal (int X, int Y, int Z) At(int u, int h, int v) => (X - DZ * u + DX * v, Y + h, Z + DX * u + DZ * v);

    /// <summary>The world box between two of its cells.</summary>
    internal ShrineBox Box(int u0, int h0, int v0, int u1, int h1, int v1) => ShrineBox.Between(At(u0, h0, v0), At(u1, h1, v1));

    /// <summary>(u, v) of a world column.</summary>
    internal (int U, int V) Local(int x, int z) => ((x - X) * -DZ + (z - Z) * DX, (x - X) * DX + (z - Z) * DZ);

    /// <summary>The facing state of a front looking along v.</summary>
    internal byte Forward => FacingOf(DX, DZ);

    /// <summary>The facing state of a front looking against v.</summary>
    internal byte Back => FacingOf(-DX, -DZ);

    /// <summary>The facing states of fronts looking along +u and -u.</summary>
    internal byte Right => FacingOf(-DZ, DX);

    /// <inheritdoc cref="Right"/>
    internal byte Left => FacingOf(DZ, -DX);

    /// <summary>The facing state (<see cref="HorizontalFacing"/>) of a front looking along (dx, dz).</summary>
    internal static byte FacingOf(int dx, int dz) => (byte)HorizontalFacing.FacingOf(new Vector3(dx, 0f, dz));
}
