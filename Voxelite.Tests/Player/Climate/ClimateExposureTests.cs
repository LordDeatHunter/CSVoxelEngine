using VoxelEngine.Player.Climate;
using Xunit;

namespace VoxelEngine.Tests.Player.Climate;

/// <summary>The climate's gauges (<see cref="ClimateExposure"/>).</summary>
public sealed class ClimateExposureTests
{
    private const float Dt = 0.05f;

    private static readonly ClimateConditions Scorch = new(HeatLevel.Scorch, ColdLevel.None);
    private static readonly ClimateConditions Frozen = new(HeatLevel.None, ColdLevel.Frozen);

    // Steps for `seconds`, summing the heat's and the cold's damage
    private static (int Damage, int Cold) Run(ClimateExposure exposure, ClimateConditions conditions,
        ClimateProtection protection, float seconds)
    {
        var damage = 0;
        var cold = 0;
        for (var t = 0f; t < seconds; t += Dt)
        {
            var step = exposure.Step(Dt, conditions, protection);
            damage += step.HeatDamage;
            cold += step.ColdDamage;
        }
        return (damage, cold);
    }

    // Steps until the gauge read by `gauge` reaches the hurt threshold; false if it never does within the cap
    private static bool StepToThreshold(ClimateExposure exposure, ClimateConditions conditions,
        System.Func<ClimateExposure, float> gauge, out int damage)
    {
        damage = 0;
        for (var t = 0f; t < 2000f && gauge(exposure) < ClimateConfig.HurtThreshold; t += Dt)
        {
            var step = exposure.Step(Dt, conditions, ClimateProtection.None);
            damage += step.HeatDamage + step.ColdDamage;
        }
        return gauge(exposure) >= ClimateConfig.HurtThreshold;
    }

    [Fact]
    public void TheHeatShowsBeforeItHurtsAndDrainsOnlyPastItsThreshold()
    {
        var exposure = new ClimateExposure();
        Assert.True(StepToThreshold(exposure, Scorch, e => e.Heat, out var before));
        Assert.Equal(0, before);
        Assert.True(exposure.HeatHurts);
        Assert.True(Run(exposure, Scorch, ClimateProtection.None, 30f).Damage > 0);
    }

    [Fact]
    public void PastItsThresholdTheColdLandsSeparateHitsThatComeCloserTogetherTowardFull()
    {
        var exposure = new ClimateExposure();
        Assert.True(StepToThreshold(exposure, Frozen, e => e.Cold, out _));

        // From the threshold to well past full: every hit is its own step, the gaps between them shrink
        var hitTimes = new System.Collections.Generic.List<float>();
        var lastStepHit = false;
        for (var t = 0f; t < 40f; t += Dt)
        {
            var hits = exposure.ColdHits;
            var step = exposure.Step(Dt, Frozen, ClimateProtection.None);
            var hit = step.ColdDamage > 0;
            Assert.Equal(hit, exposure.ColdHits != hits);
            Assert.False(hit && lastStepHit, "two hits in a row: a drain, not separate hits");
            lastStepHit = hit;
            if (hit) hitTimes.Add(t);
        }
        Assert.True(hitTimes.Count >= 4);
        var firstGap = hitTimes[1] - hitTimes[0];
        var lastGap = hitTimes[^1] - hitTimes[^2];
        Assert.True(lastGap < firstGap, $"the hits did not come closer: {firstGap:0.00}s then {lastGap:0.00}s");
        // Never further apart than the hit before (a step's rounding aside)
        for (var i = 2; i < hitTimes.Count; i++)
            Assert.True(hitTimes[i] - hitTimes[i - 1] <= hitTimes[i - 1] - hitTimes[i - 2] + Dt * 1.5f);
        Assert.True(ClimateExposure.HitInterval(ClimateConfig.HurtThreshold) > ClimateExposure.HitInterval(1f));
    }
}
