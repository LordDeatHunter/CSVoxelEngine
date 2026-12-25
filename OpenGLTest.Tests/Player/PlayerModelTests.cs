using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;
using VoxelEngine.DevStudio;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Posing;
using Xunit;

namespace VoxelEngine.Tests.Player;

public sealed class PlayerModelTests
{
    public PlayerModelTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALanternRaisesTheHandAndHangsBelowItWithoutTurningOver(bool flying)
    {
        var ordinary = new PlayerModel { HoldingItem = true };
        var lantern = new PlayerModel { HoldingItem = true, HoldingLantern = true };
        for (var i = 0; i < 120; i++)
        {
            ordinary.Update(1f / 60f, 0f, flying: flying);
            lantern.Update(1f / 60f, 0f, flying: flying);
        }
        var eye = new Vector3(.5f, 70f, .5f);
        var hand = lantern.GetHandAnchorMatrix(eye, -90f, PlayerModel.FirstPersonBodyBack);
        var rest = ordinary.GetHandAnchorMatrix(eye, -90f, PlayerModel.FirstPersonBodyBack);
        Assert.True(hand.Translation.Y > rest.Translation.Y);
        Assert.True(hand.Translation.Z < eye.Z);
        var matrix = HeldItemPose.LanternMatrix(hand, -90f);
        var center = Vector3.Transform(Vector3.Zero, matrix);
        Assert.True(center.Y < hand.Translation.Y);
        Assert.True(Vector3.TransformNormal(Vector3.UnitY, matrix).Y > 0f);
    }


    [Fact]
    public void StandingStillKeepsLimbsAtRest()
    {
        var player = new PlayerModel();
        player.Update(1f, 0f);
        var pose = player.GetPose();
        Assert.Equal(0f, pose.LeftHip, 3);
        Assert.True(MathF.Abs(pose.RightShoulder - PlayerModel.RestShoulderForward) < 0.03f);
        Assert.True(pose.RightElbow >= PlayerModel.RestElbow);
        Assert.Equal(0f, pose.Bob, 3);
        Assert.Equal(1f, player.MineT);
    }

