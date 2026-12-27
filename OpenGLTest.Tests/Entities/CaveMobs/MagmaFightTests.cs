using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.CaveMobs;

/// <summary>
/// The rules of the Magma Elemental's fight, simulated headless (<see cref="MagmaFightRig"/>): it sleeps until somebody
/// comes and cannot be hurt while it is down, asleep or shielded; every strike is a ground mark shown for at least the
/// minimum announce time and hits only who stands in it when its clock runs out; marks of two attacks never lie on the
/// same ground at once; its phases come in order behind untouchable transitions however hard it is hit; it is spent after
/// a phrase's heavy attack, and hurt more then; the fighters share its attention, in reach or far off; with nobody left
/// it heals and sleeps again; and a whole fight runs through all three phases to its death, its loot on the ring.
/// </summary>
public sealed class MagmaFightTests
{
    private const float Step = MagmaFightRig.Step;

    // Fights until it is dead, striking it whenever it is spent; every tick is shown to the observer
    private static void FightToTheDeath(MagmaFightRig rig, Action? eachTick = null)
    {
        var dead = rig.RunUntil(() => rig.Boss.IsDying || rig.Boss.IsDead, 900f, () =>
        {
            if (rig.Boss.Spent) rig.Strike(12);
            eachTick?.Invoke();
        });
        Assert.True(dead, $"it never died: phase {rig.Boss.Phase}, health {rig.Boss.Health}/{rig.Boss.MaxHealth}");
    }

    [Fact]
    public void ItSleepsUntilSomebodyComesAndTakesNoDamageWhileDownAsleepOrShielded()
    {
        var rig = new MagmaFightRig(1);
        for (var frame = 0; frame < 100; frame++) rig.Tick();
        Assert.True(rig.Boss.Dormant);
        Assert.True(rig.Boss.IsSubmerged);
        Assert.False(rig.Boss.IsBoss);
        rig.Strike(500);
        Assert.Equal(rig.Boss.MaxHealth, rig.Boss.Health);

        // Somebody steps onto the ring: it makes its entrance, shielded for as long as that plays
        var awake = new MagmaFightRig(1, MagmaFightRig.FighterAt(5f, 0f));
        Assert.True(awake.RunUntil(() => !awake.Boss.Dormant, 5f));
        Assert.True(awake.Boss.IsBoss);
        Assert.True(awake.Boss.Shielded);
        awake.Strike(500);
        Assert.Equal(awake.Boss.MaxHealth, awake.Boss.Health);

        awake.UntilVulnerable();
        awake.Strike(20);
        Assert.True(awake.Boss.Health < awake.Boss.MaxHealth);
    }

    [Fact]
    public void FrostburnBitesItHarderThanOtherHarmThroughItsCrust()
    {
        var rig = new MagmaFightRig(1, MagmaFightRig.FighterAt(5f, 0f));
        rig.UntilVulnerable();
        var frost = StatusEffectRegistry.Require(Mob.FrostEffect);
        Assert.True(StatusEffects.Apply(rig.Boss, frost.Name));
        var before = rig.Boss.Health;
        Assert.True(rig.RunUntil(() => rig.Boss.Health < before, frost.TickSeconds + 1f), "the cold never bit");
        Assert.True(before - rig.Boss.Health > StatusEffectSet.DamagePerTick(frost.DamageShare, rig.Boss.MaxHealth));
    }

