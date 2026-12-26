using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>
/// The Old Bloom's rules, fought headless (<see cref="GardenFightRig"/>): nothing hurts it while its petals are closed; open,
/// a blow lands on the one living heart that looks its way and never spills into another; a heart's death covers the rest
/// and starts the next phase, with quicker attacks and one more, longer arm to its sweep; the less health it has left, the
/// more boulders its quake brings down; and it never opens while more than a few of what it let out live, nor waits for
/// them for good.
/// </summary>
public sealed class BloomFightTests
{
    private static (GardenFightRig Rig, OldBloom Bloom) Fight(int seed)
    {
        var rig = new GardenFightRig(OldBloom.EntityName, seed, [], GardenFightRig.FighterAt(8f, 0f));
        return (rig, (OldBloom)rig.Boss);
    }

    private static Vector3 SideOf(OldBloom bloom, int heart) => bloom.Feet + OldBloom.HeartSide(heart) * 5f;

    private static void UntilOpen(GardenFightRig rig, OldBloom bloom) =>
        Assert.True(rig.RunUntil(() => bloom.Open, 90f), "its petals never opened");

    private static int[] Hearts(OldBloom bloom) =>
        Enumerable.Range(0, GardenBossConfig.Hearts).Select(bloom.HeartHealth).ToArray();

    [Fact]
    public void NothingHurtsItFromAnySideUntilItsPetalsAreOpen()
    {
        var (rig, bloom) = Fight(1);
        var tried = 0;
        rig.RunUntil(() => bloom.Open, 90f, () =>
        {
            if (bloom.Open || bloom.Dormant) return;
            for (var heart = 0; heart < GardenBossConfig.Hearts; heart++)
                Assert.Equal(0, rig.Strike(500, SideOf(bloom, heart)));
            // Harm with no direction (a poison's tick) finds no way in either
            bloom.TakeDamage(500);
            Assert.Equal(bloom.MaxHealth, bloom.Health);
            tried++;
        });
        Assert.True(bloom.Open);
        Assert.True(tried > 0);

        // Open, every heart can be reached from its own side
        for (var heart = 0; heart < GardenBossConfig.Hearts; heart++)
        {
            var before = Hearts(bloom);
            Assert.True(rig.Strike(20, SideOf(bloom, heart)) > 0);
            var after = Hearts(bloom);
            for (var other = 0; other < GardenBossConfig.Hearts; other++)
                Assert.Equal(other == heart, after[other] < before[other]);
        }
    }

    [Fact]
    public void ABlowOnItsCoverSwaysOnlyTheLeafItFellOnAndLeavesItStillAgain()
    {
        var (rig, bloom) = Fight(3);
        Assert.True(rig.RunUntil(() => !bloom.Dormant && bloom.IsResting, 20f));
        var skeleton = new RigSkeleton(PlayerRig.FromBbmodel(bloom.Type.Model));
        for (var leaf = 0; leaf < BloomLeaves.Count; leaf++)
        {
            var before = Pose(bloom, skeleton);
            Assert.Equal(0, rig.Strike(500, bloom.Feet + BloomLeaves.SideOf(leaf) * 4f));
            Assert.True(bloom.Leaves.TryTakeStruck(out var struck));
            Assert.Equal(leaf, struck);
            Assert.False(bloom.Leaves.TryTakeStruck(out _));

            // Only the leaf's own clock runs, so whatever differs is the sway
            bloom.Leaves.Tick(0.07f);
            var swaying = Pose(bloom, skeleton);
            for (var other = 0; other < BloomLeaves.Count; other++)
            {
                var part = skeleton.IndexOf(BloomLeaves.Parts[other].Leaf);
                Assert.Equal(other == leaf, before[part] != swaying[part]);
                Assert.Equal(other == leaf, bloom.Leaves.Sways(other));
            }
            bloom.Leaves.Tick(JuiceConfig.GardenLeafWobbleSeconds);
            Assert.Equal(before, Pose(bloom, skeleton));
        }
    }

