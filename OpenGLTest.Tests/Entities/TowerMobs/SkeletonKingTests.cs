using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.TowerMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.TowerMobs;

/// <summary>
/// The Skeleton King's own rules, driven headless: its shipped model satisfies its contract, it is an undead boss
/// whose boss bar replaces the floating healthbar, the replicated attack count names its three clips by remainder,
/// its leash turns it home only past the radius and puts back a king that fell off the roof, its shockwave reaches
/// only nearby feet, its volley fans symmetrically at one speed, and a target in reach is slammed once per swing.
/// </summary>
public sealed class SkeletonKingTests
{
    public SkeletonKingTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static EntityType Type => EntityRegistry.Require(SkeletonKing.EntityName);

    private static readonly Vector3 HomeFeet = new(8.5f, 1f, 8.5f);

    private static SkeletonKingHome Home => new((3, 4), HomeFeet, 6f);

    private static Vector3 CenterAt(Vector3 feet) => feet + new Vector3(0f, MobConfig.SkeletonKingHeight * 0.5f, 0f);

    [Fact]
    public void ShippedModelSatisfiesItsContract()
    {
        SkeletonKing.ValidateContent(Type);
        foreach (var child in new[] { "Head", "ArmL", "ArmR" })
            Assert.Equal("Torso", Type.Model.Parts[child].Parent);
    }

    [Fact]
    public void TheKingIsAnUndeadBossWithABossBarInsteadOfAHealthbar()
    {
        var king = new SkeletonKing(Type, CenterAt(HomeFeet), Home, spawnIn: false);
        Assert.True(king.IsBoss);
        Assert.True(king.IsUndead);
        Assert.False(king.ShowsHealthbar);
        Assert.True(float.IsFinite(king.BossBarRange), "an arena boss's bar should not show from anywhere");
        Assert.Equal(king.MaxHealth, king.Health);
        Assert.Equal(Home, king.Home);
    }

    [Fact]
    public void TheAttackCountNamesEveryVariantsClipByRemainder()
    {
        var king = new SkeletonKing(Type, CenterAt(HomeFeet), Home, spawnIn: false);
        const int variants = 9;
        for (var round = 0; round < 3; round++)
        {
            Assert.Equal(SkeletonKing.SlamClip, king.AttackClipFor(round * variants + SkeletonKing.SlamVariant));
            Assert.Equal(SkeletonKing.VolleyClip, king.AttackClipFor(round * variants + SkeletonKing.VolleyVariant));
            Assert.Equal(SkeletonKing.SummonClip, king.AttackClipFor(round * variants + SkeletonKing.SummonVariant));
            // The block rise has its own clip; the rain, the cage and the roar call on the invoke clip
            Assert.Equal(SkeletonKing.RiseClip, king.AttackClipFor(round * variants + SkeletonKing.EruptionVariant));
            Assert.Equal(SkeletonKing.InvokeClip, king.AttackClipFor(round * variants + SkeletonKing.RainVariant));
            Assert.Equal(SkeletonKing.InvokeClip, king.AttackClipFor(round * variants + SkeletonKing.CageVariant));
            Assert.Equal(SkeletonKing.InvokeClip, king.AttackClipFor(round * variants + SkeletonKing.RoarVariant));
            Assert.Equal(SkeletonKing.ChargeClip, king.AttackClipFor(round * variants + SkeletonKing.ChargeVariant));
            Assert.Equal(SkeletonKing.WhirlClip, king.AttackClipFor(round * variants + SkeletonKing.WhirlVariant));
        }
        Assert.Equal(SkeletonKing.SlamClip, king.AttackClip);
    }

    [Fact]
    public void AWindUpMarksWhereItLandsUntilTheBlowAndARiseMarksOneLinePerPhase()
    {
        // Driven as a client's mirror: the first count only sets it, a moved count starts that variant's attack
        var king = new SkeletonKing(Type, CenterAt(HomeFeet), Home, spawnIn: false);
        king.MirrorAttackCount(SkeletonKing.VolleyVariant);
        // A volley (count moved to the next volley) marks no ground
        king.MirrorAttackCount(SkeletonKing.VolleyVariant + 9);
        Assert.Empty(king.Telegraph);
        Assert.False(king.TryTakeTelegraphStarted());

        king.MirrorAttackCount(SkeletonKing.SlamVariant + 18);
        Assert.NotEmpty(king.Telegraph);
        Assert.True(king.TryTakeTelegraphStarted());
        Assert.False(king.TryTakeTelegraphStarted());
        // The marks stand until the club lands, and are gone once it has
        var landed = false;
        for (var t = 0f; t < 5f && !landed; t += Dt)
        {
            Assert.NotEmpty(king.Telegraph);
            king.AnimateMirror(Dt);
            landed = king.TryTakeSlamLanded(out _);
        }
        Assert.True(landed);
        king.AnimateMirror(Dt);
        Assert.Empty(king.Telegraph);

        for (var phase = 1; phase <= 3; phase++)
        {
            var riser = new SkeletonKing(Type, CenterAt(HomeFeet), Home, spawnIn: false);
            riser.MirrorPhase(phase);
            riser.MirrorAttackCount(0);
            riser.MirrorAttackCount(SkeletonKing.EruptionVariant);
            Assert.Equal(phase * BoneEruption.PointCount, riser.Telegraph.Count);
        }
    }

