using System;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Interaction;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Ledge;
using Xunit;

namespace VoxelEngine.Tests.Networking.Client;

public sealed class RemotePlayerAnimationTests
{
    private const float Dt = 1f / 60f;

    private static RemotePlayer NewRemote()
    {
        var remote = new RemotePlayer(1, "Other", PlayerRig.BuiltIn());
        remote.SetTarget(new Vector3(0f, 1.62f, 0f), -90f, 0f);
        for (var i = 0; i < 30; i++) remote.Update(Dt);
        return remote;
    }

    [Fact]
    public void ADeadPlayerFallsOverAsTheirOwnBodyDoesStaysDownAndStandsUpOnTheRespawn()
    {
        var eye = new Vector3(0f, 1.62f, 0f);
        var remote = NewRemote();
        remote.SetTarget(eye, -90f, 0f, dead: true);
        remote.Update(Dt);
        Assert.InRange(remote.Model.DeathFall, 0.001f, 0.5f);

        // The fall takes the death animation's length, then holds its last frame however long the player stays dead
        for (var t = 0f; t < VoxelEngine.UI.Menus.RespawnPrompt.DelaySeconds * 5f; t += Dt)
        {
            remote.SetTarget(eye, -90f, 0f, dead: true);
            remote.Update(Dt);
        }
        Assert.Equal(1f, remote.Model.DeathFall);

        remote.SetTarget(eye, -90f, 0f);
        remote.Update(Dt);
        Assert.Equal(0f, remote.Model.DeathFall);

        // A player first seen dead is already lying down
        var late = new RemotePlayer(2, "Late", PlayerRig.BuiltIn());
        late.SetTarget(eye, -90f, 0f, dead: true);
        late.Update(Dt);
        Assert.Equal(1f, late.Model.DeathFall);
    }

    [Fact]
    public void AnOffhandMealRaisesTheRemotePlayersLeftHandAndThenLowersIt()
    {
        TestContent.EnsureLoaded();
        var food = ContentRegistry.RequireItem("apple");
        var remote = NewRemote();
        remote.SetTarget(Vector3.Zero, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.None, 1, offhandId: food.Id);
        remote.SetTarget(Vector3.Zero, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.UseChargeOffhand, 2, offhandId: food.Id);
        for (var t = 0f; t < food.UseSeconds * 0.5f; t += Dt) remote.Update(Dt);
        Assert.True(remote.Model.ArmsSwapped);
        Assert.True(remote.Model.Eating.Weight > 0f);
        for (var t = 0f; t < food.UseSeconds; t += Dt) remote.Update(Dt);
        Assert.Equal(0f, remote.Model.Eating.Weight);
    }

