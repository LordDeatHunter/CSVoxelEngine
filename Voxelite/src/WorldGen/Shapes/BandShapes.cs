using System;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// Turns any solid shape into the funky terrain's per-column band masks (<see cref="FunkyColumns"/>): bit k of a
/// column's mask is the cell at its band base + k. Shared by every sculpted form that folds into the bands.
/// </summary>
internal static class BandShapes
{
    /// <summary>
    /// The cells of column (<paramref name="x"/>, <paramref name="z"/>) for which <paramref name="contains"/> holds,
    /// from the cell above <paramref name="bandBase"/> up to <paramref name="top"/> (capped to the band's 128 cells).
    /// </summary>
    internal static UInt128 Bits<T>(in T shape, int x, int z, int bandBase, int bottom, int top)
        where T : struct, ISolidShape
    {
        var bits = UInt128.Zero;
        var from = Math.Max(bandBase + 1, bottom);
        var to = Math.Min(top, bandBase + 127);
        for (var y = from; y <= to; y++)
            if (shape.Contains(x, y, z)) bits |= UInt128.One << (y - bandBase);
        return bits;
    }
}
