using System;

namespace VoxelEngine.WorldGen.Chambers.Forms;

/// <summary>
/// A hanging rock curtain: a thin, folded sheet <paramref name="thickness"/> through, along the heading
/// (<paramref name="cos"/>, <paramref name="sin"/>) for <paramref name="halfLength"/> each side of
/// (<paramref name="x"/>, <paramref name="z"/>), hanging from the roof at <paramref name="roofY"/> down a ragged
/// <paramref name="hang"/>. Its folds wave across the sheet. Runs on up into the roof, so it is rooted.
/// </summary>
internal sealed class CurtainForm(ChamberBox bounds, float x, float z, float cos, float sin, float halfLength, float roofY,
    float hang, float thickness, ulong hash) : ChamberForm(bounds)
{
    public override bool Contains(int x1, int y1, int z1, float siteDistance)
    {
        var dx = x1 + 0.5f - x;
        var dz = z1 + 0.5f - z;
        var u = dx * cos + dz * sin;
        if (MathF.Abs(u) > halfLength) return false;
        var v = dz * cos - dx * sin;
        var phase = SplitMix64.Unit(hash, 0) * MathF.Tau;
        var fold = 1.8f * MathF.Sin(u * 0.45f + phase);
        if (MathF.Abs(v - fold) > thickness) return false;

        // A ragged hem: deepest in the middle, frayed every couple of blocks
        var share = u / halfLength;
        var hem = roofY - hang * (1f - 0.6f * share * share) * (0.75f + 0.25f * Layer(hash, (int)MathF.Floor(u), 2));
        return y1 + 0.5f > hem;
    }
}
