using System;
using System.Numerics;
using VoxelEngine.Player.Posing;

namespace VoxelEngine.Player.Grapple;

/// <summary>
/// Where a grappling hook's rope and hook are drawn, GL-free: the renderer draws what this says and the tests hold it to
/// its rules. The rope runs from the thrower's hand to the hook along <see cref="FishingLine.Points"/>'s curve: straight
/// while it holds the body taut, sagging under its own weight by a share of its slack when the body is nearer the
/// anchor than the rope is long, and a little behind a flying hook. Each of its <see cref="FishingLine.Segments"/> pieces
/// stretches the one-block rope model (<see cref="Segment"/>); the hook model points its rope ring back at the hand
/// (<see cref="Hook"/>).
/// </summary>
public static class GrappleRope
{
    // The sag of a slack rope per block of slack, and the most it ever hangs
    private const float SagPerSlackBlock = 0.35f;
    private const float MaxSagBlocks = 1.6f;
    // A flying or returning rope trails a little behind its hook, a share of its length
    private const float FlightSagShare = 0.04f;

    /// <summary>How far the middle of the rope from <paramref name="hand"/> hangs below its chord for a hook showing
    /// <paramref name="look"/>: none while the rope holds the body taut.</summary>
    public static float Sag(Vector3 hand, GrappleLook look)
    {
        var distance = Vector3.Distance(hand, look.Point);
        if (look.State != GrappleState.Attached) return MathF.Min(MaxSagBlocks, distance * FlightSagShare);
        return MathF.Min(MaxSagBlocks, MathF.Max(0f, look.RopeLength - distance) * SagPerSlackBlock);
    }

    /// <summary>Fills <paramref name="points"/> (<see cref="FishingLine.Segments"/> + 1 long) with the rope from
    /// <paramref name="hand"/> to the hook of <paramref name="look"/>.</summary>
    public static void Points(Vector3 hand, GrappleLook look, Span<Vector3> points) =>
        FishingLine.Points(hand, look.Point, Sag(hand, look), points);

    /// <summary>The matrix that lays the rope model (one block along +Y from its base) from <paramref name="from"/> to
    /// <paramref name="to"/>, stretched to their distance.</summary>
    public static Matrix4x4 Segment(Vector3 from, Vector3 to)
    {
        var along = to - from;
        var length = along.Length();
        if (length < 1e-5f) return Matrix4x4.CreateScale(1f, 0f, 1f) * Matrix4x4.CreateTranslation(from);
        return Matrix4x4.CreateScale(1f, length, 1f) * Turn(along / length) * Matrix4x4.CreateTranslation(from);
    }

    /// <summary>The matrix of the hook model (authored with its rope ring toward +Y) at <paramref name="tip"/>, its ring
    /// turned back toward <paramref name="hand"/> so the prongs lead in flight and dig in at the anchor.</summary>
    public static Matrix4x4 Hook(Vector3 tip, Vector3 hand)
    {
        var back = hand - tip;
        var up = back.LengthSquared() > 1e-8f ? Vector3.Normalize(back) : Vector3.UnitY;
        return Turn(up) * Matrix4x4.CreateTranslation(tip);
    }

    // The turn that carries +Y onto the unit direction
    private static Matrix4x4 Turn(Vector3 direction)
    {
        var dot = Vector3.Dot(Vector3.UnitY, direction);
        if (dot > 0.9999f) return Matrix4x4.Identity;
        if (dot < -0.9999f) return Matrix4x4.CreateRotationX(MathF.PI);
        var axis = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, direction));
        return Matrix4x4.CreateFromAxisAngle(axis, MathF.Acos(dot));
    }
}
