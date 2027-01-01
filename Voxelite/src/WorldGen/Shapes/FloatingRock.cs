using System;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A chunk of ground torn loose and hanging in the air: a flattened dome of <see cref="Radius"/> rising
/// <see cref="DomeShare"/> of its radius over its waist at <see cref="CenterY"/>, over a keel tapering to a point
/// <see cref="KeelShare"/> of its radius under it (the floating island's carrot). Every <see cref="LayerBlocks"/> of
/// height the section rolls its own two- and three-lobed bulge of up to <see cref="LobeAmplitude"/>, so its sides step
/// and its outline is never round. Shared shape code; a pure value, every cell a function of the fields.
/// </summary>
internal readonly record struct FloatingRock(float CenterX, int CenterY, float CenterZ, float Radius, float DomeShare,
    float KeelShare, ulong Hash) : ISolidShape
{
    /// <summary>The height of the stepped layers whose lobes differ.</summary>
    internal const int LayerBlocks = 3;

    /// <summary>The largest share a lobe widens the section by.</summary>
    internal const float LobeAmplitude = 0.22f;

    /// <summary>The highest solid y.</summary>
    internal int Top => CenterY + (int)MathF.Floor(Radius * DomeShare);

    /// <summary>The lowest solid y.</summary>
    internal int Bottom => CenterY - (int)MathF.Ceiling(Radius * KeelShare);

    /// <inheritdoc />
    public (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds
    {
        get
        {
            var r = Radius * (1f + LobeAmplitude) + 1f;
            return ((int)MathF.Floor(CenterX - r), Bottom, (int)MathF.Floor(CenterZ - r),
                (int)MathF.Ceiling(CenterX + r), Top, (int)MathF.Ceiling(CenterZ + r));
        }
    }

    /// <inheritdoc />
    public bool Contains(int x, int y, int z)
    {
        var dy = y - CenterY;
        float section;
        if (dy >= 0)
        {
            var h = Radius * DomeShare;
            if (dy > h) return false;
            var s = dy / h;
            // A flat top with a rounded shoulder
            section = Radius * MathF.Sqrt(1f - s * s * s * s);
        }
        else
        {
            var depth = Radius * KeelShare;
            if (-dy > depth) return false;
            section = Radius * MathF.Pow(1f + dy / depth, 0.9f);
        }

        var dx = x + 0.5f - CenterX;
        var dz = z + 0.5f - CenterZ;
        var d2 = dx * dx + dz * dz;
        var reach = section * (1f + LobeAmplitude);
        if (d2 >= reach * reach) return false;
        if (d2 < 1e-6f) return section > 0.3f;
        var len = MathF.Sqrt(d2);
        var cos1 = dx / len;
        var sin1 = dz / len;
        var cos2 = cos1 * cos1 - sin1 * sin1;
        var sin2 = 2f * cos1 * sin1;
        var cos3 = cos1 * (4f * cos1 * cos1 - 3f);
        var sin3 = sin1 * (3f - 4f * sin1 * sin1);
        var layer = (int)MathF.Floor((float)dy / LayerBlocks);
        var h0 = Hash + (ulong)(uint)layer * 0x9E3779B97F4A7C15UL;
        var lobe = LobeAmplitude * 0.35f * ((SplitMix64.Unit(h0, 0) * 2f - 1f) * cos2
                                            + (SplitMix64.Unit(h0, 1) * 2f - 1f) * sin2
                                            + (SplitMix64.Unit(h0, 2) * 2f - 1f) * cos3
                                            + (SplitMix64.Unit(h0, 3) * 2f - 1f) * sin3);
        var r = section * (1f + lobe);
        return d2 < r * r;
    }
}
