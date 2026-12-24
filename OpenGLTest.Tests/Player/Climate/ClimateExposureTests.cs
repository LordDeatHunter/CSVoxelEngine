using VoxelEngine.Player;
using VoxelEngine.Player.Climate;
using Xunit;

namespace VoxelEngine.Tests.Player.Climate;

/// <summary>
/// The climate's gauges (<see cref="ClimateExposure"/>): a hot place fills the heat gauge and only past its threshold
/// does it drain health, faster in the deep heat than the scorchlands, water cools quicker than leaving the heat; a cold
/// place fills the cold gauge, faster in the frozen wasteland and under night, snow and water, a fire thaws it quicker
/// than leaving the cold; past the threshold the cold lands separate hits, closer together toward full, and it slows the
/// body more the fuller it is; worn protection slows both by its share and stops them at full.
/// </summary>
public sealed class ClimateExposureTests
{
    private const float Dt = 0.05f;

    private static readonly ClimateConditions Scorch = new(HeatLevel.Scorch, ColdLevel.None);
    private static readonly ClimateConditions DeepHeat = new(HeatLevel.Deep, ColdLevel.None);
    private static readonly ClimateConditions Taiga = new(HeatLevel.None, ColdLevel.Taiga);
    private static readonly ClimateConditions Frozen = new(HeatLevel.None, ColdLevel.Frozen);

    // Steps until the gauge read by `gauge` is full; the seconds it took (capped)
    private static float SecondsToFill(ClimateExposure exposure, ClimateConditions conditions, ClimateProtection protection,
        System.Func<ClimateExposure, float> gauge, float cap = 2000f)
    {
        var t = 0f;
        while (gauge(exposure) < 1f && t < cap)
        {
            exposure.Step(Dt, conditions, protection);
            t += Dt;
        }
        return t;
    }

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
    public void TheDeepHeatFillsAndDrainsFasterThanTheScorchlands()
    {
        var scorchFill = SecondsToFill(new ClimateExposure(), Scorch, ClimateProtection.None, e => e.Heat);
        var deepFill = SecondsToFill(new ClimateExposure(), DeepHeat, ClimateProtection.None, e => e.Heat);
        Assert.True(deepFill < scorchFill);

        var scorch = new ClimateExposure();
        var deep = new ClimateExposure();
        SecondsToFill(scorch, Scorch, ClimateProtection.None, e => e.Heat);
        SecondsToFill(deep, DeepHeat, ClimateProtection.None, e => e.Heat);
        Assert.True(Run(deep, DeepHeat, ClimateProtection.None, 60f).Damage
                    > Run(scorch, Scorch, ClimateProtection.None, 60f).Damage);
    }

    [Fact]
    public void TheHeatDrainsOverMinutesNotSeconds()
    {
        // The worst heat, unprotected, from a full gauge: a full pool lasts more than a minute
        var exposure = new ClimateExposure();
        SecondsToFill(exposure, DeepHeat, ClimateProtection.None, e => e.Heat);
        Assert.True(Run(exposure, DeepHeat, ClimateProtection.None, 60f).Damage < VoxelEngine.Player.PlayerHealth.MaxHealth);
    }

    [Fact]
    public void WaterCoolsFasterThanLeavingTheHeat()
    {
        var away = new ClimateExposure();
        var wet = new ClimateExposure();
        SecondsToFill(away, Scorch, ClimateProtection.None, e => e.Heat);
        SecondsToFill(wet, Scorch, ClimateProtection.None, e => e.Heat);

        Run(away, ClimateConditions.Mild, ClimateProtection.None, 2f);
        Run(wet, Scorch with { InWater = true }, ClimateProtection.None, 2f);
        Assert.True(wet.Heat < away.Heat);
        Assert.True(away.Heat < 1f);
        // In water, even in the heat, nothing drains
        Assert.Equal(0, Run(wet, Scorch with { InWater = true }, ClimateProtection.None, 10f).Damage);
    }

