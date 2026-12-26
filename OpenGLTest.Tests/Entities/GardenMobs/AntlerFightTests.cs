using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>
/// The Antlered One's rules, fought headless (<see cref="GardenFightRig"/>): what a blow does goes by the side it comes from;
/// a charge keeps to its marked lane, and one that ends at a pillar sticks it there while the hall shakes; it kicks
/// whoever camps behind it; it leaps at anybody, comes down exactly on the disc it marked as it sprang and shakes the hall
/// there; and it calls room mobs in batches all through the fight, never past their cap.
/// </summary>
public sealed class AntlerFightTests
{
    private static (GardenFightRig Rig, AntleredOne Stag) Fight(int seed, GardenPillar[] pillars, params StubTarget[] fighters)
    {
        var rig = new GardenFightRig(AntleredOne.EntityName, seed, pillars, fighters);
        return (rig, (AntleredOne)rig.Boss);
    }

    // Two fighters at opposite ends of the hall, each with a pillar right behind them: whichever it charges, it has the
    // room to and ends at stone
    private static (GardenFightRig Rig, AntleredOne Stag) FightBetweenPillars(int seed) =>
        Fight(seed, [GardenFightRig.PillarAt(0f, 15f), GardenFightRig.PillarAt(0f, -15f)],
            GardenFightRig.FighterAt(0f, 11.5f), GardenFightRig.FighterAt(0f, -11.5f));

    [Fact]
    public void ABlowIsWorthMostFromBehindLessFromTheSideAndLeastFromTheFront()
    {
        var (rig, stag) = Fight(1, [], GardenFightRig.FighterAt(8f, 0f));
        Assert.True(rig.RunUntil(() => !stag.Dormant, 5f));
        var side = new Vector3(stag.Heading.Z, 0f, -stag.Heading.X);

        var front = rig.Strike(200, stag.Position + stag.Heading * 3f);
        var left = rig.Strike(200, stag.Position + side * 3f);
        var right = rig.Strike(200, stag.Position - side * 3f);
        var back = rig.Strike(200, stag.Position - stag.Heading * 3f);

        Assert.True(front > 0);
        Assert.True(front < left);
        Assert.Equal(left, right);
        Assert.True(left < back);
        // Even the weakest blow at its front does something
        Assert.True(rig.Strike(1, stag.Position + stag.Heading * 3f) > 0);
    }

    [Fact]
    public void OnlyABlowOnItsBackIsShownAsOne()
    {
        var (rig, stag) = Fight(2, [], GardenFightRig.FighterAt(8f, 0f));
        Assert.True(rig.RunUntil(() => !stag.Dormant, 5f));
        while (stag.TryTakeCue(out _)) { }

        rig.Strike(50, stag.Position + stag.Heading * 3f);
        Assert.False(stag.TryTakeCue(out _));
        rig.Strike(50, stag.Position - stag.Heading * 3f);
        Assert.True(stag.TryTakeCue(out var cue));
        Assert.Equal(GardenBossCue.BackHit, cue);
    }

    [Fact]
    public void AChargeThatEndsAtAPillarSticksItThereAndShakesTheHall()
    {
        var (rig, stag) = FightBetweenPillars(3);
        Assert.True(rig.RunUntil(() => stag.Stuck, 60f), "it never ran into the pillar");
        Assert.Contains(stag.Marks, mark => mark.Kind == GardenMarkKind.Shockwave);
        Assert.Contains(stag.Marks, mark => mark.Kind == GardenMarkKind.Boulder);
        Assert.DoesNotContain(stag.Marks, mark => mark.Kind == GardenMarkKind.Charge);

        // It stands where it hit, facing the stone, until it works itself free
        var (at, heading) = (stag.Position, stag.Heading);
        Assert.True(rig.RunUntil(() => !stag.Stuck, 30f, () =>
        {
            if (!stag.Stuck) return;
            Assert.Equal(at, stag.Position);
            Assert.Equal(heading, stag.Heading);
        }), "it never came free");
    }

    [Fact]
    public void AChargeNeverLeavesItsMarkedLane()
    {
        var (rig, stag) = FightBetweenPillars(4);
        var ran = 0;
        GardenMark? lane = null;
        rig.Run(40f, () =>
        {
            foreach (var mark in stag.Marks)
                if (mark.Kind == GardenMarkKind.Charge) lane = mark;
            if (!stag.Charging) return;
            Assert.NotNull(lane);
            Assert.True(lane!.Value.Covers(stag.Position), $"at {stag.Position}, off the lane from {lane!.Value.Origin}");
            ran++;
        });
        Assert.True(ran > 0);
    }

