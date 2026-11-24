using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Guarding;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>
/// A mob's guard is readable and beatable: it never rises without a reaction delay or mid-swing, turns only a frontal
/// melee blow (a flank, a back, a projectile land), lowers after a block or a hold and then stays open for its cooldown,
/// breaks and staggers under a heavy blow, and may answer a block with a counter. The warrior carries one, the archer
/// does not, and its state reaches a client's mirror.
/// </summary>
public sealed class MobGuardTests
{
    public MobGuardTests() => TestContent.EnsureLoaded();

    private static readonly GuardTuning Tuning = MobConfig.SkeletonGuard;
    private const float Dt = 1f / 60f;

    // The mob stands at the origin facing -Z; a blow from in front comes from -Z
    private static readonly Vector3 Forward = -Vector3.UnitZ;
    private static readonly Vector3 Front = new(0f, 1f, -2f);
    private static readonly Vector3 Side = new(2f, 1f, 0f);
    private static readonly Vector3 Behind = new(0f, 1f, 2f);

    private static float Always() => 0f;
    private static float Never() => 0.999f;

    // A guard brought up by a threat it always answers, ticked until it is up; returns the seconds that took
    private static float RaiseUp(MobGuard guard)
    {
        var elapsed = 0f;
        while (!guard.IsUp && elapsed < 5f)
        {
            guard.Update(Dt, threatened: true, busy: false, champion: false, Always);
            elapsed += Dt;
        }
        Assert.True(guard.IsUp);
        return elapsed;
    }

    [Fact]
    public void AGuardComesUpOnlyAfterAVisibleReaction() =>
        Assert.True(RaiseUp(new MobGuard(Tuning)) >= Tuning.ReactionMinSeconds);

    [Fact]
    public void AGuardNeverRisesMidSwingOrWithoutAThreat()
    {
        var guard = new MobGuard(Tuning);
        for (var t = 0f; t < 3f; t += Dt)
        {
            guard.Update(Dt, threatened: true, busy: true, champion: false, Always);
            Assert.False(guard.IsUp);
        }
        for (var t = 0f; t < 3f; t += Dt)
        {
            guard.Update(Dt, threatened: false, busy: false, champion: false, Always);
            Assert.False(guard.IsUp);
        }
    }

    [Fact]
    public void AnUpGuardTurnsOnlyAFrontalMeleeBlow()
    {
        foreach (var (from, blow) in new[] { (Side, MobBlow.Melee), (Behind, MobBlow.Melee), (Front, MobBlow.Ranged) })
        {
            var guard = new MobGuard(Tuning);
            RaiseUp(guard);
            Assert.Equal(GuardOutcome.None, guard.Receive(blow, Vector3.Zero, Forward, from, Never));
            Assert.True(guard.IsUp);
        }
        var blocking = new MobGuard(Tuning);
        RaiseUp(blocking);
        Assert.Equal(GuardOutcome.Blocked, blocking.Receive(MobBlow.Melee, Vector3.Zero, Forward, Front, Never));
    }

    [Fact]
    public void ABlockLowersTheGuardAndLeavesItOpenForItsCooldown()
    {
        var guard = new MobGuard(Tuning);
        RaiseUp(guard);
        guard.Receive(MobBlow.Melee, Vector3.Zero, Forward, Front, Never);
        Assert.False(guard.IsUp);
        Assert.Equal(GuardOutcome.None, guard.Receive(MobBlow.Melee, Vector3.Zero, Forward, Front, Never));
        for (var t = 0f; t < Tuning.CooldownSeconds - Dt; t += Dt)
        {
            guard.Update(Dt, threatened: true, busy: false, champion: false, Always);
            Assert.False(guard.IsUp);
        }
    }

    [Fact]
    public void AHeldGuardComesDownByItselfAndOpensAWindow()
    {
        var guard = new MobGuard(Tuning);
        RaiseUp(guard);
        var held = 0f;
        while (guard.IsUp && held < 10f)
        {
            guard.Update(Dt, threatened: true, busy: false, champion: false, Always);
            held += Dt;
        }
        Assert.False(guard.IsUp);
        Assert.True(held <= Tuning.HoldSeconds + 2 * Dt);
        Assert.Equal(MobGuardState.Cooldown, guard.State);
    }

