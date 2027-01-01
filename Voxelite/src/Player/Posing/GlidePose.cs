using System;
using System.Numerics;
using Pose = VoxelEngine.Player.PlayerModel.Pose;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// The body hanging under an open glider: both fists over the head on its grips, the legs trailing behind (farther the
/// faster it flies) and the body rolling with its bank, the glider itself (<see cref="LeafFrame"/>) between the fists, nose
/// after the look. A parachute is held by its stem, both fists together on it, over legs that dangle: it stays level but
/// for its lean, sways a little on the way down and springs open like an umbrella. Nothing else is
/// drawn in either hand. The hands are put there by the arm solve
/// (<see cref="BodyPartMatrices"/>). The local player, a remote one and DevStudio drive it alike. Cosmetic:
/// <see cref="Glide.GlideWing"/> is the gameplay. GL-free.
/// </summary>
internal sealed class GlidePose
{
    // The model's grips (leaf_glider.bbmodel): this far out to each side of its origin
    private const float HandSide = 5.2f / 16f;
    // Over the feet and ahead of the body's middle, in reach of nearly straight arms
    private const float HandHeight = 1.98f;
    private const float HandForward = 0.06f;
    // A parachute's stem (giant_banana_peel.bbmodel) lies between the palms, right over the head. The raised shoulders
    // slide in and take the fists about 1.5 units closer than this
    private const float StemHandSide = 3.5f / 16f;
    private const float StemHandForward = 0.1f;
    private const float BlendRate = 5f;
    private const float FollowRate = 5f;
    // The leaf's nose follows this share of the look's pitch, within these bounds (degrees)
    private const float NoseShare = 0.5f;
    private const float NoseDownDegrees = -32f;
    private const float NoseUpDegrees = 16f;
    // How small the leaf unfurls from
    private const float FurledScale = 0.12f;
    // How narrow and how long a parachute hangs before it springs open, and its sway in radians and radians a second
    private const float FoldedWidth = 0.22f;
    private const float FoldedLength = 1.25f;
    private const float SwayRadians = 0.075f;
    private const float SwayRate = 1.9f;

    private const float SlowHip = -0.12f;
    private const float FastHip = -0.75f;
    private const float SlowKnee = -0.4f;
    private const float FastKnee = -0.22f;
    private const float SlowTorso = -0.04f;
    private const float FastTorso = -0.4f;
    private const float LegSway = 0.09f;

    private bool _open;
    private float _targetBank;
    private float _targetSpeed;
    private float _bank;
    private float _speed;
    private float _seconds;

    /// <summary>How far open it is shown, 0 (away) to 1.</summary>
    public float Blend { get; private set; }

    /// <summary>Whether any of the glider shows.</summary>
    public bool IsShown => Blend > 0.01f;

    /// <summary>Whether what is held open is a parachute, held by its stem; kept while it folds away.</summary>
    public bool IsParachute { get; private set; }

    /// <summary>Whether both hands are far enough on the glider that nothing else is drawn in them.</summary>
    public bool HidesHeld => Blend > 0.3f;

    /// <summary>Sets the glide to show: whether the glider is open, its bank (-1 left .. 1 right), how fast it flies
    /// (0..1, <see cref="Glide.GlideRules.SpeedShare"/>) and whether it is a parachute.</summary>
    public void Set(bool open, float bank, float speedShare, bool parachute = false)
    {
        _open = open;
        // One that folds away keeps its hold
        if (open) IsParachute = parachute;
        _targetBank = open ? Math.Clamp(bank, -1f, 1f) : 0f;
        if (open) _targetSpeed = MathUtils.Clamp01(speedShare);
    }

    /// <summary>Eases what is shown by <paramref name="deltaTime"/>.</summary>
    public void Step(float deltaTime)
    {
        Blend = MathUtils.Clamp01(Blend + (_open ? 1f : -1f) * BlendRate * deltaTime);
        _bank = MathUtils.Damp(_bank, _targetBank, FollowRate, deltaTime);
        _speed = MathUtils.Damp(_speed, _targetSpeed, FollowRate, deltaTime);
        _seconds = IsShown ? _seconds + deltaTime : 0f;
    }

