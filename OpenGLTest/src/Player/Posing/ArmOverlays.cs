using System;
using System.Numerics;

namespace VoxelEngine.Player.Posing;

/// <summary>Lays the pose-specific arm frames (jump, swim stroke and float, rope climb, dodge slide, punch chamber, cocked throw) over the base arm frames.</summary>
internal sealed class ArmOverlays
{
    private readonly PlayerModel _model;

    internal ArmOverlays(PlayerModel model) => _model = model;

    // Swim stroke arm poses (ApplyArmFrames): reaching forward with the hands together, and thrust
    // out to the sides, slightly behind the shoulders.
    private const float SwimReachRoll = 0.12f;
    private const float SwimReachFlex = 1.75f;
    private const float SwimSideRoll = 1.5f;
    private const float SwimSideFlex = 0f;
    private const float SwimSideBehind = 0.3f;

    // Airborne arms are thrown out to the sides (abduction about the body's front axis) with a
    // slight forward flex and a soft elbow, instead of hanging forward. A sprint jump trails them
    // further back and lower.
    private const float AirArmRoll = 0.95f;
    private const float SprintAirArmRoll = 0.6f;
    private const float AirArmFlex = 0.12f;
    private const float SprintAirArmFlex = -0.3f;
    private const float AirElbowFlex = 0.35f;
    private const float SprintAirElbowFlex = 0.25f;

    // The chambered punch: the upper arm flares out to the side and forward and the forearm is folded
    // across so the wrist points to the front; the thrust then brings the elbow in and forward.
    private const float PunchChamberRoll = 1.2f;
    private const float PunchChamberYaw = 0.35f;
    private const float PunchChamberForearm = 1.15f;

    // The cocked pose proper (ApplyArmFrames): the upper arm out to the right and a little behind
    // the body, the forearm bent up at about a right angle to it, wrist above the elbow, and the
    // shoulders wound back toward the throwing side. These replace the old straight-up arm.
    private const float ThrowArmRoll = 1.4f;
    private const float ThrowArmFlex = 0.1f;
    private const float ThrowArmBehind = 0.4f;
    private const float ThrowForearmTilt = 0.3f;
    private const float ThrowForearmUp = 1.45f;

    // Climbing a rope: the upper arms raised forward and turned in toward the strand, the forearms folded up to it;
    // one hand reaches up as the other pulls down
    private const float ClimbArmRoll = 0.1f;
    private const float ClimbArmFlex = 1.9f;
    private const float ClimbArmYaw = 0.35f;
    private const float ClimbForearmFlex = 0.9f;
    private const float ClimbReachFlex = 0.4f;

    // The guard: a shield arm swung up in front of the chest, the forearm folded across it so the shield covers the
    // body; a sword arm brought forward before the right of the chest, the forearm level, so the blade (turned by the
    // item's own guard.raisedRotation) lies across the front below the eyes
    internal const float GuardBlendRate = 22f;
    private const float ShieldGuardRoll = 0.15f;
    private const float ShieldGuardFlex = 0.75f;
    private const float ShieldGuardYaw = 0.45f;
    private const float ShieldGuardForearm = 1.25f;
    private const float ShieldGuardForearmBend = 0.5f;
    private const float SwordGuardRoll = 0.2f;
    private const float SwordGuardFlex = 0.62f;
    private const float SwordGuardYaw = 0.15f;
    private const float SwordGuardForearm = 1.35f;
    private const float SwordGuardForearmBend = 0.25f;