    [Fact]
    public void FullCoolingKeepsTheHeatGaugeEmptyAndHalfCoolingHalvesItsPace()
    {
        var cooled = new ClimateExposure();
        Run(cooled, Scorch, new ClimateProtection(0f, 1f, 1f), 120f);
        Assert.Equal(0f, cooled.Heat);

        var bare = SecondsToFill(new ClimateExposure(), Scorch, ClimateProtection.None, e => e.Heat);
        var half = SecondsToFill(new ClimateExposure(), Scorch, new ClimateProtection(0f, 0.5f, 0.5f), e => e.Heat);
        Assert.InRange(half / bare, 1.9f, 2.1f);
    }

    [Fact]
    public void TheDeepHeatReadsTheDeepCoolingShare()
    {
        // Full cooling at the surface, half of it deep: the scorchlands never heat, hell still does
        var amulet = new ClimateProtection(0f, 1f, 0.5f);
        var surface = new ClimateExposure();
        var deep = new ClimateExposure();
        Run(surface, Scorch, amulet, 60f);
        Run(deep, DeepHeat, amulet, 5f);
        Assert.Equal(0f, surface.Heat);
        Assert.True(deep.Heat > 0f);
    }

    [Fact]
    public void TheFrozenWastelandChillsFasterThanTheTaiga()
    {
        var taiga = new ClimateExposure();
        var frozen = new ClimateExposure();
        Run(taiga, Taiga, ClimateProtection.None, 10f);
        Run(frozen, Frozen, ClimateProtection.None, 10f);
        Assert.True(frozen.Cold > taiga.Cold);
    }

    [Fact]
    public void TheTaigaAloneNeverHurtsAndAtItsWorstStaysMilderThanTheFrozenWasteland()
    {
        var calm = new ClimateExposure();
        Assert.Equal(0, Run(calm, Taiga, ClimateProtection.None, 600f).Cold);
        Assert.True(calm.Cold > 0f);

        var blizzard = Taiga with { Night = true, Precipitation = 1f, Storm = 1f };
        var worst = new ClimateExposure();
        var frozen = new ClimateExposure();
        var taigaHarm = Run(worst, blizzard, ClimateProtection.None, 300f).Cold;
        Assert.True(taigaHarm > 0, "a night blizzard in the taiga should bite");
        Assert.True(taigaHarm < Run(frozen, Frozen, ClimateProtection.None, 300f).Cold);

        // Out of the wasteland into the calm taiga, a full gauge eases down to what the taiga holds
        Run(frozen, Taiga, ClimateProtection.None, 60f);
        Assert.Equal(calm.Cold, frozen.Cold, 3);
    }

    [Fact]
    public void NightSnowStormAndWaterEachMakeTheColdWorse()
    {
        var plain = SecondsToFill(new ClimateExposure(), Frozen, ClimateProtection.None, e => e.Cold);
        foreach (var worse in new[] { Frozen with { Night = true }, Frozen with { Precipitation = 1f }, Frozen with { Storm = 1f },
                     Frozen with { InWater = true } })
            Assert.True(SecondsToFill(new ClimateExposure(), worse, ClimateProtection.None, e => e.Cold) < plain,
                $"{worse} did not chill faster");
    }

    [Fact]
    public void AStormMakesTheHeatFillFaster() =>
        Assert.True(SecondsToFill(new ClimateExposure(), Scorch with { Storm = 1f }, ClimateProtection.None, e => e.Heat)
                    < SecondsToFill(new ClimateExposure(), Scorch, ClimateProtection.None, e => e.Heat));

