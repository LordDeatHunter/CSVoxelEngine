using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Entities.GardenMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.Ents;

/// <summary>
/// The forest ent's rules, fought headless (<see cref="EntFightRig"/>): it is a tree until somebody strikes it, and nothing
/// hurts it before it stands out of the ground; every blow is announced; it answers whoever is near with its arms and feet
/// and whoever keeps away with roots and acorns; it rages under half its health; and once everybody left it is the same
/// tree in the same place again, whole.
/// </summary>
public sealed class EntFightTests
{
    [Fact]
    public void ItSleepsBesideAnybodyUntilItIsStruckAndIsNoBossBeforeItStandsOutOfTheGround()
    {
        var rig = new EntFightRig(1, EntFightRig.FighterAt(1.5f, 0f));
        var (at, facing) = (rig.Ent.Position, rig.Ent.Facing);
        rig.Run(5f);
        Assert.True(rig.Ent.Dormant);
        Assert.True(rig.Ent.IsConcealed);
        Assert.False(rig.Ent.IsBoss);
        Assert.Equal(at, rig.Ent.Position);
        Assert.Equal(facing, rig.Ent.Facing);

        Assert.Equal(0, rig.Strike(100, EntFightRig.Home + new Vector3(2f, 1f, 0f)));
        rig.Tick();
        Assert.False(rig.Ent.Dormant);
        Assert.False(rig.Ent.IsConcealed);
        Assert.False(rig.Ent.IsBoss);
        // Still on its way out: nothing counts yet
        Assert.Equal(0, rig.Strike(100, EntFightRig.Home + new Vector3(2f, 1f, 0f)));

        Assert.True(rig.RunUntil(() => rig.Ent.IsBoss, 10f));
        Assert.True(rig.Strike(10, EntFightRig.Home + new Vector3(2f, 1f, 0f)) > 0);
    }