    [Fact]
    public void ACageLeavesOneGapAndBurstsOnceAfterItsDelay()
    {
        var cage = new BoneCage(Vector3.Zero, seed: 7);
        Assert.Equal(MobConfig.SkeletonKingCagePoints - MobConfig.SkeletonKingCageGapPoints, cage.Points.Length);
        foreach (var point in cage.Points)
            Assert.Equal(MobConfig.SkeletonKingCageRadius, new Vector2(point.X, point.Z).Length(), 3);
        // The same seed marks the same ring (a client's mirror), another may not
        Assert.Equal(cage.Points, new BoneCage(Vector3.Zero, seed: 7).Points);

        var bursts = 0;
        var elapsed = 0f;
        for (var t = 0f; t < MobConfig.SkeletonKingCageDelaySeconds * 2f; t += 1f / 60f)
        {
            if (cage.Tick(1f / 60f)) bursts++;
            if (bursts == 0) elapsed = t;
        }
        Assert.Equal(1, bursts);
        Assert.True(elapsed >= MobConfig.SkeletonKingCageDelaySeconds - 0.05f);
        Assert.True(cage.Done);
    }

    [Fact]
    public void TheLeashTurnsTheKingHomeOnlyPastItsRadius()
    {
        Assert.Equal(Vector3.Zero, SkeletonKing.HomeMove(CenterAt(HomeFeet), Home));
        Assert.Equal(Vector3.Zero,
            SkeletonKing.HomeMove(CenterAt(HomeFeet + new Vector3(Home.LeashRadius * 0.9f, 0f, 0f)), Home));

        var away = SkeletonKing.HomeMove(CenterAt(HomeFeet + new Vector3(Home.LeashRadius * 2f, 0f, 0f)), Home);
        Assert.Equal(1f, away.Length(), 3);
        Assert.Equal(0f, away.Y);
        Assert.True(away.X < 0f, "the home move points away from home");
    }

    [Fact]
    public void EnforceLeashPutsBackAKingThatFellOrWasKnockedFar()
    {
        var home = new SkeletonKing(Type, CenterAt(HomeFeet), Home, spawnIn: false);
        Assert.False(home.EnforceLeash());
        Assert.Equal(CenterAt(HomeFeet), home.Position);

        var fallen = new SkeletonKing(Type,
            CenterAt(HomeFeet - new Vector3(0f, MobConfig.SkeletonKingLeashDropBlocks * 2f, 0f)), Home, spawnIn: false);
        Assert.True(fallen.EnforceLeash());
        Assert.Equal(CenterAt(HomeFeet), fallen.Position);
        Assert.Equal(Vector3.Zero, fallen.Velocity);

        var knocked = new SkeletonKing(Type,
            CenterAt(HomeFeet + new Vector3(Home.LeashRadius + MobConfig.SkeletonKingLeashMarginBlocks * 2f, 0f, 0f)),
            Home, spawnIn: false);
        Assert.True(knocked.EnforceLeash());
        Assert.Equal(CenterAt(HomeFeet), knocked.Position);
    }

    [Fact]
    public void TheBludgeonStrikesOnlyTheConeInFrontAndItsRingSparesTheFar()
    {
        var feet = new Vector3(0f, 10f, 0f);
        var center = feet + new Vector3(0f, MobConfig.SkeletonKingHeight * 0.5f, 0f);
        var forward = -Vector3.UnitZ;
        var reach = MobConfig.SkeletonKingBludgeonReach;
        Assert.True(SkeletonKing.InBludgeon(center, feet, forward, StubTarget.EyeAt(feet + new Vector3(0f, 0f, -reach * 0.5f))));
        // Behind, beside, past its reach or high above, the club misses
        Assert.False(SkeletonKing.InBludgeon(center, feet, forward, StubTarget.EyeAt(feet + new Vector3(0f, 0f, reach * 0.5f))));
        Assert.False(SkeletonKing.InBludgeon(center, feet, forward, StubTarget.EyeAt(feet + new Vector3(reach * 0.5f, 0f, 0.2f))));
        Assert.False(SkeletonKing.InBludgeon(center, feet, forward, StubTarget.EyeAt(feet + new Vector3(0f, 0f, -reach - 1f))));
        Assert.False(SkeletonKing.InBludgeon(center, feet, forward,
            StubTarget.EyeAt(feet + new Vector3(0f, MobConfig.SkeletonKingSlamHeight + 2f, -1f))));

        // The ring past the cone reaches out to its radius and no farther
        var ring = MobConfig.SkeletonKingBludgeonRingRadius;
        Assert.True(SkeletonKing.InRing(feet, StubTarget.EyeAt(feet + new Vector3(ring * 0.9f, 0f, 0f)), ring));
        Assert.False(SkeletonKing.InRing(feet, StubTarget.EyeAt(feet + new Vector3(ring + 1f, 0f, 0f)), ring));
    }

