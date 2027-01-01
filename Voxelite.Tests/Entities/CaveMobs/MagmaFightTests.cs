using System;
using System.Collections.Generic;
using System.Numerics;
using Xunit;

namespace VoxelEngine.Tests.Entities.CaveMobs;

/// <summary>The rules of the Magma Elemental's fight, simulated headless (<see cref="MagmaFightRig"/>).</summary>
public sealed class MagmaFightTests
{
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
