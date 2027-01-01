using System;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A freestanding rock arch: a rib swept along the upper half of an ellipse standing in the vertical plane of the unit
/// axis (<see cref="AxisX"/>, <see cref="AxisZ"/>), from one foot <see cref="HalfSpan"/> before the center to the other
/// as far past it, rising <see cref="Rise"/> over <see cref="BaseY"/>. Its section is an ellipse whose in-plane radius
/// runs from <see cref="FootRadius"/> at the feet to <see cref="CrownRadius"/> over the crown and whose depth across the
/// plane runs from <see cref="FootDepth"/> to <see cref="Depth"/>; one leg is <see cref="LegBias"/> thicker than the
/// other. Every <see cref="StrataBlocks"/> of height the section rolls a set-back and a lattice noise lumps it, so the rib
/// reads as eroded, bedded rock rather than a tube. Below the base each leg runs straight down. Shared shape code; a
/// pure value, every cell a function of the fields and <see cref="Hash"/>.
/// </summary>
internal readonly record struct ArchRib(float CenterX, float CenterZ, float AxisX, float AxisZ, int BaseY,
    float HalfSpan, float Rise, float FootRadius, float CrownRadius, float FootDepth, float Depth, float LegBias,
    ulong Hash) : ISolidShape
{
    /// <summary>The height of the strata whose set-backs differ.</summary>
    internal const int StrataBlocks = 3;

    /// <summary>The largest share a stratum's set-back and the lumps together move the section by.</summary>
    internal const float Roughness = 0.24f;

    private const float LumpSpacing = 5f;

    private float Bulge => 1f + Roughness;

    /// <summary>The highest solid cell's y.</summary>
    internal int Top => BaseY + (int)MathF.Ceiling(Rise + CrownRadius * Bulge);

    /// <summary>The underside of the crown: the opening is clear below it over the middle of the span.</summary>
    internal float CrownUnderside => BaseY + Rise - CrownRadius * Bulge;

    /// <summary>Where each foot stands, in world space (first the one behind the center along the axis).</summary>
    internal (float X, float Z) Foot(int side) =>
        (CenterX + AxisX * HalfSpan * (side == 0 ? -1f : 1f), CenterZ + AxisZ * HalfSpan * (side == 0 ? -1f : 1f));

    /// <inheritdoc />
    public (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds
    {
        get
        {
            var along = HalfSpan + MathF.Max(FootRadius, CrownRadius) * (1f + MathF.Abs(LegBias)) * Bulge + 1f;
            var across = MathF.Max(FootDepth, Depth) * (1f + MathF.Abs(LegBias)) * Bulge + 1f;
            var ex = MathF.Abs(AxisX) * along + MathF.Abs(AxisZ) * across;
            var ez = MathF.Abs(AxisZ) * along + MathF.Abs(AxisX) * across;
            return ((int)MathF.Floor(CenterX - ex), int.MinValue / 2, (int)MathF.Floor(CenterZ - ez),
                (int)MathF.Ceiling(CenterX + ex), Top, (int)MathF.Ceiling(CenterZ + ez));
        }
    }

    /// <inheritdoc />
    public bool Contains(int x, int y, int z)
    {
        if (y > Top) return false;
        var dx = x + 0.5f - CenterX;
        var dz = z + 0.5f - CenterZ;
        var u = dx * AxisX + dz * AxisZ;
        var v = dz * AxisX - dx * AxisZ;
        var ey = y + 0.5f - BaseY;

        // The nearest spine point: straight down the leg under the base, else on the ray from the ellipse's center
        float inPlane, legShare;
        bool firstLeg;
        if (ey <= 0f)
        {
            firstLeg = u < 0f;
            inPlane = MathF.Abs(MathF.Abs(u) - HalfSpan);
            legShare = 1f;
        }
        else
        {
            var theta = MathF.Atan2(ey / Rise, u / HalfSpan);
            var (sin, cos) = MathF.SinCos(theta);
            var qu = HalfSpan * cos - u;
            var qy = Rise * sin - ey;
            inPlane = MathF.Sqrt(qu * qu + qy * qy);
            firstLeg = cos < 0f;
            legShare = cos * cos;
        }
        var bias = 1f + (firstLeg ? LegBias : -LegBias);
        var radius = MathUtils.LerpUnclamped(CrownRadius, FootRadius, legShare) * bias;
        var depth = MathUtils.LerpUnclamped(Depth, FootDepth, legShare) * bias;
        var stratum = (int)MathF.Floor(y / (float)StrataBlocks);
        var setBack = SplitMix64.Unit(Hash + (ulong)(uint)stratum * 0x9E3779B97F4A7C15UL, 0) * 2f - 1f;
        var lump = ValueLattice.Sample(x, y, z, LumpSpacing, (int)Hash) * 2f - 1f;
        var factor = 1f + Roughness * (0.4f * setBack + 0.6f * lump);
        var a = inPlane / (radius * factor);
        var b = v / (depth * factor);
        return a * a + b * b < 1f;
    }
}
