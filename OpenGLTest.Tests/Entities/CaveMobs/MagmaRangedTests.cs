using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.CaveMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.CaveMobs;

/// <summary>The Magma Elemental's ranged set (<see cref="MagmaRanged"/>, the ranged attacks of <see cref="MagmaFight"/>)
/// and the rule that closes the cheap kills: standing far off, on a ledge or outside the arena is no free fight.</summary>
public sealed class MagmaRangedTests
{
    private const float Far = 26f;

    private static HashSet<MagmaMarkKind> KindsSeen(MagmaFightRig rig, float seconds, Action? eachTick = null)
    {
        var kinds = new HashSet<MagmaMarkKind>();
        rig.RunUntil(() => rig.Boss.IsDead, seconds, () =>
        {
            foreach (var mark in rig.Boss.Marks) kinds.Add(mark.Kind);
            eachTick?.Invoke();
        });
        return kinds;
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(7f)]
    public void WhoeverStandsStillFarOffIsStruckByTheRangedSetOnTheGroundOrUpOnALedge(float ledge)
    {
        var fighter = MagmaFightRig.FighterAt(Far, 0f);
        fighter.Eye += new Vector3(0f, ledge, 0f);
        var rig = new MagmaFightRig(21, fighter);
        Assert.False(rig.Fight.InReach(fighter));

        var kinds = KindsSeen(rig, 120f);

        Assert.Contains(MagmaMarkKind.Lance, kinds);
        Assert.Contains(MagmaMarkKind.Geyser, kinds);
        Assert.Contains(MagmaMarkKind.Bomb, kinds);
        Assert.DoesNotContain(MagmaMarkKind.Slam, kinds);
        Assert.True(fighter.DamageTaken > 0, "a fighter who never moved was never hit from afar");
    }

    [Fact]
    public void AGeyserComesUpUnderWhereTheFarFighterStandsAndALanceRunsThroughThem()
    {
        var fighter = MagmaFightRig.FighterAt(Far, 3f);
        var rig = new MagmaFightRig(22, fighter);
        var known = new HashSet<int>();
        var lances = 0;
        var geysers = 0;
        rig.RunUntil(() => lances > 0 && geysers > 0, 120f, () =>
        {
            foreach (var mark in rig.Boss.Marks)
            {
                if (mark.Kind is not (MagmaMarkKind.Lance or MagmaMarkKind.Geyser) || !known.Add(mark.Id)) continue;
                Assert.True(mark.Covers(MagmaFightRig.FeetOf(fighter)), $"a {mark.Kind} was laid off its target");
                if (mark.Kind == MagmaMarkKind.Lance) lances++;
                else geysers++;
            }
        });
        Assert.True(lances > 0 && geysers > 0);
    }

    [Fact]
    public void ALanceIsLeftSidewaysNotBackwards()
    {
        var fighter = MagmaFightRig.FighterAt(Far - 8f, 0f);
        var rig = new MagmaFightRig(23, fighter);
        MagmaMark? lance = null;
        rig.RunUntil(() => lance != null, 120f, () =>
        {
            foreach (var mark in rig.Boss.Marks)
                if (mark.Kind == MagmaMarkKind.Lance && mark.Covers(MagmaFightRig.FeetOf(fighter))) lance = mark;
        });
        Assert.NotNull(lance);

        var feet = MagmaFightRig.FeetOf(fighter);
        var away = lance.Value.Forward;
        var aside = new Vector3(-away.Z, 0f, away.X);
        Assert.True(lance.Value.Covers(feet + away * 5f), "stepping back along the line got out of the lance");
        Assert.False(lance.Value.Covers(feet + aside * (MagmaElementalConfig.LanceHalfWidth + 1f)));
        Assert.False(lance.Value.Covers(feet - aside * (MagmaElementalConfig.LanceHalfWidth + 1f)));
    }

    [Fact]
    public void ABarragesRowReachesShortOfItsTargetAndPastIt()
    {
        var fighter = MagmaFightRig.FighterAt(Far, 0f);
        var rig = new MagmaFightRig(24, fighter);
        var line = Vector2.UnitX;
        var feet = MagmaFightRig.FeetOf(fighter);
        var along = Enumerable.Range(0, MagmaElementalConfig.BarrageBombs)
            .Select(i => MagmaRanged.BarrageLanding(rig.Arena, fighter, line, i).X - feet.X).ToList();

        Assert.Contains(along, offset => MathF.Abs(offset) < 0.01f);
        Assert.Contains(along, offset => offset < -1f);
        Assert.Contains(along, offset => offset > 1f);
        Assert.Equal(along.OrderBy(offset => offset), along);
    }

    [Fact]
    public void InAGroupTheRangedAttacksGoForWhoeverStandsFarOff()
    {
        var near = MagmaFightRig.FighterAt(5f, 0f);
        var far = MagmaFightRig.FighterAt(-Far, 0f);
        var rig = new MagmaFightRig(25, near, far);
        var known = new HashSet<int>();
        var aimed = 0;
        rig.RunUntil(() => aimed >= 2, 180f, () =>
        {
            // The near one stays in reach wherever it surfaces, the far one stays out of it
            if (!rig.Boss.IsSubmerged)
            {
                var at = rig.Boss.Position;
                near.Eye = Support.StubTarget.EyeAt(new Vector3(at.X + 4f, MagmaFightRig.Center.Y, at.Z));
            }
            foreach (var mark in rig.Boss.Marks)
            {
                if (mark.Kind is not (MagmaMarkKind.Lance or MagmaMarkKind.Geyser) || !known.Add(mark.Id)) continue;
                if (!rig.Fight.InReach(near) || rig.Fight.InReach(far)) continue;
                Assert.True(mark.Covers(MagmaFightRig.FeetOf(far)), $"a {mark.Kind} went for the fighter in reach");
                aimed++;
            }
        });
        Assert.True(aimed >= 2, "the ranged attacks never came while one fighter stood far off");
    }

    [Fact]
    public void ABlowFromWhereItCannotAnswerDoesNothingAndOneFromInsideTheArenaStillLands()
    {
        var rig = new MagmaFightRig(26, MagmaFightRig.FighterAt(6f, 0f));
        rig.UntilVulnerable();
        var health = rig.Boss.Health;

        var outside = MagmaFightRig.Center + new Vector3(MagmaElementalConfig.ArenaRadius + 6f, 1f, 0f);
        var above = MagmaFightRig.Center + new Vector3(0f, MagmaElementalConfig.ArenaAbove + 6f, 0f);
        rig.Boss.TakeDamage(rig.Boss.ScaleDamage(40, outside));
        rig.Boss.TakeDamage(rig.Boss.ScaleDamage(40, above));
        Assert.Equal(health, rig.Boss.Health);

        var inside = MagmaFightRig.Center + new Vector3(MagmaElementalConfig.ArenaRadius - 4f, 1f, 0f);
        rig.Boss.TakeDamage(rig.Boss.ScaleDamage(40, inside));
        Assert.True(rig.Boss.Health < health, "a blow from far inside the arena was turned too");
    }
}
