using System;
using System.Collections.Generic;
using VoxelEngine.Entities.TowerMobs;
using Xunit;

namespace VoxelEngine.Tests.Entities.TowerMobs;

/// <summary>
/// The Skeleton King's decision rules, GL-free: the first health observation sets the phase silently, each later
/// phase rise owes exactly one summon (and the rise into the second form a roar before it) taken before anything else,
/// the phase never falls until a reset, every attack waits for its cooldown and its conditions, the pick is weighted
/// across what the moment allows and never runs one attack three times in a row, each phase unlocks its attacks, and the
/// second form brings attacks back sooner.
/// </summary>
public sealed class SkeletonKingBrainTests
{
    private const float Dt = 1f / 60f;

    // A share safely inside each phase
    private const float Phase1 = 1f;
    private static float Phase2 => (MobConfig.SkeletonKingPhase2Share + MobConfig.SkeletonKingPhase3Share) * 0.5f;
    private static float Phase3 => MobConfig.SkeletonKingPhase3Share * 0.5f;

    private static float VolleyBand => (MobConfig.SkeletonKingVolleyMinRange + MobConfig.SkeletonKingVolleyMaxRange) * 0.5f;

    // A distance outside every band and out of reach
    private static float VolleyOnlyBand =>
        (MathF.Max(MobConfig.SkeletonKingEruptionMaxRange, MobConfig.SkeletonKingVolleyMinRange) + MobConfig.SkeletonKingVolleyMaxRange) * 0.5f;
    private static float Nowhere => MathF.Max(MobConfig.SkeletonKingVolleyMaxRange, MobConfig.SkeletonKingChargeMaxRange) * 2f;

    // Ticks the brain until every cooldown has run out
    private static void Rest(SkeletonKingBrain brain)
    {
        for (var i = 0; i < (int)(60f / Dt); i++) brain.Tick(Dt);
    }

    [Fact]
    public void TheFirstObservationIsSilent()
    {
        var brain = new SkeletonKingBrain(() => 0f);
        brain.Observe(Phase3);
        Assert.Equal(3, brain.Phase);
        Rest(brain);

        // Nothing owed: a target in reach meets an attack, not a roar or a summon owed by a rise
        var first = brain.Choose(1f, inSlamReach: true, seesTarget: true, grounded: true);
        Assert.NotEqual(SkeletonKingAttack.Roar, first);
        Assert.NotEqual(SkeletonKingAttack.None, first);
    }

    [Fact]
    public void EnteringAPhaseOwesOneSummonAndTheSecondFormARoarFirst()
    {
        var brain = new SkeletonKingBrain(() => 0f);
        brain.Observe(Phase1);
        Rest(brain);
        brain.Observe(Phase2);
        Assert.Equal(2, brain.Phase);

        // The owed summon comes before a ready bludgeon, and only once
        Assert.Equal(SkeletonKingAttack.Summon, brain.Choose(1f, inSlamReach: true, seesTarget: true, grounded: true));
        Assert.Equal(SkeletonKingAttack.Slam, brain.Choose(1f, inSlamReach: true, seesTarget: true, grounded: true));

        // Entering the second form owes a roar and then a summon, before anything else
        Rest(brain);
        brain.Observe(Phase3);
        Assert.Equal(SkeletonKingAttack.Roar, brain.Choose(Nowhere, inSlamReach: false, seesTarget: true, grounded: true));
        Assert.Equal(SkeletonKingAttack.Summon, brain.Choose(Nowhere, inSlamReach: false, seesTarget: true, grounded: true));
        // The roar is only ever owed, never picked
        Rest(brain);
        for (var i = 0; i < 20; i++)
            Assert.NotEqual(SkeletonKingAttack.Roar, brain.Choose(1f, inSlamReach: true, seesTarget: true, grounded: true));
    }

