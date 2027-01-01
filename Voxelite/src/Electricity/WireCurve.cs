using System;
using System.Numerics;

namespace VoxelEngine.Electricity;

/// <summary>
/// The line a wire hangs in: a parabola from one end to the other, deepest at its middle by
/// <see cref="ElectricConfig.SagShare"/> of how far apart its ends stand on the level (a wire straight up and down does not
/// sag). The preview, the drawn wire, the blocked check and the shock all read this one curve. GL-free.
/// </summary>
public readonly record struct WireCurve(Vector3 From, Vector3 To)
{
    private const float BlocksPerSegment = 0.7f;
    private const int MinSegments = 2;

    /// <summary>How far apart the two ends are.</summary>
    public float Length => Vector3.Distance(From, To);

    /// <summary>Drawn straight: a preview that cannot be hung yet, whose sag would only hide it in the ground.</summary>
    public bool Taut { get; init; }

    /// <summary>How far the middle hangs below the straight line.</summary>
    public float Sag => Taut ? 0f : ElectricConfig.SagShare * new Vector2(To.X - From.X, To.Z - From.Z).Length();

    /// <summary>Straight pieces it is drawn and tested as.</summary>
    public int Segments => Math.Max(MinSegments, (int)MathF.Ceiling(Length / BlocksPerSegment));

    /// <summary>The point a share <paramref name="t"/> (0..1) of the way along.</summary>
    public Vector3 PointAt(float t) => Vector3.Lerp(From, To, t) - new Vector3(0f, 4f * Sag * t * (1f - t), 0f);

    /// <summary>The low and high corner of the box it hangs in.</summary>
    public (Vector3 Min, Vector3 Max) Bounds()
    {
        var low = Vector3.Min(From, To) - new Vector3(0f, Sag, 0f);
        return (low, Vector3.Max(From, To));
    }

    /// <summary>Whether any of it passes within <paramref name="reach"/> of the box round <paramref name="center"/>.</summary>
    public bool ComesWithin(float reach, Vector3 center, Vector3 halfExtent)
    {
        var segments = Segments * 2;
        for (var i = 0; i <= segments; i++)
        {
            var apart = Vector3.Max(Vector3.Abs(PointAt(i / (float)segments) - center) - halfExtent, Vector3.Zero);
            if (apart.LengthSquared() <= reach * reach) return true;
        }
        return false;
    }

    /// <summary>The point of it nearest to <paramref name="from"/>.</summary>
    public Vector3 Nearest(Vector3 from)
    {
        var nearest = From;
        var segments = Segments * 2;
        for (var i = 1; i <= segments; i++)
        {
            var point = PointAt(i / (float)segments);
            if (Vector3.DistanceSquared(point, from) < Vector3.DistanceSquared(nearest, from)) nearest = point;
        }
        return nearest;
    }

    /// <summary>How far along the ray from <paramref name="eye"/> along unit <paramref name="aim"/> it passes within
    /// <paramref name="radius"/> of the wire, at most <paramref name="reach"/>; null when it never does.</summary>
    public float? RayPass(Vector3 eye, Vector3 aim, float reach, float radius)
    {
        float? nearest = null;
        var segments = Segments * 4;
        for (var i = 0; i <= segments; i++)
        {
            var point = PointAt(i / (float)segments);
            var along = Vector3.Dot(point - eye, aim);
            if (along < 0f || along > (nearest ?? reach)) continue;
            if (Vector3.DistanceSquared(eye + aim * along, point) <= radius * radius) nearest = along;
        }
        return nearest;
    }
}