    [Fact]
    public void OnlyABlowItsCoverStopsSwaysALeaf()
    {
        var (rig, bloom) = Fight(3);
        // One in its sleep does, too
        rig.Strike(10, SideOf(bloom, 0));
        Assert.True(bloom.Leaves.TryTakeStruck(out _));
        UntilOpen(rig, bloom);
        for (var heart = 0; heart < GardenBossConfig.Hearts; heart++) rig.Strike(10, SideOf(bloom, heart));
        Assert.False(bloom.Leaves.TryTakeStruck(out _));
    }

    private static Matrix4x4[] Pose(OldBloom bloom, RigSkeleton skeleton)
    {
        var parts = new Matrix4x4[skeleton.Names.Length];
        bloom.PosePartsAt(skeleton, Matrix4x4.Identity, parts);
        return parts;
    }

    [Fact]
    public void AMissileStopsAtTheClosedPetalsAndOnlyAtALivingHeartOnceTheyAreOpen()
    {
        var (rig, bloom) = Fight(2);
        var overHeart = bloom.Feet + new Vector3(0f, bloom.BodyHeight * 0.9f, 0f);
        Assert.True(bloom.OverlapsBox(overHeart, 0.1f));

        UntilOpen(rig, bloom);
        Assert.False(bloom.OverlapsBox(overHeart, 0.1f));
        for (var heart = 0; heart < GardenBossConfig.Hearts; heart++)
            Assert.True(bloom.OverlapsBox(bloom.HeartPoint(heart), 0.1f));

        rig.Strike(bloom.MaxHealth, SideOf(bloom, 1));
        UntilOpen(rig, bloom);
        Assert.False(bloom.OverlapsBox(bloom.HeartPoint(1), 0.1f));
        Assert.True(bloom.OverlapsBox(bloom.HeartPoint(0), 0.1f));
    }

    [Fact]
    public void ABlowNeverSpillsPastItsHeartWhoseDeathCoversTheOthersAndStartsTheNextPhase()
    {
        var (rig, bloom) = Fight(3);
        UntilOpen(rig, bloom);
        var phase = bloom.Phase;
        var full = Hearts(bloom);

        Assert.Equal(full[0], rig.Strike(bloom.MaxHealth, SideOf(bloom, 0)));
        Assert.Equal(new[] { 0, full[1], full[2] }, Hearts(bloom));
        Assert.False(bloom.IsDead);
        Assert.False(bloom.Open);
        Assert.Equal(phase + 1, bloom.Phase);
        Assert.Equal(0, rig.Strike(500, SideOf(bloom, 1)));

        // A dead heart's side stays shut, open or not
        UntilOpen(rig, bloom);
        Assert.Equal(0, rig.Strike(500, SideOf(bloom, 0)));
        Assert.True(rig.Strike(20, SideOf(bloom, 1)) > 0);
    }

    [Fact]
    public void ItsShareOfHealthIsTheHeartsAndItDiesWithTheLastOne()
    {
        var (rig, bloom) = Fight(4);
        for (var heart = 0; heart < GardenBossConfig.Hearts; heart++)
        {
            Assert.Equal(Hearts(bloom).Sum(), bloom.Health);
            Assert.False(bloom.IsDead);
            UntilOpen(rig, bloom);
            rig.Strike(bloom.MaxHealth, SideOf(bloom, heart));
        }
        Assert.True(bloom.IsDead);
        Assert.All(bloom.BossBarParts, share => Assert.Equal(0f, share));
    }

    [Fact]
    public void TheLessHealthIsLeftTheMoreBouldersFall()
    {
        for (var share = 0.1f; share <= 1f; share += 0.1f)
            Assert.True(BloomFight.BouldersAt(share - 0.1f) >= BloomFight.BouldersAt(share));
        Assert.InRange(BloomFight.BouldersAt(0f), BloomFight.BouldersAt(1f) + 1, GardenBossConfig.BoulderMax);

        var (rig, bloom) = Fight(5);
        var whole = BouldersOfTheNextQuake(rig);
        UntilOpen(rig, bloom);
        rig.Strike(bloom.MaxHealth, SideOf(bloom, 0));
        Assert.True(BouldersOfTheNextQuake(rig) > whole);
    }

