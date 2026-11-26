using System;
using System.Numerics;
using VoxelEngine.Player.Dodge;
using Pose = VoxelEngine.Player.PlayerModel.Pose;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// The dodge's body as pure functions of its progress t (0..1, <see cref="PlayerModel.DodgeProgress"/>): the body
/// snaps into a tuck (knees to the chest, arms hugging them, the back curled), turns one whole flip in the air (over
/// its side for a side roll, over backward for a back dodge) and opens out again to land on its feet. The flip is a
/// full turn, so the pose equals the base pose at both ends. Cosmetic; <see cref="PlayerDodge"/> is the gameplay.
/// </summary>
internal static class DodgeMotion
{
    // Shares of the dodge: the flip runs between these, the tuck is full from TuckIn to TuckOut and gone by TuckEnd
    internal const float SpinStart = 0.04f;
    internal const float SpinEnd = 0.74f;
    internal const float TuckIn = 0.2f;
    internal const float TuckOut = 0.5f;
    internal const float TuckEnd = 0.86f;

    // The tucked joints in radians (the Pose convention: positive hip and shoulder flex forward, a knee bends negative)
    private const float TuckHip = 1.75f;
    private const float TuckKnee = -2.2f;
    private const float TuckShoulder = 1.05f;
    private const float TuckElbow = 1.75f;
    private const float TuckTorso = -0.6f;
    // A side roll leads with the knee of the side it rolls to, drawn in a little further
    private const float LeadHipExtra = 0.3f;
    // A back dodge throws the arms up over the head as it launches, before they come in to the knees
    private const float BackArmThrow = 2.6f;
    private const float BackArmThrowEnd = 0.3f;

    // How far above the hips the body turns about: the middle of the tucked ball
    private const float SpinCenterAboveHips = 0.2f;

    /// <summary>How tucked the body is at <paramref name="t"/>, 0..1, 0 with zero slope at both ends.</summary>
    internal static float Tuck(float t)
    {
        t = MathUtils.Clamp01(t);
        if (t < TuckIn) return MathUtils.SmoothStep(t / TuckIn);
        if (t < TuckOut) return 1f;
        return 1f - MathUtils.SmoothStep((t - TuckOut) / (TuckEnd - TuckOut));
    }

    /// <summary>The angle of the flip at <paramref name="t"/>, in radians: 0 at the start to one whole turn.</summary>
    internal static float Spin(float t) =>
        MathF.Tau * MathUtils.SmoothStep((MathUtils.Clamp01(t) - SpinStart) / (SpinEnd - SpinStart));

    /// <summary>
    /// The flip as a rotation of the whole body in its own space (x right, y up, the front toward -z), about a point
    /// <see cref="SpinCenterAboveHips"/> over the hips at <paramref name="hipHeight"/>. The identity at both ends.
    /// </summary>
    internal static Matrix4x4 BodySpin(float t, DodgeDirection direction, float hipHeight)
    {
        var center = hipHeight + SpinCenterAboveHips;
        return Matrix4x4.CreateTranslation(0f, -center, 0f) * SpinRotation(t, direction)
               * Matrix4x4.CreateTranslation(0f, center, 0f);
    }

    /// <summary>The rotation of the flip at <paramref name="t"/> alone, in the body's space: the head goes over toward
    /// the side rolled to (about the front axis), or over backward (about the right axis).</summary>
    internal static Matrix4x4 SpinRotation(float t, DodgeDirection direction)
    {
        var angle = Spin(t);
        return direction switch
        {
            DodgeDirection.Left => Matrix4x4.CreateRotationZ(angle),
            DodgeDirection.Right => Matrix4x4.CreateRotationZ(-angle),
            _ => Matrix4x4.CreateRotationX(angle),
        };
    }

    /// <summary>Lays the tuck over <paramref name="pose"/>, weighted by <see cref="Tuck"/>.</summary>
    internal static Pose Apply(in Pose pose, float t, DodgeDirection direction)
    {
        var weight = Tuck(t);
        if (weight <= 0.001f) return pose;
        var leftLead = direction == DodgeDirection.Left ? LeadHipExtra : 0f;
        var rightLead = direction == DodgeDirection.Right ? LeadHipExtra : 0f;
        var shoulder = TuckShoulder;
        if (direction == DodgeDirection.Back)
            shoulder = MathUtils.Lerp(BackArmThrow, TuckShoulder, MathUtils.SmoothStep(MathUtils.Clamp01(t) / BackArmThrowEnd));
        return new Pose(
            MathUtils.Lerp(pose.LeftHip, TuckHip + leftLead, weight),
            MathUtils.Lerp(pose.RightHip, TuckHip + rightLead, weight),
            MathUtils.Lerp(pose.LeftKnee, TuckKnee, weight),
            MathUtils.Lerp(pose.RightKnee, TuckKnee, weight),
            MathUtils.Lerp(pose.LeftShoulder, shoulder, weight),
            MathUtils.Lerp(pose.RightShoulder, shoulder, weight),
            MathUtils.Lerp(pose.LeftElbow, TuckElbow, weight),
            MathUtils.Lerp(pose.RightElbow, TuckElbow, weight),
            MathUtils.Lerp(pose.TorsoPitch, TuckTorso, weight),
            pose.Bob);
    }
}
