using System;
using System.Numerics;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>
/// The crown of one dry tower: how high the rock stands over its whole plan before the walls cut it, by its
/// <see cref="DryTowerKind"/>, broken into uneven blocks. An immutable pure value round the tower's center.
/// </summary>
internal sealed class DryTowerCrown
{
    internal readonly DryTowerKind Kind;
    internal readonly float Height;

    private readonly Vector2 _along;
    private readonly float _halfLength, _halfWidth;
    private readonly ulong _hash;

    internal DryTowerCrown(DryTowerKind kind, float yaw, float halfLength, float halfWidth, float height, ulong hash)
    {
        Kind = kind;
        Height = height;
        var (sin, cos) = MathF.SinCos(yaw);
        // The high end of a blade or a stair lies at either end
        _along = new Vector2(cos, sin) * (SplitMix64.Unit(hash, 0) < 0.5f ? -1f : 1f);
        _halfLength = halfLength;
        _halfWidth = halfWidth;
        _hash = hash;
    }

    /// <summary>The crown's height at <paramref name="p"/>.</summary>
    internal float At(Vector2 p)
    {
        var u = Vector2.Dot(p, _along);
        var v = _along.X * p.Y - _along.Y * p.X;
        var broad = SplitMix64.Mix(RockStrips.At(u, DryTowerConfig.CrownBlock, _hash + 1, out _)
                                   ^ RockStrips.At(v, DryTowerConfig.CrownBlock, _hash + 2, out _) * 3);
        var small = SplitMix64.Mix(RockStrips.At(u, DryTowerConfig.CrownChip, _hash + 3, out _)
                                   ^ RockStrips.At(v, DryTowerConfig.CrownChip, _hash + 4, out _) * 3);
        var jag = SplitMix64.Unit(broad, 0) * DryTowerConfig.CrownJag + SplitMix64.Unit(small, 0) * DryTowerConfig.CrownChip;
        return Kind switch
        {
            DryTowerKind.Flat => Flat(u, v) - jag,
            DryTowerKind.Blade => Blade(u, v) - jag * 0.4f,
            DryTowerKind.Rounded => Rounded(u, v) - jag * 0.8f,
            DryTowerKind.Stepped => Stepped(u, v, broad) - jag * 0.8f,
            _ => Horned(u, v) - jag * 0.6f,
        };
    }

    private float Roll(int index, float min, float max) => MathUtils.Lerp(min, max, SplitMix64.Unit(_hash, index));

    // Nearly level, a little lower toward one end, with a tooth near one edge
    private float Flat(float u, float v)
    {
        var tooth = Roll(10, DryTowerConfig.MinTooth, DryTowerConfig.MaxTooth);
        var level = Height - tooth - 0.07f * (_halfLength - u);
        var du = u - _halfLength * Roll(11, -0.1f, 0.45f);
        var dv = v - _halfWidth * Roll(12, -0.35f, 0.35f);
        var off = MathF.Sqrt(du * du + dv * dv) / Roll(13, 5.5f, 8.5f);
        return off >= 1f ? level : level + tooth * MathF.Min(1f, (1f - off) * 2.6f);
    }

    // One plane falling from an edge near the high end, sheer behind it
    private float Blade(float u, float v)
    {
        var (sin, cos) = MathF.SinCos(Roll(10, -0.5f, 0.5f));
        var past = (_halfLength * Roll(11, 0.25f, 0.5f) - u) * cos + v * sin;
        var edge = Height - 0.12f * MathF.Abs(v);
        return past > 0f ? edge - past * Roll(12, DryTowerConfig.MinBladeSlope, DryTowerConfig.MaxBladeSlope)
            : edge + past * DryTowerConfig.BladeBack;
    }

    private float Rounded(float u, float v)
    {
        var (a, b) = (MathF.Abs(u / _halfLength), MathF.Abs(v / _halfWidth));
        return Height * (1f - DryTowerConfig.RoundedDrop * MathF.Pow(a * a + b * b, 1.1f));
    }

    // Levels from the high end down, their edges broken along the crown's blocks
    private float Stepped(float u, float v, ulong block)
    {
        var place = u / _halfLength + 0.25f * v / _halfWidth + 0.3f * (SplitMix64.Unit(block, 1) - 0.5f);
        return place > Roll(10, 0f, 0.3f) ? Height
            : place > Roll(11, -0.5f, -0.2f) ? Height * Roll(12, 0.74f, 0.86f)
            : Height * Roll(13, 0.46f, 0.62f);
    }

    private float Horned(float u, float v)
    {
        float Horn(float at, float side, float top)
        {
            var (du, dv) = (u - at * _halfLength, v - side * _halfWidth);
            return top - 1.9f * MathF.Max(0f, MathF.Sqrt(du * du + dv * dv) - 4f);
        }
        return MathF.Max(MathF.Max(Horn(Roll(10, 0.3f, 0.45f), Roll(11, -0.3f, 0.3f), Height),
                Horn(Roll(12, -0.5f, -0.35f), Roll(13, -0.3f, 0.3f), Height * Roll(14, 0.8f, 0.94f))),
            Height * Roll(15, 0.58f, 0.7f));
    }
}