    [Fact]
    public void WhoeverStaysBehindItIsKicked()
    {
        var camper = GardenFightRig.FighterAt(8f, 0f);
        var (rig, stag) = Fight(5, [], camper);
        var kicked = false;
        rig.RunUntil(() => kicked, 40f, () =>
        {
            camper.Eye = StubTarget.EyeAt(stag.Feet - stag.Heading * 3f);
            kicked |= stag.Marks.Any(mark => mark.Kind == GardenMarkKind.HindKick && mark.Covers(camper.Eye));
        });
        Assert.True(kicked);
    }

    [Fact]
    public void ALeapComesDownOnTheDiscMarkedAsItSpringsClearOfPillarsAndCeilingAndShakesTheHallThere()
    {
        var (rig, stag) = Fight(41, [GardenFightRig.PillarAt(5f, 5f), GardenFightRig.PillarAt(-6f, -4f)],
            GardenFightRig.FighterAt(14f, 2f), GardenFightRig.FighterAt(-10f, 12f));
        Assert.True(rig.RunUntil(() => stag.Landing != null, 90f), "it never leapt");
        var disc = stag.Landing!.Value;
        Assert.Contains(rig.Fighters, fighter => disc.Covers(fighter.Eye));
        var wave = Assert.Single(stag.Marks, mark => mark.Kind == GardenMarkKind.Shockwave);
        Assert.Equal(disc.Origin, wave.Origin);
        Assert.Equal(disc.Left, wave.Left - wave.Run, 0.001f);
        Assert.Contains(stag.Marks, mark => mark.Kind == GardenMarkKind.Boulder);

        var highest = 0f;
        Assert.True(rig.RunUntil(() => stag.Landing == null, 5f, () =>
        {
            if (stag.Landing is not { } still) return;
            Assert.Equal(disc.Origin, still.Origin);
            var height = stag.Feet.Y - rig.Arena.Floor.Y;
            highest = float.Max(highest, height);
            Assert.InRange(height, -0.01f, rig.Arena.Height - GardenBossConfig.LeapHeadroom);
            Assert.True(rig.Arena.IsOpen(stag.Ground, GardenBossConfig.LeapRoom - 0.05f), "it went through stone");
        }));
        Assert.True(highest > GardenBossConfig.LeapLeastHeight, $"it rose {highest} blocks");
        Assert.True(Vector3.Distance(disc.Origin, stag.Feet) < 0.001f, $"it landed at {stag.Feet}, not at {disc.Origin}");
        wave = stag.Marks.Single(mark => mark.Kind == GardenMarkKind.Shockwave);
        Assert.True(wave.Left - wave.Run < GardenFightRig.Step, "the wave did not start as it landed");
    }

    [Fact]
    public void ItLeapsAtEverybodyCalmAndEnragedButNeverTwiceInARow()
    {
        foreach (var enraged in new[] { false, true })
        {
            var (rig, stag) = Fight(42, [], GardenFightRig.FighterAt(0f, 14f), GardenFightRig.FighterAt(-12f, -6f));
            Assert.True(rig.RunUntil(() => !stag.Dormant, 5f));
            if (enraged) stag.TakeDamage((int)(stag.MaxHealth * (1f - GardenBossConfig.EnrageShare)) + 1);
            var moves = new List<AntlerMove>();
            var seen = stag.AttackCount;
            var prey = new HashSet<int>();
            rig.Run(500f, () =>
            {
                if (stag.Landing is { } disc) prey.UnionWith(Enumerable.Range(0, 2).Where(i => disc.Covers(rig.Fighters[i].Eye)));
                if (stag.AttackCount == seen) return;
                seen = stag.AttackCount;
                moves.Add(stag.Move);
            });
            Assert.Equal(enraged, stag.Raging);
            Assert.Equal(2, prey.Count);
            for (var i = 1; i < moves.Count; i++)
                Assert.False(moves[i] == AntlerMove.Leap && moves[i - 1] == AntlerMove.Leap, "it leapt twice in a row");
            Assert.True(moves.Count(move => move == AntlerMove.Leap) * 2 < moves.Count, "it does little else");
        }
    }

