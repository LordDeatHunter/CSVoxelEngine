using System;
using System.Numerics;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// The course of one line between two station ports, GL-free and a pure function of its ends and hash: in plan a cubic
/// Hermite curve leaving each port along its track (so it joins the station without a kink), bent by a gentle lateral
/// wander that fades to nothing at both ends; in height a climb from one bed to the other at a constant grade, eased in
/// and out over <see cref="RailTunnelConfig.EaseBlocks"/> (level at both ports). Distances along it are horizontal
/// blocks (<see cref="Length"/>), from a dense arc-length table.
/// </summary>
public sealed class RailPath
{
    private const float TableStepBlocks = 1f;

    private readonly Vector2[] _points;
    private readonly float[] _arc;
    private readonly float _startY;
    private readonly float _rise;

    /// <param name="start">The first port's bed point.</param>
    /// <param name="outStart">The horizontal unit direction the line leaves the first port in.</param>
    /// <param name="end">The second port's bed point.</param>
    /// <param name="outEnd">The horizontal unit direction the line leaves the second port in (it arrives against it).</param>
    /// <param name="hash">What the wander rolls from.</param>
    public RailPath(Vector3 start, Vector3 outStart, Vector3 end, Vector3 outEnd, ulong hash)
    {
        Start = start;
        End = end;
        var a = new Vector2(start.X, start.Z);
        var b = new Vector2(end.X, end.Z);
        var chord = Vector2.Distance(a, b);
        var ta = new Vector2(outStart.X, outStart.Z) * chord;
        var tb = -new Vector2(outEnd.X, outEnd.Z) * chord;
        var side = chord > 1e-3f ? new Vector2(-(b - a).Y, (b - a).X) / chord : Vector2.Zero;
        var amplitude = (SplitMix64.Unit(hash, 0) * 2f - 1f) * Math.Min(RailTunnelConfig.MaxWander, chord * 0.08f);
        var waves = 1 + (int)(SplitMix64.Unit(hash, 1) * 2f);
        var phase = SplitMix64.Unit(hash, 2) * MathF.Tau;

        var count = Math.Max(16, (int)MathF.Ceiling(chord * 1.6f / TableStepBlocks));
        _points = new Vector2[count + 1];
        _arc = new float[count + 1];
        for (var i = 0; i <= count; i++)
        {
            var t = (float)i / count;
            var t2 = t * t;
            var t3 = t2 * t;
            var hermite = (2 * t3 - 3 * t2 + 1) * a + (t3 - 2 * t2 + t) * ta + (-2 * t3 + 3 * t2) * b + (t3 - t2) * tb;
            var fade = MathF.Sin(MathF.PI * t);
            _points[i] = hermite + side * (amplitude * fade * fade * MathF.Sin(MathF.PI * waves * t + phase));
            if (i > 0) _arc[i] = _arc[i - 1] + Vector2.Distance(_points[i - 1], _points[i]);
        }
        _points[0] = a;
        _points[count] = b;
        Length = _arc[count];
        _startY = start.Y;
        _rise = end.Y - start.Y;
        StartDirection = new Vector2(outStart.X, outStart.Z);
        EndDirection = -new Vector2(outEnd.X, outEnd.Z);
    }

    /// <summary>The first port's bed point.</summary>
    public Vector3 Start { get; }

    /// <summary>The second port's bed point.</summary>
    public Vector3 End { get; }

    /// <summary>The horizontal length of the course, blocks.</summary>
    public float Length { get; }

    /// <summary>The direction of travel at the start (along the first station's track).</summary>
    public Vector2 StartDirection { get; }

    /// <summary>The direction of travel at the end (along the second station's track).</summary>
    public Vector2 EndDirection { get; }

    /// <summary>The steepest grade the climb needs: the rise over the length left once both eases are taken off.</summary>
    public float Grade => MathF.Abs(_rise) / MathF.Max(1f, Length - RailTunnelConfig.EaseBlocks);

    /// <summary>The bed point <paramref name="distance"/> horizontal blocks along the course.</summary>
    public Vector3 PointAt(float distance)
    {
        var xz = PlanAt(distance);
        return new Vector3(xz.X, HeightAt(distance), xz.Y);
    }

    /// <summary>The horizontal unit direction of travel <paramref name="distance"/> blocks along the course.</summary>
    public Vector2 DirectionAt(float distance)
    {
        if (distance <= 0f) return StartDirection;
        if (distance >= Length) return EndDirection;
        var ahead = PlanAt(MathF.Min(Length, distance + 0.5f));
        var behind = PlanAt(MathF.Max(0f, distance - 0.5f));
        var step = ahead - behind;
        return step.LengthSquared() > 1e-8f ? Vector2.Normalize(step) : StartDirection;
    }

    /// <summary>The bed's height <paramref name="distance"/> blocks along: level for the first ease, a constant grade,
    /// level again for the last.</summary>
    public float HeightAt(float distance)
    {
        var length = Length;
        var ease = MathF.Min(RailTunnelConfig.EaseBlocks, length * 0.5f);
        var s = Math.Clamp(distance, 0f, length);
        var area = MathF.Max(1e-3f, length - ease);
        float share;
        if (s <= ease) share = s * s / (2f * ease);
        else if (s < length - ease) share = ease * 0.5f + (s - ease);
        else share = area - (length - s) * (length - s) / (2f * ease);
        return _startY + _rise * share / area;
    }

    /// <summary>The rise per block of run <paramref name="distance"/> blocks along (0 at both ports).</summary>
    public float GradeAt(float distance)
    {
        var length = Length;
        var ease = MathF.Min(RailTunnelConfig.EaseBlocks, length * 0.5f);
        var s = Math.Clamp(distance, 0f, length);
        var shape = MathF.Min(1f, MathF.Min(s / ease, (length - s) / ease));
        return _rise * shape / MathF.Max(1e-3f, length - ease);
    }

    private Vector2 PlanAt(float distance)
    {
        if (distance <= 0f) return _points[0];
        if (distance >= Length) return _points[^1];
        int lo = 0, hi = _arc.Length - 1;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) >> 1;
            if (_arc[mid] <= distance) lo = mid;
            else hi = mid;
        }
        var span = _arc[lo + 1] - _arc[lo];
        return Vector2.Lerp(_points[lo], _points[lo + 1], span > 1e-6f ? (distance - _arc[lo]) / span : 0f);
    }
}
