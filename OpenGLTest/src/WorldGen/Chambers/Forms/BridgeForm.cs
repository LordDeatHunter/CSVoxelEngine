using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A rock bridge across a chamber: a bar through (<paramref name="x"/>, <paramref name="z"/>) along the heading
/// (<paramref name="cos"/>, <paramref name="sin"/>), its deck <paramref name="thickness"/> deep at <paramref name="deckY"/>,
/// <paramref name="halfWidth"/> wide each side, rising <paramref name="rise"/> at its middle and thickening into
/// buttresses toward the walls <paramref name="span"/> out, its sides wobbling. The bar runs on past the walls at both
/// ends, so it is rooted in them.
/// </summary>
internal sealed class BridgeForm(ChamberBox bounds, float x, float z, float cos, float sin, float deckY, float thickness,
    float halfWidth, float span, float rise, ulong hash) : ChamberForm(bounds)
{
    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var dx = x1 + 0.5f - x;
        var dz = z1 + 0.5f - z;
        var u = dx * cos + dz * sin;
        var v = dz * cos - dx * sin;
        var phase = SplitMix64.Unit(hash, 0) * MathF.Tau;
        var width = halfWidth * (1f + 0.25f * MathF.Sin(u * 0.37f + phase) + 0.1f * Layer(hash, (int)MathF.Floor(u), 3));
        if (MathF.Abs(v) > width) return false;

        var share = MathF.Abs(u) / span;
        var top = deckY + rise * MathF.Max(0f, 1f - share * share);
        // The underside sags into buttresses past the middle half of the span
        var buttress = MathF.Max(0f, share - 0.45f);
        var bottom = top - thickness - span * 1.6f * buttress * buttress;
        var cy = y1 + 0.5f;
        return cy <= top && cy >= bottom;
    }
}
