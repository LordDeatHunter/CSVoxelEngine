using System;
using System.Numerics;

namespace VoxelEngine.Player.Posing;

/// <summary>A raised elbow leads the pick head. The wrist rolls the shaft down toward the aim,
/// then both joints ease directly from the impact into the current carrying pose.</summary>
internal static class PickaxeMotion
{
    internal const float RecoveryEnd = 0.90f;
    private const float LiftEnd = 0.28f;
    private const float FollowThrough = 0.63f;

    internal static (float Retract, float Extend, float Recover) Weights(float t) =>
        (MathUtils.SmoothStep(0f, LiftEnd, t), MathUtils.SmoothStep(LiftEnd, PunchPose.PunchStrikeEnd, t),
            MathUtils.SmoothStep(FollowThrough, RecoveryEnd, t));

    // View-space fist targets, measured right, up and forward from the eye.
    internal static readonly Vector3 Lift = new(0.36f, 0.16f, 0.32f);
    internal static readonly Vector3 Strike = new(0.14f, -0.085f, 0.57f);

    /// <summary>Keep the same point on the shaft inside the palm throughout the arc. The pick's
    /// display transform already turns the diagonal handle upright.</summary>
    internal static Matrix4x4 Held(PlayerModel model, Matrix4x4 forearm, Matrix4x4 display,
        float yaw, float pitch, bool offhand, float scale, Vector3 grip)
    {
        var side = offhand ? -1f : 1f;
        var palm = Vector3.Transform(new Vector3(0f, model.HandDepth() + 0.09f, 0f), forearm);
        var t = model.Picking && model.ArmsSwapped == offhand ? model.MineT : 0f;
        var (lift, _, recovery) = Weights(t);
        var active = lift * (1f - recovery);
        var drop = MathUtils.SmoothStep(LiftEnd + 0.02f, PunchPose.PunchStrikeEnd + 0.04f, t);
        var look = MathUtils.ToRadians(pitch);
        var wrist = MathUtils.Lerp(-0.30f, look + MathUtils.Lerp(0.18f, -0.77f, drop), active);
        var inward = MathUtils.Lerp(0.12f, MathUtils.Lerp(-0.14f, 0.24f, drop), active);
        var carry = MathUtils.ToRadians(-model.DrawnBodyYaw(yaw) - 90f) + model.SwayYaw;
        var aim = MathUtils.ToRadians(-yaw - 90f);
        var turn = carry + MathF.IEEERemainder(aim - carry, MathF.Tau) * active;
        // Cant the head so its leading tine meets the aim instead of hiding the whole blade edge-on.
        var hand = Matrix4x4.CreateRotationY(0.32f * side * active)
                   * Matrix4x4.CreateRotationX(wrist) * Matrix4x4.CreateRotationY(turn + side * inward)
                   * Matrix4x4.CreateTranslation(palm);
        var shift = grip - HeldItemPose.HeldItemGrip;
        return HeldItemPose.Pose(hand, display, scale, new Vector3(0f, 0.11f, 0.025f) + shift);
    }
}