    [Fact]
    public void WalkingSwingsOppositeLimbsWithKneeAndElbowFlex()
    {
        var player = new PlayerModel();
        for (var i = 0; i < 60; i++)
            player.Update(1f / 60f, 8f);

        var pose = player.GetPose();
        Assert.True(player.MoveBlend > 0.9f);
        // Hips counter-swing; shoulders counter-swing about the forward rest pose.
        Assert.Equal(pose.LeftHip, -pose.RightHip, 3);
        Assert.Equal(pose.LeftShoulder - PlayerModel.RestShoulderForward,
            -(pose.RightShoulder - PlayerModel.RestShoulderForward), 2);
        // Two segments: knees bend backward (negative), elbows stay flexed forward.
        Assert.True(pose.LeftKnee <= 0f && pose.RightKnee <= 0f);
        Assert.True(pose.LeftElbow > 0f && pose.RightElbow > 0f);
        // Swing stays within a sane range.
        Assert.True(MathF.Abs(pose.LeftHip) <= 0.7f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecoveringLegFoldsAndForwardArmDrives(bool sprinting)
    {
        var player = new PlayerModel();
        var previous = player.GetPose();
        for (var i = 0; i < 180; i++)
        {
            player.Update(1f / 60f, sprinting ? 12f : 8f, sprinting, grounded: true);
            var pose = player.GetPose();
            if (i >= 60)
            {
                // Away from the turning points, the advancing thigh carries the bent knee.
                if (MathF.Abs(pose.LeftHip - previous.LeftHip) > 0.02f)
                    Assert.Equal(pose.LeftHip > previous.LeftHip, pose.LeftKnee < pose.RightKnee);
                if (MathF.Abs(pose.LeftShoulder - pose.RightShoulder) > 0.1f)
                    Assert.Equal(pose.LeftShoulder > pose.RightShoulder, pose.LeftElbow > pose.RightElbow);
            }
            previous = pose;
        }
    }

    [Fact]
    public void SprintUsesALargerCycleThanWalking()
    {
        var walk = new PlayerModel();
        var walkPeak = 0f;
        for (var i = 0; i < 180; i++)
        {
            walk.Update(1f / 60f, 8f, sprinting: false, grounded: true);
            walkPeak = MathF.Max(walkPeak, MathF.Abs(walk.GetPose().LeftHip));
        }

        var run = new PlayerModel();
        var runPeak = 0f;
        for (var i = 0; i < 180; i++)
        {
            run.Update(1f / 60f, 12f, sprinting: true, grounded: true);
            runPeak = MathF.Max(runPeak, MathF.Abs(run.GetPose().LeftHip));
        }

        Assert.True(walk.RunBlend < 0.1f);
        Assert.True(run.RunBlend > 0.9f);
        Assert.True(runPeak > walkPeak + 0.15f);
        Assert.True(run.GetPose().TorsoPitch < walk.GetPose().TorsoPitch - 0.05f);
    }

    [Fact]
    public void AirtimeUsesAJumpPoseInsteadOfTheRunCycle()
    {
        var player = new PlayerModel();
        for (var i = 0; i < 180; i++)
            player.Update(1f / 60f, 12f, sprinting: true, grounded: false, verticalVelocity: 5f);
        Assert.True(player.RunBlend < 0.1f);
        Assert.True(player.AirBlend > 0.9f);
        var pose = player.GetPose();
        Assert.True(pose.LeftHip > 0.3f);
        Assert.True(pose.RightHip < -0.2f);
        Assert.True(pose.LeftKnee < -0.2f && pose.RightKnee < -0.2f);
        Assert.Equal(0f, pose.Bob, 3);
    }

    [Fact]
    public void SprintJumpSplitsWiderThanAStandingJump()
    {
        var hop = new PlayerModel();
        for (var i = 0; i < 180; i++)
            hop.Update(1f / 60f, 0f, sprinting: false, grounded: false, verticalVelocity: 5f);
        var leap = new PlayerModel();
        for (var i = 0; i < 180; i++)
            leap.Update(1f / 60f, 12f, sprinting: true, grounded: false, verticalVelocity: 5f);

        var hopPose = hop.GetPose();
        var leapPose = leap.GetPose();
        Assert.True(leapPose.LeftHip - leapPose.RightHip > hopPose.LeftHip - hopPose.RightHip + 0.3f);
        Assert.True(leapPose.TorsoPitch < hopPose.TorsoPitch - 0.1f);
    }

    [Fact]
    public void FallingExtendsTheLegsTowardLanding()
    {
        var rising = new PlayerModel();
        for (var i = 0; i < 180; i++)
            rising.Update(1f / 60f, 0f, sprinting: false, grounded: false, verticalVelocity: 10f);
        var falling = new PlayerModel();
        for (var i = 0; i < 180; i++)
            falling.Update(1f / 60f, 0f, sprinting: false, grounded: false, verticalVelocity: -12f);

        Assert.True(rising.GetPose().LeftKnee < falling.GetPose().LeftKnee - 0.15f);
    }

    [Fact]
    public void PunchSwingsTheRightArmAndDecays()
    {
        var player = new PlayerModel();
        player.Update(1f / 60f, 0f);
        var rest = player.GetPose().RightShoulder;

        player.Punch();
        Assert.Equal(0f, player.MineT);
        player.Update(0.125f, 0f);
        var mid = player.GetPose().RightShoulder;
        Assert.True(mid > rest + 0.5f);

        for (var i = 0; i < 60; i++)
            player.Update(1f / 60f, 0f);
        Assert.Equal(1f, player.MineT);
        Assert.True(MathF.Abs(player.GetPose().RightShoulder - rest) < 0.05f);
    }

    [Fact]
    public void AnOffhandActionAnimatesTheLeftArmAsTheMirrorOfTheMainHandOne()
    {
        PlayerModel Ready()
        {
            var model = new PlayerModel { HoldingItem = true, HoldingOffhand = true };
            for (var i = 0; i < 120; i++)
                model.Update(1f / 60f, 0f);
            return model;
        }

        var main = Ready();
        var off = Ready();
        var eye = new Vector3(0.5f, 70f, 0.5f);
        var back = PlayerModel.FirstPersonBodyBack;
        Vector3 Fist(Matrix4x4 anchor) => Vector3.Transform(Vector3.Zero, anchor) - eye;

        main.Punch();
        off.Punch(offhand: true);
        main.Update(PlayerModel.MineDuration * 0.4f, 0f);
        off.Update(PlayerModel.MineDuration * 0.4f, 0f);

        var acting = Fist(main.GetHandAnchorMatrix(eye, -90f, back));
        var mirrored = Fist(off.GetOffhandAnchorMatrix(eye, -90f, back));
        Assert.True(Vector3.Distance(new Vector3(-acting.X, acting.Y, acting.Z), mirrored) < 0.03f);

        // The other arm does what the left arm does in a main-hand punch (its counter-swing), mirrored
        var counter = Fist(main.GetOffhandAnchorMatrix(eye, -90f, back));
        var other = Fist(off.GetHandAnchorMatrix(eye, -90f, back));
        Assert.True(Vector3.Distance(new Vector3(-counter.X, counter.Y, counter.Z), other) < 0.03f);

        // The swap ends with the action: the arms are back on their own sides
        for (var i = 0; i < 90; i++)
            off.Update(1f / 60f, 0f);
        Assert.False(off.ArmsSwapped);
    }

    [Fact]
    public void PunchSwingsTheRightArmWhileAirborne()
    {
        var player = new PlayerModel();
        for (var i = 0; i < 180; i++)
            player.Update(1f / 60f, 0f, sprinting: false, grounded: false, verticalVelocity: -12f);
        Assert.True(player.AirBlend > 0.9f);
        var airborneRest = player.GetPose().RightShoulder;

        player.Punch();
        player.Update(0.125f, 0f, sprinting: false, grounded: false, verticalVelocity: -12f);
        var airborneSwing = player.GetPose().RightShoulder;
        Assert.True(airborneSwing > airborneRest + 0.5f);
    }

    [Fact]
    public void PunchDrivesTheFistOntoTheAim()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);

        var eye = new Vector3(0.5f, 70f, 0.5f);
        var aim = new Vector3(0f, 0f, -1f);
        // The first-person framing the jab is solved for; the shadow pass draws the same joints
        // from the true feet instead.
        var draw = PlayerModel.FirstPersonBodyBack;
        Vector3 Fist() => Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f, draw));
        // Angle between the aim and the direction to the fist: 0 is dead on the crosshair.
        float OffAim() => MathF.Acos(Vector3.Dot(Vector3.Normalize(Fist() - eye), aim));

        player.Punch();
        player.Update(PlayerModel.MineDuration * 0.22f, 0f);
        var chamberOffAim = OffAim();
        var chamberElbow = player.GetPose().RightElbow;
        player.Update(PlayerModel.MineDuration * 0.33f, 0f);
        var strikeOffAim = OffAim();
        var strikeElbow = player.GetPose().RightElbow;

        // The jab closes most of the angle the chambered fist sits off the crosshair instead of
        // staying out on the shoulder's line, and it gets there by straightening the elbow.
        Assert.True(chamberOffAim > 0.3f);
        Assert.True(strikeOffAim < chamberOffAim * 0.5f);
        Assert.True(strikeElbow < chamberElbow - 1f);
        Assert.True(Fist().Y <= eye.Y);
    }

    [Fact]
    public void PunchRisesToTheAimLineWithoutPassingAboveIt()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);

        var eye = new Vector3(0.5f, 70f, 0.5f);
        float FistAboveEye() => Vector3.Transform(Vector3.Zero,
            player.GetHandAnchorMatrix(eye, -90f, PlayerModel.FirstPersonBodyBack)).Y - eye.Y;

        player.Punch();
        var highest = FistAboveEye();
        for (var i = 0; i < 25; i++)
        {
            player.Update(PlayerModel.MineDuration / 25f, 0f);
            highest = MathF.Max(highest, FistAboveEye());
        }

        // An upward swing rode the fist over the face; the jab tops out on the aim line, which
        // keeps the crosshair itself clear.
        Assert.True(highest <= 0f);
    }

    [Fact]
    public void PunchFollowsTheAimWhenLookingUp()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);

        var eye = new Vector3(0.5f, 70f, 0.5f);
        // Angle between the aim and the direction to the fist at the impact, for a look pitch.
        float OffAimAtImpact(float pitchDeg)
        {
            player.Punch();
            player.Update(PlayerModel.MineDuration * 0.55f, 0f);
            var fist = Vector3.Transform(Vector3.Zero,
                player.GetHandAnchorMatrix(eye, -90f, PlayerModel.FirstPersonBodyBack, pitchDeg));
            var p = pitchDeg * MathF.PI / 180f;
            return MathF.Acos(Vector3.Dot(Vector3.Normalize(fist - eye),
                new Vector3(0f, MathF.Sin(p), -MathF.Cos(p))));
        }

        var level = OffAimAtImpact(0f);
        var overhead = OffAimAtImpact(85f);

        // The jab is solved against the view, not the body, so looking up sends the fist up
        // along the new aim instead of leaving it punching out where the body faces.
        Assert.True(level < 0.4f, $"level off-aim {level}");
        Assert.True(MathF.Abs(overhead - level) < 0.15f, $"level {level} overhead {overhead}");
    }

    [Fact]
    public void BodyRootedAtFeetBelowTheEyeFacingCameraYaw()
    {
        var player = new PlayerModel();
        var eye = new Vector3(0.5f, 70f, 0.5f);
        var torso = player.GetPartMatrix("Torso", eye, -90f, 0f);
        var feet = eye - new Vector3(0f, Camera.EyeHeight, 0f);
        // Torso origin sits at hip height above the feet.
        var hip = Vector3.Transform(Vector3.Zero, torso);
        Assert.Equal(feet.X, hip.X, 3);
        Assert.Equal(feet.Y + PlayerRig.HipY, hip.Y, 3);
        Assert.Equal(feet.Z, hip.Z, 3);
    }

    [Fact]
    public void FirstPersonShowsTorsoButNotHead()
    {
        Assert.Contains("Torso", PlayerModel.FirstPersonParts);
        Assert.DoesNotContain("Head", PlayerModel.FirstPersonParts);
        Assert.Contains("UpperArmL", PlayerModel.FirstPersonParts);
        Assert.Contains("ShinR", PlayerModel.FirstPersonParts);
    }

    [Fact]
    public void AHiddenBodyLeavesOnlyTheArmsInFirstPerson()
    {
        Assert.Same(PlayerModel.FirstPersonParts, PlayerModel.FirstPersonPartsShown(hideBody: false));

        // Every arm part of the full body stays, so a held item never floats, and nothing else does
        var arms = PlayerModel.BodyParts.Where(p => p.Contains("Arm") || p.Contains("arm")).ToArray();
        Assert.Equal(arms, PlayerModel.FirstPersonPartsShown(hideBody: true));
    }

    [Fact]
    public void BackOffsetSlidesTheBodyAwayFromFacing()
    {
        var player = new PlayerModel();
        var eye = new Vector3(0.5f, 70f, 0.5f);
        // Yaw -90 faces -Z, so "back" is +Z.
        var shifted = player.GetPartMatrix("Torso", eye, -90f, 0f, PlayerModel.FirstPersonBodyBack);
        var hip = Vector3.Transform(Vector3.Zero, shifted);
        Assert.Equal(eye.X, hip.X, 3);
        Assert.Equal(eye.Z + PlayerModel.FirstPersonBodyBack, hip.Z, 3);
        Assert.True(PlayerModel.FirstPersonBodyBack > PlayerRig.TorsoDepth * 0.5f);
    }

    [Fact]
    public void HandHangsBelowTheEyeOnTheRightSide()
    {
        var player = new PlayerModel();
        Assert.Equal(-PlayerRig.ForearmLength, player.HandDepth());

        // Yaw -90 faces -Z, so the right hand sits at +X and forward at -Z.
        var eye = new Vector3(0.5f, 70f, 0.5f);
        var hand = Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f));
        Assert.True(hand.Y < eye.Y - 0.5f);
        Assert.True(hand.X > eye.X);
        Assert.True(hand.Z < eye.Z);
    }

    [Fact]
    public void HoldingRaisesTheRightHandAndReleasesIt()
    {
        var player = new PlayerModel();
        var eye = new Vector3(0.5f, 70f, 0.5f);
        var rest = Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f));

        player.HoldingItem = true;
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);
        Assert.Equal(1f, player.HoldBlend, 3);
        var raised = Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f));
        Assert.True(raised.Y > rest.Y + 0.2f);
        Assert.True(raised.Z < rest.Z - 0.1f);

        player.HoldingItem = false;
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);
        Assert.Equal(0f, player.HoldBlend, 3);
        var lowered = Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f));
        Assert.True(Vector3.Distance(rest, lowered) < 0.05f);
    }

    [Fact]
    public void PaletteHasOneOpaqueSwatchPerSlot()
    {
        var pixels = PlayerRig.PalettePixels();
        Assert.Equal(PlayerRig.PaletteCols * PlayerRig.PaletteRows * 4, pixels.Length);
        for (var i = 0; i < PlayerRig.PaletteCols * PlayerRig.PaletteRows; i++)
            Assert.Equal(255, pixels[i * 4 + 3]);
    }

    [Fact]
    public void SliceSwingFinishesAfterItsDuration()
    {
        var player = new PlayerModel();
        player.StartSlice(1);
        Assert.True(player.IsSlicing);
        Assert.Equal(0f, player.SliceProgress, 3);

        for (var i = 0; i < 60; i++)
            player.Update(1f / 60f, 0f);

        Assert.False(player.IsSlicing);
        Assert.Equal(1f, player.SliceProgress, 3);
    }

    [Fact]
    public void SliceSweepWindsUpStrikesLeftAndSettles()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);

        var eye = new Vector3(0.5f, 70f, 0.5f);
        float HandX() => Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f)).X;

        player.StartSlice(1);
        var rest = HandX();

        player.Update(PlayerModel.SliceDuration * 0.26f, 0f); // peak of the wind-up
        var windup = HandX();

        player.Update(PlayerModel.SliceDuration * 0.23f, 0f); // end of the strike
        var followThrough = HandX();

        player.Update(PlayerModel.SliceDuration * 0.51f, 0f);  // settled back to the idle pose
        var settled = HandX();

        // Right-to-left, against the body center: wound up to the player's right, struck to the left.
        Assert.True(windup > eye.X);
        Assert.True(followThrough < eye.X);
        Assert.True(windup > followThrough);
        // No teleport: the swing ends at the pose it started from.
        Assert.True(MathF.Abs(settled - rest) < 0.05f);
    }

    [Fact]
    public void SliceReturnMirrorsTheSweep()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);

        var eye = new Vector3(0.5f, 70f, 0.5f);
        float HandX() => Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f)).X;

        player.StartSlice(-1);
        player.Update(PlayerModel.SliceDuration * 0.26f, 0f);
        var windup = HandX();

        player.Update(PlayerModel.SliceDuration * 0.23f, 0f);
        var followThrough = HandX();

        // The return mirrors the first swing: wound up to the left, struck through to the right.
        Assert.True(windup < eye.X);
        Assert.True(followThrough > eye.X);
    }

    [Fact]
    public void TheSlicingArmIsExtendedForwardAndTheBladeFollowsTheWristThroughTheCut()
    {
        TestContent.EnsureLoaded();
        // The blade as drawn: the sprite's tip is its (1, 1, 0) diagonal, taken through the item's display transform
        // (plus what the pose adds to it for the frame) and the hand anchor.
        var item = ItemRegistry.TryGet(ContentRegistry.RequireItem("obsidian_dagger").Id)!;

        foreach (var direction in new[] { 1, -1 })
        {
            var player = new PlayerModel { HoldingItem = true };
            for (var i = 0; i < 120; i++)
                player.Update(1f / 60f, 0f);
            var eye = new Vector3(0.5f, 70f, 0.5f);

            player.StartSlice(direction);
            var samples = new System.Collections.Generic.List<(Vector3 Forearm, Vector3 Tip, float Reach)>();
            for (var i = 0; i < 42; i++)
            {
                player.Update(PlayerModel.SliceDuration / 42f, 0f);
                var progress = player.SliceProgress;
                if (progress < 0.26f || progress > 0.49f) continue;

                var forearmMatrix = player.GetPartMatrix("ForearmR", eye, -90f, 0f);
                var hand = Vector3.Transform(new Vector3(0f, player.HandDepth(), 0f), forearmMatrix);
                var shoulder = player.GetPartMatrix("UpperArmR", eye, -90f, 0f).Translation;
                var forearm = Vector3.Normalize(hand - forearmMatrix.Translation);
                var blade = item.DisplayMatrix(player.HeldItemRotationOffset) * player.GetHandAnchorMatrix(eye, -90f);
                var tip = Vector3.Normalize(Vector3.TransformNormal(new Vector3(1, 1, 0), blade));
                samples.Add((forearm, tip, Vector3.Distance(shoulder, hand)));
            }

            foreach (var (forearm, tip, reach) in samples)
            {
                // The arm is held out in front, close to straight (the arm is 0.75 long), and its forearm points forward
                // along it, not up.
                Assert.True(reach > 0.66f, $"direction {direction}: the arm is bent in the cut (reach {reach}).");
                Assert.True(forearm.Y < 0.4f, $"direction {direction}: the forearm points up ({forearm}).");
                // The blade follows the wrist: its tip points roughly the way the forearm does (the mid-cut turn, below,
                // leads it ahead of the forearm, never away from it).
                Assert.True(Vector3.Dot(tip, forearm) > 0.55f, $"direction {direction}: the blade does not follow the wrist ({tip} vs {forearm}).");
            }

            // The sweep: out to the wind-up side, across the front, to the far side.
            Assert.True(samples[0].Forearm.X * direction > 0.5f);
            Assert.True(samples[samples.Count / 2].Forearm.Z < -0.6f);
            Assert.True(samples[^1].Forearm.X * direction < -0.4f);
        }
    }

    // The blade as drawn: the sprite's tip is its (1, 1, 0) diagonal and its in-plane edge the (1, -1, 0) one, both
    // taken through the item's display transform (plus what the pose adds for the frame) and the hand anchor.
    private static (Vector3 Tip, Vector3 Edge) DrawnBlade(PlayerModel player, Item item, Vector3 eye)
    {
        var blade = item.DisplayMatrix(player.HeldItemRotationOffset) * player.GetHandAnchorMatrix(eye, -90f);
        return (Vector3.Normalize(Vector3.TransformNormal(new Vector3(1, 1, 0), blade)),
            Vector3.Normalize(Vector3.TransformNormal(new Vector3(1, -1, 0), blade)));
    }

    [Fact]
    public void TheMidCutTurnOfTheBladeIsAddedInTheItemsOwnDisplaySpaceOnlyThroughTheMainPartOfTheCut()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);
        // At rest the pose adds nothing to the item's display rotation.
        Assert.Equal(Vector3.Zero, player.HeldItemRotationOffset);

        player.StartSlice(1);
        Vector3 At(float progress)
        {
            player.Update(PlayerModel.SliceDuration * (progress - player.SliceProgress), 0f);
            return player.HeldItemRotationOffset;
        }

        // The rest frames at either end of the swing are untouched ...
        Assert.Equal(Vector3.Zero, At(0.05f));
        var mid = At(0.3f);
        // ... through the main part of the cut the turn is on in full, the same at every frame of it, and it is a yaw
        // and a roll (the sliders a blade is tuned with), never a pitch ...
        Assert.NotEqual(0f, mid.Y);
        Assert.NotEqual(0f, mid.Z);
        Assert.Equal(0f, mid.X);
        Assert.Equal(mid, At(0.4f));
        Assert.Equal(mid, At(0.47f));
        // ... and it has faded out again by the end of the recovery.
        Assert.Equal(Vector3.Zero, At(0.8f));
        for (var i = 0; i < 60; i++) player.Update(1f / 60f, 0f);
        Assert.Equal(Vector3.Zero, player.HeldItemRotationOffset);

        // The turn is the difference between the display rotation the blade reads right with mid-cut and its own: so
        // drawing the item with its rotation plus the offset is the same as an item authored at that rotation.
        TestContent.EnsureLoaded();
        var item = ItemRegistry.TryGet(ContentRegistry.RequireItem("obsidian_dagger").Id)!;
        var tuned = new ItemDisplayEditor();
        tuned.Select(item.Id);
        tuned.Rotation += mid;
        var withOffset = item.DisplayMatrix(mid);
        var authored = tuned.DisplayMatrix();
        Assert.True(MaxDifference(withOffset, authored) < 1e-4f);
    }

    [Fact]
    public void TheDrawnBladeLeadsAheadOfTheForearmThroughTheCutAndTheReturnSwingIsItsMirrorImage()
    {
        TestContent.EnsureLoaded();
        var item = ItemRegistry.TryGet(ContentRegistry.RequireItem("obsidian_dagger").Id)!;
        var eye = new Vector3(0.5f, 70f, 0.5f);
        var progresses = new[] { 0.3f, 0.35f, 0.4f, 0.45f, 0.48f };

        (Vector3 Tip, Vector3 Edge, Vector3 Forearm)[] Swing(int direction)
        {
            var player = new PlayerModel { HoldingItem = true };
            for (var i = 0; i < 120; i++)
                player.Update(1f / 60f, 0f);
            player.StartSlice(direction);
            var frames = new (Vector3, Vector3, Vector3)[progresses.Length];
            for (var k = 0; k < progresses.Length; k++)
            {
                player.Update(PlayerModel.SliceDuration * (progresses[k] - player.SliceProgress), 0f);
                var forearmMatrix = player.GetPartMatrix("ForearmR", eye, -90f, 0f);
                var hand = Vector3.Transform(new Vector3(0f, player.HandDepth(), 0f), forearmMatrix);
                var (tip, edge) = DrawnBlade(player, item, eye);
                frames[k] = (tip, edge, Vector3.Normalize(hand - forearmMatrix.Translation));
            }
            return frames;
        }

        var first = Swing(1);
        var back = Swing(-1);
        for (var k = 0; k < progresses.Length; k++)
        {
            // Seen from above, the tip is turned ahead of the forearm, in the direction the hand travels (the first
            // swing goes from the right round to the left, the return the other way).
            foreach (var (frames, direction) in new[] { (first, 1), (back, -1) })
            {
                var forearm = frames[k].Forearm with { Y = 0f };
                var tip = frames[k].Tip with { Y = 0f };
                var lead = Vector3.Cross(forearm, tip).Y * direction;
                Assert.True(lead > 0.05f,
                    $"direction {direction} at {progresses[k]:F2}: the blade is not turned ahead of the forearm (lead {lead}).");
            }

            // The return swing draws the blade as the mirror image (across the player's facing) of the first: the same
            // tip and the same leading edge, flipped left to right.
            var mirrorTip = first[k].Tip with { X = -first[k].Tip.X };
            var mirrorEdge = first[k].Edge with { X = -first[k].Edge.X };
            Assert.True(Vector3.Dot(back[k].Tip, mirrorTip) > 0.98f, $"at {progresses[k]:F2} the return's tip is not the mirror of the first swing's.");
            Assert.True(Vector3.Dot(back[k].Edge, mirrorEdge) > 0.98f, $"at {progresses[k]:F2} the return's edge is not the mirror of the first swing's.");
        }
    }

    private static float MaxDifference(Matrix4x4 a, Matrix4x4 b)
    {
        var m = 0f;
        m = MathF.Max(m, MathF.Abs(a.M11 - b.M11)); m = MathF.Max(m, MathF.Abs(a.M12 - b.M12)); m = MathF.Max(m, MathF.Abs(a.M13 - b.M13));
        m = MathF.Max(m, MathF.Abs(a.M21 - b.M21)); m = MathF.Max(m, MathF.Abs(a.M22 - b.M22)); m = MathF.Max(m, MathF.Abs(a.M23 - b.M23));
        m = MathF.Max(m, MathF.Abs(a.M31 - b.M31)); m = MathF.Max(m, MathF.Abs(a.M32 - b.M32)); m = MathF.Max(m, MathF.Abs(a.M33 - b.M33));
        m = MathF.Max(m, MathF.Abs(a.M41 - b.M41)); m = MathF.Max(m, MathF.Abs(a.M42 - b.M42)); m = MathF.Max(m, MathF.Abs(a.M43 - b.M43));
        return m;
    }

    [Fact]
    public void SliceStartsHighAndBringsTheHandDownToChestHeightByTheEndOfTheStrike()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);

        var eye = new Vector3(0.5f, 70f, 0.5f);
        float HandY() => Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f)).Y;

        player.StartSlice(1);
        player.Update(PlayerModel.SliceDuration * 0.26f, 0f);
        var start = HandY();
        player.Update(PlayerModel.SliceDuration * 0.23f, 0f);
        var end = HandY();

        // The cut comes down a clear diagonal from the wind-up to the end of the strike ...
        Assert.True(start > end + 0.3f);
        // ... and finishes at about chest height, well below the eye line.
        Assert.True(end < eye.Y - 0.3f);
    }

    [Fact]
    public void SliceKeepsTheShoulderAnchored()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);

        var eye = new Vector3(0.5f, 70f, 0.5f);
        // The whole body moves in a slice (it turns and sinks into the blow), so the check is that the
        // shoulder joint stays where it is on the torso rather than at a fixed place in the world.
        float ShoulderToTorso() => Vector3.Distance(
            player.GetPartMatrix("UpperArmR", eye, -90f, 0f).Translation,
            player.GetPartMatrix("Torso", eye, -90f, 0f).Translation);

        player.StartSlice(1);
        var rest = ShoulderToTorso();
        player.Update(PlayerModel.SliceDuration * PlayerModel.SliceImpactProgress, 0f);
        var strike = ShoulderToTorso();

        // The hand is lowered by re-posing the arm, so the shoulder joint itself never detaches from the
        // torso; it only slides in a little toward the body as the arm lifts (the shoulder socket, 0.09).
        Assert.InRange(MathF.Abs(rest - strike), 0f, 0.1f);
    }

    // ---- the sword ----

    private static PlayerModel Swordsman(SwordSwing swing, out Vector3 eye)
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);
        eye = new Vector3(0.5f, 70f, 0.5f);
        player.StartSword(swing);
        return player;
    }

    // Steps a sword swing to a progress (its own duration, not the slice's) at frame rate, as the game does, so the
    // springs that trail the pose (the shoulder pull) see the whole motion rather than one jump.
    private static void SwordTo(PlayerModel player, float progress)
    {
        var duration = PlayerModel.SwordDuration(player.ActiveSwordSwing);
        while (player.SwordProgress < progress)
        {
            var left = duration * (progress - player.SwordProgress);
            player.Update(MathF.Min(1f / 60f, left), 0f);
            if (left <= 1f / 60f) break;
        }
    }

    private static Vector3 Hand(PlayerModel player, Vector3 eye) =>
        Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f));

    [Fact]
    public void EverySwordSwingFinishesAfterItsOwnDurationAndTheFinisherIsTheSlowest()
    {
        foreach (var swing in SwordSwings.All)
        {
            var player = new PlayerModel();
            player.StartSword(swing);
            Assert.True(player.IsSwordSwinging);
            Assert.Equal(swing, player.ActiveSwordSwing);
            Assert.Equal(0f, player.SwordProgress, 3);

            var duration = PlayerModel.SwordDuration(swing);
            player.Update(duration * 0.9f, 0f);
            Assert.True(player.IsSwordSwinging);
            player.Update(duration * 0.1f + 1e-3f, 0f);
            Assert.False(player.IsSwordSwinging);
            Assert.Equal(1f, player.SwordProgress, 3);
            // The damage lands inside the swing, after the wind-up
            Assert.InRange(PlayerModel.SwordImpactProgress(swing), 0.2f, 0.8f);
        }

        // The chain's pacing: the quick follow-up, the opener, then the heavy finisher
        Assert.True(PlayerModel.SwordDuration(SwordSwing.BackCut) < PlayerModel.SwordDuration(SwordSwing.Cut));
        Assert.True(PlayerModel.SwordDuration(SwordSwing.Cut) < PlayerModel.SwordDuration(SwordSwing.Chop));
        Assert.Equal(PlayerModel.SwordDuration(SwordSwing.BackCut), PlayerModel.ShortestSwordSwingSeconds);
    }

    [Fact]
    public void TheCutComesDownFromHighOnTheRightToLowOnTheLeft()
    {
        var player = Swordsman(SwordSwing.Cut, out var eye);
        var rest = Hand(player, eye);

        SwordTo(player, 0.32f);
        var wound = Hand(player, eye);
        SwordTo(player, 0.52f);
        var struck = Hand(player, eye);
        SwordTo(player, 1f);
        var settled = Hand(player, eye);

        // Wound up out to the right and above the shoulder, struck through to the left and well below it
        Assert.True(wound.X > eye.X, $"wound {wound}");
        Assert.True(struck.X < eye.X, $"struck {struck}");
        Assert.True(wound.Y > struck.Y + 0.6f, $"wound {wound} struck {struck}");
        Assert.True(wound.Y > eye.Y - 0.2f, $"the wind-up is not raised: {wound}");
        Assert.True(struck.Y < eye.Y - 0.6f, $"the cut does not end low: {struck}");
        // No teleport: the swing ends at the pose it started from
        Assert.True(Vector3.Distance(settled, rest) < 0.05f);
    }

    [Fact]
    public void TheBackCutRisesFromLowOnTheLeftToHighOnTheRight()
    {
        var player = Swordsman(SwordSwing.BackCut, out var eye);

        SwordTo(player, 0.28f);
        var wound = Hand(player, eye);
        SwordTo(player, 0.48f);
        var struck = Hand(player, eye);

        Assert.True(wound.X < eye.X, $"wound {wound}");
        Assert.True(struck.X > eye.X, $"struck {struck}");
        Assert.True(struck.Y > wound.Y + 0.6f, $"wound {wound} struck {struck}");
    }

    [Fact]
    public void TheChopRaisesTheBladeOverheadAndBringsItStraightDownTheMiddle()
    {
        TestContent.EnsureLoaded();
        var item = ItemRegistry.TryGet(ContentRegistry.RequireItem("iron_sword").Id)!;
        var player = Swordsman(SwordSwing.Chop, out var eye);

        SwordTo(player, 0.42f);
        var wound = Hand(player, eye);
        SwordTo(player, 0.56f);
        var struck = Hand(player, eye);
        var blade = item.DisplayMatrix(player.HeldItemRotationOffset) * player.GetHandAnchorMatrix(eye, -90f);
        var tip = Vector3.Normalize(Vector3.TransformNormal(new Vector3(1, 1, 0), blade));

        // The hand goes over the head and comes down in front, never swinging out to a side
        Assert.True(wound.Y > eye.Y, $"the wind-up is not overhead: {wound}");
        Assert.True(struck.Y < eye.Y - 0.5f, $"the chop does not come down: {struck}");
        Assert.True(MathF.Abs(wound.X - eye.X) < 0.4f && MathF.Abs(struck.X - eye.X) < 0.4f, $"the chop swings sideways: {wound} {struck}");
        Assert.True(struck.Z < eye.Z - 0.3f, $"the blow does not land in front: {struck}");
        // At the bottom of the blow the blade points down and forward, not up or across
        Assert.True(tip.Y < -0.3f, $"the blade is not pointed down at the end of the chop ({tip})");
        Assert.True(MathF.Abs(tip.X) < 0.5f, $"the blade is turned across at the end of the chop ({tip})");
    }

    [Fact]
    public void TheChopSinksTheBodyDeeperAndFoldsItFurtherForwardThanACut()
    {
        // The deepest the knees bend and the furthest the torso leans forward over a whole swing (knees bend
        // backward, negative; a forward lean is a negative torso pitch).
        (float Knee, float Torso) Deepest(SwordSwing swing)
        {
            var player = Swordsman(swing, out _);
            var knee = float.PositiveInfinity;
            var torso = float.PositiveInfinity;
            for (var progress = 0.02f; progress < 1f; progress += 0.02f)
            {
                SwordTo(player, progress);
                var pose = player.GetPose();
                knee = MathF.Min(knee, pose.LeftKnee);
                torso = MathF.Min(torso, pose.TorsoPitch);
            }
            return (knee, torso);
        }

        var restPlayer = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++) restPlayer.Update(1f / 60f, 0f);
        var rest = restPlayer.GetPose();
        var cut = Deepest(SwordSwing.Cut);
        var chop = Deepest(SwordSwing.Chop);

        Assert.True(cut.Knee < rest.LeftKnee - 0.1f, $"the cut never sinks ({cut.Knee} vs {rest.LeftKnee})");
        Assert.True(chop.Knee < cut.Knee - 0.05f, $"the chop sinks no deeper than the cut ({chop.Knee} vs {cut.Knee})");
        Assert.True(chop.Torso < cut.Torso - 0.1f, $"the chop folds no further than the cut ({chop.Torso} vs {cut.Torso})");
        Assert.True(chop.Torso < rest.TorsoPitch - 0.3f, $"the chop barely folds ({chop.Torso} vs {rest.TorsoPitch})");
    }

    [Fact]
    public void EverySwordSwingKeepsTheShoulderOnTheTorso()
    {
        foreach (var swing in SwordSwings.All)
        {
            var player = Swordsman(swing, out var eye);
            float ShoulderToTorso() => Vector3.Distance(
                player.GetPartMatrix("UpperArmR", eye, -90f, 0f).Translation,
                player.GetPartMatrix("Torso", eye, -90f, 0f).Translation);
            var rest = ShoulderToTorso();
            for (var progress = 0.1f; progress < 1f; progress += 0.1f)
            {
                SwordTo(player, progress);
                Assert.InRange(MathF.Abs(rest - ShoulderToTorso()), 0f, 0.12f);
            }
        }
    }

    [Fact]
    public void OneBladeSwingAtATime()
    {
        var player = new PlayerModel();
        player.StartSlice(1);
        player.StartSword(SwordSwing.Cut);
        Assert.True(player.IsSwordSwinging);
        Assert.False(player.IsSlicing);

        player.StartSlice(-1);
        Assert.True(player.IsSlicing);
        Assert.False(player.IsSwordSwinging);
    }

    // World positions with the body at the origin facing -Z (the default look), +X its right.
    private static Vector3 PartOrigin(PlayerModel player, string part) =>
        Vector3.Transform(Vector3.Zero, player.GetPartMatrix(part, new Vector3(0.5f, 70f, 0.5f), -90f, 0f));

    [Fact]
    public void ThrowChargeCocksTheArmOutToTheRightWithTheWristAboveTheElbow()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);
        var eye = new Vector3(0.5f, 70f, 0.5f);
        Vector3 Hand() => Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f));
        var restHand = Hand();

        player.StartThrowCharge();
        player.UpdateThrowCharge(0f);
        var tapped = Hand();
        player.UpdateThrowCharge(0.5f);
        var half = Hand();
        player.UpdateThrowCharge(1f);
        var full = Hand();

        // The hand travels out to the right as the charge builds, then the wrist lifts above the elbow.
        Assert.True(half.X > tapped.X + 0.2f);
        Assert.True(full.X > tapped.X + 0.2f);
        Assert.True(full.Y > half.Y + 0.2f);

        var shoulder = PartOrigin(player, "UpperArmR");
        var elbow = PartOrigin(player, "ForearmR");
        // The upper arm points almost straight out to the right, a little behind the body ...
        Assert.True(elbow.X - shoulder.X > 0.25f);
        Assert.True(MathF.Abs(elbow.Y - shoulder.Y) < 0.2f);
        Assert.True(elbow.Z >= shoulder.Z - 0.02f);
        // ... and the wrist sits above the elbow, nowhere near straight up from the shoulder.
        Assert.True(full.Y > elbow.Y + 0.15f);
        Assert.True(full.Y < shoulder.Y + 0.45f);
        Assert.True(full.Y > restHand.Y + 0.15f);
    }

    [Fact]
    public void ThrowChargeWindsTheShouldersBackTowardTheThrowingSide()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
            player.Update(1f / 60f, 0f);
        var eye = new Vector3(0.5f, 70f, 0.5f);
        // The torso's own right axis in the world: +X at rest, swinging its right side toward the back (+Z).
        float RightSideZ() => Vector3.TransformNormal(Vector3.UnitX, player.GetPartMatrix("Torso", eye, -90f, 0f)).Z;
        var rest = RightSideZ();

        player.StartThrowCharge();
        player.UpdateThrowCharge(1f);

        Assert.True(RightSideZ() > rest + 0.2f);
    }

    [Fact]
    public void ThrowReleaseWhipsForwardAndSettlesBackToRest()
    {
        var player = new PlayerModel();
        player.Update(1f / 60f, 0f);
        var eye = new Vector3(0.5f, 70f, 0.5f);
        Vector3 Hand() => Vector3.Transform(Vector3.Zero, player.GetHandAnchorMatrix(eye, -90f));
        var rest = Hand();

        player.StartThrowCharge();
        player.UpdateThrowCharge(1f);
        var cocked = Hand();
        player.ReleaseThrow(1f);
        Assert.True(player.IsThrowing);
        Assert.Equal(0f, player.ThrowProgress, 3);
        // The release starts exactly from the cocked pose.
        Assert.True(Vector3.Distance(cocked, Hand()) < 0.01f);

        var mostForward = float.MaxValue;
        for (var i = 0; i < 40; i++)
        {
            player.Update(PlayerModel.ThrowDuration / 40f, 0f);
            mostForward = MathF.Min(mostForward, Hand().Z);
        }

        Assert.True(mostForward < rest.Z - 0.15f);
        for (var i = 0; i < 60; i++)
            player.Update(1f / 60f, 0f);
        Assert.False(player.IsThrowing);
        Assert.True(Vector3.Distance(rest, Hand()) < 0.05f);
    }

    [Fact]
    public void ThrowCancelDropsTheCockedArm()
    {
        var player = new PlayerModel();
        player.Update(1f / 60f, 0f);
        var rest = player.GetPose().RightShoulder;

        player.StartThrowCharge();
        player.UpdateThrowCharge(1f);
        Assert.True(player.GetPose().RightShoulder > rest + 0.5f);

        player.CancelThrowCharge();
        Assert.True(MathF.Abs(player.GetPose().RightShoulder - rest) < 0.05f);
        Assert.False(player.IsThrowing);
    }

    [Fact]
    public void ThrowReleaseCarriesItsChargeExplicitly()
    {
        var player = new PlayerModel();
        player.Update(1f / 60f, 0f);
        var rest = player.GetPose().RightShoulder;

        player.StartThrowCharge();
        player.UpdateThrowCharge(1f);
        var cocked = player.GetPose().RightShoulder;
        player.CancelThrowCharge();
        player.ReleaseThrow(1f);

        Assert.True(player.IsThrowing);
        Assert.Equal(cocked, player.GetPose().RightShoulder, 4);
        Assert.True(player.GetPose().RightShoulder > rest + 0.5f);
    }

    [Theory]
    [InlineData(0.25f)]
    [InlineData(0.6f)]
    public void AnAxeChopLastsExactlyTheSecondsItWasGivenAndLandsItsBlowInsideIt(float seconds)
    {
        var player = new PlayerModel();
        player.StartAxeChop(seconds);
        Assert.True(player.IsSwordSwinging);
        Assert.Equal(SwordSwing.AxeChop, player.ActiveSwordSwing);

        player.Update(seconds * 0.9f, 0f);
        Assert.True(player.IsSwordSwinging);
        player.Update(seconds * 0.1f + 1e-3f, 0f);
        Assert.False(player.IsSwordSwinging);
        Assert.InRange(PlayerModel.SwordImpactProgress(SwordSwing.AxeChop), 0.3f, 0.8f);
    }

    [Fact]
    public void AnAxeChopSweepsFlatAcrossTheFrontFromTheRightToTheLeft()
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++) player.Update(1f / 60f, 0f);
        var eye = new Vector3(0.5f, 70f, 0.5f);
        player.StartAxeChop(0.4f);

        var impact = PlayerModel.SwordImpactProgress(SwordSwing.AxeChop);
        Vector3? wound = null, struck = null;
        var highest = float.MinValue;
        var lowest = float.MaxValue;
        while (player.IsSwordSwinging)
        {
            player.Update(1f / 60f, 0f);
            var hand = Hand(player, eye);
            if (player.SwordProgress >= 0.3f && player.SwordProgress < impact)
            {
                // The hand at its furthest right before the blow
                if (wound == null || hand.X > wound.Value.X) wound = hand;
            }
            if (player.SwordProgress >= impact && struck == null) struck = hand;
            if (player.SwordProgress < impact + 0.1f)
            {
                highest = MathF.Max(highest, hand.Y);
                lowest = MathF.Min(lowest, hand.Y);
            }
        }

        // Wound out to the right, struck across to the left of the body: a swing from the side...
        Assert.True(wound!.Value.X > eye.X, $"wound {wound}");
        Assert.True(struck!.Value.X < wound.Value.X - 0.5f, $"wound {wound} struck {struck}");
        // ...that stays at one height instead of going over the head
        Assert.True(highest < eye.Y, $"the arm goes over the head: {highest}");
        Assert.True(highest - lowest < 0.5f, $"the swing is not flat: {lowest}..{highest}");
    }

    // ---- the bow ----

    private static PlayerModel Archer(float charge, out Vector3 eye)
    {
        var player = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++) player.Update(1f / 60f, 0f);
        eye = new Vector3(0.5f, 70f, 0.5f);
        player.StartUseCharge(UsePose.Bow);
        player.UpdateUseCharge(charge);
        for (var i = 0; i < 120; i++) player.Update(1f / 60f, 0f);
        return player;
    }

    private static Vector3 Hand(PlayerModel player, string forearm, Vector3 eye) =>
        Vector3.Transform(new Vector3(0f, player.HandDepth(), 0f), player.GetPartMatrix(forearm, eye, -90f, 0f));

    [Fact]
    public void TheBowDrawPullsTheStringHandBackAndTurnsTheShouldersMoreWithTheCharge()
    {
        var rest = Archer(0f, out var eye);
        var half = Archer(0.5f, out _);
        var full = Archer(1f, out _);

        // The string hand comes up to the face as the draw rises
        float ToHead(PlayerModel m) => Vector3.Distance(Hand(m, "ForearmR", eye),
            Vector3.Transform(Vector3.Zero, m.GetPartMatrix("Head", eye, -90f, 0f)));
        Assert.True(ToHead(half) < ToHead(rest));
        Assert.True(ToHead(full) < ToHead(half));
        Assert.True(MathF.Abs(full.Bow.TorsoTwist()) > MathF.Abs(half.Bow.TorsoTwist()));
        Assert.Equal(0f, rest.Bow.TorsoTwist(), 3);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(35f)]
    [InlineData(-50f)]
    public void AtFullDrawTheBowHandIsStraightDownTheAimFromTheStringHand(float pitch)
    {
        var player = Archer(1f, out var eye);
        // The left hand holds the bow and the right draws the string
        var bowHand = Vector3.Transform(new Vector3(0f, player.HandDepth(), 0f), player.GetPartMatrix("ForearmL", eye, -90f, pitch));
        var stringHand = Vector3.Transform(new Vector3(0f, player.HandDepth(), 0f), player.GetPartMatrix("ForearmR", eye, -90f, pitch));
        var arrow = bowHand - stringHand;
        // The arrow lies along the look, and is drawn a good way back
        Assert.True(arrow.Length() > 0.5f);
        Assert.True(Vector3.Dot(Vector3.Normalize(arrow), Vector3Utils.FromYawPitch(-90f, pitch)) > 0.98f);
    }

    private static readonly string[] ArmParts = ["UpperArmL", "ForearmL", "UpperArmR", "ForearmR"];

    [Fact]
    public void FirstPersonShowsTheVeryHoldTheBodyHasFromOutside()
    {
        var player = Archer(1f, out var eye);
        // First person only stands the body back behind the eye: both fists keep their place on it
        var back = Vector3Utils.FromYawPitch(-90f, 0f) * -PlayerModel.FirstPersonBodyBack;
        foreach (var forearm in new[] { "ForearmL", "ForearmR" })
        {
            var outside = Hand(player, forearm, eye);
            var inside = Vector3.Transform(new Vector3(0f, player.HandDepth(), 0f),
                player.GetPartMatrix(forearm, eye, -90f, 0f, PlayerModel.FirstPersonBodyBack));
            Assert.True(Vector3.Distance(outside + back, inside) < 1e-3f, $"{forearm}: {outside + back} vs {inside}");
        }
    }

    // A point of a part in the first-person view: right, up and forward of the eye
    private static Vector3 InView(PlayerModel player, string part, Vector3 local, Vector3 eye, float pitch)
    {
        var offset = Vector3.Transform(local, player.GetPartMatrix(part, eye, -90f, pitch, PlayerModel.FirstPersonBodyBack)) - eye;
        var aim = Vector3Utils.FromYawPitch(-90f, pitch);
        var (right, up) = BowString.ViewAxes(aim);
        return new Vector3(Vector3.Dot(offset, right), Vector3.Dot(offset, up), Vector3.Dot(offset, aim));
    }

    [Theory]
    [InlineData(0.35f)]
    [InlineData(0.6f)]
    [InlineData(1f)]
    public void ARaisedBowIsHeldInTheSamePlaceOfTheFirstPersonViewAtEveryPitch(float charge)
    {
        var player = Archer(charge, out var eye);
        for (var pitch = MathUtils.PitchMinDegrees; pitch <= MathUtils.PitchMaxDegrees; pitch += 5f)
            foreach (var part in ArmParts)
                foreach (var local in new[] { Vector3.Zero, new Vector3(0f, player.HandDepth(), 0f) })
                {
                    var level = InView(player, part, local, eye, 0f);
                    var seen = InView(player, part, local, eye, pitch);
                    Assert.True(Vector3.Distance(level, seen) < 2e-3f, $"{part} at {pitch}: {seen}, level {level}");
                }
    }

    [Theory]
    [InlineData(0.35f)]
    [InlineData(0.6f)]
    [InlineData(1f)]
    public void ARaisedBowsArmsStayBelowTheCrosshairInFirstPerson(float charge)
    {
        var player = Archer(charge, out var eye);
        var half = player.ForearmHalfWidth();
        for (var pitch = MathUtils.PitchMinDegrees; pitch <= MathUtils.PitchMaxDegrees; pitch += 5f)
            foreach (var part in ArmParts)
                for (var step = 0; step <= 8; step++)
                    foreach (var x in new[] { -half, half })
                        foreach (var z in new[] { -half, half })
                        {
                            var seen = InView(player, part, new Vector3(x, player.HandDepth() * step / 8f, z), eye, pitch);
                            // Only what lies before the near plane is drawn
                            if (seen.Z < Camera.NearPlane) continue;
                            Assert.True(seen.Y < 0f, $"{part} at {pitch}: {seen}");
                        }
    }

    [Theory]
    [InlineData(-60f)]
    [InlineData(60f)]
    public void OnlyADrawnBowTipsTheFirstPersonBody(float pitch)
    {
        var drawn = Archer(1f, out _);
        var tip = drawn.Bow.FirstPersonTip(PlayerModel.FirstPersonBodyBack, pitch);
        Assert.Equal(MathF.Sign(pitch), MathF.Sign(tip));
        // From outside (and for every other player) the body stands as it does
        Assert.Equal(0f, drawn.Bow.FirstPersonTip(0f, pitch));
        Assert.Equal(0f, new PlayerModel().Bow.FirstPersonTip(PlayerModel.FirstPersonBodyBack, pitch));
    }

    [Fact]
    public void AtFullDrawTheStringHandIsBackPastTheEyeWithItsElbowBehindIt()
    {
        var player = Archer(1f, out var eye);
        var aim = Vector3Utils.FromYawPitch(-90f, 0f);
        var stringHand = Hand(player, "ForearmR", eye);
        var elbow = Vector3.Transform(Vector3.Zero, player.GetPartMatrix("ForearmR", eye, -90f, 0f));
        Assert.True(Vector3.Dot(stringHand - eye, aim) < 0f);
        Assert.True(Vector3.Dot(elbow - stringHand, aim) < -0.1f);
    }

    [Fact]
    public void ABowIsCarriedByTheLeftArmWhileTheRightHangsFree()
    {
        PlayerModel Settled(bool item, bool bow)
        {
            var model = new PlayerModel { HoldingItem = item, HoldingBow = bow };
            for (var i = 0; i < 240; i++) model.Update(1f / 60f, 0f);
            return model;
        }
        var eye = new Vector3(0.5f, 70f, 0.5f);
        var empty = Settled(false, false);
        var tool = Settled(true, false);
        var archer = Settled(true, true);
        // The right hand hangs where an empty one does, and the left has come off its own hanging place
        Assert.True(Vector3.Distance(Hand(archer, "ForearmR", eye), Hand(empty, "ForearmR", eye)) < 1e-3f);
        Assert.True(Vector3.Distance(Hand(tool, "ForearmR", eye), Hand(empty, "ForearmR", eye)) > 0.05f);
        Assert.True(Vector3.Distance(Hand(archer, "ForearmL", eye), Hand(empty, "ForearmL", eye)) > 0.05f);
        Assert.True(Vector3.Distance(Hand(tool, "ForearmL", eye), Hand(empty, "ForearmL", eye)) < 1e-3f);
    }

    [Fact]
    public void AReleasedStringHandSlipsBackBeforeTheArmsComeDown()
    {
        var player = Archer(1f, out _);
        var drawn = player.Bow.Pull();
        player.CancelUseCharge();
        player.Update(BowPose.ReleaseSeconds * 0.3f, 0f);
        Assert.True(player.Bow.Pull() > drawn);
        Assert.True(player.Bow.BodyWeight() > 0.9f);
        Assert.True(player.Bow.Kick() > 0.5f);
        Assert.Equal(0f, player.Bow.Tension(), 3);
    }

    [Fact]
    public void ReleasingABowSnapsTheStringArmBackFirstThenSettlesTheBody()
    {
        var player = Archer(1f, out _);
        player.CancelUseCharge();
        Assert.True(player.BowReleaseProgress < 1f);

        // Shortly after the let-go the string arm is already mostly gone while the body still shows the draw
        player.Update(BowPose.ReleaseSeconds * BowPose.SnapShare, 0f);
        Assert.True(player.Bow.DrawWeight() < 0.1f);
        Assert.True(player.Bow.BodyWeight() > player.Bow.DrawWeight() + 0.2f);

        player.Update(BowPose.ReleaseSeconds, 0f);
        Assert.Equal(1f, player.BowReleaseProgress, 3);
        Assert.Equal(0f, player.Bow.DrawWeight(), 3);
        Assert.Equal(0f, player.Bow.BodyWeight(), 3);
    }

    [Fact]
    public void ATapThatDrewNothingShowsNoRelease()
    {
        var player = new PlayerModel();
        player.StartUseCharge(UsePose.Bow);
        player.UpdateUseCharge(BowPose.MinReleaseCharge * 0.5f);
        player.CancelUseCharge();
        Assert.Equal(1f, player.BowReleaseProgress);
    }

    [Fact]
    public void ARaisedUseIsNotABowDraw()
    {
        var player = new PlayerModel();
        player.StartUseCharge();
        player.UpdateUseCharge(1f);
        player.Update(1f / 60f, 0f);
        Assert.Equal(0f, player.Bow.DrawWeight());
        Assert.Equal(0f, player.Bow.BodyWeight());
        player.CancelUseCharge();
        Assert.Equal(1f, player.BowReleaseProgress);
    }

    // ---- the staff cast ----

    [Fact]
    public void TheStaffTipsForwardWithTheThrustAndStaysLeveledThroughAHeldChannel()
    {
        Assert.Equal(0f, CastMotion.StaffTilt(0f, 0f), 4);
        Assert.Equal(0f, CastMotion.StaffTilt(1f, 0f), 4);
        Assert.Equal(0f, CastMotion.StaffTilt(CastMotion.RaiseEnd * 0.5f, 0f), 4);
        var thrust = CastMotion.StaffTilt(CastMotion.ThrustEnd, 0f);
        Assert.True(thrust > 0f);
        // A held channel levels it further, with or without the gesture playing, and never lets the arm drop
        Assert.True(CastMotion.StaffTilt(1f, 1f) > thrust);
        Assert.Equal(CastMotion.StaffTilt(1f, 1f), CastMotion.StaffTilt(CastMotion.ThrustEnd, 1f), 4);
        Assert.Equal(1f, CastMotion.Weight(1f, 1f), 4);

        var previous = CastMotion.StaffTilt(0f, 0f);
        for (var i = 0; i <= 400; i++)
        {
            var tilt = CastMotion.StaffTilt(i / 400f, 0f);
            Assert.True(MathF.Abs(tilt - previous) < thrust * 0.1f, $"the tilt jumps at {i / 400f}");
            previous = tilt;
        }

        // The body eases into the hold while the channel is held and out of it after
        var model = new PlayerModel { HoldingItem = true, Channeling = true };
        for (var i = 0; i < 60; i++) model.Update(1f / 60f, 0f);
        Assert.True(model.ChannelHold > 0.95f);
        Assert.True(model.HeldItemRotationOffset.Z > thrust);
        model.Channeling = false;
        for (var i = 0; i < 90; i++) model.Update(1f / 60f, 0f);
        Assert.True(model.ChannelHold < 0.05f);
    }

    [Fact]
    public void TheCastWeightIsZeroAtBothEndsAndItsTargetsAndLeanAreContinuous()
    {
        Assert.Equal(0f, CastMotion.Weight(0f), 4);
        Assert.Equal(0f, CastMotion.Weight(1f), 4);
        Assert.Equal(1f, CastMotion.Weight((CastMotion.RaiseEnd + CastMotion.ThrustEnd) * 0.5f), 4);
        Assert.Equal(1f, CastMotion.Weight(CastMotion.ThrustEnd), 4);
        Assert.Equal(0f, CastMotion.Lean(0f), 4);
        Assert.Equal(0f, CastMotion.Lean(1f), 4);
        // The thrust leans the body forward (negative pitch)
        Assert.True(CastMotion.Lean(CastMotion.ThrustEnd) < 0f);

        // The self cast's fold toward the body is as continuous as the thrust
        foreach (var curve in new Func<float, float>[]
                 {
                     CastMotion.Weight, t => CastMotion.Shoulder(t), t => CastMotion.Elbow(t), CastMotion.Lean,
                     t => CastMotion.Shoulder(t, onSelf: true), t => CastMotion.Elbow(t, onSelf: true),
                     t => CastMotion.StaffTilt(t, 0f, onSelf: true),
                 })
        {
            const int steps = 400;
            float min = float.MaxValue, max = float.MinValue, largestStep = 0f;
            var previous = curve(0f);
            for (var i = 0; i <= steps; i++)
            {
                var value = curve(i / (float)steps);
                min = MathF.Min(min, value);
                max = MathF.Max(max, value);
                largestStep = MathF.Max(largestStep, MathF.Abs(value - previous));
                previous = value;
            }
            Assert.True(max > min);
            Assert.True(largestStep < (max - min) * 0.1f, $"a jump of {largestStep} over a range of {max - min}");
        }
    }

    // Two settled carrying models: one casts, the other is the control stepped the same way, so the idle arm drift
    // cancels out of every comparison.
    private static (PlayerModel Caster, PlayerModel Control, Vector3 Eye) Casters()
    {
        var caster = new PlayerModel { HoldingItem = true };
        var control = new PlayerModel { HoldingItem = true };
        for (var i = 0; i < 120; i++)
        {
            caster.Update(1f / 60f, 0f);
            control.Update(1f / 60f, 0f);
        }
        caster.Cast();
        return (caster, control, new Vector3(0.5f, 70f, 0.5f));
    }

    // The cast's hand offset from the control's, sampled at fine steps over the whole cast and a margin after it.
    private static List<(float Progress, Vector3 Offset)> CastOffsets(out bool castingAfter)
    {
        var (caster, control, eye) = Casters();
        var samples = new List<(float, Vector3)> { (caster.CastProgress, Hand(caster, eye) - Hand(control, eye)) };
        const int steps = 300;
        var dt = PlayerModel.CastDuration / steps;
        for (var i = 0; i < steps + 30; i++)
        {
            caster.Update(dt, 0f);
            control.Update(dt, 0f);
            samples.Add((caster.CastProgress, Hand(caster, eye) - Hand(control, eye)));
        }
        castingAfter = caster.IsCasting;
        return samples;
    }

    [Fact]
    public void ACastFinishesAfterItsDurationAndLeavesTheHandWhereItStarted()
    {
        var (caster, _, _) = Casters();
        Assert.True(caster.IsCasting);
        caster.Update(PlayerModel.CastDuration * 0.9f, 0f);
        Assert.True(caster.IsCasting);

        var samples = CastOffsets(out var castingAfter);
        Assert.False(castingAfter);
        Assert.True(samples[0].Offset.Length() < 1e-4f);
        Assert.True(samples[^1].Offset.Length() < 1e-4f, $"the hand ends {samples[^1].Offset} off its rest");
    }

    [Fact]
    public void ACastDoesNotSnapAtEitherEnd()
    {
        var samples = CastOffsets(out _);
        var largest = 0f;
        for (var i = 1; i < samples.Count; i++)
            largest = MathF.Max(largest, Vector3.Distance(samples[i].Offset, samples[i - 1].Offset));
        var first = Vector3.Distance(samples[1].Offset, samples[0].Offset);
        var finished = samples.FindIndex(s => s.Progress >= 1f);
        var last = Vector3.Distance(samples[finished].Offset, samples[finished - 1].Offset);
        Assert.True(largest > 0f);
        Assert.True(first < largest * 0.1f, $"first step {first}, largest {largest}");
        Assert.True(last < largest * 0.1f, $"last step {last}, largest {largest}");
    }

    [Fact]
    public void ACastRaisesTheHandThenItsForwardReachPeaksAtTheThrust()
    {
        var samples = CastOffsets(out _);
        // The raise lifts the hand above its rest
        var raised = samples.First(s => s.Progress >= CastMotion.RaiseEnd).Offset;
        Assert.True(raised.Y > 0.2f, $"raised {raised}");

        // The model faces -Z at yaw -90: the farthest forward the hand reaches is in the thrust, beyond its rest
        var peak = samples.MinBy(s => s.Offset.Z);
        Assert.InRange(peak.Progress, CastMotion.RaiseEnd, CastMotion.RecoilEnd);
        Assert.True(peak.Offset.Z < -0.1f, $"peak {peak.Offset}");
    }
}
