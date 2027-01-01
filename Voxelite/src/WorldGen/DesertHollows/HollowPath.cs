using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>
/// A winding line through a desert hollow (a cleft, a gully or the way out over the rim): a polyline whose points carry the
/// half width, the floor's depth under the datum and the half width at the top, read by <see cref="TryNearest"/>.
/// </summary>
internal sealed class HollowPath
{
    private readonly HollowPathVertex[] _points;
    private readonly float[] _along;
    private readonly float _minX, _minZ, _maxX, _maxZ;

    internal HollowPath(List<HollowPathVertex> points)
    {
        _points = points.ToArray();
        _along = new float[_points.Length];
        (_minX, _minZ, _maxX, _maxZ) = (_points[0].X, _points[0].Z, _points[0].X, _points[0].Z);
        for (var i = 1; i < _points.Length; i++)
        {
            var (a, b) = (_points[i - 1], _points[i]);
            _along[i] = _along[i - 1] + MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));
            (_minX, _maxX) = (MathF.Min(_minX, b.X), MathF.Max(_maxX, b.X));
            (_minZ, _maxZ) = (MathF.Min(_minZ, b.Z), MathF.Max(_maxZ, b.Z));
        }
    }

    internal float Length => _along[^1];

    internal ReadOnlySpan<HollowPathVertex> Points => _points;

    /// <summary>The nearest spot of the line to (x, z), if one lies within <paramref name="reach"/>.</summary>
    internal bool TryNearest(float x, float z, float reach, out HollowPathPoint nearest)
    {
        nearest = default;
        if (x < _minX - reach || x > _maxX + reach || z < _minZ - reach || z > _maxZ + reach) return false;
        var best = reach * reach;
        var found = false;
        for (var i = 1; i < _points.Length; i++)
        {
            ref readonly var a = ref _points[i - 1];
            ref readonly var b = ref _points[i];
            var (ux, uz) = (b.X - a.X, b.Z - a.Z);
            var (px, pz) = (x - a.X, z - a.Z);
            var length = _along[i] - _along[i - 1];
            var t = Math.Clamp((px * ux + pz * uz) / (length * length), 0f, 1f);
            var (dx, dz) = (px - t * ux, pz - t * uz);
            var square = dx * dx + dz * dz;
            if (square >= best) continue;
            best = square;
            found = true;
            nearest = new HollowPathPoint(MathF.CopySign(MathF.Sqrt(square), ux * pz - uz * px), _along[i - 1] + t * length,
                MathUtils.Lerp(a.Half, b.Half, t), MathUtils.Lerp(a.Depth, b.Depth, t), MathUtils.Lerp(a.TopHalf, b.TopHalf, t));
        }
        return found;
    }
}