    private static int BouldersOfTheNextQuake(GardenFightRig rig)
    {
        // A quake's boulders come with its wave; a dead heart's rocks come without one
        Assert.True(rig.RunUntil(() => rig.Boss.Marks.Any(mark => mark.Kind == GardenMarkKind.Shockwave), 90f), "it never shook the hall");
        return rig.Boss.Marks.Count(mark => mark.Kind == GardenMarkKind.Boulder);
    }

    [Fact]
    public void ADeadHeartBringsRocksDownWaveAfterWaveWhileItRecoversAndAttacksNobody()
    {
        var (rig, bloom) = Fight(31);
        UntilOpen(rig, bloom);
        rig.Strike(bloom.MaxHealth, SideOf(bloom, 0));

        var landings = new Dictionary<int, float>();
        var underFighter = 0;
        var clock = 0f;
        int? attacks = null;
        Assert.True(rig.RunUntil(() => attacks != null && !bloom.Recovering, 20f, () =>
        {
            clock += GardenFightRig.Step;
            if (!bloom.Recovering) return;
            attacks ??= bloom.AttackCount;
            Assert.Equal(attacks, bloom.AttackCount);
            Assert.False(bloom.Open);
            var rocks = bloom.Marks;
            Assert.All(rocks, mark => Assert.Equal(GardenMarkKind.Boulder, mark.Kind));
            Assert.True(rocks.Count <= GardenBossConfig.BoulderMax, "more rocks in the air than the rig has parts for");
            for (var i = 0; i < rocks.Count; i++)
            {
                for (var j = 0; j < i; j++)
                    Assert.True(Vector3.Distance(rocks[i].Origin, rocks[j].Origin) >= GardenBossConfig.BoulderSpacing);
                if (landings.TryAdd(rocks[i].Id, clock + rocks[i].Left) && rocks[i].Covers(rig.Fighters[0].Eye)) underFighter++;
            }
        }), "it never recovered");

        var falls = landings.Values.Order().ToArray();
        Assert.True(falls[^1] >= GardenBossConfig.RockFallSeconds, $"the last rock came down after {falls[^1]} s");
        for (var i = 1; i < falls.Length; i++) Assert.True(falls[i] - falls[i - 1] < 1f, "the rocks paused");
        Assert.InRange(underFighter, 1, falls.Length - 1);
        Assert.True(rig.RunUntil(() => bloom.AttackCount != attacks, 5f), "it never attacked again");
    }

    [Fact]
    public void AHallThatEmptiesWhileTheRocksFallPutsItToSleepWithNoneLeft()
    {
        var (rig, bloom) = Fight(32);
        UntilOpen(rig, bloom);
        rig.Strike(bloom.MaxHealth, SideOf(bloom, 0));
        Assert.True(rig.RunUntil(() => bloom.Marks.Count > 0, 5f));
        rig.Fighters.Clear();
        Assert.True(rig.RunUntil(() => bloom.Dormant, GardenBossConfig.ResetSeconds + 1f));
        Assert.False(bloom.Recovering);
        Assert.Empty(bloom.Marks);
    }

    [Fact]
    public void AThornSeedLeavesThornsWhereItWasMarkedToLandAndTheyWither()
    {
        var (rig, bloom) = Fight(6);
        UntilOpen(rig, bloom);
        // Seeds are what it learns when its first heart dies
        rig.Strike(bloom.MaxHealth, SideOf(bloom, 0));
        Assert.True(rig.RunUntil(() => bloom.Marks.Any(mark => mark.Kind == GardenMarkKind.ThornSeed), 90f));
        var seeds = bloom.Marks.Where(mark => mark.Kind == GardenMarkKind.ThornSeed).Select(mark => mark.Origin).ToArray();
        Assert.True(rig.RunUntil(() => bloom.Marks.Any(mark => mark.Kind == GardenMarkKind.ThornPatch), 10f));
        Assert.All(bloom.Marks.Where(mark => mark.Kind == GardenMarkKind.ThornPatch), patch => Assert.Contains(patch.Origin, seeds));
        var first = bloom.Marks.First(mark => mark.Kind == GardenMarkKind.ThornPatch).Id;
        Assert.True(rig.RunUntil(() => bloom.Marks.All(mark => mark.Id != first), GardenBossConfig.ThornPatchSeconds + 1f));
    }

