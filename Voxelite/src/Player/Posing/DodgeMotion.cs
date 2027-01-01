using System.Numerics;
using VoxelEngine.Player.Dodge;
using Pose = VoxelEngine.Player.PlayerModel.Pose;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// The dodge's body as pure functions of its progress t (0..1, <see cref="PlayerModel.DodgeProgress"/>): a slide
/// along the ground. The body drops at once into the slide, holds it while it skids and rises again at the end
/// (<see cref="Weight"/>, 0 at both ends, so the pose equals the base pose before and after). To a side the whole
/// body leans over about its feet, away from where it is going, so the feet lead: the leading leg stretched out, the
/// other folded under, the low hand down at the ground and the high arm out for balance, the torso held a little more
/// upright than the legs. Backward it is a low lunge skidding back: the body pitched forward over a deeply bent front
/// leg, the other leg stretched out behind, one hand down in front and the other arm swept back. A diagonal (back and
/// to a side) is the side slide pitched forward as well, so the head still goes over away from where the body slides.
/// Cosmetic; <see cref="PlayerDodge"/> is the gameplay.
/// </summary>
internal static class DodgeMotion
{
    // Shares of the dodge: down into the slide by DropEnd, held until RiseStart, up again by the end
    internal const float DropEnd = 0.16f;
    internal const float RiseStart = 0.68f;

    // How far the whole body leans over about its feet, in radians: sideways for a side slide, forward for a back
    // one, and both at once (each a little less) for a diagonal
    private const float SideLean = 0.85f;
    private const float BackLean = 0.45f;
    private const float DiagonalSideLean = 0.7f;
    private const float DiagonalBackLean = 0.35f;
    // The share of the side lean the torso takes back out, so the hips lead and the chest stays nearer upright
    private const float SideTorsoRighting = 0.45f;

    // A side slide's legs (the Pose convention: positive hip flexes forward, a knee bends negative) and torso pitch
    private const float SideLeadHip = 0.2f;
    private const float SideLeadKnee = -0.12f;
    private const float SideFoldHip = 1.05f;
    private const float SideFoldKnee = -1.75f;
    private const float SideTorso = -0.2f;

    // A back slide's lunge: the left leg bent deep under the body, the right stretched out behind, the chest low,
    // and the drop that keeps both feet on the ground
    private const float BackFrontHip = 1.3f;
    private const float BackFrontKnee = -1.7f;
    private const float BackRearHip = -0.5f;
    private const float BackRearKnee = -0.15f;
    private const float BackTorso = -0.35f;
    private const float BackDrop = 0.24f;

    /// <summary>One arm's slide pose, in <see cref="LimbFrames.UpperFrame"/>'s and <see cref="LimbFrames.ForeFrame"/>'s terms.</summary>
    internal readonly record struct ArmPose(float Roll, float Flex, float Yaw, float Forearm, float Bend);

    // To a side: the low arm (the side leaned to) reaches out and down to the ground, the high one is flung up and out
    private static readonly ArmPose SideLowArm = new(0.75f, 0.15f, 0f, 0.15f, 0f);
    private static readonly ArmPose SideHighArm = new(1.75f, 0.2f, 0f, 0.5f, 0.2f);
    // Backward: the left hand down at the ground ahead, the right arm swept back behind
    private static readonly ArmPose BackGroundArm = new(0.2f, 0.95f, 0f, 0.1f, 0f);
    private static readonly ArmPose BackSweptArm = new(0.5f, -1.1f, 0f, 0.35f, 0f);

    // The side a slide goes to: -1 left, +1 right, 0 straight back
    private static float SideOf(DodgeDirection direction) => direction switch
    {
        DodgeDirection.Left or DodgeDirection.BackLeft => -1f,
        DodgeDirection.Right or DodgeDirection.BackRight => 1f,
        _ => 0f,
    };

    /// <summary>How far into the slide pose the body is at <paramref name="t"/>, 0..1, 0 with zero slope at both ends.</summary>
    internal static float Weight(float t)
    {
        t = MathUtils.Clamp01(t);
        if (t < DropEnd) return MathUtils.SmoothStep(t / DropEnd);
        if (t < RiseStart) return 1f;
        return 1f - MathUtils.SmoothStep((t - RiseStart) / (1f - RiseStart));
    }

    /// <summary>
    /// The lean of the whole body about its feet at <paramref name="t"/>, in its own space (x right, y up, the front
    /// toward -z): the head goes over away from the side slid to, forward for a back slide, and both for a diagonal.
    /// The identity at both ends.
    /// </summary>
    internal static Matrix4x4 BodyLean(float t, DodgeDirection direction)
    {
        var weight = Weight(t);
        var side = SideOf(direction);
        return direction switch
        {
            DodgeDirection.Left or DodgeDirection.Right => Matrix4x4.CreateRotationZ(side * SideLean * weight),
            DodgeDirection.Back => Matrix4x4.CreateRotationX(-BackLean * weight),
            _ => Matrix4x4.CreateRotationZ(side * DiagonalSideLean * weight)
                 * Matrix4x4.CreateRotationX(-DiagonalBackLean * weight),
        };
    }

    /// <summary>The roll the torso adds on its hips at <paramref name="t"/>: part of a sideways lean taken back out.</summary>
    internal static float TorsoRoll(float t, DodgeDirection direction) =>
        -SideOf(direction) * SideLean * SideTorsoRighting * Weight(t);

    /// <summary>The slide pose of the right arm, or the left when not <paramref name="right"/>.</summary>
    internal static ArmPose Arm(DodgeDirection direction, bool right)
    {
        var side = SideOf(direction);
        if (side == 0f) return right ? BackSweptArm : BackGroundArm;
        // The body leans away from where it slides, so the low arm is the one on the other side
        return right == side < 0f ? SideLowArm : SideHighArm;
    }

    /// <summary>Lays the slide's legs, torso pitch and drop over <paramref name="pose"/>, weighted by <see cref="Weight"/>;
    /// the arms are frames (<see cref="Arm"/>, laid by <see cref="ArmOverlays"/>).</summary>
    internal static Pose Apply(in Pose pose, float t, DodgeDirection direction)
    {
        var weight = Weight(t);
        if (weight <= 0.001f) return pose;
        // To a side the leading leg is the one on the side slid to; straight back the right leg trails out behind
        var slideSide = SideOf(direction);
        var leftLeads = slideSide < 0f;
        var side = slideSide != 0f;
        var leftHip = side ? (leftLeads ? SideLeadHip : SideFoldHip) : BackFrontHip;
        var rightHip = side ? (leftLeads ? SideFoldHip : SideLeadHip) : BackRearHip;
        var leftKnee = side ? (leftLeads ? SideLeadKnee : SideFoldKnee) : BackFrontKnee;
        var rightKnee = side ? (leftLeads ? SideFoldKnee : SideLeadKnee) : BackRearKnee;
        return new Pose(
            MathUtils.Lerp(pose.LeftHip, leftHip, weight),
            MathUtils.Lerp(pose.RightHip, rightHip, weight),
            MathUtils.Lerp(pose.LeftKnee, leftKnee, weight),
            MathUtils.Lerp(pose.RightKnee, rightKnee, weight),
            pose.LeftShoulder, pose.RightShoulder, pose.LeftElbow, pose.RightElbow,
            MathUtils.Lerp(pose.TorsoPitch, side ? SideTorso : BackTorso, weight),
            MathUtils.Lerp(pose.Bob, side ? 0f : -BackDrop, weight));
    }
}
