using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A waisted stone pillar: a column through a chamber from floor to roof, <see cref="Waist"/> in radius at its narrowest
/// and flaring by <see cref="Flare"/> into the floor at <see cref="FloorY"/> and the roof at <see cref="RoofY"/>, leaning
/// by (<see cref="LeanX"/>, <see cref="LeanZ"/>) per block of height, fluted by <see cref="Flutes"/> grooves
/// <see cref="FluteDepth"/> deep, its bedding stepping its outline every couple of blocks. A broken pillar keeps only a
/// stump below <see cref="StumpTop"/> and a tooth above <see cref="ToothBottom"/>, each snapped raggedly; an intact one
/// has a stump top over its roof. Runs on through the floor and the roof, so it is rooted both ways.
/// </summary>
internal sealed class PillarForm(ChamberBox bounds, float x, float z, float floorY, float roofY, float waist, float flare,
    float leanX, float leanZ, int flutes, float fluteDepth, float stumpTop, float toothBottom, ulong hash) : ChamberForm(bounds)
{
    public float X { get; } = x;
    public float Z { get; } = z;
    public float FloorY { get; } = floorY;
    public float RoofY { get; } = roofY;
    public float Waist { get; } = waist;
    public float Flare { get; } = flare;
    public float LeanX { get; } = leanX;
    public float LeanZ { get; } = leanZ;
    public int Flutes { get; } = flutes;
    public float FluteDepth { get; } = fluteDepth;
    public float StumpTop { get; } = stumpTop;
    public float ToothBottom { get; } = toothBottom;

    /// <summary>Whether the pillar is broken into a stump and a tooth.</summary>
    public bool Broken => StumpTop < ToothBottom;

    /// <summary>The largest radius any cell lies from the axis.</summary>
    public float MaxRadius => Waist * (1f + 2f * Flare) * (1f + FluteDepth) * 1.1f + 1f;

    public override bool Contains(int x, int y, int z, float siteDistance)
    {
        var cy = y + 0.5f;
        var h = cy - FloorY;
        var dx = x + 0.5f - X - LeanX * h;
        var dz = z + 0.5f - Z - LeanZ * h;
        var d2 = dx * dx + dz * dz;
        var cap = MaxRadius;
        if (d2 >= cap * cap) return false;

        // The flare: an exponential swell toward each end, capped so a pillar does not swallow the floor round it
        var length = MathF.Max(2.5f, (RoofY - FloorY) * 0.2f);
        var swell = MathF.Exp(-MathF.Max(h, 0f) / length) + MathF.Exp(-MathF.Max(RoofY - cy, 0f) / length);
        var radius = Waist * (1f + Flare * MathF.Min(swell, 2f)) * (1f + 0.07f * Layer(hash, y, 2));
        if (Flutes > 0 && d2 > 1e-4f)
            radius *= 1f + FluteDepth * MathF.Cos(Flutes * MathF.Atan2(dz, dx) + SplitMix64.Unit(hash, 1) * MathF.Tau);
        if (d2 >= radius * radius) return false;
        if (!Broken) return true;

        // A snapped end: each quarter of the pillar breaks off at its own height
        var quarter = (int)((MathF.Atan2(dz, dx) + MathF.PI) * (2f / MathF.PI)) & 3;
        var jag = SplitMix64.Unit(hash, 4 + quarter) * 2.5f;
        return cy < StumpTop + jag || cy > ToothBottom - jag;
    }
}