    [Fact]
    public void OpeningItThrowsOutSporesAllRoundAndRaisesFewerBloomsNearItsStalk()
    {
        var (rig, bloom) = Fight(7);
        var calls = new List<GardenCall>();
        rig.AnswerCalls(calls.Add);
        rig.RunUntil(() => bloom.Open, 90f, () => Assert.True(bloom.Open || calls.Count == 0, "it called some while covered"));
        Assert.True(bloom.Open);

        var spores = calls.Where(call => call.Kind == DriftSpore.EntityName).ToArray();
        var blooms = calls.Where(call => call.Kind == SpitterBloom.EntityName).ToArray();
        Assert.Equal(calls.Count, spores.Length + blooms.Length);
        Assert.InRange(blooms.Length, 1, spores.Length - 1);
        Assert.All(blooms, call =>
        {
            Assert.True(rig.Arena.IsOpen(new Vector2(call.Feet.X, call.Feet.Z), 0.5f));
            Assert.Equal(rig.Arena.Floor.Y, call.Feet.Y);
            Assert.InRange(Vector3.Distance(call.Feet, bloom.Feet), GardenBossConfig.BloomHalfExtent, GardenFightRig.Half * 0.5f);
        });
        // Each flies away from the stalk, and together they fly to every side
        Assert.All(spores, call => Assert.True(Vector3.Dot(call.Launch, call.Feet - bloom.Feet) > 0f));
        var sum = spores.Aggregate(Vector3.Zero, (total, call) => total + call.Launch with { Y = 0f });
        Assert.True(sum.Length() < spores[0].Launch.Length() * 0.1f);
    }

    [Fact]
    public void ItAttacksOnInsteadOfOpeningWhileMoreThanAFewOfWhatItLetOutLive()
    {
        var (rig, bloom) = Fight(8);
        rig.AnswerCalls();
        UntilOpen(rig, bloom);
        Assert.True(rig.RunUntil(() => !bloom.Open, 20f));
        var quakes = 0;
        Assert.True(rig.RunUntil(() => bloom.Adds.Living == 0, GardenBossConfig.AddLifeSeconds + 1f, () =>
        {
            Assert.False(bloom.Open, "it opened with its mobs about");
            quakes += bloom.Marks.Count(mark => mark.Kind == GardenMarkKind.Slam && mark.Total - mark.Left < GardenFightRig.Step * 0.5f);
        }), "nobody killed them, and they never went");
        Assert.True(quakes > 1, $"{quakes} turns played while they lived");
        // They withered, unkilled, and it opens again
        Assert.All(rig.Called, mob => Assert.True(mob.IsDying && !mob.IsDead));
        UntilOpen(rig, bloom);
    }

    [Fact]
    public void ItOpensAfterOneTurnOnceTheyAreAllDead()
    {
        var (rig, bloom) = Fight(9);
        rig.AnswerCalls();
        UntilOpen(rig, bloom);
        Assert.True(rig.RunUntil(() => !bloom.Open, 20f, rig.KillCalled));
        var quakes = new HashSet<int>();
        Assert.True(rig.RunUntil(() => bloom.Open, 90f, () =>
        {
            foreach (var mark in bloom.Marks)
                if (mark.Kind == GardenMarkKind.Slam) quakes.Add(mark.Id);
        }));
        Assert.Single(quakes);
    }

    [Fact]
    public void ItOpensWithExactlyAsManyLeftAsItPutsUpWithAndNotWithOneMore()
    {
        foreach (var extra in new[] { 0, 1 })
        {
            var (rig, bloom) = Fight(33);
            rig.AnswerCalls();
            UntilOpen(rig, bloom);
            var left = BloomFight.AddsToOpenWith(bloom.Players) + extra;
            Assert.InRange(left, 1, bloom.Adds.Living);
            rig.KillCalledDownTo(left);
            Assert.True(rig.RunUntil(() => !bloom.Open, 20f));
            Assert.Equal(left, bloom.Adds.Living);

            var quakes = new HashSet<int>();
            Assert.True(rig.RunUntil(() => bloom.Open || quakes.Count > 1, 90f, () =>
            {
                foreach (var mark in bloom.Marks)
                    if (mark.Kind == GardenMarkKind.Slam) quakes.Add(mark.Id);
            }));
            Assert.Equal(extra == 0, bloom.Open);
        }
    }

