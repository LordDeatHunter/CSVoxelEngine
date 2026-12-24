using System;
using System.Numerics;

namespace VoxelEngine.Railway;

/// <summary>
/// The shape of one span: a cubic Bezier from <see cref="Start"/> to <see cref="End"/> that leaves the start along its
/// outward tangent and arrives at the end against the end's outward tangent, so two spans meeting at a node share its
/// direction and the joint has neither a gap nor a kink. Its handles are as long as a circular arc of the same turn
/// needs (<see cref="HandleShare"/>), so an equal turn at both ends is close to a true arc and a straight run is a
/// straight line. Sampled at build into an arc-length table, so a distance along it gives a point and a direction in
/// constant work. A pure function of its four inputs: the server, every client and a save all build the same curve.
/// GL-free.
/// </summary>
public sealed class TrackCurve
{
    /// <summary>About how far apart the table's samples lie, in blocks.</summary>
    public const float SampleBlocks = 0.25f;

    private const int MinSamples = 4;
    private const int MaxSamples = 1024;

    private readonly Vector3 _c1;
    private readonly Vector3 _c2;
    private readonly Vector3[] _points;
    private readonly float[] _lengths;

    /// <param name="start">Where the span starts (a node's position).</param>
    /// <param name="outStart">The unit direction it leaves the start in.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="outEnd">The unit direction pointing from the end into the span (the end node's outward tangent).</param>
    public TrackCurve(Vector3 start, Vector3 outStart, Vector3 end, Vector3 outEnd)
    {
        Start = start;
        End = end;
        var chord = Vector3.Distance(start, end);
        var turn = MathF.Abs(TrackHeading.Turn(TrackHeading.YawOf(outStart), TrackHeading.YawOf(-outEnd)));
        var handle = chord * HandleShare(turn);
        _c1 = start + outStart * handle;
        _c2 = end + outEnd * handle;

        var estimate = Vector3.Distance(start, _c1) + Vector3.Distance(_c1, _c2) + Vector3.Distance(_c2, end);
        var count = Math.Clamp((int)MathF.Ceiling(estimate / SampleBlocks), MinSamples, MaxSamples);
        _points = new Vector3[count + 1];
        _lengths = new float[count + 1];
        _points[0] = start;
        for (var i = 1; i <= count; i++)
        {
            _points[i] = Bezier((float)i / count);
            _lengths[i] = _lengths[i - 1] + Vector3.Distance(_points[i - 1], _points[i]);
        }
        _points[count] = end;
        Length = _lengths[count];
    }

    /// <summary>Where the span starts.</summary>
    public Vector3 Start { get; }

    /// <summary>Where the span ends.</summary>
    public Vector3 End { get; }

    /// <summary>Its length along the curve, in blocks.</summary>
    public float Length { get; }

    /// <summary>How many samples the table holds past the first.</summary>
    public int Segments => _points.Length - 1;

    /// <summary>Sample <paramref name="index"/> of the table (0 the start, <see cref="Segments"/> the end).</summary>
    public Vector3 Sample(int index) => _points[index];

    /// <summary>
    /// The handle length a cubic Bezier needs, as a share of its chord, to follow a circular arc that turns by
    /// <paramref name="turn"/> radians: a third for a straight line, a little more as the turn grows.
    /// </summary>
    public static float HandleShare(float turn)
    {
        if (turn < 1e-3f) return 1f / 3f;
        return Math.Clamp(2f / 3f * MathF.Tan(turn / 4f) / MathF.Sin(turn / 2f), 0.2f, 0.6f);
    }

    /// <summary>The point <paramref name="distance"/> blocks along the curve from its start (clamped to the span).</summary>
    public Vector3 PointAt(float distance)
    {
        var (i, f) = Locate(distance);
        return Vector3.Lerp(_points[i], _points[i + 1], f);
    }

    /// <summary>The unit direction of travel from start to end at <paramref name="distance"/> blocks along it.</summary>
    public Vector3 DirectionAt(float distance)
    {
        var (i, _) = Locate(distance);
        return Vector3.Normalize(_points[i + 1] - _points[i]);
    }

    /// <summary>The unit direction of travel at <paramref name="distance"/> blocks along it, from the curve itself rather
    /// than its table: what a node set on the curve heads by.</summary>
    public Vector3 TangentAt(float distance)
    {
        var (i, f) = Locate(distance);
        var t = (i + f) / Segments;
        var u = 1f - t;
        var slope = u * u * (_c1 - Start) + 2f * u * t * (_c2 - _c1) + t * t * (End - _c2);
        return slope.LengthSquared() > 1e-8f ? Vector3.Normalize(slope) : DirectionAt(distance);
    }

    // The table segment holding a distance and how far through it the distance lies
    private (int Index, float Fraction) Locate(float distance)
    {
        if (distance <= 0f) return (0, 0f);
        if (distance >= Length) return (_points.Length - 2, 1f);
        int lo = 0, hi = _lengths.Length - 1;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) >> 1;
            if (_lengths[mid] <= distance) lo = mid;
            else hi = mid;
        }
        var span = _lengths[lo + 1] - _lengths[lo];
        return (lo, span > 1e-6f ? (distance - _lengths[lo]) / span : 0f);
    }

    /// <summary>
    /// The tightest horizontal turn along the curve as a radius, in blocks (infinity for a straight line): the turn
    /// between two neighboring table segments over the length they share.
    /// </summary>
    public float MinRadius()
    {
        var min = float.PositiveInfinity;
        for (var i = 1; i < _points.Length - 1; i++)
        {
            var a = (_points[i] - _points[i - 1]).FlattenY();
            var b = (_points[i + 1] - _points[i]).FlattenY();
            var la = a.Length();
            var lb = b.Length();
            if (la < 1e-4f || lb < 1e-4f) continue;
            var turn = MathF.Abs(TrackHeading.Turn(TrackHeading.YawOf(a), TrackHeading.YawOf(b)));
            if (turn < 1e-5f) continue;
            min = MathF.Min(min, (la + lb) * 0.5f / turn);
        }
        return min;
    }

    /// <summary>The steepest rise or fall along the curve, as height over horizontal distance (0 on the flat).</summary>
    public float MaxGrade()
    {
        var max = 0f;
        for (var i = 1; i < _points.Length; i++)
        {
            var step = _points[i] - _points[i - 1];
            var run = step.FlattenY().Length();
            max = MathF.Max(max, run > 1e-4f ? MathF.Abs(step.Y) / run : (MathF.Abs(step.Y) > 1e-4f ? float.PositiveInfinity : 0f));
        }
        return max;
    }

    private Vector3 Bezier(float t)
    {
        var u = 1f - t;
        return u * u * u * Start + 3f * u * u * t * _c1 + 3f * u * t * t * _c2 + t * t * t * End;
    }
}
