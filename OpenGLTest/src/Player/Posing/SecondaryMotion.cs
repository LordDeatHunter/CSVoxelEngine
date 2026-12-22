using System;
using Pose = VoxelEngine.Player.PlayerModel.Pose;

namespace VoxelEngine.Player.Posing;

/// <summary>The body-wide secondary motion laid over the pose: landing dip, crouch, flinch, sway, equip dip, the blade swings' and the throw's twist and lean, the cast's lean, the swim tilt, head turn and death fall.</summary>
internal sealed class SecondaryMotion
{
    private readonly PlayerModel _model;

    internal SecondaryMotion(PlayerModel model) => _model = model;

    private const float ThrowWindTwist = 0.55f;
    private const float ThrowFollowTwist = 0.3f;

    internal PoseMods ComputeMods()
    {
        var dip = Math.Clamp(_model.LandingDip, -0.15f, 0.6f);
        var crouch = _model.CrouchBlend;
        var ground = 1f - _model.AirBlend;
        var move = _model.MoveBlend * ground * (1f - _model.SwimBlend);

        // A blade swing (a slice or a sword swing): the body turns and the shoulders twist with the sweep, it
        // rolls toward the swing's side, leans over the blow, and the weight sinks into the strike (knees and hips
        // bend and the torso dips toward it).
        var blade = _model.Blade;

        // Throw: the shoulders wind back toward the throwing (right) side and lean back while the
        // arm is cocked, then whip forward through the release and settle.
        float throwLean = 0f;
        float throwTwist = 0f;
        if (_model.ThrowCharge.HasValue)
        {
            var cocked = MathUtils.SmoothStep(_model.ThrowCharge.Value);
            throwLean = 0.18f * cocked;
            throwTwist = -ThrowWindTwist * cocked;
        }
        else if (_model.ThrowProgress < 1f)
        {
            var cocked = MathUtils.SmoothStep(_model.ThrowReleaseCharge);
            var strike = MathUtils.EaseOutCubic(MathF.Min(1f, _model.ThrowProgress / ThrowPose.ThrowStrikeEnd));
            var settle = 1f - MathUtils.SmoothStep((_model.ThrowProgress - ThrowPose.ThrowStrikeEnd) / (1f - ThrowPose.ThrowStrikeEnd));
            throwLean = MathUtils.Lerp(0.18f * cocked, -0.3f, strike) * settle;
            throwTwist = MathUtils.Lerp(-ThrowWindTwist * cocked, ThrowFollowTwist, strike) * settle;
        }

        // The arm-driven twist and roll turn the other way while the left arm acts
        var armSide = _model.ArmsSwapped ? -1f : 1f;
        var fall = _model.DeathFall;
        return new PoseMods
        {
            HipBend = dip * 0.55f + crouch * 0.7f + blade.Dip * 0.25f,
            KneeBend = dip * 1.1f + crouch * 1.4f + blade.Dip * 0.4f,
            RootYaw = blade.RootYaw,
            Shoulders = _model.SwayPitch + dip * 0.3f,
            RightShoulderExtra = -_model.EquipLowering * 0.9f,
            TorsoPitch = -dip * 0.2f - crouch * 0.25f + _model.Flinch * 0.3f + throwLean - blade.Dip * 0.22f + blade.Lean
                         + _model.Bow.TorsoLean() + CastMotion.Lean(_model.CastProgress),
            Drop = dip * 0.12f + crouch * 0.17f + blade.Dip * 0.06f,
            TorsoYaw = MathF.Sin(_model.WalkPhase) * 0.1f * move + blade.TorsoTwist
                       + armSide * (throwTwist
                                    - PunchPose.PunchTwist * _model.Jab.Drive),
            // The body also leans a little toward whichever side its shoulders are being pulled out to.
            // (and takes part of a side slide's lean back out, so the hips lead a dodge)
            TorsoRoll = MathF.Cos(_model.WalkPhase) * 0.035f * move + blade.TorsoRoll + _model.Flinch * 0.08f
                        - armSide * (_model.RightPullX + _model.LeftPullX) * 0.8f
                        + (_model.DodgeLeans ? DodgeMotion.TorsoRoll(_model.DodgeProgress, _model.DodgeDirection) : 0f),
            HeadPitch = _model.Flinch * 0.45f - crouch * 0.1f,
            HeadYaw = -MathUtils.ToRadians(HeadTurnDegrees()),
            // The whole body (legs included) tips toward the heading: forward when swimming ahead, back
            // when backing off, rolled toward a strafe, plus a lunge at the burst.
            // The surface float stands the body back up, so it carries none of either.
            SwimPitch = _model.SwimBlend * (1f - _model.Swim.FloatShare()) * (-0.25f - 0.85f * MathUtils.Clamp01(_model.SwimForward / 5f)
                                      + 0.45f * MathUtils.Clamp01(-_model.SwimForward / 5f)
                                      - 0.18f * MathUtils.Pulse(_model.SwimStrokeProgress, 0.08f)),
            SwimRoll = -_model.SwimBlend * (1f - _model.Swim.FloatShare()) * Math.Clamp(_model.SwimSide / 5f, -1f, 1f) * 0.6f,
            DeathPitch = MathUtils.EaseInCubic(MathUtils.Clamp01(fall)) * 1.5f,
        };
    }

    internal static Pose ApplyMods(in Pose pose, in PoseMods m) => new(
        pose.LeftHip + m.HipBend, pose.RightHip + m.HipBend,
        pose.LeftKnee - m.KneeBend, pose.RightKnee - m.KneeBend,
        pose.LeftShoulder + m.Shoulders, pose.RightShoulder + m.Shoulders + m.RightShoulderExtra,
        pose.LeftElbow, pose.RightElbow,
        pose.TorsoPitch + m.TorsoPitch, pose.Bob - m.Drop);

    // The head's turn off the drawn body (degrees): the look's lead over a lagging body, or over the wall a ledge holds
    // the body to, as far as the neck turns; none while the body faces the look
    private float HeadTurnDegrees()
    {
        var ledge = _model.Ledge;
        if (!_model.LookKnown || (!_model.BodyYawLags && !ledge.Holds)) return 0f;
        var turn = PlayerModel.WrapDegrees(_model.LookYaw - _model.DrawnBodyYaw(_model.LookYaw));
        return ledge.Holds ? Math.Clamp(turn, -LedgePose.NeckLimitDegrees, LedgePose.NeckLimitDegrees) : turn;
    }
}