    [Fact]
    public void ThePhaseNeverFallsButResetDoes()
    {
        var brain = new SkeletonKingBrain(() => 0f);
        brain.Observe(Phase1);
        brain.Observe(Phase3);
        brain.Observe(Phase1);
        Assert.Equal(3, brain.Phase);
        Assert.True(brain.IsEnraged);

        brain.Reset();
        Assert.Equal(1, brain.Phase);
        Assert.False(brain.IsEnraged);

        // After a reset the next observation is silent again
        brain.Observe(Phase2);
        Rest(brain);
        var pick = brain.Choose(1f, inSlamReach: true, seesTarget: true, grounded: true);
        Assert.NotEqual(SkeletonKingAttack.Roar, pick);
    }

    [Fact]
    public void SlamWaitsForItsCooldown()
    {
        var brain = new SkeletonKingBrain(() => 1f);
        brain.Observe(Phase1);
        Assert.Equal(SkeletonKingAttack.Slam, brain.Choose(1f, inSlamReach: true, seesTarget: true, grounded: false));
        Assert.Equal(SkeletonKingAttack.None, brain.Choose(1f, inSlamReach: true, seesTarget: true, grounded: false));

        var frames = 0;
        while (brain.Choose(1f, inSlamReach: true, seesTarget: true, grounded: false) != SkeletonKingAttack.Slam)
        {
            brain.Tick(Dt);
            frames++;
            Assert.True(frames < 10_000, "the slam never came back");
        }
        Assert.True(frames > 1, "the slam came back at once");
    }

    [Fact]
    public void VolleyNeedsSightBandAndGround()
    {
        var brain = new SkeletonKingBrain(() => 1f);
        brain.Observe(Phase1);
        Rest(brain);

        Assert.Equal(SkeletonKingAttack.None, brain.Choose(VolleyOnlyBand, inSlamReach: false, seesTarget: false, grounded: true));
        Assert.Equal(SkeletonKingAttack.None, brain.Choose(VolleyOnlyBand, inSlamReach: false, seesTarget: true, grounded: false));
        Assert.Equal(SkeletonKingAttack.None,
            brain.Choose(MobConfig.SkeletonKingVolleyMinRange * 0.5f, inSlamReach: false, seesTarget: true, grounded: true));
        Assert.Equal(SkeletonKingAttack.None, brain.Choose(Nowhere, inSlamReach: false, seesTarget: true, grounded: true));

        Assert.Equal(SkeletonKingAttack.Volley, brain.Choose(VolleyOnlyBand, inSlamReach: false, seesTarget: true, grounded: true));
        // Then it waits for its cooldown
        Assert.Equal(SkeletonKingAttack.None, brain.Choose(VolleyOnlyBand, inSlamReach: false, seesTarget: true, grounded: true));

        // A fresh king waits before its first volley
        var fresh = new SkeletonKingBrain(() => 1f);
        fresh.Observe(Phase1);
        Assert.Equal(SkeletonKingAttack.None, fresh.Choose(VolleyOnlyBand, inSlamReach: false, seesTarget: true, grounded: true));
    }

    [Fact]
    public void SummonsComeOnlyFromPhaseTwo()
    {
        var brain = new SkeletonKingBrain(() => 0f);
        brain.Observe(Phase1);
        Rest(brain);
        Assert.Equal(SkeletonKingAttack.None, brain.Choose(Nowhere, inSlamReach: false, seesTarget: true, grounded: true));

        var phase2 = new SkeletonKingBrain(() => 0f);
        phase2.Observe(Phase2); // silent: nothing owed
        Rest(phase2);
        Assert.Equal(SkeletonKingAttack.Summon, phase2.Choose(Nowhere, inSlamReach: false, seesTarget: true, grounded: true));
        // The summon then waits for its cooldown
        Assert.Equal(SkeletonKingAttack.None, phase2.Choose(Nowhere, inSlamReach: false, seesTarget: true, grounded: true));
    }