    [Fact]
    public void AHeavyBlowBreaksTheGuardAndStaggers()
    {
        var guard = new MobGuard(Tuning);
        RaiseUp(guard);
        Assert.Equal(GuardOutcome.Broken, guard.Receive(MobBlow.Heavy, Vector3.Zero, Forward, Front, Never));
        Assert.True(guard.IsStaggered);
        Assert.False(guard.TakeCounter());
        for (var t = 0f; t < Tuning.StaggerSeconds + Dt; t += Dt)
            guard.Update(Dt, threatened: true, busy: false, champion: false, Always);
        Assert.False(guard.IsStaggered);
        Assert.False(guard.IsUp);
    }

    [Fact]
    public void ABlockMayBeAnsweredByACounterTakenOnce()
    {
        var guard = new MobGuard(Tuning);
        RaiseUp(guard);
        guard.Receive(MobBlow.Melee, Vector3.Zero, Forward, Front, Always);
        Assert.True(guard.TakeCounter());
        Assert.False(guard.TakeCounter());

        var calm = new MobGuard(Tuning);
        RaiseUp(calm);
        calm.Receive(MobBlow.Melee, Vector3.Zero, Forward, Front, Never);
        Assert.False(calm.TakeCounter());
    }

    [Fact]
    public void AChampionRaisesItsGuardMoreReadily()
    {
        // A roll just past the ordinary chance raises a champion's guard but not an ordinary mob's
        var roll = Tuning.RaiseChance + Tuning.ChampionRaiseBonus * 0.5f;
        var ordinary = new MobGuard(Tuning);
        var champion = new MobGuard(Tuning);
        for (var t = 0f; t < 2f; t += Dt)
        {
            ordinary.Update(Dt, true, false, champion: false, () => roll);
            champion.Update(Dt, true, false, champion: true, () => roll);
        }
        Assert.Equal(MobGuardState.Down, ordinary.State);
        Assert.NotEqual(MobGuardState.Down, champion.State);
    }

    [Fact]
    public void TheWarriorCarriesAGuardAndTheArcherDoesNotAndItsStateReachesTheWire()
    {
        var warrior = new Skeleton(EntityRegistry.Require(Skeleton.WarriorEntityName), Vector3.Zero, spawnIn: false,
            SkeletonRole.Warrior);
        var archer = new Skeleton(EntityRegistry.Require(Skeleton.EntityName), Vector3.Zero, spawnIn: false);
        Assert.NotNull(warrior.Guard);
        Assert.Null(archer.Guard);

        using var writer = new PacketWriter(NetMessage.EntityList);
        var sent = new NetEntity(NetEntityKind.Skeleton, 3, Vector3.One, 0f, 20, 0, 0, Vector3.Zero, Guard: 2);
        NetEntityCodec.Write(writer, sent);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.EntityList, reader.Message);
        Assert.Equal(sent.Guard, NetEntityCodec.Read(reader).Guard);
    }
    [Fact]
    public void TheGolemLikeBrutesAndTheWarriorGuardAndAnUnknownOrClipLessGuardIsRefused()
    {
        foreach (var kind in new[] { Skeleton.WarriorEntityName, "hellbrute", "cloudgolem", "magmaborn", "cinder_knight", Goblin.ChieftainEntityName })
            Assert.NotNull(EntityRegistry.Require(kind).Guard);
        Assert.Null(EntityRegistry.Require(Skeleton.EntityName).Guard);

        var clipless = EntityRegistry.ByName.Values.First(type => !type.Model.Animations.Exists(clip => clip.Name == RiggedMob.GuardClip)).Model;
        Assert.Throws<InvalidOperationException>(() => VoxelEngine.Content.EntityLoader.ParseGuard("no_such_guard", "test",
            EntityRegistry.Require("hellbrute").Model));
        // A model without the guard clips cannot guard
        Assert.Throws<InvalidOperationException>(() => VoxelEngine.Content.EntityLoader.ParseGuard("arms", "test", clipless));
        Assert.Null(VoxelEngine.Content.EntityLoader.ParseGuard(null, "test", clipless));
    }
}
