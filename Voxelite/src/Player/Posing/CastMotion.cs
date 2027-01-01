using System;
using Pose = VoxelEngine.Player.PlayerModel.Pose;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// The staff cast's gesture as pure functions of its progress t (0..1, <see cref="PlayerModel.CastProgress"/>):
/// the right arm raises the staff up over the head-front, thrusts it straight forward with a snap, recoils a
/// little and eases back to whatever the base pose holds, with a small lean back on the raise and forward into
/// the thrust; the staff tips forward out of the fist with the thrust, its tip toward what it is cast at
/// (<see cref="StaffTilt"/>). A cast on yourself (<c>onSelf</c>, <see cref="PlayerModel.CastOnSelf"/>) raises the
/// staff higher and brings it down folded toward the chest instead, its tip turned back at the body, so the magic falls
/// over the caster. A held channel (<see cref="PlayerModel.ChannelHold"/>, 0..1) settles the arm lower than
/// the thrust with the staff leveled further, so its beam leaves under the line of sight. Cosmetic only; the held
/// item stays the staff.
/// </summary>
internal static class CastMotion
{
    // Phase ends as shares of the cast: the raise, the snapping thrust, the recoil, then the eased return
    internal const float RaiseEnd = 0.28f;
    internal const float ThrustEnd = 0.48f;
    internal const float RecoilEnd = 0.62f;

    // Absolute joint targets in radians, the ThrowPose convention (positive shoulder = forward flex)
    internal const float RaisedShoulder = 2.3f;
    internal const float RaisedElbow = 1.0f;
    internal const float ThrustShoulder = 1.55f;
    internal const float ThrustElbow = 0.05f;
    internal const float RecoilShoulder = 1.35f;
    internal const float RecoilElbow = 0.35f;

    // A self cast's arm: raised higher, then folded in toward the chest, then settling a little out again
    internal const float SelfRaisedShoulder = 2.75f;
    internal const float SelfRaisedElbow = 0.5f;
    internal const float SelfFoldShoulder = 0.85f;
    internal const float SelfFoldElbow = 1.95f;
    internal const float SelfSettleShoulder = 0.7f;
    internal const float SelfSettleElbow = 1.6f;

    // Degrees a self cast turns the staff's tip back toward the body (a display roll the other way)
    internal const float SelfTiltDegrees = -70f;

    // A held channel's arm: out ahead at chest height, the elbow a little bent
    internal const float HoldShoulder = 1.05f;
    internal const float HoldElbow = 0.3f;

    // Degrees the staff tips forward out of the fist (a display roll): at the thrust, and through a held channel
    internal const float ThrustTiltDegrees = 35f;
    internal const float HoldTiltDegrees = 62f;

    // Torso pitch the gesture adds (negative = forward): back a touch on the raise, forward into the thrust
    private const float RaiseLean = 0.04f;
    private const float ThrustLean = -0.12f;

    /// <summary>How much of the gesture's arm shows: eased in over the raise, full through the thrust and recoil,
    /// eased out over the return; 0 with zero slope at both ends.</summary>
    internal static float Weight(float t)
    {
        t = MathUtils.Clamp01(t);
        if (t < RaiseEnd) return MathUtils.SmoothStep(t / RaiseEnd);
        if (t < RecoilEnd) return 1f;
        return 1f - MathUtils.SmoothStep((t - RecoilEnd) / (1f - RecoilEnd));
    }

    /// <summary>How much of the cast arm shows with a channel held by <paramref name="hold"/> (0..1): the gesture's
    /// own weight, never under the hold.</summary>
    internal static float Weight(float t, float hold) => MathF.Max(Weight(t), MathUtils.Clamp01(hold));