    [Fact]
    public void ItPutsUpWithSomeOfItsMobsAndWithNoFewerTheMorePlayersThereAre()
    {
        Assert.True(BloomFight.AddsToOpenWith(1) > 0);
        for (var players = 1; players < GardenBossConfig.MaxScaledPlayers; players++)
            Assert.InRange(BloomFight.AddsToOpenWith(players + 1) - BloomFight.AddsToOpenWith(players), 0, 1);
        Assert.True(BloomFight.AddsToOpenWith(GardenBossConfig.MaxScaledPlayers) > BloomFight.AddsToOpenWith(1));
    }

    [Fact]
    public void WhoeverKeepsAwayDrawsRootsUnderTheirFeetThenRoundThatSpotEvenWhileAnotherFightsCloseBy()
    {
        var near = GardenFightRig.FighterAt(3f, 0f);
        var far = GardenFightRig.FighterAt(-14f, 6f);
        var rig = new GardenFightRig(OldBloom.EntityName, 34, [], near, far);
        var bloom = (OldBloom)rig.Boss;
        var laid = new Dictionary<int, (GardenMark Mark, float At)>();
        var clock = 0f;
        rig.Run(90f, () =>
        {
            clock += GardenFightRig.Step;
            foreach (var mark in bloom.Marks)
                if (mark.Kind == GardenMarkKind.RootBarrage) laid.TryAdd(mark.Id, (mark, clock));
        });

        Assert.All(laid.Values, root => Assert.False(root.Mark.Covers(near.Eye), "it came up under the one who fights"));
        var volleys = Volleys(laid.Values);
        Assert.True(volleys.Count > 1, "it let them stand there");
        foreach (var volley in volleys)
        {
            // The first under the feet, a few more round it one by one, none of them there again
            Assert.True(volley[0].Mark.Covers(far.Eye));
            Assert.Equal(new Vector2(far.Eye.X, far.Eye.Z), Ground(volley[0].Mark));
            Assert.InRange(volley.Count - 1, GardenBossConfig.BarrageRoundLeast, GardenBossConfig.BarrageRoundMost);
            for (var i = 1; i < volley.Count; i++)
            {
                Assert.True(volley[i].At > volley[i - 1].At, "two at once");
                Assert.False(volley[i].Mark.Covers(far.Eye));
                Assert.True(Vector2.Distance(Ground(volley[i].Mark), Ground(volley[0].Mark)) < GardenBossConfig.WhipRadius * 2f,
                    "there is room to stand between it and the first");
            }
        }
    }

    [Fact]
    public void ABarrageGoesForTheSpotItWasCalledAtSoWalkingOffEscapesIt()
    {
        var far = GardenFightRig.FighterAt(-14f, 0f);
        var rig = new GardenFightRig(OldBloom.EntityName, 35, [], far);
        bool Laid() => rig.Boss.Marks.Any(mark => mark.Kind == GardenMarkKind.RootBarrage);
        Assert.True(rig.RunUntil(Laid, 60f));
        // Away over the open floor, a little after the first mark shows
        rig.Run(0.25f);
        rig.Run(GardenBossConfig.BarrageAnnounceSeconds[0] + GardenBossConfig.BarrageGapSeconds * GardenBossConfig.BarrageRoundMost, () =>
        {
            far.Eye += new Vector3(0f, 0f, PlayerPhysics.BaseSpeed * GardenFightRig.Step) * (far.Eye.Z < rig.Arena.Floor.Z + 12f ? 1f : 0f);
            Assert.DoesNotContain(rig.Boss.Fight!.Blows, blow => blow.Damage == GardenBlows.Of(GardenMarkKind.RootBarrage).Damage);
        });
    }