    [Fact]
    public void EveryStrikeIsAMarkShownForTheMinimumTimeAndHitsOnlyWhoStandsInItWhenItRunsOut()
    {
        var near = MagmaFightRig.FighterAt(5f, 0f);
        var far = MagmaFightRig.FighterAt(0f, 26f);
        var rig = new MagmaFightRig(3, near, far);
        var firstSeen = new Dictionary<int, MagmaMark>();
        var shown = new Dictionary<int, float>();
        var before = new List<MagmaMark>();
        var blows = 0;

        FightToTheDeath(rig, () =>
        {
            foreach (var blow in rig.Fight.Blows)
            {
                blows++;
                var feet = MagmaFightRig.FeetOf(blow.Target);
                // The mark that struck was live a tick ago, is gone now and covers where the struck fighter stands
                var struck = before.Where(m => rig.Boss.Marks.All(live => live.Id != m.Id) && m.Covers(feet)).ToList();
                Assert.True(struck.Count > 0, $"a blow of {blow.Damage} landed with no mark under its target");
                Assert.Contains(struck, m => shown[m.Id] >= MagmaElementalConfig.MinAnnounceSeconds - Step);
            }

            before.Clear();
            foreach (var mark in rig.Boss.Marks)
            {
                before.Add(mark);
                if (firstSeen.TryAdd(mark.Id, mark)) shown[mark.Id] = 0f;
                else shown[mark.Id] += Step;
                if (mark.Kind == MagmaMarkKind.Surfacing) continue;
                Assert.True(firstSeen[mark.Id].Total >= MagmaElementalConfig.MinAnnounceSeconds,
                    $"a {mark.Kind} mark strikes {firstSeen[mark.Id].Total:0.00} s after it is laid");
            }
        });

        Assert.True(blows > 0);
        // Standing still is no answer, in reach of its arms or far out on an arm
        Assert.True(near.DamageTaken > 0, "a fighter standing still on the ring was never hit");
        Assert.True(far.DamageTaken > 0, "a fighter standing still far out on an arm was never hit");
    }

    [Fact]
    public void MarksOfTwoAttacksNeverLieOnTheSameGroundAtOnce()
    {
        var rig = new MagmaFightRig(5, MagmaFightRig.FighterAt(5f, 0f), MagmaFightRig.FighterAt(-20f, 0f),
            MagmaFightRig.FighterAt(0f, -5.5f));
        var kinds = new List<MagmaMarkKind>();
        var mixed = 0;

        FightToTheDeath(rig, () =>
        {
            kinds.Clear();
            foreach (var mark in rig.Boss.Marks)
                if (mark.Kind != MagmaMarkKind.Surfacing && !kinds.Contains(mark.Kind)) kinds.Add(mark.Kind);
            if (kinds.Count < 2) return;

            mixed++;
            // Two attacks at once must leave everybody room: no point of the arena lies under marks of both
            for (var x = -36; x <= 36; x += 2)
            for (var z = -36; z <= 36; z += 2)
            {
                var point = MagmaFightRig.Center + new Vector3(x + 0.5f, 0f, z + 0.5f);
                var covering = MagmaMarkKind.Surfacing;
                foreach (var mark in rig.Boss.Marks)
                {
                    if (mark.Kind == MagmaMarkKind.Surfacing || !mark.Covers(point)) continue;
                    Assert.True(covering == MagmaMarkKind.Surfacing || covering == mark.Kind,
                        $"{covering} and {mark.Kind} marks both cover {point}");
                    covering = mark.Kind;
                }
            }
        });
        // The last phase's cataclysm does run two at once, so the rule above was really put to the test
        Assert.True(mixed > 0, "no two attacks ever ran at once");
    }

    [Fact]
    public void ItsPhasesComeInOrderBehindUntouchableTransitionsHoweverHardItIsHit()
    {
        var rig = new MagmaFightRig(7, MagmaFightRig.FighterAt(5f, 0f));
        var phases = new List<int> { rig.Boss.Phase };
        for (var hit = 0; hit < 3 && !rig.Boss.IsDying; hit++)
        {
            rig.UntilVulnerable();
            var phase = rig.Boss.Phase;
            // A blow far beyond its whole health
            rig.Boss.TakeDamage(rig.Boss.MaxHealth * 10);
            if (phase == 3) break;

            Assert.False(rig.Boss.IsDying);
            Assert.True(rig.Boss.Health > 0);
            Assert.True(rig.Boss.Shielded);
            var held = rig.Boss.Health;
            // The transition plays out untouchable, and calls off whatever was under way
            rig.Tick();
            Assert.Equal(phase + 1, rig.Boss.Phase);
            Assert.Empty(rig.Boss.Marks);
            while (rig.Boss.Shielded)
            {
                rig.Boss.TakeDamage(rig.Boss.MaxHealth);
                Assert.Equal(held, rig.Boss.Health);
                rig.Tick();
            }
            phases.Add(rig.Boss.Phase);
        }

        Assert.Equal([1, 2, 3], phases);
        Assert.True(rig.Boss.IsDying || rig.Boss.IsDead, "the last phase's blow did not kill it");
    }

