using System;
using System.Numerics;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>Which part of the model a chain segment is drawn with.</summary>
public enum SandwormSegmentKind
{
    Head,
    Body,
    Tail,
}

/// <summary>
/// The sandworm's body: a chain of rigid segments, each held a fixed link distance behind the one ahead, so
/// moving the head tugs every other segment along (follow-the-leader). GL-free, state is only the segment
/// centers, and the whole thing is a deterministic function of the head's path. A link may not bend sharper
/// than <see cref="SandwormConfig.MaxBendDegrees"/>, so a hard turn sweeps the body round in an arc rather than
/// folding it.
/// </summary>
public sealed class SandwormChain
{
    private static readonly float[] Links = BuildLinks();

    private readonly Vector3[] _points;
    private readonly float _maxBendRadians = SandwormConfig.MaxBendDegrees * MathF.PI / 180f;

    /// <summary>Lays the chain out straight behind <paramref name="head"/>, opposite <paramref name="forward"/>.</summary>
    public SandwormChain(Vector3 head, Vector3 forward)
    {
        _points = new Vector3[SandwormConfig.SegmentCount];
        var back = -ChainFollow.Direction(forward, -Vector3.UnitZ);
        _points[0] = head;
        for (var i = 1; i < _points.Length; i++)
            _points[i] = _points[i - 1] + back * LinkLength(i);
    }

    /// <summary>The number of segments.</summary>
    public int Count => _points.Length;

    /// <summary>The head segment's center.</summary>
    public Vector3 Head => _points[0];

    /// <summary>The center of segment <paramref name="index"/> (0 is the head).</summary>
    public Vector3 this[int index] => _points[index];

    /// <summary>The model part segment <paramref name="index"/> is drawn with.</summary>
    public static SandwormSegmentKind KindOf(int index) =>
        index == 0 ? SandwormSegmentKind.Head
        : index == SandwormConfig.SegmentCount - 1 ? SandwormSegmentKind.Tail
        : SandwormSegmentKind.Body;

    /// <summary>The distance from segment <paramref name="index"/> to the one ahead of it.</summary>
    public static float LinkLength(int index) =>
        index <= 1 ? SandwormConfig.HeadLinkBlocks
        : index == SandwormConfig.SegmentCount - 1 ? SandwormConfig.TailLinkBlocks
        : SandwormConfig.BodyLinkBlocks;

    /// <summary>The draw scale of segment <paramref name="index"/>: 1 for the head, tapering along the body to the tail.</summary>
    public static float ScaleOf(int index)
    {
        var last = SandwormConfig.SegmentCount - 1;
        if (index <= 0) return 1f;
        if (index >= last) return SandwormConfig.TailScale;
        var t = (index - 1) / (float)Math.Max(1, last - 2);
        return SandwormConfig.BodyScaleStart + (SandwormConfig.BodyScaleEnd - SandwormConfig.BodyScaleStart) * t;
    }

    /// <summary>
    /// The direction segment <paramref name="index"/> faces: from the segment behind it toward it (the head
    /// faces along the first link), a unit vector.
    /// </summary>
    public Vector3 Forward(int index)
    {
        var toward = index == 0 ? _points[0] - _points[1] : _points[index - 1] - _points[index];
        return ChainFollow.Direction(toward, -Vector3.UnitZ);
    }

    /// <summary>
    /// Moves the head to <paramref name="head"/> and drags every segment behind it to its link distance,
    /// each toward where it was, with the bend limit applied down the chain.
    /// </summary>
    public void Follow(Vector3 head)
    {
        _points[0] = head;
        ChainFollow.Follow(_points, Links, _maxBendRadians);
    }

    /// <summary>Puts segment <paramref name="index"/> (from 1; the head moves through <see cref="Follow"/>) at
    /// <paramref name="center"/>: a client's mirror takes the server's chain from each snapshot, so every client draws the
    /// same body, and drags it on from there between snapshots. An index out of range is ignored.</summary>
    public void Set(int index, Vector3 center)
    {
        if (index >= 1 && index < _points.Length) _points[index] = center;
    }

    /// <summary>Lets the segments from <paramref name="first"/> to <paramref name="last"/> that hang over the sand fall by up to
    /// <paramref name="drop"/> blocks toward it (<see cref="SandwormPosture.RestOn"/>, <paramref name="ground"/> the sand's
    /// height under each), every link kept at its length. One under the sand stays there.</summary>
    public void Settle(ReadOnlySpan<float> ground, float drop, int first, int last)
    {
        for (var i = first; i <= last; i++)
        {
            var rest = SandwormPosture.RestOn(ground[i], i);
            if (_points[i].Y > rest) _points[i].Y = MathF.Max(rest, _points[i].Y - drop);
        }
        Follow(_points[0]);
    }