    [Fact]
    public void AVolleyIsLedAtWhereAMovingTargetWillBe()
    {
        var origin = new Vector3(0f, 2f, 0f);
        var chest = new Vector3(10f, 2f, 0f);
        Assert.Equal(chest, SkeletonKing.LeadPoint(origin, chest, Vector3.Zero));
        var led = SkeletonKing.LeadPoint(origin, chest, new Vector3(0f, 0f, 6f));
        Assert.True(led.Z > chest.Z, "a target running +Z is aimed ahead of, not at, its chest");
        Assert.Equal(chest.X, led.X, 3);
    }

    [Fact]
    public void ABurstBoneStraysOnlyAsFarAsItsOffsetsAndKeepsItsScaledSpeed()
    {
        var baseVelocity = new Vector3(18f, 6f, 5f);
        Assert.Equal(baseVelocity.X, GoblinAim.ScatterVelocity(baseVelocity, 0f, 0f, 1f).X, 3);
        Assert.Equal(baseVelocity.Y, GoblinAim.ScatterVelocity(baseVelocity, 0f, 0f, 1f).Y, 3);
        Assert.Equal(baseVelocity.Z, GoblinAim.ScatterVelocity(baseVelocity, 0f, 0f, 1f).Z, 3);

        var baseYaw = MathF.Atan2(baseVelocity.Z, baseVelocity.X);
        var baseElevation = MathF.Atan2(baseVelocity.Y, new Vector2(baseVelocity.X, baseVelocity.Z).Length());
        foreach (var (yaw, pitch, scale) in new[] { (0.2f, 0f, 1f), (-0.15f, 0.08f, 0.9f), (0.05f, -0.07f, 1.1f) })
        {
            var bone = GoblinAim.ScatterVelocity(baseVelocity, yaw, pitch, scale);
            Assert.Equal(baseVelocity.Length() * scale, bone.Length(), 3);
            Assert.Equal(baseYaw + yaw, MathF.Atan2(bone.Z, bone.X), 3);
            Assert.Equal(baseElevation + pitch, MathF.Atan2(bone.Y, new Vector2(bone.X, bone.Z).Length()), 3);
        }

        // The volley band stays inside the aimed throw's level range (a jittered bone may fall short or long: the spray)
        var levelRange = MobConfig.SkeletonKingVolleySpeed * MobConfig.SkeletonKingVolleySpeed / ThrownProjectile.Gravity;
        Assert.True(MobConfig.SkeletonKingVolleyMaxRange < levelRange * 0.9f);
    }

    [Fact]
    public void ABurstLetsItsBonesGoOneAfterAnotherAcrossItsWindowAndNeverSkipsOne()
    {
        var burst = new BoneBurst();
        burst.Start(5, 0.4f);
        Assert.True(burst.TryTake(), "the first bone did not leave at the release");
        Assert.False(burst.TryTake(), "two bones left at once");

        var taken = 1;
        for (var i = 0; i < 4; i++)
        {
            burst.Tick(0.1f + 1e-4f);
            Assert.True(burst.TryTake());
            Assert.False(burst.TryTake());
            taken++;
        }
        Assert.Equal(5, taken);
        Assert.False(burst.Active);

        // One long frame owes every bone that came due, and a stop drops the rest
        burst.Start(4, 0.3f);
        burst.Tick(1f);
        var due = 0;
        while (burst.TryTake()) due++;
        Assert.Equal(4, due);
        burst.Start(4, 0.3f);
        burst.Stop();
        burst.Tick(1f);
        Assert.False(burst.TryTake());
    }

    [Fact]
    public void ATargetInReachIsSlammedOncePerSwing()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var king = new SkeletonKing(Type, CenterAt(HomeFeet), Home, spawnIn: false, roll: () => 1f);
        var target = new StubTarget(StubTarget.EyeAt(HomeFeet + new Vector3(MobConfig.SkeletonKingSlamTriggerReach * 0.5f, 0f, 0f)));

        var swings = 0;
        var impacts = 0;
        var wasSwinging = false;
        for (var i = 0; i < (int)(15f / Dt) && impacts < 2; i++)
        {
            king.Update(Dt, chunks, target);
            var swinging = king.Animation.IsPlaying(SkeletonKing.SlamClip);
            if (swinging && !wasSwinging) swings++;
            wasSwinging = swinging;
            Assert.False(king.TryTakeBurstBone(out _, out _, out _), "volleyed at a target in reach");
            if (!king.TryTakeSlamImpact()) continue;
            impacts++;
            Assert.True(swinging, "the slam landed after its clip had ended");
            Assert.False(king.TryTakeSlamImpact(), "one slam gave two impacts");
        }
        Assert.Equal(2, impacts);
        Assert.Equal(impacts, swings);
    }
}
