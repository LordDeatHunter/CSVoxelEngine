using VoxelEngine.Entities.Dummies;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Entities.Dummies;

/// <summary>
/// The number on a training dummy's sign (<see cref="DamageMeter"/>): a first blow reads as itself, a steady swing as its
/// true rate, a burst as one blow, the number holds through any quiet, and a hit after a long one starts a new bout.
/// </summary>
public sealed class DamageMeterTests
{
    private static void Wait(DamageMeter meter, float seconds)
    {
        const int steps = 40;
        for (var i = 0; i < steps; i++) meter.Tick(seconds / steps);
    }

    [Fact]
    public void AFirstBlowReadsItsOwnDamageAndNeverARateOfThousands()
    {
        var meter = new DamageMeter();
        Assert.Equal(0f, meter.Dps);
        Wait(meter, 0.01f);
        meter.Add(12);
        Assert.Equal(12f, meter.Dps, 3);
    }

    [Theory]
    [InlineData(10, 0.5f)]
    [InlineData(30, 1.5f)]
    [InlineData(7, 2f)]
    public void ASteadySwingReadsItsDamageOverItsPaceFromTheSecondBlowOn(int damage, float pace)
    {
        var meter = new DamageMeter();
        meter.Add(damage);
        for (var blow = 2; blow <= 12; blow++)
        {
            Wait(meter, pace);
            meter.Add(damage);
            if (blow * pace >= DummyConfig.MinBoutSeconds) Assert.Equal(damage / pace, meter.Dps, 1);
        }
    }

    [Fact]
    public void ManyHitsAtOnceAreOneBlowAndAddUp()
    {
        var single = new DamageMeter();
        var spray = new DamageMeter();
        for (var swing = 0; swing < 5; swing++)
        {
            single.Add(20);
            for (var i = 0; i < 4; i++) spray.Add(5);
            Wait(single, 1f);
            Wait(spray, 1f);
        }
        Assert.Equal(single.Dps, spray.Dps, 3);
    }

    [Fact]
    public void TheNumberHoldsWhenTheHitsStopUntilTheNextBoutStartsAfresh()
    {
        var meter = new DamageMeter();
        for (var i = 0; i < 6; i++)
        {
            meter.Add(40);
            Wait(meter, 0.5f);
        }
        var last = meter.Dps;
        Wait(meter, DummyConfig.BoutGapSeconds * 20f);
        Assert.Equal(last, meter.Dps);
        Assert.False(meter.InBout);

        meter.Add(3);
        Assert.Equal(3f, meter.Dps, 3);
    }

    [Fact]
    public void APauseShorterThanTheGapStaysInTheBoutAndLowersTheRate()
    {
        var meter = new DamageMeter();
        for (var i = 0; i < 4; i++)
        {
            meter.Add(20);
            Wait(meter, 0.5f);
        }
        var before = meter.Dps;
        Wait(meter, DummyConfig.BoutGapSeconds - 1f);
        Assert.True(meter.InBout);
        meter.Add(20);
        Assert.InRange(meter.Dps, 1f, before - 1f);
    }

    [Fact]
    public void AHeldNumberIsShownButCountsIntoNoBout()
    {
        var meter = new DamageMeter();
        meter.Hold(55f);
        Assert.Equal(55f, meter.Dps);
        meter.Add(8);
        Assert.Equal(8f, meter.Dps, 3);
        meter.Hold(float.NaN);
        Assert.Equal(0f, meter.Dps);
    }

    [Fact]
    public void TheWrittenNumberStaysShortHoweverHighItRuns()
    {
        for (var dps = 0.1f; dps < NetEntity.DpsMax; dps *= 1.37f)
            Assert.InRange(DamageMeter.Format(dps).Length, 1, 6);
    }
}
