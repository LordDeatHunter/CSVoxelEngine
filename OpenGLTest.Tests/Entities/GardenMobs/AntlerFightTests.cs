using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>
/// The Antlered One's rules, fought headless (<see cref="GardenFightRig"/>): what a blow does goes by the side it comes from;
/// a charge keeps to its marked lane, and one that ends at a pillar sticks it there while the hall shakes; it kicks
/// whoever camps behind it; and the room mobs it keeps never pass their cap.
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
    public void ItCallsNoMoreRoomMobsThanItKeepsAndOnlyOntoOpenFloor()
    {
        var (rig, _) = Fight(6, [GardenFightRig.PillarAt(9f, 9f)], GardenFightRig.FighterAt(0f, -12f));
        var called = 0;
        rig.Manager.SpawnAdd = (name, feet) =>
        {
            Assert.Equal(AntleredOne.AddName, name);
            Assert.True(rig.Arena.IsOpen(new Vector2(feet.X, feet.Z), 0.5f));
            called++;
            return true;
        };
        rig.Run(120f);
        Assert.Equal(GardenBossConfig.AddsKept, called);
    }

    [Fact]
    public void ADeadRoomMobIsReplacedOnlyAfterAPause()
    {
        var adds = new GardenAdds();
        var living = 0;
        float UntilCalled()
        {
            for (var waited = 0f; waited < 120f; waited += GardenFightRig.Step)
            {
                if (!adds.Tick(GardenFightRig.Step, living)) continue;
                adds.Called(true);
                living++;
                return waited;
            }
            Assert.Fail("none was called");
            return 0f;
        }

        for (var i = 0; i < GardenBossConfig.AddsKept; i++) UntilCalled();
        for (var frame = 0; frame < 2000; frame++) Assert.False(adds.Tick(GardenFightRig.Step, living));
        living--;
        Assert.True(UntilCalled() >= GardenBossConfig.AddPauseSeconds - GardenFightRig.Step * 2f);
    }
}