    [Fact]
    public void AWindUpHoldsTheUsePoseForTheHeldItemsUseTimeThenDrops()
    {
        TestContent.EnsureLoaded();
        var eye = new Vector3(0f, 1.62f, 0f);
        var firestarter = ContentRegistry.RequireItem("firestarter");
        var remote = NewRemote();
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.None, 1, heldId: firestarter.Id);
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.UseCharge, 2, heldId: firestarter.Id);
        remote.Update(Dt);
        Assert.NotNull(remote.Model.UseCharge);

        // Half way through it is still winding up, and the pose is gone once the item's use time has run
        for (var t = Dt; t < firestarter.UseSeconds * 0.5f; t += Dt) remote.Update(Dt);
        Assert.InRange(remote.Model.UseCharge!.Value, 0.2f, 0.8f);
        for (var t = 0f; t < firestarter.UseSeconds; t += Dt) remote.Update(Dt);
        Assert.Null(remote.Model.UseCharge);

        // A wind-up the next action interrupts stops at once
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.UseCharge, 3, heldId: firestarter.Id);
        remote.Update(Dt);
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Punch, 4, heldId: firestarter.Id);
        Assert.Null(remote.Model.UseCharge);
    }

    [Theory]
    [InlineData("bronze_axe", true)]
    [InlineData("bronze_pickaxe", false)]
    public void ABreakSwingsTheHeldToolAgainAndAgainUntilItEnds(string tool, bool chops)
    {
        TestContent.EnsureLoaded();
        var eye = new Vector3(0f, 1.62f, 0f);
        var item = ContentRegistry.RequireItem(tool);
        var remote = NewRemote();
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.None, 1, heldId: item.Id);
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.MineStart, 2, heldId: item.Id);

        Assert.Equal(Mining.IsPickaxe(item), remote.Model.Picking);

        // Count the swings that start over a few seconds, one after another
        var swings = 0;
        var last = Progress();
        for (var t = 0f; t < 3f; t += Dt)
        {
            remote.Update(Dt);
            var now = Progress();
            if (now < last) swings++;
            last = now;
        }
        Assert.True(swings >= 2, $"{tool} swung {swings} times in three seconds of mining");
        if (chops) Assert.Equal(SwordSwing.AxeChop, remote.Model.ActiveSwordSwing);

        // The break's end stops them: the swing playing finishes and no other starts
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.MineEnd, 3, heldId: item.Id);
        for (var t = 0f; t < 1.5f; t += Dt) remote.Update(Dt);
        last = Progress();
        for (var t = 0f; t < 2f; t += Dt)
        {
            remote.Update(Dt);
            Assert.False(Progress() < last, $"{tool} swung again after the break ended");
            last = Progress();
        }

        float Progress() => chops ? remote.Model.SwordProgress : remote.Model.MineT;
    }

    [Fact]
    public void AnAirJumpLeavesTheSwingsAndPosesThePlayerHoldsAlone()
    {
        TestContent.EnsureLoaded();
        var eye = new Vector3(0f, 1.62f, 0f);
        var sword = ContentRegistry.RequireItem("bronze_sword").Id;
        var remote = NewRemote();
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.None, 1, heldId: sword);
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.HeavyCharge, 2, heldId: sword);
        for (var i = 0; i < 30; i++) remote.Update(Dt);

        // The poof is reported as the action that started, but the raised blade stays up through it
        Assert.Equal(NetPlayerAction.AirJump,
            remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.AirJump, 3, heldId: sword));
        for (var i = 0; i < 30; i++) remote.Update(Dt);
        Assert.True(remote.Model.IsChargingSword);
        Assert.Null(RemotePlayer.SoundOf(NetPlayerAction.AirJump));
    }

    [Fact]
    public void ABowDrawsToFullAndHoldsThereUntilItsReleaseOrLowering()
    {
        TestContent.EnsureLoaded();
        var eye = new Vector3(0f, 1.62f, 0f);
        var bow = ContentRegistry.RequireItem("bow");
        var remote = NewRemote();
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.None, 1, heldId: bow.Id);
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.UseCharge, 2, heldId: bow.Id);
        remote.Update(Dt);
        Assert.NotNull(remote.Model.BowCharge);

        // Drawn to full over its use time, and held there however long the archer aims
        for (var t = 0f; t < bow.UseSeconds * 3f; t += Dt) remote.Update(Dt);
        Assert.Equal(1f, remote.Model.BowCharge!.Value, 2);

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.BowRelease, 3, heldId: bow.Id);
        remote.Update(Dt);
        for (var t = 0f; t < 1f; t += Dt) remote.Update(Dt);
        Assert.Null(remote.Model.BowCharge);
    }

    [Fact]
    public void ARaisedHeavyBlowHoldsUntilTheBlowOrALoweringEndsIt()
    {
        TestContent.EnsureLoaded();
        var eye = new Vector3(0f, 1.62f, 0f);
        var sword = ContentRegistry.RequireItem("bronze_sword").Id;
        var remote = NewRemote();
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.None, 1, heldId: sword);

        // Raised, the blade holds overhead however long the charge lasts
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.HeavyCharge, 2, heldId: sword);
        for (var i = 0; i < 120; i++) remote.Update(Dt);
        Assert.True(remote.Model.IsChargingSword);

        // The blow brings it down as a heavy swing
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.SwordHeavy, 3, heldId: sword);
        Assert.False(remote.Model.IsChargingSword);
        Assert.Equal(SwordSwing.Heavy, remote.Model.ActiveSwordSwing);

        // Raised again and let go early: it goes on from where the blade is instead of starting over
        for (var i = 0; i < 120; i++) remote.Update(Dt);
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.HeavyCharge, 4, heldId: sword);
        for (var i = 0; i < 8; i++) remote.Update(Dt);
        var raised = remote.Model.SwordProgress;
        Assert.InRange(raised, 0.01f, PlayerModel.SwordChargeHoldProgress - 0.01f);
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.SwordHeavy, 5, heldId: sword);
        Assert.False(remote.Model.IsChargingSword);
        Assert.Equal(raised, remote.Model.SwordProgress);

        // Raised again and lowered unstruck: the blade drops without a swing
        for (var i = 0; i < 120; i++) remote.Update(Dt);
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.HeavyCharge, 6, heldId: sword);
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.HeavyChargeLowered, 7, heldId: sword);
        Assert.False(remote.Model.IsChargingSword);
    }

    [Fact]
    public void AnOffhandActionSwingsTheLeftArmOnTheRemoteModel()
    {
        var eye = new Vector3(0f, 1.62f, 0f);
        foreach (var action in new[] { NetPlayerAction.PunchOffhand, NetPlayerAction.ThrowOffhand })
        {
            var remote = NewRemote();
            remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.None, 1);
            remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, action, 2);
            Assert.True(remote.Model.ArmsSwapped);
        }

        var main = NewRemote();
        main.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.None, 1);
        main.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Punch, 2);
        Assert.False(main.Model.ArmsSwapped);
    }

    [Fact]
    public void ANewActionCounterPlaysTheSwingOnTheModelAndARepeatPlaysItAgain()
    {
        var remote = NewRemote();
        var eye = new Vector3(0f, 1.62f, 0f);
        Assert.Equal(1f, remote.Model.MineT);

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Punch, 1);
        Assert.True(remote.Model.MineT < 1f);

        for (var i = 0; i < 60; i++) remote.Update(Dt);
        Assert.Equal(1f, remote.Model.MineT);

        // The same counter again is the same broadcast, not a new swing.
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Punch, 1);
        Assert.Equal(1f, remote.Model.MineT);

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Punch, 2);
        Assert.True(remote.Model.MineT < 1f);
    }

    [Fact]
    public void ABroadcastReportsTheSwingItStartedOnlyWhenTheCounterMoves()
    {
        var remote = new RemotePlayer(1, "Other", PlayerRig.BuiltIn());
        var eye = new Vector3(0f, 1.62f, 0f);
        // The first sighting only records the counter
        Assert.Equal(NetPlayerAction.None, remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Slice, 4));
        Assert.Equal(NetPlayerAction.None, remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Slice, 4));
        Assert.Equal(NetPlayerAction.Cast, remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Cast, 5));
    }

    [Fact]
    public void BladeSwingsThrowsAndBowShotsSoundForOthersWhilePunchesAndCastsAreSilent()
    {
        foreach (var blade in new[]
                 {
                     NetPlayerAction.Slice, NetPlayerAction.SliceReturn, NetPlayerAction.SwordCut,
                     NetPlayerAction.SwordBackCut, NetPlayerAction.SwordChop,
                 })
            Assert.Equal(SfxLibrary.SwooshGroup, RemotePlayer.SoundOf(blade));
        foreach (var toss in new[] { NetPlayerAction.Throw, NetPlayerAction.ThrowOffhand })
            Assert.Equal(SfxLibrary.ThrowGroup, RemotePlayer.SoundOf(toss));
        Assert.Equal(SfxLibrary.BowShootGroup, RemotePlayer.SoundOf(NetPlayerAction.BowRelease));
        // A cast's sound (cast or fizzle) arrives with its SpellFx burst, so the gesture alone is silent
        Assert.Null(RemotePlayer.SoundOf(NetPlayerAction.Cast));
        Assert.Null(RemotePlayer.SoundOf(NetPlayerAction.Punch));
        Assert.Null(RemotePlayer.SoundOf(NetPlayerAction.None));
    }

    [Fact]
    public void ASliceAndAThrowStartTheirOwnAnimations()
    {
        var remote = NewRemote();
        var eye = new Vector3(0f, 1.62f, 0f);

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Slice, 1);
        Assert.True(remote.Model.IsSlicing);

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Throw, 2);
        Assert.True(remote.Model.IsThrowing);
    }

    [Fact]
    public void EachSwordSwingStartsItsOwnAnimation()
    {
        var remote = NewRemote();
        var eye = new Vector3(0f, 1.62f, 0f);
        byte seq = 0;
        foreach (var (action, swing) in new[]
                 {
                     (NetPlayerAction.SwordCut, SwordSwing.Cut),
                     (NetPlayerAction.SwordBackCut, SwordSwing.BackCut),
                     (NetPlayerAction.SwordChop, SwordSwing.Chop),
                 })
        {
            remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, action, ++seq);
            Assert.True(remote.Model.IsSwordSwinging);
            Assert.Equal(swing, remote.Model.ActiveSwordSwing);
            Assert.False(remote.Model.IsSlicing);
            for (var i = 0; i < 90; i++) remote.Update(Dt);
        }
    }

    [Fact]
    public void ABroadcastCastPlaysTheGestureOnce()
    {
        var remote = NewRemote();
        var eye = new Vector3(0f, 1.62f, 0f);

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Cast, 1);
        Assert.True(remote.Model.IsCasting);

        // The same counter again is the same broadcast: no second gesture
        for (var i = 0; i < 60; i++) remote.Update(Dt);
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Cast, 1);
        Assert.False(remote.Model.IsCasting);
    }

    [Fact]
    public void TheListedEffectsMirrorOntoTheRemoteBody()
    {
        var remote = NewRemote();
        var eye = new Vector3(0f, 1.62f, 0f);
        var burning = VoxelEngine.Content.StatusEffects.StatusEffectRegistry.Require("burning");

        remote.SetTarget(eye, 0f, 0f, effects: burning.Bit);
        Assert.Equal(burning.Bit, remote.Effects.Mask);
        Assert.True(remote.Effects.TintLook().W > 0f == (burning.TintLinear != null));

        remote.SetTarget(eye, 0f, 0f);
        Assert.Equal(0u, remote.Effects.Mask);
    }

    [Fact]
    public void AFirstSightingOfACastReplaysNothing()
    {
        var remote = new RemotePlayer(3, "Mage", PlayerRig.BuiltIn());
        remote.SetTarget(new Vector3(0f, 1.62f, 0f), -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Cast, 4);

        Assert.False(remote.Model.IsCasting);
    }

    [Fact]
    public void AFirstSightingOnlyRecordsTheCounterInsteadOfSwinging()
    {
        var remote = new RemotePlayer(2, "Late", PlayerRig.BuiltIn());
        remote.SetTarget(new Vector3(0f, 1.62f, 0f), -90f, 0f, NetPlayerFlags.None, NetPlayerAction.Punch, 7);

        Assert.Equal(1f, remote.Model.MineT);
    }

    [Fact]
    public void TheMovementFlagsPoseTheModel()
    {
        var remote = NewRemote();
        var eye = new Vector3(0f, 1.62f, 0f);

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.Sneaking);
        for (var i = 0; i < 60; i++) remote.Update(Dt);
        Assert.True(remote.Model.CrouchBlend > 0.9f);

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.Swimming);
        for (var i = 0; i < 90; i++) remote.Update(Dt);
        Assert.True(remote.Model.SwimBlend > 0.9f);
        Assert.True(remote.Model.CrouchBlend < 0.05f);

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.Airborne);
        for (var i = 0; i < 30; i++) remote.Update(Dt);
        Assert.True(remote.Model.AirBlend > 0.9f);
    }

    [Fact]
    public void TheFloatingFlagPosesTheSurfaceFloatOverTheSwim()
    {
        var remote = NewRemote();
        var eye = new Vector3(0f, 1.62f, 0f);

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.Swimming | NetPlayerFlags.Floating);
        for (var i = 0; i < 120; i++) remote.Update(Dt);
        Assert.True(remote.Model.SwimBlend > 0.9f);
        Assert.True(remote.Model.FloatBlend > 0.9f);

        // Under water (or from an older client that never sets the bit) it is the plain swim
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.Swimming);
        for (var i = 0; i < 120; i++) remote.Update(Dt);
        Assert.True(remote.Model.SwimBlend > 0.9f);
        Assert.True(remote.Model.FloatBlend < 0.05f);
    }

    [Fact]
    public void ARemoteSwimmerHeadingStraightDownStillStrokes()
    {
        // Swimming follows the look, so a dive straight down has no horizontal speed: it strokes all the same
        var diver = NewRemote();
        var still = NewRemote();
        var eye = new Vector3(0f, 20f, 0f);
        // Both first settle where they were first seen, so a first sighting's snap is no stroke
        for (var i = 0; i < 90; i++)
        {
            diver.SetTarget(eye, -90f, -89f, NetPlayerFlags.Swimming);
            diver.Update(Dt);
            still.SetTarget(eye, -90f, -89f, NetPlayerFlags.Swimming);
            still.Update(Dt);
        }
        var lowest = 1f;
        var stillLowest = 1f;
        for (var i = 0; i < 90; i++)
        {
            eye.Y -= SwimConfig.PaddleSpeed * Dt;
            diver.SetTarget(eye, -90f, -89f, NetPlayerFlags.Swimming);
            diver.Update(Dt);
            still.SetTarget(new Vector3(0f, 20f, 0f), -90f, -89f, NetPlayerFlags.Swimming);
            still.Update(Dt);
            lowest = MathF.Min(lowest, diver.Model.SwimStrokeProgress);
            stillLowest = MathF.Min(stillLowest, still.Model.SwimStrokeProgress);
        }

        Assert.True(lowest < 0.5f, "the diver never stroked");
        Assert.Equal(1f, stillLowest);
    }

    [Fact]
    public void AnAirborneRemoteBodyInARopesStrandClimbsInsteadOfFalling()
    {
        // No flag bit carries the climb: the mirrored cells do
        var manager = new ChunkManager(null!);
        var chunk = new Chunk(null!, Vector3.Zero, generateBlockData: false) { IsBlockDataReady = true };
        var rope = ContentRegistry.RequireBlock("rope").Id;
        for (var y = 0; y < Chunk.Size; y++)
            chunk.SetBlockRaw(8, y, 8, rope, 0);
        manager.Chunks[Vector3.Zero] = chunk;

        var remote = NewRemote();
        remote.SetTarget(new Vector3(8.5f, 10f, 8.5f), -90f, 0f, NetPlayerFlags.Airborne);
        for (var i = 0; i < 60; i++) remote.Update(Dt, manager);
        Assert.True(remote.Model.ClimbBlend > 0.9f);
        Assert.True(remote.Model.AirBlend < 0.05f);

        // Off the strand the same flag is a fall
        remote.SetTarget(new Vector3(3.5f, 10f, 8.5f), -90f, 0f, NetPlayerFlags.Airborne);
        for (var i = 0; i < 60; i++) remote.Update(Dt, manager);
        Assert.True(remote.Model.ClimbBlend < 0.05f);
        Assert.True(remote.Model.AirBlend > 0.9f);
    }

    [Fact]
    public void ARemotePlayerRunsWhenTheFlagSaysSprintAndTheyMove()
    {
        var remote = NewRemote();
        var x = 0f;
        for (var i = 0; i < 120; i++)
        {
            x += 9f * Dt;
            remote.SetTarget(new Vector3(x, 1.62f, 0f), -90f, 0f, NetPlayerFlags.Sprinting);
            remote.Update(Dt);
        }

        Assert.True(remote.Model.RunBlend > 0.8f);
    }

    [Fact]
    public void ThePlayerListCarriesTheLastSwingAndACounterThatMovesOnEveryOne()
    {
        var player = new ServerPlayer(1, "A", Vector3.Zero);
        var seq0 = player.ActionSeq;

        player.NoteAction(NetPlayerAction.Punch);
        var seq1 = player.ActionSeq;
        player.NoteAction(NetPlayerAction.Punch);

        Assert.Equal(NetPlayerAction.Punch, player.LastAction);
        Assert.NotEqual(seq0, seq1);
        Assert.NotEqual(seq1, player.ActionSeq);
    }

    [Fact]
    public void AListedLedgeHoldPosesTheRemoteAndItsCatchSoundsOnce()
    {
        var remote = NewRemote();
        var eye = remote.Eye;
        Assert.False(remote.Model.Ledge.Holds);

        // The hold begins in view: one catch for the mirror's grip sound, and the pose follows the listed progress.
        // The look is turned away from the wall: the body faces the listed wall all the same
        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.Airborne, ledge: LedgeClimb.ToWire(true, 0f, 90f));
        Assert.True(remote.TakeLedgeCatch());
        Assert.False(remote.TakeLedgeCatch());
        for (var i = 0; i < 30; i++) remote.Update(Dt);
        Assert.True(remote.Model.Ledge.Holds);
        Assert.True(remote.Model.Ledge.HidesHeld, "both hands are on the edge");
        Assert.Equal(90f, remote.Model.Ledge.WallYaw);
        var hang = remote.Model.Ledge.Progress;

        remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.Airborne, ledge: LedgeClimb.ToWire(true, 0.5f, 90f));
        for (var i = 0; i < 30; i++) remote.Update(Dt);
        Assert.False(remote.TakeLedgeCatch(), "a climb on the same hold is no new catch");
        Assert.True(remote.Model.Ledge.Progress > hang);

        // Let go: the pose blends out
        remote.SetTarget(eye, -90f, 0f);
        for (var i = 0; i < 60; i++) remote.Update(Dt);
        Assert.False(remote.Model.Ledge.Holds);
    }

    [Fact]
    public void AnotherPlayersBookIsHeldOpenRaisedForTheirScanAndTurnsItsPageWhenTheyLearn()
    {
        var eye = new Vector3(0f, 1.62f, 0f);
        var book = ContentRegistry.ItemIds["codex_arcana"];
        var remote = NewRemote();
        Assert.False(remote.Model.Book.Holding);

        byte seq = 1;
        void Feed(NetPlayerAction action, ushort held)
        {
            remote.SetTarget(eye, -90f, 0f, action: action, actionSeq: seq++, heldId: held);
            for (var i = 0; i < 40; i++) remote.Update(Dt);
        }

        Feed(NetPlayerAction.None, book);
        Assert.True(remote.Model.Book.Holding);
        Assert.True(remote.Model.Book.Held > 0.9f);
        Assert.True(remote.Model.Book.Raise < 0.1f);

        Feed(NetPlayerAction.BookScan, book);
        Assert.True(remote.Model.Book.Raise > 0.5f);

        // Something learned: the scan ends, the page turns and the flourish plays
        remote.SetTarget(eye, -90f, 0f, action: NetPlayerAction.BookLearned, actionSeq: seq++, heldId: book);
        remote.Update(Dt);
        Assert.True(remote.Model.Book.Turn >= 0f);
        Assert.True(remote.Model.Book.Burst >= 0f);
        Assert.False(remote.Model.Book.Scanning);

        // Putting the book away ends all of it
        Feed(NetPlayerAction.BookScan, book);
        Feed(NetPlayerAction.None, 0);
        Assert.False(remote.Model.Book.Scanning);
        Assert.True(remote.Model.Book.Held < 0.1f);
    }

    // A remote player holding a bandage in the hand that is about to wind it on
    private static RemotePlayer NewBandager(bool offhand, out VoxelEngine.Items.Item bandage, out Action<NetPlayerAction> feed)
    {
        TestContent.EnsureLoaded();
        var item = bandage = ContentRegistry.RequireItem("bandage");
        var remote = NewRemote();
        byte seq = 0;
        var eye = new Vector3(0f, 1.62f, 0f);
        feed = action => remote.SetTarget(eye, -90f, 0f, NetPlayerFlags.None, action, ++seq,
            heldId: offhand ? (ushort)0 : item.Id, offhandId: offhand ? item.Id : (ushort)0);
        feed(NetPlayerAction.None);
        return remote;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARemoteBandageIsWoundFromTheUseStartAndHealsOnlyOnTheServersWord(bool offhand)
    {
        var remote = NewBandager(offhand, out var bandage, out var feed);
        var wrap = remote.Model.Wrap;
        feed(offhand ? NetPlayerAction.UseChargeOffhand : NetPlayerAction.UseCharge);
        for (var t = 0f; t < bandage.UseSeconds * 0.5f; t += Dt) remote.Update(Dt);
        Assert.True(wrap.Weight > 0f);
        Assert.True(wrap.Wound > 0f);
        Assert.Equal(offhand, wrap.OnRightArm);
        Assert.Equal(offhand, remote.Model.ArmsSwapped);

        // Its own clock running out heals nothing: the last pull is held for the server's word
        for (var t = 0f; t < bandage.UseSeconds * 0.5f + NetworkConfig.NetRemoteUseLandSeconds * 0.5f; t += Dt)
            remote.Update(Dt);
        Assert.False(wrap.Healed);
        Assert.Equal(1f, wrap.Opacity);
        Assert.Equal(1f, wrap.Weight);

        // The use took effect on the server: that is the cue, and it throws no jab of its own
        feed(offhand ? NetPlayerAction.PunchOffhand : NetPlayerAction.Punch);
        Assert.True(wrap.Healed);
        Assert.True(wrap.TakeHealCue());
        Assert.Equal(1f, remote.Model.MineT);
        remote.Update(Dt);
        Assert.True(wrap.Opacity < 1f);
        for (var t = 0f; t < 2f; t += Dt) remote.Update(Dt);
        Assert.Equal(0f, wrap.Wound);
        Assert.Equal(0f, wrap.Weight);
    }

    [Theory]
    [InlineData(0.25f)]
    [InlineData(0.75f)]
    public void ARemoteBandageLetGoEarlyEndsThereAndNeverHeals(float share)
    {
        var remote = NewBandager(offhand: false, out var bandage, out var feed);
        var wrap = remote.Model.Wrap;
        feed(NetPlayerAction.UseCharge);
        for (var t = 0f; t < bandage.UseSeconds * share; t += Dt) remote.Update(Dt);
        Assert.True(wrap.Weight > 0f);

        feed(NetPlayerAction.BowLowered);
        Assert.Null(remote.Model.UseCharge);
        // It does not run on to the item's use time: half a second later the arms are down and the strip is off
        for (var t = 0f; t < 0.5f; t += Dt) remote.Update(Dt);
        Assert.Equal(0f, wrap.Weight);
        Assert.Equal(0f, wrap.Wound);
        for (var t = 0f; t < bandage.UseSeconds * 2f; t += Dt) remote.Update(Dt);
        Assert.False(wrap.Healed);
        Assert.False(wrap.TakeHealCue());
    }

    [Fact]
    public void ARemoteBandageTheServerNeverConfirmsComesOffAgain()
    {
        var remote = NewBandager(offhand: false, out var bandage, out var feed);
        var wrap = remote.Model.Wrap;
        feed(NetPlayerAction.UseCharge);
        for (var t = 0f; t < bandage.UseSeconds + NetworkConfig.NetRemoteUseLandSeconds + 1f; t += Dt) remote.Update(Dt);
        Assert.Null(remote.Model.UseCharge);
        Assert.False(wrap.Healed);
        Assert.False(wrap.TakeHealCue());
        Assert.Equal(0f, wrap.Wound);
    }

    [Fact]
    public void ARemoteBandageEndsWhenTheHandNoLongerHoldsIt()
    {
        var remote = NewBandager(offhand: false, out var bandage, out var feed);
        feed(NetPlayerAction.UseCharge);
        for (var t = 0f; t < bandage.UseSeconds * 0.5f; t += Dt) remote.Update(Dt);
        Assert.NotNull(remote.Model.UseCharge);

        // The slot was switched: the same action stays listed, only the held item changes
        remote.SetTarget(new Vector3(0f, 1.62f, 0f), -90f, 0f, NetPlayerFlags.None, NetPlayerAction.UseCharge, 2, heldId: 0);
        remote.Update(Dt);
        Assert.Null(remote.Model.UseCharge);
        for (var t = 0f; t < 0.5f; t += Dt) remote.Update(Dt);
        Assert.Equal(0f, remote.Model.Wrap.Wound);
        Assert.False(remote.Model.Wrap.Healed);
    }
}
