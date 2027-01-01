using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.Weather;

/// <summary>The dynamic weather's rules.</summary>
public sealed class WeatherTests
{
    private const int Seed = 1337;

    [Fact]
    public void TheCycleIsAPureFunctionOfSeedAndClock()
    {
        for (var t = 0.0; t < WeatherConfig.SpellSeconds * 20; t += 97.3)
            Assert.Equal(WeatherCycle.At(Seed, t), WeatherCycle.At(Seed, t));

        // Another seed draws another sequence of spells
        var differs = false;
        for (long spell = 0; spell < 40 && !differs; spell++)
            differs = WeatherCycle.Spell(Seed, spell) != WeatherCycle.Spell(Seed + 1, spell);
        Assert.True(differs);
    }

    [Fact]
    public void LightningStrikesOnlyInAStormAndAllClientsAgree()
    {
        var strikes = 0;
        for (var t = 0.0; t < 600.0; t += 0.05)
        {
            Assert.Equal(0f, Lightning.Flash(t, 0f));
            var flash = Lightning.Flash(t, 1f);
            Assert.InRange(flash, 0f, 1f);
            Assert.Equal(flash, Lightning.Flash(t, 1f));
            if (flash > 0.5f) strikes++;
        }
        Assert.True(strikes > 0, "a full storm never struck in ten minutes");
    }
}
