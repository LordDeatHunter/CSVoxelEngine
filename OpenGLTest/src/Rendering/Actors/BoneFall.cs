using System;
using System.Numerics;

namespace VoxelEngine.Rendering.Actors;

/// <summary>Ballistic motion from a detached joint's last pose. Sampled without simulation state so
/// mirrors, shadows and the color pass all see the same throw. The feet define the local ground plane.</summary>
internal static class BoneFall
{
    internal static Matrix4x4 Pose(Matrix4x4 pose, Vector3 min, Vector3 max, float floor, int part,
        float progress, float duration)
    {
        if (progress <= 0f) return pose;
        var center = Vector3.Transform((min + max) * 0.5f, pose);
        var half = (max - min) * 0.5f;
        var time = progress * duration;
        // Golden-angle spacing keeps neighboring bones from following the same path.
        var angle = part * 2.399963f;
        var heading = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
        var up = JuiceConfig.BoneLift * (0.65f + 0.35f * heading.Z);
        var contact = MathF.Max(0f, center.Y - floor - MathF.Min(half.Y, half.Z));
        var impact = MathF.Sqrt(up * up + 2f * BodyMotion.Gravity * contact);
        var flight = (up + impact) / BodyMotion.Gravity;
        var bounce = MathF.Max(0f, time - flight);
        var travel = MathF.Min(time, flight) + 0.22f * MathF.Min(bounce, 0.16f);
        var slide = heading * (travel * JuiceConfig.BoneSpeed * (1f + heading.X * 0.25f));
        var spin = MathF.Min(1f, time / flight);
        var pitch = (part % 2 == 0 ? 1f : -1f) * MathF.PI * 0.5f * spin;
        var shrink = 1f - MathUtils.SmoothStep(0.76f, 1f, progress);
        var transform = pose * Matrix4x4.CreateTranslation(-center)
                        * Matrix4x4.CreateRotationX(pitch)
                        * Matrix4x4.CreateRotationY(spin * (1f + heading.Z * 2f))
                        * Matrix4x4.CreateScale(shrink);
        // Project the rotated box onto Y so the long end of a shin never digs through the floor.
        var extent = Vector3.Dot(half, Vector3.Abs(new Vector3(transform.M12, transform.M22, transform.M32)));
        var y = center.Y + time * (up - 0.5f * BodyMotion.Gravity * time);
        var rebound = bounce * (impact * JuiceConfig.BoneRestitution - 0.5f * BodyMotion.Gravity * bounce);
        slide.Y = MathF.Max(y, floor + extent + MathF.Max(0f, rebound)) - center.Y;
        return transform * Matrix4x4.CreateTranslation(center + slide);
    }
}
