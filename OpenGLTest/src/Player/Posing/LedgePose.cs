using System;
using System.Numerics;
using VoxelEngine.Player.Ledge;
using Pose = VoxelEngine.Player.PlayerModel.Pose;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// The body on a ledge, driven by the hold's climb progress (<see cref="LedgeClimb.Progress"/>, forward and back alike):
/// hanging, both hands on the edge over the head and the legs dangling against the wall; pulling up, the hands staying
/// on the edge as the body rises past them until the arms press down beside the hips and the right knee comes up onto
/// the top; then over the edge, the left leg following, until the body stands. The hands are put on the edge by the arm
/// solve (<see cref="ArmSolver.Reach"/>, <see cref="BodyPartMatrices"/>); the body faces the wall, whatever the look
/// does, and nothing is drawn in either hand. Cosmetic: <see cref="LedgeClimb"/> is the gameplay.
/// </summary>
internal sealed class LedgePose
{
    // The hands on the edge: this far in from the body's middle toward the wall (the body's face and a hand's width onto
    // the top) and this far out to each side (a shoulder-wide grip, which also keeps them off the crosshair in first person)
    private const float HandForward = PlayerPhysics.PlayerRadius + 0.14f;
    private const float HandSide = 0.32f;
    // How fast the shown progress follows the reported one (a remote's arrives at the state rate)
    private const float ProgressFollowRate = 16f;

    // The hang's legs dangle a little forward against the wall, knees soft; the stepping knee comes up this high
    private const float HangHip = 0.12f;
    private const float HangKnee = -0.25f;
    private const float StepHip = 1.45f;
    private const float StepKnee = -1.9f;
    private const float FollowHip = 0.9f;
    private const float FollowKnee = -1.3f;
    // The torso leans into the wall on the hang and over the hands as they press down
    private const float HangTorso = -0.08f;
    private const float PressTorso = -0.5f;

    private float? _target;
    private bool _yawKnown;

    /// <summary>How far into the ledge pose the body is, 0..1, easing in and out at <see cref="LedgeConfig.PoseBlendRate"/>.</summary>
    public float Blend { get; private set; }

    /// <summary>The climb progress the pose shows, 0 (hanging) to 1 (on top).</summary>
    public float Progress { get; private set; }

    /// <summary>The yaw the body faces while on the ledge (degrees, the camera's convention): the wall's axis, taken from
    /// the look at the grab snapped to the nearest one (a grab needs the body to face the wall roughly).</summary>
    public float WallYaw { get; private set; }

    /// <summary>Whether the ledge has the body: it faces the wall and its hands are on the edge.</summary>
    public bool Holds => Blend > 0.001f;

    /// <summary>Whether both hands are far enough onto the edge that nothing is drawn in them.</summary>
    public bool HidesHeld => Blend > 0.3f;

    /// <summary>Sets the hold to show: its climb progress, or null for none. <paramref name="lookYaw"/> is the look
    /// at the moment, which the wall's axis is taken from the first time a hold is shown.</summary>
    public void Set(float? progress, float lookYaw)
    {
        if (progress is { } p && !_yawKnown)
        {
            WallYaw = MathF.Round(lookYaw / 90f) * 90f;
            Progress = MathUtils.Clamp01(p);
            _yawKnown = true;
        }
        _target = progress;
    }

    /// <summary>Eases the blend and the shown progress by <paramref name="deltaTime"/>.</summary>
    public void Step(float deltaTime)
    {
        Blend = MathUtils.Damp(Blend, _target.HasValue ? 1f : 0f, LedgeConfig.PoseBlendRate, deltaTime);
        if (_target is { } p)
            Progress = MathUtils.Damp(Progress, MathUtils.Clamp01(p), ProgressFollowRate, deltaTime);
        else if (Blend < 0.001f)
            _yawKnown = false;
    }

    // How far up the rise and over the top the progress is, each 0..1
    private float Rise => MathUtils.Clamp01(Progress / LedgeGrip.RiseShare);
    private float Over => MathUtils.Clamp01((Progress - LedgeGrip.RiseShare) / (1f - LedgeGrip.RiseShare));

    /// <summary>Where the hand of <paramref name="side"/> (+1 right, -1 left) rests on the edge, in the body's own space
    /// (feet at the origin, x right, y up, the front toward -z).</summary>
    public Vector3 HandOnEdge(float side)
    {
        // The edge's height over the feet: the hang's, falling away as the body rises, then level with them
        var edge = Camera.EyeHeight - LedgeConfig.HangEyeAboveTop - Rise * LedgeGrip.RiseLength;
        var forward = HandForward - Over * LedgeConfig.OverDistance;
        return new Vector3(side * HandSide, MathF.Max(0f, edge), -forward);
    }

    /// <summary>Lays the hang's and the climb's legs and torso over <paramref name="pose"/>, weighted by <see cref="Blend"/>.</summary>
    public Pose Apply(in Pose pose)
    {
        var weight = Blend;
        if (weight <= 0.001f) return pose;
        // The right knee comes up onto the top over the second half of the rise and steps down onto it on the way over;
        // the left follows it up over the edge and both stand at the end
        var step = MathUtils.SmoothStep(MathUtils.Clamp01((Rise - 0.5f) / 0.5f));
        var over = Over;
        var follow = MathF.Sin(over * MathF.PI);
        var stand = MathUtils.SmoothStep(over);
        var rightHip = MathUtils.Lerp(MathUtils.Lerp(HangHip, StepHip, step), 0f, stand);
        var rightKnee = MathUtils.Lerp(MathUtils.Lerp(HangKnee, StepKnee, step), 0f, stand);
        var leftHip = MathUtils.Lerp(HangHip, 0f, stand) + follow * FollowHip;
        var leftKnee = MathUtils.Lerp(HangKnee, 0f, stand) + follow * FollowKnee;
        var torso = MathUtils.Lerp(MathUtils.Lerp(HangTorso, PressTorso, MathF.Sin(Rise * MathF.PI * 0.5f)), 0f, stand);
        return new Pose(
            MathUtils.Lerp(pose.LeftHip, leftHip, weight),
            MathUtils.Lerp(pose.RightHip, rightHip, weight),
            MathUtils.Lerp(pose.LeftKnee, leftKnee, weight),
            MathUtils.Lerp(pose.RightKnee, rightKnee, weight),
            pose.LeftShoulder, pose.RightShoulder, pose.LeftElbow, pose.RightElbow,
            MathUtils.Lerp(pose.TorsoPitch, torso, weight),
            MathUtils.Lerp(pose.Bob, 0f, weight));
    }
}