    [Fact]
    public void OneThatDiesInTheAirComesDown()
    {
        var (rig, stag) = Fight(43, [], GardenFightRig.FighterAt(0f, 14f));
        Assert.True(rig.RunUntil(() => stag.Feet.Y > rig.Arena.Floor.Y + 2f, 90f), "it never leapt");
        stag.TakeDamage(stag.MaxHealth);
        Assert.True(rig.RunUntil(() => stag.Feet.Y <= rig.Arena.Floor.Y + 0.001f, stag.DeathSeconds * 0.5f), "it hangs in the air");
        Assert.Empty(stag.Marks);
    }

    [Fact]
    public void ItKeepsCallingMixedBatchesOverTheHallWhileOlderOnesLiveButNeverPastItsCap()
    {
        var (rig, stag) = Fight(6, [GardenFightRig.PillarAt(9f, 9f)], GardenFightRig.FighterAt(0f, -12f));
        var batches = new List<(float At, int Living)>();
        var clock = 0f;
        rig.AnswerCalls(call =>
        {
            Assert.True(rig.Arena.IsOpen(new Vector2(call.Feet.X, call.Feet.Z), 0.5f));
            // A spore comes in low enough to be struck from the floor
            Assert.InRange(call.Feet.Y - rig.Arena.Floor.Y, 0f, 3f);
            if (batches.Count == 0 || clock > batches[^1].At) batches.Add((clock, stag.Adds.Living));
        });
        const float fight = 200f;
        rig.Run(fight, () =>
        {
            clock += GardenFightRig.Step;
            Assert.True(stag.Adds.Living <= GardenBossConfig.BatchCap[0]);
        });

        // Nobody killed a single one: the second batch came in beside the first, and they never dried up
        Assert.True(batches.Count > 2, $"{batches.Count} batches");
        Assert.True(batches[1].Living > 0, "it waited for the first batch to be gone");
        Assert.True(batches[^1].At > fight * 0.6f, $"the last batch came after {batches[^1].At} s");
        Assert.Contains(rig.Called, mob => mob is MossBoar);
        Assert.Contains(rig.Called, mob => mob is DriftSpore);
    }

    [Fact]
    public void KillingABatchAtOnceNeitherHurriesNorStopsTheNext()
    {
        var (rig, stag) = Fight(7, [], GardenFightRig.FighterAt(0f, -12f));
        var batches = new List<float>();
        var clock = 0f;
        rig.AnswerCalls(_ =>
        {
            if (batches.Count == 0 || clock > batches[^1]) batches.Add(clock);
        });
        rig.Run(120f, () =>
        {
            clock += GardenFightRig.Step;
            rig.KillCalled();
        });
        Assert.False(stag.Raging);
        Assert.True(batches.Count > 2, $"{batches.Count} batches");
        // On its clock, but for the attack it finishes first
        for (var i = 1; i < batches.Count; i++)
            Assert.InRange(batches[i] - batches[i - 1], GardenBossConfig.BatchSeconds[0] - 0.2f,
                GardenBossConfig.BatchSeconds[0] + 20f);
    }

    [Fact]
    public void ABatchIsLedByABoarFitsItsRoomAndGrowsWithItsRageAndThePlayers()
    {
        for (var pace = 0; pace < 2; pace++)
        for (var players = 1; players <= GardenBossConfig.MaxScaledPlayers; players++)
        {
            var whole = AntlerFight.BatchOf(pace, players, int.MaxValue);
            Assert.True(whole.Boars > 0 && whole.Spores > 0);
            for (var room = 0; room <= whole.Boars + whole.Spores; room++)
            {
                var (boars, spores) = AntlerFight.BatchOf(pace, players, room);
                Assert.Equal(room, boars + spores);
                Assert.True(boars <= whole.Boars && spores <= whole.Spores);
                if (room > 0) Assert.True(boars > 0);
            }
            var more = AntlerFight.BatchOf(pace, players + 1, int.MaxValue);
            Assert.True(more.Boars + more.Spores > whole.Boars + whole.Spores);
        }
        var (calmBoars, calmSpores) = AntlerFight.BatchOf(0, 1, int.MaxValue);
        var (angryBoars, angrySpores) = AntlerFight.BatchOf(1, 1, int.MaxValue);
        Assert.True(angryBoars + angrySpores > calmBoars + calmSpores);
    }
}
