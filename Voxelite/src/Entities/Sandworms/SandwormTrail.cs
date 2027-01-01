using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// Where a server's worm was a moment ago (GL-free): a player strikes the body it sees, which is the one the server sent
/// a trip ago, so on a server a swing may also land on any stretch that was drawn within the last
/// <see cref="SandwormConfig.TrailSeconds"/>. Without it a moving body is always gone from where the player hit it.
/// </summary>
internal sealed class SandwormTrail
{
    private readonly Vector3[][] _poses;
    // Bit i: segment i was drawn in that pose
    private readonly int[] _drawn;
    private float _untilNext;
    // The pose kept last
    private int _last;

    public SandwormTrail()
    {
        _poses = new Vector3[SandwormConfig.TrailPoses][];
        for (var i = 0; i < _poses.Length; i++) _poses[i] = new Vector3[SandwormConfig.SegmentCount];
        _drawn = new int[SandwormConfig.TrailPoses];
    }

    /// <summary>Keeps the body's pose now and then, and a segment that comes out between two of them at once, so none is drawn
    /// too briefly to be kept; <paramref name="ground"/> is the sand's height under each segment and
    /// <paramref name="visible"/> which of them are drawn.</summary>
    public void Note(SandwormChain chain, ReadOnlySpan<float> ground, ReadOnlySpan<bool> visible, float deltaTime)
    {
        _untilNext -= deltaTime;
        if (_untilNext <= 0f)
        {
            _untilNext = SandwormConfig.TrailSeconds / _poses.Length;
            _last = (_last + 1) % _poses.Length;
            _drawn[_last] = 0;
        }
        for (var i = 0; i < chain.Count; i++)
        {
            if (!visible[i] || (_drawn[_last] & (1 << i)) != 0) continue;
            _poses[_last][i] = chain[i] with { Y = MathF.Max(chain[i].Y, ground[i] + SandwormConfig.AimOverSandBlocks) };
            _drawn[_last] |= 1 << i;
        }
    }

    /// <summary>Appends every point a blow could have been aimed at to <paramref name="into"/> from
    /// <paramref name="count"/> on, and returns the new count.</summary>
    public int Collect(Span<Vector3> into, int count)
    {
        for (var pose = 0; pose < _poses.Length; pose++)
        for (var i = 0; i < SandwormConfig.SegmentCount && count < into.Length; i++)
            if ((_drawn[pose] & (1 << i)) != 0) into[count++] = _poses[pose][i];
        return count;
    }

    /// <summary>The segment that <paramref name="point"/> is a point of, one <see cref="Collect"/> gave; -1 for
    /// none.</summary>
    public int SegmentAt(Vector3 point)
    {
        for (var pose = 0; pose < _poses.Length; pose++)
        for (var i = 0; i < SandwormConfig.SegmentCount; i++)
            if ((_drawn[pose] & (1 << i)) != 0 && _poses[pose][i] == point) return i;
        return -1;
    }
}
