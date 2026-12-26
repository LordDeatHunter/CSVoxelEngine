using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Simulation.Garden;
using Xunit;

namespace VoxelEngine.Tests.Entities.GardenMobs;

/// <summary>What the garden dungeon relies on from its boss's manager: one boss to a hall, asleep until somebody comes, tougher
/// for more players, whole again once the hall stood empty, and its defeat reported exactly once.</summary>
public sealed class GardenBossManagerTests
{
    private static GardenFightRig Raise(string boss, params StubTarget[] fighters) => new(boss, 21, [], fighters);

    [Fact]
    public void AHallTakesOneLivingGardenBossAndNoOtherMob()
    {
        var rig = Raise(OldBloom.EntityName);
        Assert.False(rig.Manager.TryRaise(AntleredOne.EntityName, rig.Arena));
        var elsewhere = rig.Arena with { Floor = rig.Arena.Floor + new Vector3(200f, 0f, 0f) };
        Assert.False(rig.Manager.TryRaise("slime", elsewhere));
        Assert.True(rig.Manager.TryRaise(AntleredOne.EntityName, elsewhere));
        Assert.Equal(2, rig.Manager.Mobs.Count);
    }

    [Theory]
    [InlineData(OldBloom.EntityName)]
    [InlineData(AntleredOne.EntityName)]
    public void ItSleepsUnhurtUntilSomebodyComesNearOrStrikesIt(string boss)
    {
        var far = GardenFightRig.FighterAt(GardenFightRig.Half - 1f, 0f);
        var rig = Raise(boss, far);
        rig.Run(3f);
        Assert.True(rig.Boss.Dormant);
        Assert.False(rig.Boss.IsBoss);

        // A blow from outside its hall is not one it could answer
        Assert.Equal(0, rig.Strike(500, GardenFightRig.Center + new Vector3(60f, 1f, 0f)));
        rig.Tick();
        Assert.True(rig.Boss.Dormant);

        Assert.Equal(0, rig.Strike(500, far.Eye));
        rig.Tick();
        Assert.False(rig.Boss.Dormant);
        Assert.True(rig.Boss.IsBoss);

        var near = Raise(boss, GardenFightRig.FighterAt(6f, 0f));
        near.Tick();
        Assert.False(near.Boss.Dormant);
    }

    [Theory]
    [InlineData(OldBloom.EntityName)]
    [InlineData(AntleredOne.EntityName)]
    public void MorePlayersInTheHallMakeItTougher(string boss)
    {
        var alone = Raise(boss, GardenFightRig.FighterAt(6f, 0f));
        var together = Raise(boss, GardenFightRig.FighterAt(6f, 0f), GardenFightRig.FighterAt(0f, 6f));
        alone.Tick();
        together.Tick();
        Assert.True(together.Boss.MaxHealth > alone.Boss.MaxHealth);
        Assert.Equal(together.Boss.MaxHealth, together.Boss.Health);
    }

    [Fact]
    public void AnEmptyHallPutsItBackToSleepWholeInTheMiddleWithNoMarksLeft()
    {
        var rig = Raise(AntleredOne.EntityName, GardenFightRig.FighterAt(0f, 14f));
        Assert.True(rig.RunUntil(() => Vector2.Distance(rig.Boss.Ground, rig.Arena.Center) > 3f, 60f));
        rig.Strike(400, rig.Boss.Position - rig.Boss.Heading * 3f);
        Assert.True(rig.Boss.Health < rig.Boss.MaxHealth);

        rig.Fighters.Clear();
        Assert.True(rig.RunUntil(() => rig.Boss.Dormant, GardenBossConfig.ResetSeconds + 1f));
        Assert.Equal(rig.Boss.MaxHealth, rig.Boss.Health);
        Assert.Equal(rig.Arena.Center, rig.Boss.Ground);
        Assert.Empty(rig.Boss.Marks);
    }

    [Theory]
    [InlineData(OldBloom.EntityName, new[] { 1f, 0f, 0.4f })]
    [InlineData(AntleredOne.EntityName, new[] { 0.4f })]
    public void ItWakesWithTheWoundsASaveKeptAndAnEmptyHallHealsThem(string boss, float[] wounds)
    {
        var rig = Raise(boss);
        var hall = rig.Arena with { Floor = rig.Arena.Floor + new Vector3(200f, 0f, 0f) };
        Assert.True(rig.Manager.TryRaise(boss, hall, wounds));
        var hurt = (GardenBoss)rig.Manager.Mobs[1];
        Assert.Equal(wounds, rig.Manager.WoundsIn(hall));

        rig.Fighters.Add(new StubTarget(StubTarget.EyeAt(hall.Floor + new Vector3(6f, 0f, 0f))));
        rig.Tick();
        Assert.False(hurt.Dormant);
        var share = 0f;
        foreach (var wound in wounds) share += wound / wounds.Length;
        Assert.Equal(share, hurt.Health / (float)hurt.MaxHealth, 0.02f);
        for (var i = 0; i < wounds.Length; i++) Assert.Equal(wounds[i], rig.Manager.WoundsIn(hall)![i], 0.02f);
        Assert.Null(rig.Manager.WoundsIn(rig.Arena));

        rig.Fighters.Clear();
        Assert.True(rig.RunUntil(() => hurt.Dormant, GardenBossConfig.ResetSeconds + 1f));
        Assert.Null(rig.Manager.WoundsIn(hall));
        Assert.Equal(hurt.MaxHealth, hurt.Health);
    }

