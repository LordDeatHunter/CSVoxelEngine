using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// The world matrices the sandworm model parts are drawn with, GL-free: the model is authored around its own
/// origin facing -Z (tools/generate-sandworm-model.py), so a segment is placed by a scale and a world matrix
/// facing along the chain, and the inner tooth ring dilates about the centerline.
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
    /// The matrix of segment <paramref name="index"/> part: its draw scale (times <paramref name="scaleFactor"/>)
    /// about the segment center, turned to face <see cref="Direction"/> with its top up, moved
    /// <paramref name="sink"/> blocks down.
    /// </summary>
    public static Matrix4x4 Segment(SandwormChain chain, int index, float scaleFactor = 1f, float sink = 0f)
    {
        var forward = Direction(chain, index);
        var up = MathF.Abs(forward.Y) > 0.98f ? Vector3.UnitZ : Vector3.UnitY;
        var center = chain[index] - new Vector3(0f, sink, 0f);
        return Matrix4x4.CreateScale(SandwormChain.ScaleOf(index) * scaleFactor) * Matrix4x4.CreateWorld(center, forward, up);
    }

    /// <summary>Dilate the inner tooth ring in the head's local plane, preserving throat depth.</summary>
    public static Matrix4x4 Mouth(in Matrix4x4 head, float radiusScale) =>
        Matrix4x4.CreateScale(radiusScale, radiusScale, 1f) * head;
}
