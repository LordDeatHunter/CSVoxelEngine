using VoxelEngine.Player.Climate;
using Xunit;

namespace VoxelEngine.Tests.Player.Climate;

/// <summary>
/// The climate's gauges (<see cref="ClimateExposure"/>): a hot place fills the heat gauge and only a full gauge drains
/// health, faster in the deep heat than the scorchlands, water cools quicker than leaving the heat; a cold place fills
/// the cold gauge, faster in the frozen wasteland and under night, snow and water, a fire thaws it quicker than leaving
/// the cold, and a full gauge renews the frostburn; worn protection slows both by its share and stops them at full.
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

    // Steps for `seconds`, summing the heat's damage and counting the frostburn renewals
    private static (int Damage, int Renewals) Run(ClimateExposure exposure, ClimateConditions conditions,
        ClimateProtection protection, float seconds)
    {
        var damage = 0;
        var renewals = 0;
        for (var t = 0f; t < seconds; t += Dt)
        {
            var step = exposure.Step(Dt, conditions, protection);
            damage += step.HeatDamage;
            if (step.RenewFrostburn) renewals++;
        }
        return (damage, renewals);
    }

    [Fact]
    public void TheHeatHurtsOnlyOnceItsGaugeIsFull()
    {
        var exposure = new ClimateExposure();
        var fill = SecondsToFill(exposure, Scorch, ClimateProtection.None, e => e.Heat);
        Assert.True(fill > 1f, "the heat gauge filled at once");

        var fresh = new ClimateExposure();
        Assert.Equal(0, Run(fresh, Scorch, ClimateProtection.None, fill * 0.9f).Damage);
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
        var taiga = SecondsToFill(new ClimateExposure(), Taiga, ClimateProtection.None, e => e.Cold);
        var frozen = SecondsToFill(new ClimateExposure(), Frozen, ClimateProtection.None, e => e.Cold);
        Assert.True(frozen < taiga);
    }

    [Fact]
    public void NightSnowAndWaterEachMakeTheColdWorse()
    {
        var plain = SecondsToFill(new ClimateExposure(), Taiga, ClimateProtection.None, e => e.Cold);
        foreach (var worse in new[] { Taiga with { Night = true }, Taiga with { Precipitation = 1f }, Taiga with { InWater = true } })
            Assert.True(SecondsToFill(new ClimateExposure(), worse, ClimateProtection.None, e => e.Cold) < plain,
                $"{worse} did not chill faster");
    }

    [Fact]
    public void AFullColdGaugeRenewsTheFrostburnAndAFireThawsItFasterThanLeaving()
    {
        var exposure = new ClimateExposure();
        SecondsToFill(exposure, Frozen, ClimateProtection.None, e => e.Cold);
        Assert.True(Run(exposure, Frozen, ClimateProtection.None, 5f).Renewals >= 2);

        var byFire = new ClimateExposure();
        var leaving = new ClimateExposure();
        SecondsToFill(byFire, Frozen, ClimateProtection.None, e => e.Cold);
        SecondsToFill(leaving, Frozen, ClimateProtection.None, e => e.Cold);
        // A fire in the middle of the cold still beats walking out of it
        var (_, renewals) = Run(byFire, Frozen with { Warmed = true }, ClimateProtection.None, 3f);
        Run(leaving, ClimateConditions.Mild, ClimateProtection.None, 3f);
        Assert.Equal(0, renewals);
        Assert.True(byFire.Cold < leaving.Cold);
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
    public void AMirrorShowsAFullGaugeOnlyWhenTheServersIsFull()
    {
        var server = new ClimateExposure();
        var mirror = new ClimateExposure();
        // Just short of full: the client must not see it hurt yet
        while (server.Cold < 0.99f)
            server.Step(Dt, Frozen, ClimateProtection.None);
        mirror.SetNet(server.NetHeat, server.NetCold);
        Assert.False(mirror.ColdHurts);
        Assert.True(mirror.Cold > 0f);

        SecondsToFill(server, Frozen, ClimateProtection.None, e => e.Cold);
        mirror.SetNet(server.NetHeat, server.NetCold);
        Assert.True(mirror.ColdHurts);
    }
}
