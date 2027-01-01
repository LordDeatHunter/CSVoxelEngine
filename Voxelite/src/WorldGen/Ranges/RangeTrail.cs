using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>One point of a trail's middle line: where it lies, its floor's height, half its width, the direction up the
/// flank, how much of it is carved into the wall and how much stands out of it (0..1 each), and whether a rim of rock
/// stands on its drop side.</summary>
internal readonly record struct TrailNode(float X, float Z, float Y, float Half, float UpX, float UpZ, float Carve,
    float Extrude, bool Rim);

/// <summary>A column seen from the nearest point of a trail: its distance to the middle line, the same signed toward the
/// flank above (<c>Inward</c>, negative on the drop side), and the trail's own values there.</summary>
internal readonly record struct TrailPoint(float Distance, float Inward, float Y, float Half, float Carve, float Extrude,
    bool Rim)
{
    /// <summary>Blocks from the trail's edge, negative on it.</summary>
    internal float Past => Distance - Half;
}

/// <summary>
/// One walkable trail of a <see cref="TrailRangeSite"/>, from the foot to near the top, as the points of its middle line
/// (<see cref="TrailTracer"/>) and a coarse grid that finds the nearest one. A column on it takes its floor from the
/// middle line's height, which never climbs a whole block in the distance between two columns, so the trail rises in single
/// steps wherever it is crossed. Immutable, so it is safe in the verdict cache.
/// </summary>
internal sealed class RangeTrail
{
    private const int BucketBlocks = 16;

    internal TrailNode[] Nodes { get; }

    private readonly int _minX;
    private readonly int _minZ;
    private readonly int _countX;
    private readonly int _countZ;
    // Per bucket the nodes within TrailRangeConfig.HollowGap of any of its columns, in order; null where none is
    private readonly ushort[]?[] _buckets;

    internal RangeTrail(TrailNode[] nodes)
    {
        Nodes = nodes;
        var (minX, minZ, maxX, maxZ) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        foreach (var node in nodes)
        {
            minX = MathF.Min(minX, node.X);
            minZ = MathF.Min(minZ, node.Z);
            maxX = MathF.Max(maxX, node.X);
            maxZ = MathF.Max(maxZ, node.Z);
        }
        const float reach = TrailRangeConfig.HollowGap + 2f;
        _minX = Bucket(minX - reach);
        _minZ = Bucket(minZ - reach);
        _countX = Bucket(maxX + reach) - _minX + 1;
        _countZ = Bucket(maxZ + reach) - _minZ + 1;
        var lists = new List<ushort>?[_countX * _countZ];
        for (var i = 0; i < nodes.Length; i++)
        for (var bx = Bucket(nodes[i].X - reach); bx <= Bucket(nodes[i].X + reach); bx++)
        for (var bz = Bucket(nodes[i].Z - reach); bz <= Bucket(nodes[i].Z + reach); bz++)
            (lists[(bx - _minX) * _countZ + bz - _minZ] ??= []).Add((ushort)i);
        _buckets = Array.ConvertAll(lists, static list => list?.ToArray());
    }

    private static int Bucket(float v) => (int)MathF.Floor(v / BucketBlocks);

    /// <summary>The nearest point of the trail to (x, z), when it lies within <paramref name="reach"/> blocks (at most
    /// <see cref="TrailRangeConfig.HollowGap"/>).</summary>
    internal bool TryNearest(float x, float z, float reach, out TrailPoint point)
    {
        point = default;
        var bx = Bucket(x) - _minX;
        var bz = Bucket(z) - _minZ;
        if ((uint)bx >= (uint)_countX || (uint)bz >= (uint)_countZ || _buckets[bx * _countZ + bz] is not { } near) return false;
        var best = float.MaxValue;
        var nearest = 0;
        foreach (var i in near)
        {
            var dx = x - Nodes[i].X;
            var dz = z - Nodes[i].Z;
            var d = dx * dx + dz * dz;
            if (d >= best) continue;
            best = d;
            nearest = i;
        }
        // The nodes stand about two blocks apart
        if (best > (reach + 2f) * (reach + 2f)) return false;
        var a = nearest > 0 ? Onto(nearest - 1, x, z) : default;
        var b = nearest < Nodes.Length - 1 ? Onto(nearest, x, z) : default;
        point = nearest == 0 || nearest < Nodes.Length - 1 && b.Distance < a.Distance ? b : a;
        return point.Distance < reach;
    }

    // The column seen from the nearest point of the segment from node i to the next
    private TrailPoint Onto(int i, float x, float z)
    {
        var (from, to) = (Nodes[i], Nodes[i + 1]);
        var sx = to.X - from.X;
        var sz = to.Z - from.Z;
        var t = Math.Clamp(((x - from.X) * sx + (z - from.Z) * sz) / MathF.Max(sx * sx + sz * sz, 1e-4f), 0f, 1f);
        var dx = x - from.X - sx * t;
        var dz = z - from.Z - sz * t;
        var distance = MathF.Sqrt(dx * dx + dz * dz);
        var up = dx * MathUtils.LerpUnclamped(from.UpX, to.UpX, t) + dz * MathUtils.LerpUnclamped(from.UpZ, to.UpZ, t);
        return new TrailPoint(distance, up < 0f ? -distance : distance, MathUtils.LerpUnclamped(from.Y, to.Y, t),
            MathUtils.LerpUnclamped(from.Half, to.Half, t), MathUtils.LerpUnclamped(from.Carve, to.Carve, t),
            MathUtils.LerpUnclamped(from.Extrude, to.Extrude, t), t < 0.5f ? from.Rim : to.Rim);
    }
}
