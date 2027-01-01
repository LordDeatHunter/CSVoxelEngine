using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// The world matrices the sandworm model parts are drawn with, GL-free: the model is authored around its own
/// origin facing -Z (tools/generate-sandworm-model.py), so a segment is placed by a scale and a world matrix
/// facing along the chain, the inner tooth ring dilates about the centerline, the petals fold back about their hinges and
/// the plates of the body lift off the flesh about theirs.
/// </summary>
public static class SandwormPose
{
    /// <summary>The direction segment <paramref name="index"/> faces: along the chain through it (the head and
    /// the tail along their one link, a body segment from the one behind it to the one ahead of it).</summary>
    public static Vector3 Direction(SandwormChain chain, int index)
    {
        if (index <= 0 || index >= chain.Count - 1) return chain.Forward(index);
        var along = chain[index - 1] - chain[index + 1];
        return along.LengthSquared() < 1e-8f ? chain.Forward(index) : Vector3.Normalize(along);
    }

    /// <summary>
    /// The matrix of segment <paramref name="index"/> part: its draw scale (times <paramref name="shape"/>, how much
    /// wider, taller and longer it is drawn) about the segment center, turned to face <see cref="Direction"/> with its top up, moved
    /// <paramref name="sink"/> blocks down. The back of a segment that goes nearly straight up or down is turned by the yaw
    /// the worm faces, <paramref name="facing"/>, so a swaying column never spins about itself.
    /// </summary>
    public static Matrix4x4 Segment(SandwormChain chain, int index, Vector3? shape = null, float sink = 0f, float facing = 0f)
    {
        var forward = Direction(chain, index);
        var up = Back(forward, facing);
        var center = chain[index] - new Vector3(0f, sink, 0f);
        return Matrix4x4.CreateScale(SandwormChain.ScaleOf(index) * (shape ?? Vector3.One)) * Matrix4x4.CreateWorld(center, forward, up);
    }

    // The way a segment's back points: up when it lies, away from where the worm faces when it stands
    private static Vector3 Back(Vector3 forward, float facing)
    {
        var level = new Vector3(forward.X, 0f, forward.Z);
        var steep = MathUtils.SmoothStep(0.85f, 0.99f, MathF.Abs(forward.Y));
        if (steep <= 0f) return Vector3.UnitY;
        var ahead = level + new Vector3(MathF.Sin(facing), 0f, MathF.Cos(facing)) * steep;
        // Never quite nothing, though the worm leans back over itself
        ahead = ahead.LengthSquared() < 1e-6f ? Vector3.UnitZ : Vector3.Normalize(ahead);
        return Vector3.UnitY * level.Length() - ahead * forward.Y;
    }

    /// <summary>Dilate the inner tooth ring in the head's local plane, preserving throat depth.</summary>
    public static Matrix4x4 Mouth(in Matrix4x4 head, float radiusScale) =>
        Matrix4x4.CreateScale(radiusScale, radiusScale, 1f) * head;

    /// <summary>One petal of the mouth, its mesh about its own hinge at <paramref name="pivot"/> in the head's space, folded
    /// back from the centerline by <paramref name="open"/> (0..1) of <see cref="SandwormConfig.PetalDegrees"/>.</summary>
    public static Matrix4x4 Petal(in Matrix4x4 head, Vector3 pivot, float open) =>
        Hinged(head, pivot, -Vector3.UnitZ, open * SandwormConfig.PetalDegrees);

    /// <summary>One plate of a body segment, its mesh about its own hinge at <paramref name="pivot"/>, the edge of it toward the
    /// head, its other edge lifted off the flesh by <paramref name="open"/> (0..1) of
    /// <see cref="SandwormStandConfig.PlateDegrees"/>.</summary>
    public static Matrix4x4 Plate(in Matrix4x4 body, Vector3 pivot, float open) =>
        Hinged(body, pivot, Vector3.UnitZ, open * SandwormStandConfig.PlateDegrees);

    // Turned about the hinge's tangent, which takes the way it points toward the way out from the centerline
    private static Matrix4x4 Hinged(in Matrix4x4 part, Vector3 pivot, Vector3 points, float degrees)
    {
        var outward = Vector3.Normalize(new Vector3(pivot.X, pivot.Y, 0f));
        return Matrix4x4.CreateFromAxisAngle(Vector3.Cross(points, outward), MathUtils.ToRadians(degrees))
               * Matrix4x4.CreateTranslation(pivot) * part;
    }
}