    [Fact]
    public void WhateverWouldHurtItInItsSleepWakesItUnhurt()
    {
        var rig = new EntFightRig(2, EntFightRig.FighterAt(6f, 0f));
        // A fire's tick has no striker
        rig.Ent.TakeDamage(5);
        rig.Tick();
        Assert.False(rig.Ent.Dormant);
        Assert.Equal(rig.Ent.MaxHealth, rig.Ent.Health);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ItFightsAPlayerNoHitCanHurtButOnlyHarmsOneThatCanBeHurt(bool immune)
    {
        var fighter = EntFightRig.FighterAt(4f, 0f);
        var rig = new EntFightRig(4, fighter);
        rig.Wake();
        fighter.IsFlying = immune;
        var (struck, billed) = (false, 0);
        rig.Run(20f, () =>
        {
            struck |= rig.Ent.Marks.Count > 0;
            billed += rig.Manager.DamageDealtThisFrame;
        });
        Assert.True(struck, "it never struck");
        Assert.Equal(immune, fighter.HitsTaken == 0);
        Assert.Equal(immune, billed == 0);
    }

    [Fact]
    public void EveryBlowIsAnnouncedAndItsRigHasAPartForEach()
    {
        var rig = new EntFightRig(3, EntFightRig.FighterAt(5f, 0f), EntFightRig.FighterAt(-12f, 3f));
        rig.Wake();
        var seen = new HashSet<int>();
        void Watch()
        {
            foreach (var mark in rig.Ent.Marks)
                if (seen.Add(mark.Id))
                    Assert.True(mark.Left >= GardenBossConfig.MinAnnounceSeconds - EntFightRig.Step - 0.001f,
                        $"a {mark.Kind} strikes {mark.Left:0.00} s after it is first seen");
            var roots = rig.Ent.Marks.Count(m => m.Kind is GardenMarkKind.RootWhip or GardenMarkKind.RootSpoke);
            Assert.True(roots <= Parts(GardenProps.Root), $"{roots} roots at once");
            Assert.True(rig.Ent.Marks.Count(m => m.Kind == GardenMarkKind.Boulder) <= Parts(GardenProps.Boulder));
        }
        int Parts(string prop) => Enumerable.Range(1, 99).TakeWhile(i => rig.Ent.Type.Model.Parts.ContainsKey($"{prop}_{i}")).Count();

        rig.Run(60f, Watch);
        rig.Strike(rig.Ent.Health / 2 + 10, rig.Ent.Position + rig.Ent.Heading);
        rig.Run(60f, Watch);
        Assert.True(rig.Ent.Raging);
        Assert.True(seen.Count > 20);
    }

    [Fact]
    public void SomebodyNearGetsItsArmsAndFeetAndSomebodyWhoKeepsAwayItsRootsAndAcorns()
    {
        // The near one walks along at its side
        var near = EntFightRig.FighterAt(3f, 0f);
        var close = MovesSeen(new EntFightRig(4, near), 60f, ent =>
            near.Eye = StubTarget.EyeAt(ent.Feet + ent.Heading * 3f));
        Assert.Superset(new HashSet<EntMove> { EntMove.Slam, EntMove.Sweep, EntMove.Stomp }, close);

        var runner = EntFightRig.FighterAt(12f, 0f);
        var away = MovesSeen(new EntFightRig(5, runner), 60f, ent =>
            runner.Eye = StubTarget.EyeAt(ent.Feet + ent.Heading * 9f));
        Assert.Superset(new HashSet<EntMove> { EntMove.Grasp, EntMove.Shake }, away);
        Assert.DoesNotContain(EntMove.Slam, away);
        Assert.DoesNotContain(EntMove.Sweep, away);
    }

    private static HashSet<EntMove> MovesSeen(EntFightRig rig, float seconds, Action<ForestEnt> eachTick)
    {
        rig.Wake();
        var moves = new HashSet<EntMove>();
        var count = rig.Ent.AttackCount;
        rig.Run(seconds, () =>
        {
            eachTick(rig.Ent);
            if (rig.Ent.AttackCount == count) return;
            count = rig.Ent.AttackCount;
            moves.Add(rig.Ent.Move);
        });
        return moves;
    }

    [Fact]
    public void OnlyItsSwungArmStopsAtAShieldAndWhoeverStandsClearOfAMarkIsNotHurt()
    {
        var shield = EntFightRig.FighterAt(3f, 0f);
        shield.Blocks = HitKind.Heavy;
        var rig = new EntFightRig(6, shield);
        rig.Wake();
        rig.Run(60f, () => shield.Eye = StubTarget.EyeAt(rig.Ent.Feet + rig.Ent.Heading * 3f));
        Assert.True(shield.Blocked > 0);
        Assert.True(shield.DamageTaken > 0);

        // One who steps off every mark that is about to strike takes nothing
        var nimble = EntFightRig.FighterAt(10f, 0f);
        var other = new EntFightRig(7, nimble);
        other.Wake();
        other.Run(40f, () =>
        {
            for (var turn = 0; turn < 64 && other.Ent.Marks.Any(m => m.Covers(nimble.Eye)); turn++)
            {
                var (sin, cos) = MathF.SinCos(turn * 0.7f);
                nimble.Eye = StubTarget.EyeAt(other.Ent.Feet + new Vector3(cos, 0f, sin) * (8f + turn * 0.1f));
            }
        });
        Assert.Equal(0, nimble.DamageTaken);
    }

    [Fact]
    public void UnderHalfItsHealthItRages()
    {
        var rig = new EntFightRig(8, EntFightRig.FighterAt(6f, 0f));
        rig.Wake();
        var side = EntFightRig.Home + new Vector3(4f, 1f, 0f);
        rig.Strike(rig.Ent.MaxHealth / 2 - 20, side);
        rig.Run(8f);
        Assert.False(rig.Ent.Raging);
        rig.Strike(40, side);
        Assert.True(rig.RunUntil(() => rig.Ent.Raging, 10f));
    }

    [Fact]
    public void ABlowFromFartherOffThanItCanAnswerToCountsForNothing()
    {
        var rig = new EntFightRig(9, EntFightRig.FighterAt(6f, 0f));
        rig.Wake();
        Assert.Equal(0, rig.Strike(100, EntFightRig.Home + new Vector3(ForestEntConfig.FightRadius + 5f, 1f, 0f)));
    }

    [Fact]
    public void OnceEverybodyLeftItIsTheSameTreeInTheSamePlaceWholeAndCanBeWokenAgain()
    {
        var far = EntFightRig.FighterAt(14f, 4f);
        var rig = new EntFightRig(10, far);
        var (at, facing) = (rig.Ent.Position, rig.Ent.Facing);
        rig.Wake();
        Assert.True(rig.RunUntil(() => Vector3.Distance(rig.Ent.Position, at) > 4f, 60f), "it never followed anybody");
        rig.Strike(rig.Ent.MaxHealth * 3 / 4, rig.Ent.Position);
        Assert.True(rig.RunUntil(() => rig.Ent.Raging, 10f));

        rig.Fighters.Clear();
        Assert.True(rig.RunUntil(() => rig.Ent.Dormant, ForestEntConfig.ResetSeconds + ForestEntConfig.ReturnSeconds + 20f));
        Assert.Equal(at, rig.Ent.Position);
        Assert.Equal(facing, rig.Ent.Facing);
        Assert.Equal(rig.Ent.MaxHealth, rig.Ent.Health);
        Assert.False(rig.Ent.Raging);
        Assert.Empty(rig.Ent.Marks);

        rig.Fighters.Add(far);
        rig.Wake();
    }

    [Fact]
    public void ItIsAnOakWithOnlyItsTellsShowingAsleepAndItsCrownGoesAsItWakesAndComesBackAsItSettles()
    {
        var rig = new EntFightRig(12, EntFightRig.FighterAt(5f, 0f));
        var ent = rig.Ent;
        string[] Shown() => ent.Type.Model.Parts.Keys.Where(ent.ShowsPart).ToArray();
        rig.Run(1f);
        Assert.True(ent.StandsAsOak);
        Assert.Equal(1f, ent.CrownShare);
        var tells = Shown();
        Assert.NotEmpty(tells);
        Assert.DoesNotContain("Body", tells);
        Assert.DoesNotContain(tells, part => ent.Type.Foliage!.Parts.Contains(part));

        rig.Strike(1, EntFightRig.Home + new Vector3(2f, 1f, 0f));
        var last = 1f;
        Assert.True(rig.RunUntil(() => ent.IsBoss, 10f, () =>
        {
            Assert.False(ent.StandsAsOak);
            Assert.InRange(ent.CrownShare, 0f, last);
            last = ent.CrownShare;
        }));
        Assert.Equal(0f, ent.CrownShare);
        Assert.Equal(ent.Type.Model.Parts.Count, Shown().Length);

        rig.Fighters.Clear();
        last = 0f;
        Assert.True(rig.RunUntil(() => ent.Dormant, ForestEntConfig.ResetSeconds + ForestEntConfig.ReturnSeconds + 20f, () =>
        {
            Assert.InRange(ent.CrownShare, last, 1f);
            last = ent.CrownShare;
        }));
        Assert.Equal(1f, ent.CrownShare);
        Assert.Equal(tells, Shown());
    }

    [Fact]
    public void ItNeverFollowsAnybodyPastItsLeash()
    {
        var runner = EntFightRig.FighterAt(ForestEntConfig.FightRadius - 1f, 0f);
        var rig = new EntFightRig(11, runner);
        rig.Wake();
        rig.Run(60f, () => Assert.True(
            Vector2.Distance(rig.Ent.Ground, new Vector2(EntFightRig.Home.X, EntFightRig.Home.Z)) <= ForestEntConfig.LeashRadius + 1f));
    }
}