    [Fact]
    public void AfterAPhrasesHeavyAttackItIsSpentAndABlowHurtsItMoreThanThroughItsCrust()
    {
        var rig = new MagmaFightRig(9, MagmaFightRig.FighterAt(5f, 0f));
        rig.UntilVulnerable();
        Assert.False(rig.Boss.Spent);
        var crusted = rig.Boss.ScaleDamage(100, rig.Boss.Position);

        Assert.True(rig.RunUntil(() => rig.Boss.Spent, 60f), "it never tired");
        Assert.True(rig.Boss.IsVulnerable);
        Assert.True(rig.Boss.ScaleDamage(100, rig.Boss.Position) > crusted);
        // Spent, it starts nothing: no new mark is laid until it has dived and risen again
        var ids = rig.Boss.Marks.Select(m => m.Id).ToHashSet();
        while (true)
        {
            rig.Tick();
            if (!rig.Boss.Spent) break;
            Assert.All(rig.Boss.Marks, m => Assert.Contains(m.Id, ids));
        }
        // ...then it dives under a ring that shows where it will rise, and rises there
        Assert.True(rig.RunUntil(() => rig.Boss.IsSubmerged, 2f));
        var ring = Assert.Single(rig.Boss.Marks, m => m.Kind == MagmaMarkKind.Surfacing);
        Assert.True(rig.RunUntil(() => !rig.Boss.IsSubmerged, 20f), "it never rose again");
        Assert.True(Vector2.Distance(new Vector2(ring.Origin.X, ring.Origin.Z), new Vector2(rig.Boss.Position.X, rig.Boss.Position.Z)) < 0.2f);
        Assert.Contains(rig.Arena.Stations, s => Vector2.Distance(s, new Vector2(rig.Boss.Position.X, rig.Boss.Position.Z)) < 0.2f);
    }

    [Fact]
    public void TheFightersShareItsAttention()
    {
        var first = MagmaFightRig.FighterAt(5f, 0f);
        var second = MagmaFightRig.FighterAt(-5f, 0f);
        var third = MagmaFightRig.FighterAt(0f, 24f);
        var rig = new MagmaFightRig(11, first, second, third);
        var focused = new HashSet<IMobTarget>();
        IMobTarget? last = null;
        var phrase = -2;
        var boulders = 0;

        FightToTheDeath(rig, () =>
        {
            // A new phrase never aims at the fighter the one before was for
            if (rig.Fight.PhraseIndex != phrase && rig.Fight.Focus != null && !rig.Boss.Dormant)
            {
                if (phrase != -2 && rig.Fight.PhraseIndex >= 0) Assert.NotSame(last, rig.Fight.Focus);
                phrase = rig.Fight.PhraseIndex;
                last = rig.Fight.Focus;
                focused.Add(rig.Fight.Focus);
            }
            // A smash's rockfall leaves nobody out: each fighter gets a boulder of their own
            if (rig.Fight.Falls.Any(f => !f.Bomb))
            {
                boulders++;
                foreach (var fighter in new[] { first, second, third })
                    Assert.Contains(rig.Boss.Marks,
                        m => m.Kind == MagmaMarkKind.Boulder && m.Covers(MagmaFightRig.FeetOf(fighter)));
            }
        });

        Assert.Equal(3, focused.Count);
        Assert.True(boulders > 0, "it never smashed");
        Assert.All(new[] { first, second, third }, f => Assert.True(f.DamageTaken > 0));
    }

    [Fact]
    public void AFighterWhoStepsOutOfAMarkBeforeItRunsOutIsNotHit()
    {
        var fighter = MagmaFightRig.FighterAt(5f, 0f);
        var rig = new MagmaFightRig(13, fighter);
        // The answer to every mark is to leave it: this fighter is never under a mark about to strike
        var hops = 0;
        FightToTheDeath(rig, () =>
        {
            foreach (var mark in rig.Boss.Marks)
            {
                if (mark.Kind == MagmaMarkKind.Surfacing || mark.Left > 0.3f) continue;
                if (!mark.Covers(MagmaFightRig.FeetOf(fighter))) continue;
                fighter.Eye = StubTarget.EyeAt(SafeSpot(rig));
                hops++;
            }
        });
        Assert.True(hops > 0);
        Assert.Equal(0, fighter.DamageTaken);
    }

