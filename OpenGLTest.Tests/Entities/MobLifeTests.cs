using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Entities;

public sealed class MobLifeTests
{
    public MobLifeTests() => TestContent.EnsureLoaded();

    [Fact]
    public void DetachedBonesStartInPoseSeparateAndSettleAboveTheFloor()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var pose = Matrix4x4.CreateTranslation(3f, 2.4f, 8f);
        var half = new Vector3(0.1f, 0.4f, 0.12f);
        var bone = new BoneFall(pose, -half, half, 1);
        var other = new BoneFall(pose, -half, half, 2);

        Assert.Equal(pose, bone.Pose(chunks, 0f, 1f));
        Assert.NotEqual(bone.Pose(chunks, 0.3f, 1f).Translation, other.Pose(chunks, 0.3f, 1f).Translation);
        for (var i = 30; i < 100; i++)
        {
            var m = bone.Pose(chunks, i / 100f, 1f);
            var depth = Vector3.Dot(half, Vector3.Abs(new Vector3(m.M12, m.M22, m.M32)));
            Assert.True(m.Translation.Y >= 1f + depth - 1e-5f);
        }
        Assert.Equal(0f, bone.Pose(chunks, 1f, 1f).GetDeterminant(), 4);
    }

    [Fact]
    public void PiecesClearALedgeAndLandBelowItRegardlessOfDrawFrequency()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = MobTestWorld.Floor(stone);
        chunks.Chunks[Vector3.Zero].SetBlockRaw(3, 1, 8, stone, 0);
        var pose = Matrix4x4.CreateTranslation(3.85f, 2.3f, 8.5f);
        var half = new Vector3(0.08f);
        var bone = new BoneFall(pose, -half, half, 0);
        for (var i = 0; i < 75; i++)
            bone.Pose(chunks, i / 100f, 1f);
        var landing = bone.Pose(chunks, 0.75f, 1f);
        Assert.True(landing.Translation.X > 4f);
        Assert.InRange(landing.Translation.Y, 1f, 1.25f);
        Assert.Equal(landing, bone.Pose(chunks, 0.75f, 1f));
        Assert.Equal(landing, new BoneFall(pose, -half, half, 0).Pose(chunks, 0.75f, 1f));
    }

    [Fact]
    public void AWallStopsTheRotatingPieceAndTheRaisedFloorSupportsIt()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var chunks = MobTestWorld.Floor(stone);
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var x = 2; x <= 4; x++)
            chunk.SetBlockRaw(x, 1, 8, stone, 0);
        for (var y = 2; y <= 4; y++)
            chunk.SetBlockRaw(4, y, 8, stone, 0);

        var pose = Matrix4x4.CreateTranslation(3.5f, 2.8f, 8.5f);
        var half = new Vector3(0.08f, 0.28f, 0.08f);
        var bone = new BoneFall(pose, -half, half, 0);
        for (var i = 1; i <= 75; i++)
        {
            var m = bone.Pose(chunks, i / 100f, 1f);
            var reach = Vector3.Dot(half, Vector3.Abs(new Vector3(m.M11, m.M21, m.M31)));
            Assert.True(m.Translation.X + reach <= 4f + 1e-5f);
            Assert.True(m.Translation.Y >= 2f);
        }
        Assert.True(bone.Pose(chunks, 0.75f, 1f).Translation.Y < pose.Translation.Y);
    }

    [Fact]
    public void APartStartingPartlyInsideTheFloorCanStillLaunch()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var pose = Matrix4x4.CreateTranslation(4f, 1f, 8f);
        var half = new Vector3(0.1f);
        var bone = new BoneFall(pose, -half, half, 0);
        var airborne = bone.Pose(chunks, 0.1f, 1f);
        Assert.True(airborne.Translation.Y > pose.Translation.Y + half.Y);
        Assert.True(airborne.Translation.X > pose.Translation.X);
    }

    private const float Dt = 1f / 60f;

    private static Slime NewSlime(float x = 2.5f) =>
        new(EntityRegistry.Require("slime"), new Vector3(x, 1f + Slime.HalfExtent, 2.5f));

    [Fact]
    public void ADyingMobTakesNoFurtherDamageAndDealsNone()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var slime = NewSlime();
        slime.BeginDying();
        var health = slime.Health;

        slime.TakeDamage(5);
        slime.Update(Dt, chunks, new Vector3(5.5f, 1.62f, 2.5f));

        Assert.Equal(health, slime.Health);
        Assert.False(slime.CanDealContactDamage);
    }

    [Fact]
    public void ADeathRunsFromZeroToOneAndThenIsRemovable()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var slime = NewSlime();
        Assert.False(slime.IsRemovable);
        Assert.Equal(0f, slime.DeathProgress);

        slime.BeginDying();
        slime.Update(slime.DeathSeconds * 0.5f, chunks, null);
        Assert.InRange(slime.DeathProgress, 0.4f, 0.6f);
        Assert.False(slime.IsRemovable);

        slime.Update(slime.DeathSeconds, chunks, null);
        Assert.True(slime.IsRemovable);
    }

    [Fact]
    public void AFreshMobPopsInAndSettlesAtFullScale()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var slime = NewSlime();
        Assert.Equal(0f, slime.SpawnProgress);

        for (var i = 0; i < 240; i++)
            slime.Update(Dt, chunks, null);

        Assert.Equal(1f, slime.SpawnProgress);
        Assert.InRange(slime.HorizontalScale, 0.9f, 1.1f);
        Assert.InRange(slime.VerticalScale, 0.9f, 1.1f);
    }

    [Fact]
    public void ASlimeCrouchesBeforeItLeavesTheGround()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var slime = NewSlime();
        var player = new Vector3(8.5f, 1.62f, 2.5f);
        var crouched = false;
        var wasWindingUpWhenLaunched = false;

        for (var i = 0; i < 600; i++)
        {
            var windingUp = slime.IsWindingUp;
            slime.Update(Dt, chunks, player);
            if (windingUp) crouched |= slime.VerticalScale < 0.95f;
            if (slime.IsAirborne)
            {
                wasWindingUpWhenLaunched = windingUp;
                break;
            }
        }

        Assert.True(wasWindingUpWhenLaunched);
        Assert.True(crouched);
    }

    [Fact]
    public void ALandingSquashesAndSpringsBack()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        // Dropped from height with nobody to chase: lands once and rings out.
        var slime = new Slime(EntityRegistry.Require("slime"), new Vector3(2.5f, 5f, 2.5f));
        var lowest = float.MaxValue;

        for (var i = 0; i < 90; i++)
        {
            slime.Update(Dt, chunks, null);
            if (slime.IsGrounded) lowest = MathF.Min(lowest, slime.VerticalScale);
        }

        Assert.True(lowest < 0.9f);

        for (var i = 0; i < 360; i++)
            slime.Update(Dt, chunks, null);

        Assert.InRange(slime.VerticalScale, 0.93f, 1.07f);
    }

    [Fact]
    public void AGoblinTurnsOverSeveralFramesInsteadOfSnapping()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var goblin = new Goblin(EntityRegistry.Require("goblin"), new Vector3(2.5f, 1f + Goblin.Height * 0.5f, 2.5f), 0);
        var first = new PlayerTarget(new Vector3(2.5f, 1.62f, -20f));
        goblin.Update(Dt, chunks, first);
        var facingFirst = goblin.Facing;

        var behind = new PlayerTarget(new Vector3(2.5f, 1.62f, 30f));
        goblin.Update(Dt, chunks, behind);

        // The opposite side is half a turn away; one frame covers part of it, not all of it.
        Assert.InRange(MathF.Abs(goblin.Facing - facingFirst), 0.01f, MathF.PI - 0.3f);

        for (var i = 0; i < 120; i++) goblin.Update(Dt, chunks, behind);
        Assert.InRange(MathF.Abs(MathF.Cos(goblin.Facing) - -1f), 0f, 0.05f);
    }

    [Fact]
    public void AHitFlinchesOverTheRunningActionWithoutCancelingIt()
    {
        var goblin = new Goblin(EntityRegistry.Require("goblin"), new Vector3(2.5f, 1f + Goblin.Height * 0.5f, 2.5f), 3);
        var animator = goblin.Animation;
        // Let the spawn clip end, then start a throw.
        for (var i = 0; i < 60; i++) animator.Update(Dt, 0f);
        Assert.True(animator.Play(Goblin.ThrowClip));

        goblin.TakeDamage(1);

        Assert.True(animator.IsPlaying(Goblin.ThrowClip));
        Assert.True(animator.IsOverlayPlaying);

        // The overlay is authored to return to rest, so it ends on its own.
        for (var i = 0; i < 60; i++) animator.Update(Dt, 0f);
        Assert.False(animator.IsOverlayPlaying);
    }

    [Fact]
    public void AnOverlayRotatesTheBonesItKeysAndLeavesTheRest()
    {
        var goblin = new Goblin(EntityRegistry.Require("goblin"), new Vector3(2.5f, 1f + Goblin.Height * 0.5f, 2.5f), 0);
        var animator = goblin.Animation;
        for (var i = 0; i < 60; i++) animator.Update(Dt, 0f);
        var before = animator.LocalTransform("LegL").Rotation;

        animator.PlayOverlay(Goblin.HurtClip);
        for (var i = 0; i < 4; i++) animator.Update(Dt, 0f);

        Assert.Equal(before, animator.LocalTransform("LegL").Rotation);
        Assert.NotEqual(Quaternion.Identity, animator.LocalTransform("Torso").Rotation);
    }

    private sealed class PlayerTarget(Vector3 eye) : IMobTarget
    {
        public Vector3 Eye { get; } = eye;
        public bool IsImmune => true;
        public bool TakeHit(int damage, HitKind kind, Vector3 away, float speed, float lift, string? attacker = null) => true;
    }
}