    [Fact]
    public void BelowItsThresholdTheColdNeverHits()
    {
        var exposure = new ClimateExposure();
        Assert.True(StepToThreshold(exposure, Frozen with { Night = true }, e => e.Cold, out var before));
        Assert.Equal(0, before);
        Assert.Equal(0, exposure.ColdHits);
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

    [Fact]
    public void AFireThawsTheColdFasterThanLeavingAndStopsTheHits()
    {
        var byFire = new ClimateExposure();
        var leaving = new ClimateExposure();
        SecondsToFill(byFire, Frozen, ClimateProtection.None, e => e.Cold);
        SecondsToFill(leaving, Frozen, ClimateProtection.None, e => e.Cold);
        // A fire in the middle of the cold still beats walking out of it
        var (_, hits) = Run(byFire, Frozen with { Warmed = true }, ClimateProtection.None, 3f);
        Run(leaving, ClimateConditions.Mild, ClimateProtection.None, 3f);
        Assert.True(byFire.Cold < leaving.Cold);
        Assert.True(byFire.Cold < ClimateConfig.HurtThreshold);
        Assert.True(hits <= ClimateConfig.ColdHitDamage, "the hits went on by the fire");
    }

    [Fact]
    public void TheColdSlowsTheBodyMoreTheFullerItIs()
    {
        var exposure = new ClimateExposure();
        var factors = new System.Collections.Generic.List<float>();
        for (var t = 0f; t < 200f && exposure.Cold < 1f; t += Dt)
        {
            exposure.Step(Dt, Frozen, ClimateProtection.None);
            factors.Add(exposure.MoveFactor);
        }
        Assert.Equal(1f, factors[0]);
        for (var i = 1; i < factors.Count; i++)
            Assert.True(factors[i] <= factors[i - 1]);
        // No sudden drop: no one step takes off more than a small slice of the walk
        for (var i = 1; i < factors.Count; i++)
            Assert.True(factors[i - 1] - factors[i] < 0.05f);
        Assert.True(factors[^1] < 1f);
        Assert.True(factors[^1] > 0f);
    }

    [Fact]
    public void FullWarmthKeepsTheColdAwayAndPartialWarmthOnlySlowsIt()
    {
        var warm = new ClimateExposure();
        Run(warm, Frozen with { Night = true, InWater = true }, new ClimateProtection(1f, 0f, 0f), 300f);
        Assert.Equal(0f, warm.Cold);

        var bare = SecondsToFill(new ClimateExposure(), Frozen, ClimateProtection.None, e => e.Cold);
        var partial = SecondsToFill(new ClimateExposure(), Frozen, new ClimateProtection(0.5f, 0f, 0f), e => e.Cold);
        Assert.True(partial > bare);
        Assert.True(partial < 1000f, "half warmth never let the cold fill");
    }

    [Fact]
    public void AColdHitFlashesOnlyTheCrystalsWhileEveryOtherBlowFlashesTheScreen()
    {
        var cold = new PlayerHealth();
        cold.TakeDamage(2, DamageSource.Cold);
        Assert.True(cold.Health < cold.Max);
        Assert.Equal(0f, cold.DamageFlash);

        var lava = new PlayerHealth();
        lava.TakeDamage(2, DamageSource.Lava);
        Assert.True(lava.DamageFlash > 0f);
    }

    [Fact]
    public void AMirrorTellsWhenAStatusBroughtANewColdHit()
    {
        // The client bills a status's health drop as the cold's exactly when the hit count moved with it
        var mirror = new ClimateExposure();
        Assert.True(mirror.SetNet(0, 255, 1));
        Assert.False(mirror.SetNet(0, 255, 1));
        Assert.True(mirror.SetNet(0, 255, 2));
        // The count wraps: a wrapped step is still a new hit
        mirror.SetNet(0, 255, 255);
        Assert.True(mirror.SetNet(0, 255, 0));
    }

    [Fact]
    public void AMirrorShowsTheHurtOnlyWhenTheServersGaugeHurtsAndSlowsTheSame()
    {
        var server = new ClimateExposure();
        var mirror = new ClimateExposure();
        // Just short of the threshold: the client must not see it hurt yet
        while (server.Cold < ClimateConfig.HurtThreshold - 0.005f)
            server.Step(Dt, Frozen, ClimateProtection.None);
        mirror.SetNet(server.NetHeat, server.NetCold, server.ColdHits);
        Assert.False(mirror.ColdHurts);
        Assert.True(mirror.Cold > 0f);
        Assert.Equal(server.MoveFactor, mirror.MoveFactor);

        Run(server, Frozen, ClimateProtection.None, 20f);
        mirror.SetNet(server.NetHeat, server.NetCold, server.ColdHits);
        Assert.True(mirror.ColdHurts);
        Assert.Equal(server.ColdHits, mirror.ColdHits);
        Assert.Equal(server.MoveFactor, mirror.MoveFactor);
    }
}