    [Fact]
    public void WoundsThatAreNotItsOwnOrLeaveItNoLifeAreIgnored()
    {
        foreach (var bad in new float[][] { [], [0.5f], [0f, 0f, 0f], [0.5f, float.NaN, 1f], [2f, 1f, 1f] })
        {
            var rig = Raise(AntleredOne.EntityName);
            var hall = rig.Arena with { Floor = rig.Arena.Floor + new Vector3(200f, 0f, 0f) };
            Assert.True(rig.Manager.TryRaise(OldBloom.EntityName, hall, bad));
            Assert.Null(rig.Manager.WoundsIn(hall));
        }
    }

    [Theory]
    [InlineData(OldBloom.EntityName)]
    [InlineData(AntleredOne.EntityName)]
    public void ItsDefeatIsReportedOnceAndItsMarksDieWithIt(string boss)
    {
        var rig = Raise(boss, GardenFightRig.FighterAt(8f, 0f));
        var defeats = new List<(string, GardenArena)>();
        rig.Manager.Defeated = (name, arena) => defeats.Add((name, arena));

        // Struck from all round, so an open heart is found as well as a back
        Assert.True(rig.RunUntil(() => rig.Boss.IsDead, 400f, () =>
        {
            for (var side = 0; side < 3; side++)
                rig.Strike(rig.Boss.MaxHealth / 10, rig.Boss.Position + OldBloom.HeartSide(side) * 4f);
            Assert.True(defeats.Count == 0 || rig.Boss.IsDead);
        }), "it never died");
        rig.Tick();
        Assert.Empty(rig.Boss.Marks);
        rig.Run(12f);
        Assert.Equal(new[] { (boss, rig.Arena) }, defeats);
        Assert.Empty(rig.Manager.Mobs);
    }

    [Theory]
    [InlineData(OldBloom.EntityName, false)]
    [InlineData(OldBloom.EntityName, true)]
    [InlineData(AntleredOne.EntityName, false)]
    [InlineData(AntleredOne.EntityName, true)]
    public void TheMobsItCalledAreItsOwnAndWitherWithoutADeathWhenItDiesOrSleeps(string boss, bool dies)
    {
        var rig = Raise(boss, GardenFightRig.FighterAt(8f, 0f));
        rig.AnswerCalls();
        Assert.True(rig.RunUntil(() => rig.Called.Count > 1, 90f), "it called none");
        Assert.All(rig.Called, mob => Assert.True(rig.Manager.Owns(mob)));
        Assert.False(rig.Manager.Owns(rig.Boss));

        if (dies)
            while (!rig.Boss.IsDead)
            {
                if (rig.Boss is OldBloom bloom) bloom.Open = true;
                rig.Boss.TakeDamage(rig.Boss.MaxHealth);
            }
        else rig.Fighters.Clear();
        Assert.True(rig.RunUntil(() => rig.Boss.Dormant || rig.Boss.Adds.Living == 0, GardenBossConfig.ResetSeconds + 1f));
        // Dying without having died is what leaves no loot
        Assert.All(rig.Called, mob => Assert.True(mob.IsDying && !mob.IsDead));
        Assert.All(rig.Called, mob => Assert.False(rig.Manager.Owns(mob)));
    }

    [Fact]
    public void ACalledMobThatLeavesTheHallIsLetGoAndOneThatStaysIsKept()
    {
        var rig = Raise(OldBloom.EntityName);
        var adds = new GardenAdds
        {
            Spawn = call => GardenMobManager.Build(EntityRegistry.Require(call.Kind), call.Feet, default, spawnIn: false),
        };
        var inside = new GardenCall(MossBoar.EntityName, rig.Arena.Floor + new Vector3(6f, 0f, 0f));
        Assert.True(adds.TryCall(inside));
        Assert.True(adds.TryCall(inside with { Feet = rig.Arena.Floor + new Vector3(60f, 0f, 0f) }));
        Assert.Equal(2, adds.Living);
        for (var t = 0f; t < GardenBossConfig.AddStraySeconds + 0.5f; t += GardenFightRig.Step) adds.Tick(GardenFightRig.Step, rig.Arena);
        Assert.Equal(1, adds.Living);
    }

    [Fact]
    public void OfTwoBlowsThatCatchAFighterAtOnceOnlyTheHarderLands()
    {
        var fighter = GardenFightRig.FighterAt(GardenFightRig.Half - 1f, 0f);
        var rig = Raise(OldBloom.EntityName, fighter);
        var kinds = new[] { GardenMarkKind.ThornSeed, GardenMarkKind.RootWhip, GardenMarkKind.Slam };
        foreach (var kind in kinds)
            rig.Boss.Lay(GardenMark.Disc(kind, fighter.Eye with { Y = rig.Arena.Floor.Y }, 2f, 0.5f));
        Assert.True(rig.RunUntil(() => rig.Boss.Fight!.Blows.Count > 0, 2f));
        Assert.Equal(kinds.Max(kind => GardenBlows.Of(kind).Damage), Assert.Single(rig.Boss.Fight!.Blows).Damage);
    }
}
