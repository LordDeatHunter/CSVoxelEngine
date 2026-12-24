using System.Numerics;
using VoxelEngine.Simulation.Weathering;
using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Weathering;

/// <summary>
/// Rules of the snowfall (<see cref="Snowfall"/>, drawn by <see cref="WeatherDraw"/>): falling snow lays a first layer
/// on an exposed top that carries snow and grows a snow cell by one, only on the column's top under open sky, buries a
/// small plant but never settles on what sheds snow (harvestable plants, a fluid, a chest, farmland), never where heat reaches, never past the cap or the drift step;
/// and it falls only where the sky itself shows snow, heavier with heavier weather.
/// </summary>
public sealed class SnowfallTests
{
    public SnowfallTests() => TestContent.EnsureLoaded();

    private static ushort Stone => WeatheringPlot.Id("stone");

    // The ground cell the cases stand on, inside the lower chunk
    private const int X = 8, Y = 5, Z = 8;

    [Fact]
    public void SnowSettlesOnABareTopAndThenGrowsTheLayer()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        plot.Set(X, Y, Z, Stone);

        plot.Snowfall(X, Z, WeatheringPlot.Snowing);
        Assert.Equal(1, plot.Layers(X, Y + 1, Z));

        plot.Snowfall(X, Z, WeatheringPlot.Snowing);
        Assert.Equal(2, plot.Layers(X, Y + 1, Z));
        Assert.Equal(Stone, plot.At(X, Y, Z).Id);
    }

    [Fact]
    public void SnowLandsOnTheRoofNotUnderIt()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        plot.Set(X, Y, Z, Stone);
        plot.Set(X, Y + 6, Z, Stone);

        plot.Snowfall(X, Z, WeatheringPlot.Snowing);

        Assert.Equal(1, plot.Layers(X, Y + 7, Z));
        Assert.Equal(0, plot.At(X, Y + 1, Z).Id);
    }

    [Theory]
    [InlineData("water")]
    [InlineData("cotton_plant")]
    [InlineData("wooden_chest")]
    [InlineData("farmland")]
    [InlineData("torch")]
    public void NothingSettlesOnATopThatShedsSnow(string block)
    {
        var plot = new WeatheringPlot(warmth: 0f);
        plot.Set(X, Y - 1, Z, Stone);
        plot.Set(X, Y, Z, WeatheringPlot.Id(block));

        for (var i = 0; i < 4; i++) plot.Snowfall(X, Z, WeatheringPlot.Snowing);

        Assert.Equal(0, plot.At(X, Y + 1, Z).Id);
        Assert.Equal(WeatheringPlot.Id(block), plot.At(X, Y, Z).Id);
    }

    [Fact]
    public void SnowBuriesASmallPlantButLeavesAHarvestablePlantStanding()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        plot.Set(X, Y, Z, WeatheringPlot.Id("grass"));
        plot.Set(X, Y + 1, Z, WeatheringPlot.Id("tall_grass"));
        plot.Snowfall(X, Z, WeatheringPlot.Snowing);
        Assert.Equal(1, plot.Layers(X, Y + 1, Z));

        var cotton = WeatheringPlot.Id("cotton_plant");
        plot.Set(X + 2, Y, Z, WeatheringPlot.Id("grass"));
        plot.Set(X + 2, Y + 1, Z, cotton);
        plot.Snowfall(X + 2, Z, WeatheringPlot.Snowing);
        Assert.Equal(cotton, plot.At(X + 2, Y + 1, Z).Id);
        Assert.Equal(0, plot.At(X + 2, Y + 2, Z).Id);
    }

    [Fact]
    public void GrowthStopsAtTheCapWhichNeverTrapsABody()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        plot.Set(X, Y, Z, Stone);
        // A drift needs its neighbors deep too, so the whole row of five columns snows
        for (var dx = -2; dx <= 2; dx++)
        for (var dz = -2; dz <= 2; dz++)
            plot.Set(X + dx, Y, Z + dz, Stone);

        for (var i = 0; i < 40; i++)
        for (var dx = -2; dx <= 2; dx++)
        for (var dz = -2; dz <= 2; dz++)
            plot.Snowfall(X + dx, Z + dz, WeatheringPlot.Snowing);

        var layers = plot.Layers(X, Y + 1, Z);
        Assert.Equal(SnowCover.CapAt(WeatheringPlot.Snow, X, Y + 1, Z), layers);
        Assert.False(BlockType.IsSolidCell(WeatheringPlot.Snow.Id, (byte)layers));
    }

    [Fact]
    public void AColumnNeverOutgrowsABareNeighborByMoreThanTheDriftStep()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            plot.Set(X + dx, Y, Z + dz, Stone);

        for (var i = 0; i < 20; i++) plot.Snowfall(X, Z, WeatheringPlot.Snowing);

        Assert.Equal(WeatheringConfig.SnowDriftStep, plot.Layers(X, Y + 1, Z));

        // Once the neighbors catch up, the middle may grow again
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            if (dx != 0 || dz != 0) plot.Snowfall(X + dx, Z + dz, WeatheringPlot.Snowing);
        plot.Snowfall(X, Z, WeatheringPlot.Snowing);
        Assert.Equal(WeatheringConfig.SnowDriftStep + 1, plot.Layers(X, Y + 1, Z));
    }

    [Fact]
    public void NoSnowSettlesWhereHeatWouldMeltIt()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        for (var dx = 0; dx <= 1; dx++) plot.Set(X + dx, Y, Z, Stone);
        plot.Set(X + 1, Y + 1, Z, WeatheringPlot.Id("torch"));

        plot.Snowfall(X, Z, WeatheringPlot.Snowing);
        Assert.Equal(0, plot.At(X, Y + 1, Z).Id);

        // A lit fire cell in reach keeps it bare the same way
        var fire = new WeatheringPlot(warmth: 0f);
        fire.Set(X, Y, Z, Stone);
        fire.Snowfall(X, Z, WeatheringPlot.Snowing, [[new Vector3(X + 2, Y + 1, Z)]]);
        Assert.Equal(0, fire.At(X, Y + 1, Z).Id);
    }

    [Fact]
    public void AColumnUnderAnUnknownSkyIsLeftAlone()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        plot.Set(X, Y, Z, Stone);
        // The highest loaded chunk is not all air: what stands over it is not known
        plot.Set(0, 31, 0, Stone);

        plot.Snowfall(X, Z, WeatheringPlot.Snowing);

        Assert.Equal(0, plot.At(X, Y + 1, Z).Id);
    }

    [Fact]
    public void SnowFallsOnlyWhereTheSkyShowsSnowAndHarderInHeavierWeather()
    {
        var cold = new WeatheringPlot(warmth: 0f).Chunks.ColumnSource;
        var temperate = new WeatheringPlot(warmth: 0.5f).Chunks.ColumnSource;
        var hot = new WeatheringPlot(warmth: 1f).Chunks.ColumnSource;

        Assert.True(SnowCover.SnowfallAt(cold, WeatheringPlot.Snowing, X, Z) > 0f);
        Assert.Equal(0f, SnowCover.SnowfallAt(temperate, WeatheringPlot.Snowing, X, Z));
        Assert.Equal(0f, SnowCover.SnowfallAt(hot, WeatheringPlot.Snowing, X, Z));
        Assert.Equal(0f, SnowCover.SnowfallAt(cold, WeatherState.Clear, X, Z));
        Assert.True(SnowCover.SnowfallAt(cold, WeatherState.Of(WeatherKind.Rain, 1f), X, Z)
                    > SnowCover.SnowfallAt(cold, WeatherState.Of(WeatherKind.Rain, 0.2f), X, Z));
    }

    [Fact]
    public void ADrawUnderAClearSkyLaysNothing()
    {
        var plot = new WeatheringPlot(warmth: 0f);
        plot.Set(X, Y, Z, Stone);

        plot.Snowfall(X, Z, WeatherState.Clear);

        Assert.Equal(0, plot.At(X, Y + 1, Z).Id);
    }
}
