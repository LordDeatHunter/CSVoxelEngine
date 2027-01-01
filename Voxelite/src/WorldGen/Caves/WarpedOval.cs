using System;
using System.Numerics;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// The shell of a carved cavern (a spider den, an outpost's hall): an oval of three radii round a center whose wall a
/// <see cref="ValueLattice"/> pushes in and out, so no two caverns are smooth bowls. A pure function of the cell.
/// </summary>
internal static class WarpedOval
{
    /// <summary>
    /// How far world cell (x, y, z) lies through the shell: 0 at <paramref name="center"/>, 1 on the warped wall, more
    /// outside. The lattice of <paramref name="spacing"/> blocks, salted with <paramref name="salt"/>, moves the wall
    /// by up to <paramref name="amplitude"/> of the radii.
    /// </summary>
    public static float Distance(Vector3 center, float radiusX, float radiusUp, float radiusZ, int x, int y, int z,
        float spacing, float amplitude, int salt)
    {
        var dx = (x + 0.5f - center.X) / radiusX;
        var dy = (y + 0.5f - center.Y) / radiusUp;
        var dz = (z + 0.5f - center.Z) / radiusZ;
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz)
               + (ValueLattice.Sample(x + 0.5f, y + 0.5f, z + 0.5f, spacing, salt) - 0.5f) * 2f * amplitude;
    }
}
