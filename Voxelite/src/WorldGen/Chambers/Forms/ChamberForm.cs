using System;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// One landform inside a chamber: rock the chamber leaves standing. Every form is rooted: it runs on into the floor, the
/// roof or a wall (a pillar both ways, a mound down, a curtain up, a bridge into the walls at both ends, a ledge into
/// the wall it grows from), so a form's cell never floats. <see cref="ChamberCaves"/> keeps its cells solid only inside
/// the chamber and a thin shell round it, and no other carver clears them. A pure value, every cell a function of the
/// fields.
/// </summary>
internal abstract class ChamberForm(ChamberBox bounds)
{
    /// <summary>The cells the form can hold (a rooted form's box is clipped to its chamber's).</summary>
    public ChamberBox Bounds { get; } = bounds;

    /// <summary>
    /// Whether world cell (x, y, z) is the form's rock; <paramref name="siteDistance"/> is the cell's signed distance to
    /// its chamber's domes (a ledge grows out of the wall by it).
    /// </summary>
    public abstract bool Contains(int x, int y, int z, float siteDistance);

    /// <summary>
    /// Low-frequency 3D noise in -1..1 at a cell (<see cref="ValueLattice"/>, its own lattice per form by
    /// <paramref name="hash"/>): what roughens an outline, so no form is lathe-turned.
    /// </summary>
    protected static float Rough(int x, int y, int z, float spacing, ulong hash) =>
        ValueLattice.Sample(x + 0.5f, y + 0.5f, z + 0.5f, spacing, (int)(hash >> 32)) * 2f - 1f;

    /// <summary>Polynomial smooth minimum of two distances over a blend of <paramref name="k"/>.</summary>
    protected static float SmoothMin(float a, float b, float k)
    {
        var h = MathF.Max(k - MathF.Abs(a - b), 0f) / k;
        return MathF.Min(a, b) - h * h * k * 0.25f;
    }

    /// <summary>A per-layer jitter in -1..1: rock is bedded, so a form's outline steps every few blocks of height.</summary>
    protected static float Layer(ulong hash, int y, int period) =>
        SplitMix64.Unit(hash + (ulong)(uint)MathUtils.FloorToInt(y / (float)period) * 0x9E3779B97F4A7C15UL, 0) * 2f - 1f;
}
