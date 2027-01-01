using System;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A thick slab of rock broken off and tilted: a box of half extents <see cref="HalfLength"/> (along its long axis),
/// <see cref="HalfWidth"/> (across it, level) and <see cref="HalfThickness"/> (its normal), centered on
/// (<see cref="CenterX"/>, <see cref="CenterY"/>, <see cref="CenterZ"/>), its long axis turned by <see cref="Yaw"/>
/// round Y and raised by <see cref="Pitch"/> out of the level. The ends and the sides are broken: every two blocks
/// across an end the slab stops up to <see cref="Jag"/> of its half length short, and every three blocks along a side
/// up to half that of its half width, so the edges read as snapped rock, not a cut box. Bury its low end in the ground
/// and the high end juts out over open air (a torn-off overhang); stand several together and they read as a shattered
/// plateau's tilted plates. Shared shape code; a pure value, every cell a function of the fields.
/// </summary>
internal readonly record struct TiltedSlab : ISolidShape
{
    internal readonly float CenterX, CenterY, CenterZ;
    internal readonly float HalfLength, HalfWidth, HalfThickness, Jag;
    internal readonly ulong Hash;
    // The long axis u, the level cross axis v and the normal w
    private readonly float _ux, _uy, _uz, _vx, _vz, _wx, _wy, _wz;

    internal TiltedSlab(float centerX, float centerY, float centerZ, float yaw, float pitch, float halfLength,
        float halfWidth, float halfThickness, float jag, ulong hash)
    {
        CenterX = centerX;
        CenterY = centerY;
        CenterZ = centerZ;
        HalfLength = halfLength;
        HalfWidth = halfWidth;
        HalfThickness = halfThickness;
        Jag = jag;
        Hash = hash;
        var (sy, cy) = MathF.SinCos(yaw);
        var (sp, cp) = MathF.SinCos(pitch);
        _ux = cy * cp;
        _uy = sp;
        _uz = sy * cp;
        _vx = -sy;
        _vz = cy;
        // w = u x v
        _wx = -_uy * _vz;
        _wy = _uz * _vx - _ux * _vz;
        _wz = _uy * _vx;
    }

    /// <summary>The highest world y of the slab's long axis end, the top of its raised end.</summary>
    internal float HighEndY => CenterY + MathF.Abs(_uy) * HalfLength;

    /// <inheritdoc />
    public (int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ) Bounds
    {
        get
        {
            var ex = MathF.Abs(_ux) * HalfLength + MathF.Abs(_vx) * HalfWidth + MathF.Abs(_wx) * HalfThickness + 1f;
            var ey = MathF.Abs(_uy) * HalfLength + MathF.Abs(_wy) * HalfThickness + 1f;
            var ez = MathF.Abs(_uz) * HalfLength + MathF.Abs(_vz) * HalfWidth + MathF.Abs(_wz) * HalfThickness + 1f;
            return ((int)MathF.Floor(CenterX - ex), (int)MathF.Floor(CenterY - ey), (int)MathF.Floor(CenterZ - ez),
                (int)MathF.Ceiling(CenterX + ex), (int)MathF.Ceiling(CenterY + ey), (int)MathF.Ceiling(CenterZ + ez));
        }
    }

    /// <inheritdoc />
    public bool Contains(int x, int y, int z)
    {
        var dx = x + 0.5f - CenterX;
        var dy = y + 0.5f - CenterY;
        var dz = z + 0.5f - CenterZ;
        var c = dx * _wx + dy * _wy + dz * _wz;
        if (MathF.Abs(c) > HalfThickness) return false;
        var b = dx * _vx + dz * _vz;
        if (MathF.Abs(b) > HalfWidth) return false;
        var a = dx * _ux + dy * _uy + dz * _uz;
        if (MathF.Abs(a) > HalfLength) return false;

        // The snapped ends: each two-block strip across an end stops short by its own share
        var strip = (int)MathF.Floor((b + HalfWidth) * 0.5f);
        var end = HalfLength * (1f - Jag * SplitMix64.Unit(Hash, strip + (a > 0f ? 64 : 0)));
        if (MathF.Abs(a) > end) return false;
        // The broken sides: each three-block run along a side stands in by its own share
        var run = (int)MathF.Floor((a + HalfLength) / 3f);
        var side = HalfWidth * (1f - 0.5f * Jag * SplitMix64.Unit(Hash, 128 + run + (b > 0f ? 64 : 0)));
        return MathF.Abs(b) <= side;
    }
}
