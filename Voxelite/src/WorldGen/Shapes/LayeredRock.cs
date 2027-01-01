using System;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A body of bedded rock: a stack of horizontal strata <see cref="LayerBlocks"/> thick, from its base at
/// <see cref="BaseY"/> up <see cref="Height"/> blocks, its outline a superellipse (<see cref="Squareness"/>: 2 is an
/// ellipse, higher squarer) stretched by <see cref="Stretch"/> along the unit axis (<see cref="AxisX"/>,
/// <see cref="AxisZ"/>) and narrowing from <see cref="BottomRadius"/> to <see cref="TopRadius"/>. Every layer rolls its
/// own set-back of up to <see cref="Jitter"/> either way (a hard bed juts, a soft one is recessed, so the face steps like
/// eroded sandstone: a base wears a lot, a sheer tower little) and its own two- and
/// three-lobed bulge, and over the top <see cref="CapBlocks"/> the layers round in to a shoulder. Below its base the
/// foot runs straight down, so it stands on any ground. Shared shape code (buttes, cave rocks, arch footings); a pure
/// value, every cell a function of the fields and <see cref="Hash"/>.
/// </summary>
internal readonly record struct LayeredRock(float CenterX, float CenterZ, int BaseY, int Height, float BottomRadius,
    float TopRadius, float Stretch, float AxisX, float AxisZ, float Squareness, int LayerBlocks, float CapBlocks,
    float Jitter, ulong Hash) : ISolidShape
{
    /// <summary>The largest share a lobe widens the outline by.</summary>
    internal const float LobeAmplitude = 0.14f;

    // A superellipse's corner lies this far past its radius at most (2^(1/2 - 1/n) for n up to 4)
    private const float CornerReach = 1.42f;

    /// <summary>The highest solid cell's y.</summary>
    internal int Top => BaseY + Height;

    /// <summary>The farthest any cell lies from the center, horizontally.</summary>
    internal float MaxRadius =>
        MathF.Max(BottomRadius, TopRadius) * MathF.Max(1f, Stretch) * CornerReach * (1f + Jitter + LobeAmplitude) + 1f;

    /// <inheritdoc />
    /// <remarks>Below its base the foot runs on straight down, so the box has no floor.</remarks>
    public (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds
    {
        get
        {
            var r = MaxRadius;
            return ((int)MathF.Floor(CenterX - r), int.MinValue / 2, (int)MathF.Floor(CenterZ - r),
                (int)MathF.Ceiling(CenterX + r), Top, (int)MathF.Ceiling(CenterZ + r));
        }
    }

    /// <summary>The outline's radius (before stretch, set-back and lobes) at height <paramref name="y"/>: 0 over the top.</summary>
    internal float RadiusAt(int y)
    {
        if (y > Top) return 0f;
        var t = y <= BaseY ? 0f : (y - BaseY) / (float)Height;
        var r = MathUtils.LerpUnclamped(BottomRadius, TopRadius, t);
        var fromTop = Top - y + 0.5f;
        if (CapBlocks > 0f && fromTop < CapBlocks)
        {
            var c = 1f - fromTop / CapBlocks;
            r *= MathF.Sqrt(MathF.Max(0f, 1f - c * c));
        }
        return r;
    }

    /// <inheritdoc />
    public bool Contains(int x, int y, int z)
    {
        var r = RadiusAt(y);
        if (r <= 0f) return false;
        var dx = x + 0.5f - CenterX;
        var dz = z + 0.5f - CenterZ;
        var reach = r * MathF.Max(1f, Stretch) * CornerReach * (1f + Jitter + LobeAmplitude);
        if (dx * dx + dz * dz >= reach * reach) return false;

        var u = (dx * AxisX + dz * AxisZ) / Stretch;
        var v = dz * AxisX - dx * AxisZ;
        var layer = (int)MathF.Floor(Math.Max(y - BaseY, 0) / (float)LayerBlocks);
        var h = Hash + (ulong)(uint)layer * 0x9E3779B97F4A7C15UL;
        var factor = 1f + (SplitMix64.Unit(h, 0) * 2f - 1f) * Jitter + Lobe(h, u, v);
        var limit = r * factor;
        var au = MathF.Abs(u) / limit;
        var av = MathF.Abs(v) / limit;
        if (au >= 1f || av >= 1f) return false;
        return MathF.Pow(au, Squareness) + MathF.Pow(av, Squareness) < 1f;
    }

    // The layer's two- and three-lobed bulge in direction (u, v)
    private static float Lobe(ulong h, float u, float v)
    {
        var d2 = u * u + v * v;
        if (d2 <= 1e-6f) return 0f;
        var len = MathF.Sqrt(d2);
        var cos1 = u / len;
        var sin1 = v / len;
        var cos2 = cos1 * cos1 - sin1 * sin1;
        var sin2 = 2f * cos1 * sin1;
        var cos3 = cos1 * (4f * cos1 * cos1 - 3f);
        var sin3 = sin1 * (3f - 4f * sin1 * sin1);
        // Each pair spans at most sqrt 2, so the sum stays under LobeAmplitude
        return LobeAmplitude * 0.35f * ((SplitMix64.Unit(h, 1) * 2f - 1f) * cos2 + (SplitMix64.Unit(h, 2) * 2f - 1f) * sin2
                                        + (SplitMix64.Unit(h, 3) * 2f - 1f) * cos3 + (SplitMix64.Unit(h, 4) * 2f - 1f) * sin3);
    }
}