    /// <summary>
    /// Degrees the staff tips forward out of the fist, as a display roll (<see cref="PlayerModel.HeldItemRotationOffset"/>):
    /// none through the raise, up to <see cref="ThrustTiltDegrees"/> with the thrust, kept through the recoil and eased
    /// off over the return; a held channel takes it to <see cref="HoldTiltDegrees"/>. Continuous, 0 at rest.
    /// </summary>
    internal static float StaffTilt(float t, float hold, bool onSelf = false)
    {
        t = MathUtils.Clamp01(t);
        float thrust;
        if (t < RaiseEnd) thrust = 0f;
        else if (t < ThrustEnd) thrust = MathUtils.EaseOutCubic((t - RaiseEnd) / (ThrustEnd - RaiseEnd));
        else if (t < RecoilEnd) thrust = 1f;
        else thrust = 1f - MathUtils.SmoothStep((t - RecoilEnd) / (1f - RecoilEnd));
        return MathUtils.Lerp(thrust * (onSelf ? SelfTiltDegrees : ThrustTiltDegrees), HoldTiltDegrees,
            MathUtils.Clamp01(hold));
    }

    /// <summary>The right shoulder's target at progress <paramref name="t"/>, of a self cast when
    /// <paramref name="onSelf"/>.</summary>
    internal static float Shoulder(float t, bool onSelf = false) => onSelf
        ? Target(t, SelfRaisedShoulder, SelfFoldShoulder, SelfSettleShoulder)
        : Target(t, RaisedShoulder, ThrustShoulder, RecoilShoulder);

    /// <summary>The right elbow's target at progress <paramref name="t"/>, of a self cast when
    /// <paramref name="onSelf"/>.</summary>
    internal static float Elbow(float t, bool onSelf = false) => onSelf
        ? Target(t, SelfRaisedElbow, SelfFoldElbow, SelfSettleElbow)
        : Target(t, RaisedElbow, ThrustElbow, RecoilElbow);

    // Each phase starts where the last one ended, so the target is continuous
    private static float Target(float t, float raised, float thrust, float recoil)
    {
        t = MathUtils.Clamp01(t);
        if (t < RaiseEnd) return raised;
        if (t < ThrustEnd) return MathUtils.Lerp(raised, thrust, MathUtils.EaseOutCubic((t - RaiseEnd) / (ThrustEnd - RaiseEnd)));
        if (t < RecoilEnd) return MathUtils.Lerp(thrust, recoil, MathUtils.SmoothStep((t - ThrustEnd) / (RecoilEnd - ThrustEnd)));
        return recoil;
    }

    /// <summary>The torso pitch the gesture adds at progress <paramref name="t"/> (negative leans forward);
    /// continuous and 0 at both ends.</summary>
    internal static float Lean(float t)
    {
        t = MathUtils.Clamp01(t);
        float shape;
        if (t < RaiseEnd) shape = RaiseLean;
        else if (t < ThrustEnd) shape = MathUtils.Lerp(RaiseLean, ThrustLean, MathUtils.SmoothStep((t - RaiseEnd) / (ThrustEnd - RaiseEnd)));
        else shape = MathUtils.Lerp(ThrustLean, 0f, MathUtils.SmoothStep((t - ThrustEnd) / (1f - ThrustEnd)));
        return Weight(t) * shape;
    }

    /// <summary>Lays the gesture's right arm over <paramref name="pose"/>, settled toward a held channel's arm by
    /// <paramref name="hold"/> (0..1), the self cast's arm when <paramref name="onSelf"/>; every other joint is left
    /// as it is.</summary>
    internal static Pose Apply(in Pose pose, float t, float hold, bool onSelf = false)
    {
        var weight = Weight(t, hold);
        if (weight <= 0.001f) return pose;
        hold = MathUtils.Clamp01(hold);
        var shoulder = MathUtils.Lerp(pose.RightShoulder, MathUtils.Lerp(Shoulder(t, onSelf), HoldShoulder, hold), weight);
        var elbow = MathUtils.Lerp(pose.RightElbow, MathUtils.Lerp(Elbow(t, onSelf), HoldElbow, hold), weight);
        return new Pose(pose.LeftHip, pose.RightHip, pose.LeftKnee, pose.RightKnee,
            pose.LeftShoulder, shoulder, pose.LeftElbow, elbow, pose.TorsoPitch, pose.Bob);
    }
}
