using System.Numerics;
using VoxelEngine.Simulation.Weathering;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Weathering;

/// <summary>
/// Rules of the melt (<c>Melt</c>, the snow's and the ice's random tick, over <see cref="HeatField"/>): heat in reach
/// takes snow a layer at a time and ice the way breaking it does (air, never a new water source); the nearer the source
/// the hotter, nothing past its radius and nothing through a wall; a lit fire melts like a warming block; blocks meant
/// to stay cold never melt; and snow out of the cold thaws in the sun only, while snow in the cold keeps.
/// </summary>
public sealed class MeltTests
{
    public MeltTests() => TestContent.EnsureLoaded();

    private static ushort Stone => WeatheringPlot.Id("stone");
    private static ushort Torch => WeatheringPlot.Id("torch");

    private const int X = 8, Y = 5, Z = 8;

    private static readonly WeatheringInputs Night = WeatheringInputs.Calm with { Daylight = false };

    [Fact]
    public void HeatTakesSnowALayerAtATimeUntilTheCellIsEmpty()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        plot.Set(X, Y, Z, Stone);
        plot.Set(X + 1, Y, Z, Stone);
        plot.Set(X + 1, Y + 1, Z, Torch);
        plot.Set(X, Y + 1, Z, WeatheringPlot.Snow.Id, 3);

        var seen = 3;
        for (var i = 0; i < 200 && seen > 0; i++)
        {
            plot.Tick(X, Y + 1, Z, Night);
            var layers = plot.Layers(X, Y + 1, Z);
            Assert.InRange(seen - layers, 0, 1);
            seen = layers;
        }
        Assert.Equal(0, plot.At(X, Y + 1, Z).Id);
    }

    [Fact]
    public void IceInReachOfLavaGoesToAirNotToWater()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        var ice = WeatheringPlot.Id("ice");
        plot.Set(X, Y, Z, ice);
        plot.Set(X + 1, Y, Z, WeatheringPlot.Id("lava"));

        for (var i = 0; i < 50 && plot.At(X, Y, Z).Id == ice; i++) plot.Tick(X, Y, Z, Night);

        Assert.Equal(0, plot.At(X, Y, Z).Id);
    }

    [Theory]
    [InlineData("igloo_bricks")]
    [InlineData("permafrost")]
    [InlineData("frost_stone")]
    public void BlocksMeantToStayColdNeverMelt(string block)
    {
        var plot = new WeatheringPlot(warmth: 0f);
        var id = WeatheringPlot.Id(block);
        plot.Set(X, Y, Z, id);
        plot.Set(X + 1, Y, Z, WeatheringPlot.Id("lava"));

        for (var i = 0; i < 50; i++) plot.Tick(X, Y, Z, Night);

        Assert.Equal(id, plot.At(X, Y, Z).Id);
    }

    [Fact]
    public void NearerIsHotterAndPastTheRadiusIsCold()
    {
        const int radius = 4;
        var last = float.MaxValue;
        for (var d = 1f; d <= radius; d += 0.5f)
        {
            var heat = HeatField.Falloff(d, radius);
            Assert.True(heat > 0f && heat <= last, $"heat {heat} at {d}");
            last = heat;
        }
        Assert.Equal(1f, HeatField.Falloff(1f, radius));
        Assert.Equal(0f, HeatField.Falloff(radius + 0.01f, radius));
    }

    [Fact]
    public void ASourceReachesAsFarAsItsWarmRadiusAndAWallBlocksIt()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        var torch = BlockType.ById[Torch]!;
        plot.Set(X, Y, Z, Torch);
        var heat = new HeatField();

        Assert.True(heat.At(plot.Chunks, [], X + torch.WarmRadius, Y, Z) > 0f);
        Assert.Equal(0f, heat.At(plot.Chunks, [], X + torch.WarmRadius + 1, Y, Z));
        Assert.True(heat.At(plot.Chunks, [], X + 1, Y, Z) > heat.At(plot.Chunks, [], X + 2, Y, Z));

        plot.Set(X + 1, Y, Z, Stone);
        Assert.Equal(0f, heat.At(plot.Chunks, [], X + 2, Y, Z));
    }

    [Fact]
    public void ALitFireMeltsLikeAWarmingBlock()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        plot.Set(X, Y, Z, WeatheringPlot.Snow.Id, 2);
        var lit = new WeatheringInputs(WeatherState.Clear, false, [[new Vector3(X + 1, Y, Z)]]);

        for (var i = 0; i < 50 && plot.At(X, Y, Z).Id != 0; i++) plot.Tick(X, Y, Z, lit);

        Assert.Equal(0, plot.At(X, Y, Z).Id);
    }

    [Fact]
    public void SnowOutOfTheColdThawsInTheSunOnly()
    {
        // The plot's own worldgen column must not be one worldgen snows, or its snow would keep for that reason
        Assert.False(SnowGenerator.HasSnow(X, Z, SnowGenerator.ColdWeightAt(X, Z, Y + 1)));

        Assert.True(ThawedAfterTicks(warmth: 0.5f, WeatheringInputs.Calm), "warm snow in the sun never thawed");
        Assert.False(ThawedAfterTicks(warmth: 0.5f, Night), "warm snow thawed at night");
        Assert.False(ThawedAfterTicks(warmth: 0.5f, WeatheringInputs.Calm with { Weather = WeatheringPlot.Snowing }),
            "warm snow thawed while rain fell on it");
        Assert.False(ThawedAfterTicks(warmth: 0f, WeatheringInputs.Calm), "snow in the cold thawed");
    }

    private static bool ThawedAfterTicks(float warmth, WeatheringInputs inputs)
    {
        var plot = new WeatheringPlot(warmth);
        plot.Set(X, Y, Z, Stone);
        plot.Set(X, Y + 1, Z, WeatheringPlot.Snow.Id, 4);
        for (var i = 0; i < 100; i++) plot.Tick(X, Y + 1, Z, inputs);
        return plot.Layers(X, Y + 1, Z) < 4;
    }
}