    /// <summary>Lays the pose-specific arm frames over the base ones; <paramref name="side"/> is +1 right, -1 left.</summary>
    internal void ApplyArmFrames(float side, ref Quaternion upper, ref Quaternion fore)
    {
        var right = side > 0f;

        // Jumping: arms out to the sides. A carried item keeps the right arm nearer the front.
        // (the right slot is the left arm while the arms are swapped, which carries no main-hand item)
        var air = _model.AirBlend * (1f - _model.SwimBlend) * (right != _model.ArmsSwapped ? 1f - 0.6f * _model.HoldBlend : 1f);
        if (air > 0.001f)
        {
            var rise = MathUtils.Clamp01(_model.AirVelocity / 11f);
            var fall = MathUtils.Clamp01(-_model.AirVelocity / 12f);
            var roll = MathUtils.Lerp(AirArmRoll, SprintAirArmRoll, _model.AirRun) + (rise - fall * 0.3f) * 0.25f;
            LimbFrames.Blend(ref upper, LimbFrames.UpperFrame(side, roll, MathUtils.Lerp(AirArmFlex, SprintAirArmFlex, _model.AirRun), 0f), air);
            LimbFrames.Blend(ref fore, LimbFrames.ForeFrame(side, MathUtils.Lerp(AirElbowFlex, SprintAirElbowFlex, _model.AirRun), 0f), air);
        }

        // Swimming: the arms reach out in front, thrust out to the sides at the burst (a little behind
        // the shoulders), hold there for a beat and creep back to the front for the next stroke.
        if (_model.SwimBlend > 0.001f)
        {
            var out_ = _model.Swim.StrokeOut();
            var sculling = MathF.Sin(_model.SwimBobTime * 2.3f) * 0.07f * (1f - out_);
            var reachRoll = SwimReachRoll;
            var roll = MathUtils.Lerp(reachRoll, SwimSideRoll, out_);
            var flex = MathUtils.Lerp(SwimReachFlex, SwimSideFlex, out_) + sculling;
            var yaw = MathUtils.Lerp(0f, -SwimSideBehind, out_);
            LimbFrames.Blend(ref upper, LimbFrames.UpperFrame(side, roll, flex, yaw), _model.SwimBlend);
            LimbFrames.Blend(ref fore, LimbFrames.ForeFrame(side, MathUtils.Lerp(0.1f, 0.3f, out_), 0f), _model.SwimBlend);

            // Floating: the arms scull beside the hips instead, the forearms bent forward and the
            // hands sweeping out and back in together (the yaw mirrors with the side)
            var floatW = _model.FloatBlend;
            if (floatW > 0.001f)
            {
                var scull = MathF.Sin(_model.SwimBobTime * SwimPose.FloatScullRate);
                var scullFlex = MathF.Cos(_model.SwimBobTime * SwimPose.FloatScullRate) * SwimPose.FloatScullFlex;
                LimbFrames.Blend(ref upper, LimbFrames.UpperFrame(side, SwimPose.FloatArmRoll, SwimPose.FloatArmFlex + scullFlex, SwimPose.FloatScullYaw * scull), floatW);
                LimbFrames.Blend(ref fore, LimbFrames.ForeFrame(side, SwimPose.FloatForearmFlex, 0f), floatW);
            }
        }

        // Climbing a rope: both arms up in front of the face, one hand reaching over the other as the body moves
        var climb = _model.ClimbBlend;
        if (climb > 0.001f)
        {
            var reach = MathF.Sin(_model.ClimbPhase + (right ? 0f : MathF.PI));
            LimbFrames.Blend(ref upper, LimbFrames.UpperFrame(side, ClimbArmRoll, ClimbArmFlex + reach * ClimbReachFlex, ClimbArmYaw), climb);
            LimbFrames.Blend(ref fore, LimbFrames.ForeFrame(side, ClimbForearmFlex - reach * ClimbReachFlex, 0f), climb);
        }

        // A dodge's slide: one hand down at the ground, the other arm out for balance (or swept back)
        var slide = DodgeMotion.Weight(_model.DodgeProgress);
        if (slide > 0.001f)
        {
            var arm = DodgeMotion.Arm(_model.DodgeDirection, right != _model.ArmsSwapped);
            LimbFrames.Blend(ref upper, LimbFrames.UpperFrame(side, arm.Roll, arm.Flex, arm.Yaw), slide);
            LimbFrames.Blend(ref fore, LimbFrames.ForeFrame(side, arm.Forearm, arm.Bend), slide);
        }

        // A bow's draw: the item arm out forward, the other arm folded back to the cheek
        var bowBody = _model.Bow.BodyWeight();
        var bowDraw = _model.Bow.DrawWeight();
        if (right && bowBody > 0.001f)
        {
            LimbFrames.Blend(ref upper, LimbFrames.UpperFrame(side, BowPose.BowArmRoll, BowPose.BowArmFlex, BowPose.BowArmYaw), bowBody);
            LimbFrames.Blend(ref fore, LimbFrames.ForeFrame(side, BowPose.BowForearmFlex, 0f), bowBody);
        }
        else if (!right && bowDraw > 0.001f)
        {
            LimbFrames.Blend(ref upper, LimbFrames.UpperFrame(side, BowPose.StringArmRoll, BowPose.StringArmFlex, BowPose.StringArmYaw), bowDraw);
            LimbFrames.Blend(ref fore, LimbFrames.ForeFrame(side, BowPose.StringForearmFlex, BowPose.StringForearmBend), bowDraw);
        }

        // The guard: the guarding arm (the left for a shield, the right for a sword; the slots trade sides while the
        // arms are swapped) comes up across the front
        var guard = _model.GuardBlend;
        if (guard > 0.001f && right == (_model.GuardOffhand ? _model.ArmsSwapped : !_model.ArmsSwapped))
        {
            var shield = _model.GuardOffhand;
            LimbFrames.Blend(ref upper, LimbFrames.UpperFrame(side, shield ? ShieldGuardRoll : SwordGuardRoll,
                shield ? ShieldGuardFlex : SwordGuardFlex, shield ? ShieldGuardYaw : SwordGuardYaw), guard);
            LimbFrames.Blend(ref fore, LimbFrames.ForeFrame(side, shield ? ShieldGuardForearm : SwordGuardForearm,
                shield ? ShieldGuardForearmBend : SwordGuardForearmBend), guard);
        }

        if (!right) return;

        // Punch: the flare is full at the chamber and gone again at full extension, where the IK
        // frame (the fist on the aim line) takes over, so the elbow swings from out to the side to
        // forward as the arm thrusts.
        if (_model.MineT < 1f)
        {
            var w = PunchPose.PunchWeights(_model.MineT);
            var flare = w.Retract * (1f - w.Extend) * (1f - w.Recover);
            LimbFrames.Blend(ref upper, LimbFrames.UpperFrame(side, PunchChamberRoll, 0f, PunchChamberYaw), flare);
            LimbFrames.Blend(ref fore, LimbFrames.ForeFrame(side, PunchChamberForearm, 0.1f), flare);
        }

        // Throw: the cocked arm out to the right and behind, forearm up.
        var cock = _model.ThrowArm.ThrowArmWeight();
        if (cock > 0.001f)
        {
            LimbFrames.Blend(ref upper, LimbFrames.UpperFrame(side, ThrowArmRoll, ThrowArmFlex, -ThrowArmBehind), cock);
            LimbFrames.Blend(ref fore, LimbFrames.ForeFrame(side, ThrowForearmTilt, ThrowForearmUp), cock);
        }
    }
}