    // The bank as a roll about the body's front: a right turn lowers the right side
    private float Roll => -_bank * MathUtils.ToRadians(GlideConfig.BankDegrees);

    /// <summary>Where the fist of <paramref name="side"/> (+1 right, -1 left) holds the glider, in the body's own space
    /// (feet at the origin, x right, y up, the front toward -z).</summary>
    public Vector3 HandAt(float side)
    {
        var reach = side * (IsParachute ? StemHandSide : HandSide);
        return new Vector3(reach * MathF.Cos(Roll), HandHeight + reach * MathF.Sin(Roll),
            -(IsParachute ? StemHandForward : HandForward));
    }

    /// <summary>The matrix the glider's model is drawn with: its origin at <paramref name="grip"/>, the point between the
    /// two fists in the world, turned with a body at <paramref name="yawRadians"/> (the part matrices' convention), banked,
    /// its nose after a look at <paramref name="pitchDegrees"/> (a parachute's never is), and unfurling as it opens.</summary>
    public Matrix4x4 LeafFrame(Vector3 grip, float yawRadians, float pitchDegrees)
    {
        if (IsParachute) return ParachuteFrame(grip, yawRadians);
        var nose = Math.Clamp(pitchDegrees * NoseShare, NoseDownDegrees, NoseUpDegrees);
        // Lerp clamps its share, so the overshoot of the unfurling is spelled out
        var scale = FurledScale + (1f - FurledScale) * MathUtils.EaseOutBack(Blend);
        return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationX(MathUtils.ToRadians(nose))
               * Matrix4x4.CreateRotationZ(Roll) * Matrix4x4.CreateRotationY(yawRadians) * Matrix4x4.CreateTranslation(grip);
    }

    // It hangs folded, narrow and long, and springs out past its width; the sway goes round over the grip
    private Matrix4x4 ParachuteFrame(Vector3 grip, float yawRadians)
    {
        var spring = MathUtils.EaseOutBack(Blend);
        var width = FoldedWidth + (1f - FoldedWidth) * spring;
        var length = FoldedLength + (1f - FoldedLength) * spring;
        var sway = SwayRadians * Blend;
        return Matrix4x4.CreateScale(width, length, width)
               * Matrix4x4.CreateRotationX(MathF.Sin(_seconds * SwayRate * 0.8f) * sway)
               * Matrix4x4.CreateRotationZ(Roll + MathF.Sin(_seconds * SwayRate) * sway)
               * Matrix4x4.CreateRotationY(yawRadians) * Matrix4x4.CreateTranslation(grip);
    }

    /// <summary>Lays the hanging legs and the lean over <paramref name="pose"/>, weighted by <see cref="Blend"/>.</summary>
    public Pose Apply(in Pose pose)
    {
        if (!IsShown) return pose;
        var weight = MathUtils.SmoothStep(Blend);
        var hip = MathUtils.Lerp(SlowHip, FastHip, _speed);
        var knee = MathUtils.Lerp(SlowKnee, FastKnee, _speed);
        var sway = MathF.Sin(_seconds * 2.3f) * LegSway;
        return new Pose(
            MathUtils.Lerp(pose.LeftHip, hip + sway, weight),
            MathUtils.Lerp(pose.RightHip, hip - sway, weight),
            MathUtils.Lerp(pose.LeftKnee, knee - sway, weight),
            MathUtils.Lerp(pose.RightKnee, knee + sway, weight),
            pose.LeftShoulder, pose.RightShoulder, pose.LeftElbow, pose.RightElbow,
            MathUtils.Lerp(pose.TorsoPitch, MathUtils.Lerp(SlowTorso, FastTorso, _speed), weight),
            MathUtils.Lerp(pose.Bob, 0f, weight));
    }
}