    /// <summary>Bends the segments up to <paramref name="end"/> into the neck of a reared snake under a head that faces
    /// <paramref name="yaw"/>, as far as <paramref name="weight"/> (0..1) says: back from the head, then steeper and steeper
    /// down to the sand.</summary>
    public void Rear(float yaw, int end, float weight)
    {
        var back = new Vector3(-MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
        for (var i = 1; i < end; i++)
        {
            var pitch = (SandwormConfig.RearPitchDegrees + (i - 1) * SandwormConfig.RearBendDegrees) * MathF.PI / 180f;
            var goal = _points[i - 1] + (back * MathF.Cos(pitch) - Vector3.UnitY * MathF.Sin(pitch)) * Links[i];
            _points[i] = Vector3.Lerp(_points[i], goal, weight);
        }
        Follow(_points[0]);
    }

    /// <summary>Moves every segment behind the head <paramref name="share"/> of the way to where <paramref name="body"/> has it
    /// (<see cref="SandwormColumn.Collect"/>).</summary>
    public void Take(ReadOnlySpan<Vector3> body, float share)
    {
        for (var i = 1; i < _points.Length; i++) _points[i] = Vector3.Lerp(_points[i], body[i], share);
        Follow(_points[0]);
    }

    /// <summary>Moves every segment <paramref name="share"/> of the way to lying on the sand behind the one ahead, along the
    /// way it lies already; one that hangs or stands straight under it goes back from <paramref name="yaw"/>.</summary>
    public void LieDown(float yaw, ReadOnlySpan<float> ground, float share)
    {
        var back = new Vector3(-MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
        for (var i = 1; i < _points.Length; i++)
        {
            var away = new Vector3(_points[i].X - _points[i - 1].X, 0f, _points[i].Z - _points[i - 1].Z);
            if (away.Length() > Links[i] * 0.3f) back = Vector3.Normalize(away);
            var goal = _points[i - 1] + back * Links[i];
            _points[i] = Vector3.Lerp(_points[i], goal with { Y = SandwormPosture.RestOn(ground[i], i) }, share);
        }
        Follow(_points[0]);
    }

    /// <summary>Swings the end of the body from segment <paramref name="root"/> on so the last segment comes as near
    /// <paramref name="goal"/> as it reaches, the root and everything ahead of it left where they are.</summary>
    public void ReachTail(int root, Vector3 goal)
    {
        var last = _points.Length - 1;
        for (var pass = 0; pass < 4; pass++)
        {
            _points[last] = goal;
            for (var i = last - 1; i > root; i--)
                _points[i] = _points[i + 1] + ChainFollow.Direction(_points[i] - _points[i + 1], Vector3.UnitY) * Links[i + 1];
            for (var i = root + 1; i <= last; i++)
                _points[i] = _points[i - 1] + ChainFollow.Direction(_points[i] - _points[i - 1], Vector3.UnitY) * Links[i];
        }
    }

    /// <summary>Lays the body behind the head on the circle round <paramref name="center"/> the head runs (yaw growing), as
    /// much of it as the head has drawn on by <paramref name="traveled"/> blocks of its way; the rest trails after.</summary>
    public void Wrap(Vector3 center, float traveled, ReadOnlySpan<float> ground)
    {
        var away = new Vector3(_points[0].X - center.X, 0f, _points[0].Z - center.Z);
        var radius = away.Length();
        if (radius < Links[1]) return;
        var yaw = MathF.Atan2(away.X, away.Z);
        var arc = 0f;
        for (var i = 1; i < _points.Length; i++)
        {
            arc += Links[i];
            var weight = MathUtils.Clamp01((traveled - arc) / Links[1]);
            if (weight <= 0f) break;
            yaw -= 2f * MathF.Asin(MathF.Min(1f, Links[i] / (2f * radius)));
            var goal = new Vector3(center.X + MathF.Sin(yaw) * radius, SandwormPosture.RestOn(ground[i], i),
                center.Z + MathF.Cos(yaw) * radius);
            _points[i] = Vector3.Lerp(_points[i], goal, weight);
        }
        Follow(_points[0]);
    }

    private static float[] BuildLinks()
    {
        var links = new float[SandwormConfig.SegmentCount];
        for (var i = 1; i < links.Length; i++) links[i] = LinkLength(i);
        return links;
    }
}