    // Ground in the arena no live mark covers: there always is some
    private static Vector3 SafeSpot(MagmaFightRig rig)
    {
        for (var radius = 4f; radius <= 30f; radius += 2f)
        for (var step = 0; step < 16; step++)
        {
            var (sin, cos) = MathF.SinCos(step * MathF.Tau / 16f);
            var point = MagmaFightRig.Center + new Vector3(cos * radius, 0f, sin * radius);
            if (!rig.Arena.OnFooting(new Vector2(point.X, point.Z))) continue;
            if (rig.Boss.Marks.All(m => m.Kind == MagmaMarkKind.Surfacing || !m.Covers(point))) return point;
        }
        Assert.Fail("every bit of footing lies under a mark");
        return default;
    }

    [Fact]
    public void WithNobodyLeftItHealsAndSleepsAgainAndWakesForTheNextComer()
    {
        var fighter = MagmaFightRig.FighterAt(5f, 0f);
        var rig = new MagmaFightRig(15, fighter);
        rig.UntilVulnerable();
        rig.Boss.TakeDamage(rig.Boss.MaxHealth);
        Assert.True(rig.RunUntil(() => rig.Boss.Phase == 2 && rig.Boss.Marks.Count > 0, 60f));

        // Dead fighters are nobody, the same as fighters who left
        fighter.IsDead = true;
        Assert.True(rig.RunUntil(() => rig.Boss.Dormant, 60f), "it never went back to sleep");
        Assert.Equal(rig.Boss.MaxHealth, rig.Boss.Health);
        Assert.Equal(1, rig.Boss.Phase);
        Assert.Empty(rig.Boss.Marks);
        Assert.False(rig.Boss.Spent || rig.Boss.Shielded || rig.Boss.PhaseDue);
        for (var frame = 0; frame < 200; frame++) rig.Tick();
        Assert.True(rig.Boss.Dormant && rig.Boss.IsSubmerged);
        Assert.Empty(rig.Boss.Marks);

        fighter.IsDead = false;
        Assert.True(rig.RunUntil(() => !rig.Boss.Dormant, 10f), "it did not wake for the next comer");
        rig.UntilVulnerable();
        Assert.Equal(1, rig.Boss.Phase);
    }

    [Fact]
    public void AWholeFightRunsThroughAllThreePhasesToItsDeathAndItsLootLandsOnTheRing()
    {
        var rig = new MagmaFightRig(17, MagmaFightRig.FighterAt(5f, 0f), MagmaFightRig.FighterAt(0f, 22f));
        var phases = new List<int>();
        FightToTheDeath(rig, () =>
        {
            if (phases.Count == 0 || phases[^1] != rig.Boss.Phase) phases.Add(rig.Boss.Phase);
            // Its feet never leave the lava's surface, up or down
            Assert.Equal(rig.Arena.LavaTop, rig.Boss.Feet.Y, 3);
        });
        Assert.Equal([1, 2, 3], phases);

        // Dying it calls everything off, and when its death has played out the loot lies on footing
        Assert.True(rig.RunUntil(() => rig.Mobs.Mobs.Count == 0, 30f), "its body never went away");
        Assert.NotEmpty(rig.Drops.Drops);
        Assert.All(rig.Drops.Drops, d => Assert.True(rig.Arena.OnFooting(new Vector2(d.Position.X, d.Position.Z)),
            $"loot fell into the lava at {d.Position}"));
    }

    [Fact]
    public void ABodyRestoredFromASaveWakesInThePhaseItsHealthSays()
    {
        var saved = new MagmaFightRig(19, MagmaFightRig.FighterAt(5f, 0f));
        saved.UntilVulnerable();
        saved.Boss.TakeDamage(saved.Boss.MaxHealth);
        Assert.True(saved.RunUntil(() => saved.Boss.Phase == 2 && saved.Boss.IsVulnerable, 30f));
        saved.Strike(30);

        var restored = new MagmaFightRig(19, [MagmaFightRig.FighterAt(5f, 0f)], saved.Boss.Health);
        Assert.Equal(2, restored.Boss.Phase);
        Assert.Equal(saved.Boss.Health, restored.Boss.Health);
        // Whatever it was doing is not restored: it makes its entrance again, nothing marked
        Assert.True(restored.Boss.Shielded);
        Assert.Empty(restored.Boss.Marks);
        restored.UntilVulnerable();
        Assert.Equal(2, restored.Boss.Phase);
    }
}