    [Fact]
    public void NoAttackRunsThreeTimesInARow()
    {
        // In reach in phase 1 only the bludgeon is ever allowed: twice, then never a third time in a row
        var brain = new SkeletonKingBrain(() => 0f);
        brain.Observe(Phase1);
        Assert.Equal(SkeletonKingAttack.Slam, brain.Choose(1f, inSlamReach: true, seesTarget: false, grounded: true));
        Rest(brain);
        Assert.Equal(SkeletonKingAttack.Slam, brain.Choose(1f, inSlamReach: true, seesTarget: false, grounded: true));
        Rest(brain);
        Assert.Equal(SkeletonKingAttack.None, brain.Choose(1f, inSlamReach: true, seesTarget: false, grounded: true));
        // Something else in between lets it come back
        Assert.Equal(SkeletonKingAttack.Volley, brain.Choose(VolleyBand, inSlamReach: false, seesTarget: true, grounded: true));
        Assert.Equal(SkeletonKingAttack.Slam, brain.Choose(1f, inSlamReach: true, seesTarget: false, grounded: true));
    }

    [Fact]
    public void ThePickSpreadsAcrossWhatTheMomentAllows()
    {
        // A phase-3 king with a target close and in sight: over many rolls it uses more than one attack
        var seen = new HashSet<SkeletonKingAttack>();
        for (var r = 0; r < 40; r++)
        {
            var roll = r / 40f;
            var brain = new SkeletonKingBrain(() => roll);
            brain.Observe(Phase3);
            Rest(brain);
            seen.Add(brain.Choose(2f, inSlamReach: true, seesTarget: true, grounded: true));
        }
        seen.Remove(SkeletonKingAttack.None);
        Assert.True(seen.Count >= 3, $"only {seen.Count} attacks ever came up");
    }

    [Fact]
    public void EachPhaseUnlocksItsAttacks()
    {
        var close = 2f;
        var cage = (MobConfig.SkeletonKingCageMinRange + MobConfig.SkeletonKingCageMaxRange) * 0.5f;
        var charge = (MobConfig.SkeletonKingChargeMinRange + MobConfig.SkeletonKingChargeMaxRange) * 0.5f;
        foreach (var attack in new[] { SkeletonKingAttack.Charge, SkeletonKingAttack.Cage, SkeletonKingAttack.Summon })
        {
            var distance = attack == SkeletonKingAttack.Cage ? cage : charge;
            Assert.False(SkeletonKingBrain.Eligible(attack, 1, distance, false, true, true));
            Assert.True(SkeletonKingBrain.Eligible(attack, 2, distance, false, true, true));
        }
        foreach (var attack in new[] { SkeletonKingAttack.Whirl, SkeletonKingAttack.Rain })
        {
            Assert.False(SkeletonKingBrain.Eligible(attack, 2, close, true, true, true));
            Assert.True(SkeletonKingBrain.Eligible(attack, 3, close, true, true, true));
        }
        // The charge needs sight and the ground; the whirlwind a target close by
        Assert.False(SkeletonKingBrain.Eligible(SkeletonKingAttack.Charge, 3, charge, false, false, true));
        Assert.False(SkeletonKingBrain.Eligible(SkeletonKingAttack.Charge, 3, charge, false, true, false));
        Assert.False(SkeletonKingBrain.Eligible(SkeletonKingAttack.Whirl, 3, MobConfig.SkeletonKingWhirlTriggerReach + 2f,
            false, true, true));
    }

    [Fact]
    public void TheSecondFormShortensCooldownsAndQuickensTheWalk()
    {
        var calm = new SkeletonKingBrain(() => 1f);
        calm.Observe(Phase1);
        var enraged = new SkeletonKingBrain(() => 1f);
        enraged.Observe(Phase3);
        Assert.True(enraged.SpeedFactor > calm.SpeedFactor);
        Assert.True(enraged.CooldownScale < calm.CooldownScale);

        // A bludgeon picked in the second form comes back sooner than one in the first
        Assert.True(SkeletonKingBrain.CooldownOf(SkeletonKingAttack.Slam) * enraged.CooldownScale
                    < SkeletonKingBrain.CooldownOf(SkeletonKingAttack.Slam) * calm.CooldownScale);
    }
}