    [Fact]
    public void NobodyWithinItsReachDrawsABarrageAndNoneIsCalledWhileItRestsOrCowers()
    {
        var (rig, bloom) = Fight(36);
        rig.RunUntil(() => bloom.Open, 90f, () => Assert.Equal(0, Barrage(bloom)));
        Assert.True(bloom.Open);

        rig.Fighters[0] = GardenFightRig.FighterAt(15f, 0f);
        Assert.True(rig.RunUntil(() => !bloom.Open, 20f, () => Assert.Equal(0, Barrage(bloom))));
        UntilOpen(rig, bloom);
        // What was still coming as it opened strikes; then the hall is quiet until it attacks again
        rig.Run(GardenBossConfig.BarrageAnnounceSeconds[0]);
        rig.Strike(bloom.MaxHealth, SideOf(bloom, 0));
        Assert.True(rig.RunUntil(() => bloom.Recovering, 1f));
        rig.RunUntil(() => !bloom.Recovering, 20f, () => Assert.True(!bloom.Recovering || Barrage(bloom) == 0));
    }

    private static int Barrage(OldBloom bloom) => bloom.Marks.Count(mark => mark.Kind == GardenMarkKind.RootBarrage);

    private static Vector2 Ground(GardenMark mark) => new(mark.Origin.X, mark.Origin.Z);

    // The roots of a barrage, one volley after another: each follows the last within a gap or two
    private static List<List<(GardenMark Mark, float At)>> Volleys(IEnumerable<(GardenMark Mark, float At)> laid)
    {
        var volleys = new List<List<(GardenMark Mark, float At)>>();
        foreach (var root in laid.OrderBy(root => root.At))
        {
            if (volleys.Count == 0 || root.At - volleys[^1][^1].At > GardenBossConfig.BarrageGapSeconds * 2f) volleys.Add([]);
            volleys[^1].Add(root);
        }
        return volleys;
    }

    [Fact]
    public void ADeadHeartGivesItsSweepOneMoreArmEachLongerAllEvenlySpread()
    {
        var reach = 0f;
        for (var dead = 0; dead < GardenBossConfig.Hearts; dead++)
        {
            var (rig, bloom) = Fight(10 + dead);
            for (var heart = 0; heart < dead; heart++)
            {
                UntilOpen(rig, bloom);
                rig.Strike(bloom.MaxHealth, SideOf(bloom, heart));
            }
            Assert.Equal(dead, bloom.DeadHearts);
            Assert.True(rig.RunUntil(() => Arms(bloom).Length > 0, 90f), "it never swept");

            var arms = Arms(bloom);
            Assert.Equal(dead + 1, arms.Length);
            for (var i = 0; i < arms.Length; i++)
            {
                Assert.Equal(arms[0].Outer, arms[i].Outer);
                Assert.Equal(arms[0].Total, arms[i].Total);
                var next = i + 1 < arms.Length ? arms[i + 1].Yaw : arms[0].Yaw + MathF.Tau;
                Assert.Equal(MathF.Tau / arms.Length, next - arms[i].Yaw, 0.001f);
            }
            Assert.True(arms[0].Outer > reach, "it did not get longer");
            Assert.True(arms[0].Outer < GardenFightRig.Half, "it reaches into the walls");
            reach = arms[0].Outer;
        }
    }

    private static GardenMark[] Arms(OldBloom bloom) =>
        bloom.Marks.Where(mark => mark.Kind == GardenMarkKind.VineSweep).ToArray();

    [Fact]
    public void EveryDeadHeartShortensTheWarningOfEachAttackItKnew()
    {
        var before = new Dictionary<GardenMarkKind, float>();
        for (var dead = 0; dead < GardenBossConfig.Hearts; dead++)
        {
            var (rig, bloom) = Fight(20 + dead);
            for (var heart = 0; heart < dead; heart++)
            {
                UntilOpen(rig, bloom);
                rig.Strike(bloom.MaxHealth, SideOf(bloom, heart));
            }
            var now = new Dictionary<GardenMarkKind, float>();
            Assert.True(rig.RunUntil(() => bloom.Open, 90f, () =>
            {
                foreach (var mark in bloom.Marks)
                    if (mark.Kind is GardenMarkKind.RootWhip or GardenMarkKind.VineSweep or GardenMarkKind.ThornSeed or GardenMarkKind.Slam)
                        now[mark.Kind] = mark.Total - mark.Run;
            }));
            foreach (var (kind, lead) in before)
                Assert.True(now[kind] < lead, $"{kind} warns {now[kind]} s after {lead} s with {dead} dead hearts");
            before = now;
        }
    }
}
